using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Contact data for one wheel for one physics tick, produced by the Unity-side contact sampler.
    /// Everything is already projected to scalars in the wheel's frames, so the sim needs no vector math.
    /// Frames: u = strut axis (chassis up), n = effective contact normal, f = contact forward, l = contact lateral (axle).
    /// </summary>
    public struct WheelContact
    {
        public bool Grounded;
        /// <summary>Effective radial tire deflection δ0 (m) with the hub at the compression used for the casts.</summary>
        public float Penetration;
        /// <summary>n·u. How much hub motion along the strut changes the deflection.</summary>
        public float NormalDotStrut;
        /// <summary>f·u. Part of the longitudinal tire force that acts along the strut (curb climbing).</summary>
        public float ForwardDotStrut;
        /// <summary>l·u.</summary>
        public float LateralDotStrut;
        /// <summary>Chassis velocity at the hub relative to the ground, along n (m/s). Positive = moving away from the ground.</summary>
        public float NormalSpeed;
        /// <summary>Chassis velocity at the contact point relative to the ground, along f (m/s).</summary>
        public float LongSpeed;
        /// <summary>Same, along l (m/s).</summary>
        public float LatSpeed;
        /// <summary>Gravity along the strut, g·u (m/s², usually ≈ −9.81).</summary>
        public float GravityAlongStrut;
        /// <summary>Chassis acceleration at the strut top along u (m/s²), from the previous tick.</summary>
        public float ChassisAccelAlongStrut;
        public SurfaceParams Surface;
    }

    /// <summary>
    /// One wheel: unsprung hub on the strut axis, radial tire spring with rim contact, transient slip state.
    /// Spin is integrated by <see cref="VehicleSim"/>'s drivetrain solver.
    /// </summary>
    public sealed class WheelSim
    {
        public readonly TireParams Tire;
        public readonly SuspensionParams Suspension;
        public readonly TireModel Model;
        public readonly float Inertia;
        public readonly float HubMass;

        // ---- Persistent state ----
        /// <summary>Suspension compression x (m), 0 = full droop.</summary>
        public float Compression;
        /// <summary>dx/dt (m/s), positive = compressing.</summary>
        public float CompressionVelocity;
        /// <summary>Spin rate (rad/s), positive = rolling forward.</summary>
        public float AngularVelocity;
        /// <summary>Accumulated spin angle for visuals (rad, wrapped).</summary>
        public float SpinAngle;
        /// <summary>Transient slip ratio κ (relaxation state).</summary>
        public float SlipRatio;
        /// <summary>Transient tan(α) (relaxation state).</summary>
        public float TanSlipAngle;

        // ---- Per-tick input ----
        private WheelContact _c;
        private float _x0;

        // ---- Per-substep values ----
        public float NormalForce { get; private set; }
        public float LongForce { get; private set; }
        public float LatForce { get; private set; }
        public float AligningTorque { get; private set; }
        public float Deflection { get; private set; }
        public float RollingRadius { get; private set; }
        public float StrutForce { get; private set; }
        public bool RimContact { get; private set; }

        // ---- Tick averages (what the chassis receives) ----
        public float AvgNormalForce { get; private set; }
        public float AvgLongForce { get; private set; }
        public float AvgLatForce { get; private set; }
        public float AvgAligningTorque { get; private set; }
        public float AvgStrutForce { get; private set; }
        private float _sumFn, _sumFx, _sumFy, _sumMz, _sumStrut;
        private int _samples;

        /// <summary>Pressure-driven multipliers (M5 tire damage writes these). 1 = nominal.</summary>
        public float StiffnessScale = 1f;
        public float RadiusScale = 1f;
        public float GripScale = 1f;
        /// <summary>Tyre-pressure effects (CTIS): extra μ multiplier, rolling resistance multiplier, relaxation length multiplier.</summary>
        public float PressureGripScale = 1f;
        public float RollingScale = 1f;
        public float RelaxationScale = 1f;

        public WheelSim(in TireParams tire, in SuspensionParams suspension)
        {
            Tire = tire;
            Suspension = suspension;
            Model = new TireModel(tire);
            Inertia = Math.Max(0.05f, tire.EffectiveInertia);
            HubMass = Math.Max(1f, suspension.UnsprungMass + tire.Mass);
            RollingRadius = tire.Radius;
        }

        public float CurrentRadius => Tire.Radius * RadiusScale;
        public SurfaceParams Surface => _c.Surface;
        public bool Grounded => _c.Grounded;

        /// <summary>Slip angle α (rad) from the transient state.</summary>
        public float SlipAngle => MathF.Atan(TanSlipAngle);

        public void Reset(float compression)
        {
            Compression = MathX.Clamp(compression, 0f, Suspension.Travel);
            CompressionVelocity = 0f;
            AngularVelocity = 0f;
            SlipRatio = 0f;
            TanSlipAngle = 0f;
            NormalForce = LongForce = LatForce = AligningTorque = 0f;
            AvgNormalForce = AvgLongForce = AvgLatForce = AvgAligningTorque = AvgStrutForce = 0f;
        }

        public void BeginTick(in WheelContact contact)
        {
            _c = contact;
            _x0 = Compression;
            _sumFn = _sumFx = _sumFy = _sumMz = _sumStrut = 0f;
            _samples = 0;
        }

        /// <summary>Sub-step part 1: normal force from the radial tire spring (+ rim) at time t since tick start.</summary>
        public void ComputeNormalForce(float t)
        {
            NormalForce = 0f;
            Deflection = 0f;
            RimContact = false;
            if (!_c.Grounded) { RollingRadius = CurrentRadius; return; }

            float a = _c.NormalDotStrut;
            float delta = _c.Penetration - (Compression - _x0) * a - _c.NormalSpeed * t;
            if (delta <= 0f) { RollingRadius = CurrentRadius; return; }

            float deltaDot = -(_c.NormalSpeed + CompressionVelocity * a);
            float fn = Tire.RadialStiffness * StiffnessScale * delta + Tire.RadialDamping * deltaDot;

            float sidewall = Tire.SidewallHeight * RadiusScale;
            if (delta > sidewall)
            {
                RimContact = true;
                fn += Tire.RimStiffness * (delta - sidewall);
            }

            NormalForce = Math.Max(0f, fn);
            Deflection = delta;
            RollingRadius = CurrentRadius - Math.Min(delta, sidewall) * Tire.RollingRadiusFactor;
        }

        /// <summary>Sub-step part 2: advance the slip relaxation state and evaluate tire forces.</summary>
        public void ComputeTireForces(float dt)
        {
            float vx = _c.LongSpeed + CompressionVelocity * _c.ForwardDotStrut;
            float vy = _c.LatSpeed + CompressionVelocity * _c.LateralDotStrut;

            if (NormalForce <= 0f)
            {
                // Airborne: the carcass deflection relaxes quickly.
                float decay = 1f / (1f + dt * 30f);
                SlipRatio *= decay;
                TanSlipAngle *= decay;
                LongForce = LatForce = AligningTorque = 0f;
                return;
            }

            float vsx = vx - AngularVelocity * RollingRadius; // longitudinal slip velocity
            float absVx = Math.Abs(vx);
            float sx = Math.Max(0.01f, Tire.RelaxationLengthLong * RelaxationScale);
            float sy = Math.Max(0.01f, Tire.RelaxationLengthLat * RelaxationScale);

            // σ·dκ/dt + |Vx|·κ = −Vsx  and  σ·d(tanα)/dt + |Vx|·tanα = −Vy, integrated implicitly (unconditionally stable).
            SlipRatio = (SlipRatio - dt / sx * vsx) / (1f + dt * absVx / sx);
            TanSlipAngle = (TanSlipAngle - dt / sy * vy) / (1f + dt * absVx / sy);
            SlipRatio = MathX.Clamp(SlipRatio, -3f, 3f);
            TanSlipAngle = MathX.Clamp(TanSlipAngle, -3f, 3f);

            float grip = _c.Surface.Grip * GripScale * PressureGripScale;
            Model.Evaluate(SlipRatio, MathF.Atan(TanSlipAngle), NormalForce, grip, out float fx, out float fy, out float mz, _c.Surface.Loose);

            // Low-speed damping: removes the spring-like standstill oscillation of the relaxation model.
            float thr = Math.Max(0.1f, Tire.LowSpeedThreshold);
            float blend = 1f - MathX.Clamp01(absVx / thr);
            if (blend > 0f)
            {
                float loadRatio = Math.Min(2f, NormalForce / Math.Max(1f, Tire.NominalLoad));
                float c = Tire.LowSpeedDamping * blend * loadRatio;
                // Explicit-integration guard for the wheel's spin: c·R²·dt/I must stay well below 2.
                float cMax = 0.8f * Inertia / Math.Max(1e-4f, RollingRadius * RollingRadius * dt);
                if (c > cMax) c = cMax;
                fx -= c * vsx;
                fy -= c * vy;
            }

            // Never exceed the friction ellipse.
            float limit = Model.MaxForce(NormalForce, grip);
            float mag = MathF.Sqrt(fx * fx + fy * fy);
            if (mag > limit && mag > 0f)
            {
                float k = limit / mag;
                fx *= k;
                fy *= k;
            }

            LongForce = fx;
            LatForce = fy;
            AligningTorque = mz;
        }

        /// <summary>Force the contact puts on the hub along the strut (N).</summary>
        public float HubForceAlongStrut =>
            NormalForce * _c.NormalDotStrut + LongForce * _c.ForwardDotStrut + LatForce * _c.LateralDotStrut;

        /// <summary>Spring + damper + bump stop force (N), positive = pushes hub down / chassis up.</summary>
        public float StrutBaseForce()
        {
            ref readonly SuspensionParams s = ref Suspension;
            float x = Compression;
            float f = s.Preload + s.SpringRate * x;

            float v = CompressionVelocity;
            float c = v >= 0f ? s.BumpDamping : s.ReboundDamping;
            float av = Math.Abs(v);
            float knee = Math.Max(1e-3f, s.DamperKneeSpeed);
            float damp = av <= knee ? c * av : c * knee + c * s.DamperFastRatio * (av - knee);
            f += MathX.Sign(v) * damp;

            float bsStart = s.Travel - s.BumpStopLength;
            if (x > bsStart && s.BumpStopLength > 0f)
            {
                float pen = x - bsStart;
                f += s.BumpStopStiffness * pen * (1f + pen / s.BumpStopLength);
            }
            return f;
        }

        /// <summary>Sub-step part 3: integrate the unsprung hub. <paramref name="extraStrutForce"/> is the anti-roll bar share.</summary>
        public void IntegrateHub(float dt, float extraStrutForce)
        {
            float fs = StrutBaseForce() + extraStrutForce;
            float fHub = HubForceAlongStrut;
            float m = HubMass;
            float inertial = _c.GravityAlongStrut - _c.ChassisAccelAlongStrut;
            float net = fHub - fs + m * inertial;

            CompressionVelocity += net / m * dt;
            Compression += CompressionVelocity * dt;

            float transmitted = fs;
            float travel = Suspension.Travel;
            if (Compression <= 0f)
            {
                Compression = 0f;
                if (CompressionVelocity < 0f) CompressionVelocity = 0f;
                // Pinned on the droop stop: the hub's loads go straight into the chassis.
                if (net < 0f) transmitted = fHub + m * _c.GravityAlongStrut;
            }
            else if (Compression >= travel)
            {
                Compression = travel;
                if (CompressionVelocity > 0f) CompressionVelocity = 0f;
                if (net > 0f) transmitted = fHub + m * _c.GravityAlongStrut;
            }
            StrutForce = transmitted;
        }

        /// <summary>Sub-step part 4: accumulate averages and spin angle (after the drivetrain updated ω).</summary>
        public void EndSubstep(float dt)
        {
            _sumFn += NormalForce;
            _sumFx += LongForce;
            _sumFy += LatForce;
            _sumMz += AligningTorque;
            _sumStrut += StrutForce;
            _samples++;

            SpinAngle += AngularVelocity * dt;
            if (SpinAngle > MathX.TwoPi) SpinAngle -= MathX.TwoPi * MathF.Floor(SpinAngle / MathX.TwoPi);
            else if (SpinAngle < 0f) SpinAngle += MathX.TwoPi * MathF.Ceiling(-SpinAngle / MathX.TwoPi);
        }

        public void EndTick()
        {
            float inv = _samples > 0 ? 1f / _samples : 0f;
            AvgNormalForce = _sumFn * inv;
            AvgLongForce = _sumFx * inv;
            AvgLatForce = _sumFy * inv;
            AvgAligningTorque = _sumMz * inv;
            AvgStrutForce = _sumStrut * inv;
        }

        /// <summary>Torque the road applies to the wheel through the tire (N·m).</summary>
        public float TireTorque => -LongForce * RollingRadius;

        /// <summary>Rolling resistance torque capacity (N·m), applied as a friction constraint.</summary>
        public float RollingResistanceTorque =>
            Tire.RollingResistance * _c.Surface.RollingResistance * RollingScale * NormalForce * RollingRadius;
    }
}
