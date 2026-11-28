using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Everything <see cref="VehicleSim"/> needs, as plain data. Built from ScriptableObjects on the Unity side.</summary>
    public sealed class VehicleSimParams
    {
        public TireParams[] Tires;
        public SuspensionParams[] Suspensions;
        public AxleParams[] Axles;
        public EngineParams Engine;
        public TransmissionParams Transmission;
        public DrivetrainParams Drivetrain;
        public TransmissionType TransmissionType = TransmissionType.Manual;
        public bool ClutchAssist;
        /// <summary>Sub-steps per physics tick (8 at 100 Hz = 800 Hz wheel/drivetrain integration).</summary>
        public int Substeps = 8;
        /// <summary>Sequential-impulse iterations for the drivetrain constraints.</summary>
        public int SolverIterations = 8;
    }

    /// <summary>
    /// Pure C# vehicle simulation: wheels (hub + tire), engine, gearbox, transfer case, differentials and brakes.
    /// The chassis is NOT simulated here: the caller supplies contact kinematics each tick and applies the
    /// averaged forces to its rigid body. Allocation-free after construction.
    /// </summary>
    public sealed class VehicleSim
    {
        public readonly WheelSim[] Wheels;
        public readonly AxleParams[] Axles;
        public readonly EngineSim Engine;
        public readonly TransmissionSim Transmission;
        public readonly DrivetrainParams Drivetrain;
        public readonly int Substeps;
        public readonly int SolverIterations;

        // Drivetrain bodies: index 0 = engine crank, 1..N = wheels.
        private readonly int _bodyCount;
        private readonly float[] _omega;
        private readonly float[] _invI;
        private readonly float[] _driveWeight; // per wheel: ω_shaft = Σ w_i ω_i
        private readonly ConstraintRow[] _rows;
        private int _rowCount;
        private readonly float _converterK;

        // ---- Telemetry (tick averages / latest) ----
        /// <summary>Torque the clutch / lock-up clutch transmits from crank to gearbox (N·m, tick average).</summary>
        public float ClutchTorque { get; private set; }
        public float DriveshaftTorque { get; private set; }
        public float ConverterTorque { get; private set; }
        public float ShaftAngularVelocity { get; private set; }
        /// <summary>Total ratio engine → driveshaft-average-wheel (signed). 0 when decoupled.</summary>
        public float TotalRatio { get; private set; }
        public TransferMode Transfer { get; private set; }
        public bool DiffLocked { get; private set; }

        private float _clutchSum, _convSum;
        private float _lastShaftTorque;

        public VehicleSim(VehicleSimParams p)
        {
            if (p.Tires == null || p.Suspensions == null || p.Tires.Length != p.Suspensions.Length)
                throw new ArgumentException("Tires and Suspensions must be non-null and the same length.");

            int n = p.Tires.Length;
            Wheels = new WheelSim[n];
            for (int i = 0; i < n; i++) Wheels[i] = new WheelSim(p.Tires[i], p.Suspensions[i]);

            Axles = p.Axles ?? Array.Empty<AxleParams>();
            Engine = new EngineSim(p.Engine);
            Transmission = new TransmissionSim(p.Transmission, p.TransmissionType, p.ClutchAssist);
            Drivetrain = p.Drivetrain;
            Substeps = Math.Max(1, p.Substeps);
            SolverIterations = Math.Max(1, p.SolverIterations);

            _bodyCount = n + 1;
            _omega = new float[_bodyCount];
            _invI = new float[_bodyCount];
            _driveWeight = new float[n];
            _invI[0] = Engine.InvInertia;
            for (int i = 0; i < n; i++) _invI[i + 1] = 1f / Wheels[i].Inertia;

            // engine friction + clutch/lock-up + park + driveline drag + brakes (n) + axle locks + centre locks
            int maxRows = 4 + n + 2 * Axles.Length;
            _rows = new ConstraintRow[maxRows];
            for (int i = 0; i < maxRows; i++) _rows[i] = new ConstraintRow(_bodyCount);

            // Torque converter capacity: absorbs the engine's WOT torque at the stall speed with the turbine held.
            float stallW = Math.Max(100f, p.Transmission.ConverterStallRpm) * MathX.RpmToRadPerSec;
            float stallT = Math.Max(1f, p.Engine.TorqueCurve.Evaluate(p.Transmission.ConverterStallRpm));
            _converterK = stallT / (stallW * stallW);

            Reset(false);
        }

        /// <summary>Reset dynamic state. Suspension starts at mid travel.</summary>
        public void Reset(bool engineRunning)
        {
            for (int i = 0; i < Wheels.Length; i++) Wheels[i].Reset(Wheels[i].Suspension.Travel * 0.5f);
            Engine.Reset(engineRunning);
            Transmission.Reset();
            ClutchTorque = DriveshaftTorque = ConverterTorque = 0f;
            _lastShaftTorque = 0f;
        }

        public float EngineRpm => Engine.Rpm;

        /// <summary>Sequential shift (see <see cref="TransmissionSim.RequestShift"/>).</summary>
        public bool RequestShift(int direction, float clutchPedal, float forwardSpeed) =>
            Transmission.RequestShift(direction, clutchPedal, forwardSpeed);

        /// <summary>Advance the vehicle by one physics tick.</summary>
        /// <param name="dt">Physics tick (s), e.g. 0.01.</param>
        /// <param name="c">Driver controls.</param>
        /// <param name="contacts">One entry per wheel, from the contact sampler.</param>
        public void Step(float dt, in VehicleControls c, WheelContact[] contacts)
        {
            int n = Wheels.Length;
            if (contacts == null || contacts.Length < n) throw new ArgumentException("contacts must have one entry per wheel");

            Engine.Ignition = c.Ignition;
            Transfer = c.Transfer;
            DiffLocked = c.DiffLock;
            ComputeDriveWeights(c.Transfer);

            // Low range is a property of the transfer case, whether the drive is part-time or permanent.
            float range = (c.Transfer == TransferMode.FourLow && Drivetrain.LowRangeRatio > 1f)
                ? Drivetrain.LowRangeRatio : 1f;
            float finalTimesRange = Transmission.P.FinalDrive * range;

            // Shaft speed from the previous tick drives the shift scheduler.
            float shaftW = ShaftOmega();
            Transmission.Update(dt, c.Throttle, Math.Abs(shaftW) * finalTimesRange * MathX.RadPerSecToRpm);

            for (int i = 0; i < n; i++) Wheels[i].BeginTick(contacts[i]);

            float h = dt / Substeps;
            _clutchSum = 0f;
            _convSum = 0f;

            for (int s = 0; s < Substeps; s++)
            {
                float t = s * h;

                // 1. Tire normal + friction forces (use ω from the previous sub-step).
                for (int i = 0; i < n; i++)
                {
                    Wheels[i].ComputeNormalForce(t);
                    Wheels[i].ComputeTireForces(h);
                }

                // 2. Suspension hubs (anti-roll bars couple left/right).
                for (int a = 0; a < Axles.Length; a++)
                {
                    int l = Axles[a].LeftWheel, r = Axles[a].RightWheel;
                    if (!ValidWheel(l) || !ValidWheel(r)) continue;
                    float k = 0.5f * (Wheels[l].Suspension.AntiRollStiffness + Wheels[r].Suspension.AntiRollStiffness);
                    float f = k * (Wheels[l].Compression - Wheels[r].Compression);
                    Wheels[l].IntegrateHub(h, f);
                    Wheels[r].IntegrateHub(h, -f);
                }
                for (int i = 0; i < n; i++)
                    if (!IsOnAxle(i)) Wheels[i].IntegrateHub(h, 0f);

                // 3. Drivetrain.
                StepDrivetrain(h, c, finalTimesRange);

                for (int i = 0; i < n; i++) Wheels[i].EndSubstep(h);
            }

            for (int i = 0; i < n; i++) Wheels[i].EndTick();
            ClutchTorque = _clutchSum / Substeps;
            ConverterTorque = _convSum / Substeps;
            ShaftAngularVelocity = ShaftOmega();
        }

        private bool ValidWheel(int i) => i >= 0 && i < Wheels.Length;

        private bool IsOnAxle(int wheel)
        {
            for (int a = 0; a < Axles.Length; a++)
                if (Axles[a].LeftWheel == wheel || Axles[a].RightWheel == wheel) return true;
            return false;
        }

        private bool AxleDriven(int a, TransferMode mode)
        {
            if (Axles[a].DriveShare <= 0f) return false;
            if (Drivetrain.PartTime4WD && mode == TransferMode.TwoHigh) return Axles[a].PrimaryDrive;
            return true;
        }

        private void ComputeDriveWeights(TransferMode mode)
        {
            Array.Clear(_driveWeight, 0, _driveWeight.Length);
            float total = 0f;
            for (int a = 0; a < Axles.Length; a++)
                if (AxleDriven(a, mode)) total += Axles[a].DriveShare;
            if (total <= 0f) return;

            for (int a = 0; a < Axles.Length; a++)
            {
                if (!AxleDriven(a, mode)) continue;
                float share = Axles[a].DriveShare / total;
                if (ValidWheel(Axles[a].LeftWheel)) _driveWeight[Axles[a].LeftWheel] += 0.5f * share;
                if (ValidWheel(Axles[a].RightWheel)) _driveWeight[Axles[a].RightWheel] += 0.5f * share;
            }
        }

        private float ShaftOmega()
        {
            float w = 0f;
            for (int i = 0; i < Wheels.Length; i++) w += _driveWeight[i] * Wheels[i].AngularVelocity;
            return w;
        }

        private void StepDrivetrain(float h, in VehicleControls c, float finalTimesRange)
        {
            int n = Wheels.Length;
            float[] w = _omega;
            w[0] = Engine.AngularVelocity;
            for (int i = 0; i < n; i++) w[i + 1] = Wheels[i].AngularVelocity;

            float ratio = Transmission.CurrentRatio * finalTimesRange; // engine ω = ratio · ω_shaft
            TotalRatio = ratio;
            bool coupled = Math.Abs(ratio) > 1e-4f;
            bool auto = Transmission.Type == TransmissionType.Automatic;

            // ---- External torques ----
            float engineTorque = Engine.ExternalTorque(c.Throttle, c.Starter, h);
            w[0] += engineTorque * _invI[0] * h;

            for (int i = 0; i < n; i++) w[i + 1] += Wheels[i].TireTorque * _invI[i + 1] * h;

            float shaftW = 0f;
            for (int i = 0; i < n; i++) shaftW += _driveWeight[i] * w[i + 1];

            // Torque converter (explicit fluid coupling) when the lock-up clutch is open.
            float tcTorque = 0f;      // impeller (engine-side) torque
            float turbineTorque = 0f; // turbine (gearbox-input) torque
            if (auto && coupled)
            {
                float we = w[0];
                float wt = ratio * shaftW;
                float sr = Math.Abs(we) > 1f ? wt / we : 0f;
                if (!Transmission.LockupEngaged)
                {
                    if (Transmission.Gear >= Transmission.P.LockupMinGear && sr > 0.9f && Engine.Rpm > 1200f)
                        Transmission.LockupEngaged = true;
                }
                else if (sr < 0.8f || Engine.Rpm < 1100f || Transmission.Gear < Transmission.P.LockupMinGear)
                {
                    Transmission.LockupEngaged = false;
                }

                if (!Transmission.LockupEngaged)
                {
                    float pump = _converterK * (we * Math.Abs(we) - wt * Math.Abs(wt));
                    float cp = Math.Max(0.05f, Transmission.P.ConverterCouplingPoint);
                    float tr = pump > 0f && sr < cp
                        ? MathX.Lerp(Transmission.P.ConverterStallTorqueRatio, 1f, Math.Max(0f, sr) / cp)
                        : 1f;
                    float turbine = pump * tr;
                    w[0] -= pump * _invI[0] * h;
                    float shaftTorque = turbine * ratio;
                    for (int i = 0; i < n; i++)
                        w[i + 1] += _driveWeight[i] * shaftTorque * _invI[i + 1] * h;
                    tcTorque = pump;
                    turbineTorque = turbine;
                }
            }
            else
            {
                Transmission.LockupEngaged = false;
            }

            // ---- Constraints ----
            _rowCount = 0;

            // Engine friction: crank speed → 0, bounded by friction torque.
            {
                ConstraintRow row = NextRow();
                row.J[0] = 1f;
                row.SetBounds(Engine.FrictionTorque() * h);
            }

            // Brakes + rolling resistance per wheel.
            for (int a = 0; a < Axles.Length; a++)
            {
                AddBrakeRow(Axles[a].LeftWheel, Axles[a], c, h);
                AddBrakeRow(Axles[a].RightWheel, Axles[a], c, h);
            }

            // Driveline drag on the shaft.
            if (Drivetrain.DrivelineDrag > 0f && AnyDriveWeight())
            {
                ConstraintRow row = NextRow();
                for (int i = 0; i < n; i++) row.J[i + 1] = _driveWeight[i];
                row.SetBounds(Drivetrain.DrivelineDrag * h);
            }

            // Differential locks.
            for (int a = 0; a < Axles.Length; a++)
            {
                ref readonly AxleParams ax = ref Axles[a];
                if (!ValidWheel(ax.LeftWheel) || !ValidWheel(ax.RightWheel)) continue;
                float cap;
                switch (ax.Differential)
                {
                    case DiffType.Welded: cap = float.PositiveInfinity; break;
                    case DiffType.Locker: cap = c.DiffLock ? float.PositiveInfinity : 0f; break;
                    case DiffType.LimitedSlip:
                        cap = ax.LsdPreload + ax.LsdBias * Math.Abs(_lastShaftTorque) * (_driveWeight[ax.LeftWheel] + _driveWeight[ax.RightWheel]);
                        break;
                    default: cap = 0f; break;
                }
                if (cap <= 0f) continue;
                ConstraintRow row = NextRow();
                row.J[ax.LeftWheel + 1] = 1f;
                row.J[ax.RightWheel + 1] = -1f;
                row.SetBounds(float.IsPositiveInfinity(cap) ? cap : cap * h);
            }

            // Centre / inter-axle locks between consecutive driven axles.
            bool centreLocked = Drivetrain.PartTime4WD
                ? c.Transfer != TransferMode.TwoHigh
                : Drivetrain.CenterDiff == DiffType.Welded || (Drivetrain.CenterDiff == DiffType.Locker && c.CenterDiffLock);
            if (centreLocked)
            {
                int prev = -1;
                for (int a = 0; a < Axles.Length; a++)
                {
                    if (!AxleDriven(a, c.Transfer)) continue;
                    if (prev >= 0)
                    {
                        ConstraintRow row = NextRow();
                        AddAxleSpeed(row, prev, 0.5f);
                        AddAxleSpeed(row, a, -0.5f);
                        row.SetBounds(float.PositiveInfinity);
                    }
                    prev = a;
                }
            }

            // Park pawl.
            if (Transmission.IsPark && AnyDriveWeight())
            {
                ConstraintRow row = NextRow();
                for (int i = 0; i < n; i++) row.J[i + 1] = _driveWeight[i];
                row.SetBounds(float.PositiveInfinity);
            }

            // Clutch (manual) or lock-up clutch (automatic): ω_e − ratio·ω_shaft = 0.
            ConstraintRow clutch = null;
            if (coupled)
            {
                float cap = auto
                    ? (Transmission.LockupEngaged ? Transmission.P.LockupCapacity : 0f)
                    : Transmission.ManualClutchCapacity(c.Clutch, Engine.Rpm, Engine.P.IdleRpm);
                if (cap > 0f)
                {
                    clutch = NextRow();
                    clutch.J[0] = 1f;
                    for (int i = 0; i < n; i++) clutch.J[i + 1] = -ratio * _driveWeight[i];
                    clutch.SetBounds(cap * h);
                }
            }
            else if (!auto)
            {
                Transmission.ManualClutchCapacity(c.Clutch, Engine.Rpm, Engine.P.IdleRpm); // keeps telemetry fresh
            }

            for (int r = 0; r < _rowCount; r++) _rows[r].Prepare(_invI, _bodyCount);
            for (int it = 0; it < SolverIterations; it++)
                for (int r = 0; r < _rowCount; r++) _rows[r].Solve(w, _invI, _bodyCount);

            // ---- Write back ----
            Engine.AngularVelocity = w[0];
            for (int i = 0; i < n; i++) Wheels[i].AngularVelocity = w[i + 1];
            Engine.PostSubstep(c.Starter);

            // The row's impulse acts on the crank (J[0] = 1); torque delivered to the gearbox is its negative.
            float clutchT = clutch != null ? -clutch.Impulse / h : 0f;
            _clutchSum += clutchT;
            _convSum += tcTorque;
            float shaftTorqueNow = (clutchT + turbineTorque) * ratio;
            _lastShaftTorque = shaftTorqueNow;
            DriveshaftTorque = shaftTorqueNow;
        }

        private bool AnyDriveWeight()
        {
            for (int i = 0; i < _driveWeight.Length; i++) if (_driveWeight[i] > 0f) return true;
            return false;
        }

        private void AddAxleSpeed(ConstraintRow row, int axle, float k)
        {
            if (ValidWheel(Axles[axle].LeftWheel)) row.J[Axles[axle].LeftWheel + 1] += k;
            if (ValidWheel(Axles[axle].RightWheel)) row.J[Axles[axle].RightWheel + 1] += k;
        }

        private void AddBrakeRow(int wheel, in AxleParams ax, in VehicleControls c, float h)
        {
            if (!ValidWheel(wheel)) return;
            float torque = ax.BrakeTorque * MathX.Clamp01(c.Brake)
                         + ax.HandbrakeTorque * MathX.Clamp01(c.Handbrake)
                         + Wheels[wheel].RollingResistanceTorque;
            if (torque <= 0f) return;
            ConstraintRow row = NextRow();
            row.J[wheel + 1] = 1f;
            row.SetBounds(torque * h);
        }

        private ConstraintRow NextRow()
        {
            ConstraintRow row = _rows[_rowCount++];
            row.Clear();
            return row;
        }

        /// <summary>One velocity constraint J·ω = 0 with a bounded accumulated impulse (sequential impulses).</summary>
        private sealed class ConstraintRow
        {
            public readonly float[] J;
            public float Lo, Hi;
            public float Impulse;
            private float _effMass;

            public ConstraintRow(int bodies)
            {
                J = new float[bodies];
            }

            public void Clear()
            {
                Array.Clear(J, 0, J.Length);
                Impulse = 0f;
                Lo = Hi = 0f;
            }

            /// <summary>Symmetric impulse bound (N·m·s). Infinity = rigid.</summary>
            public void SetBounds(float maxImpulse)
            {
                Hi = maxImpulse;
                Lo = -maxImpulse;
            }

            public void Prepare(float[] invI, int count)
            {
                float k = 0f;
                for (int i = 0; i < count; i++) k += J[i] * J[i] * invI[i];
                _effMass = k > 1e-12f ? 1f / k : 0f;
            }

            public void Solve(float[] w, float[] invI, int count)
            {
                if (_effMass == 0f) return;
                float cdot = 0f;
                for (int i = 0; i < count; i++) cdot += J[i] * w[i];
                float lambda = -cdot * _effMass;
                float old = Impulse;
                float next = old + lambda;
                if (next > Hi) next = Hi;
                else if (next < Lo) next = Lo;
                float d = next - old;
                if (d == 0f) return;
                Impulse = next;
                for (int i = 0; i < count; i++)
                    if (J[i] != 0f) w[i] += invI[i] * J[i] * d;
            }
        }
    }
}
