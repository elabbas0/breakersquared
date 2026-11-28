using Breaker.Core;
using Breaker.Vehicle.Sim;

namespace Breaker.Tests
{
    /// <summary>Factory for a 4-wheel scout car sim using the shipped default parameters.</summary>
    internal static class TestVehicles
    {
        public const float TotalMass = 1550f;

        /// <summary>Wheel order: 0 FL, 1 FR, 2 RL, 3 RR.</summary>
        public static VehicleSimParams Scout(TransmissionType type = TransmissionType.Manual, bool clutchAssist = false)
        {
            var tire = TireParams.ScoutAllTerrain;
            return new VehicleSimParams
            {
                Tires = new[] { tire, tire, tire, tire },
                Suspensions = new[]
                {
                    SuspensionParams.ScoutFront, SuspensionParams.ScoutFront,
                    SuspensionParams.ScoutRear, SuspensionParams.ScoutRear,
                },
                Axles = new[]
                {
                    new AxleParams { LeftWheel = 0, RightWheel = 1, DriveShare = 0.5f, PrimaryDrive = false,
                                     Differential = DiffType.Open, BrakeTorque = 2000f, HandbrakeTorque = 0f },
                    new AxleParams { LeftWheel = 2, RightWheel = 3, DriveShare = 0.5f, PrimaryDrive = true,
                                     Differential = DiffType.Locker, BrakeTorque = 1300f, HandbrakeTorque = 1200f },
                },
                Engine = EngineParams.ScoutPetrol,
                Transmission = TransmissionParams.Scout,
                Drivetrain = DrivetrainParams.ScoutPartTime,
                TransmissionType = type,
                ClutchAssist = clutchAssist,
            };
        }
    }

    /// <summary>
    /// Minimal chassis for tests: a rigid point mass with vertical and longitudinal freedom on a flat (optionally
    /// inclined) plane, no pitch/roll. Mirrors what VehicleController does with the Rigidbody, in 1D.
    /// </summary>
    internal sealed class FlatGroundHarness
    {
        public readonly VehicleSim Sim;
        public readonly WheelContact[] Contacts;
        public readonly bool[] WheelOnGround;
        public readonly float SprungMass;
        public readonly float TotalMass;
        /// <summary>Strut-top height above the ground plane (m).</summary>
        public float Z;
        public float VZ;
        /// <summary>Distance travelled along the slope (m), + = uphill/forward.</summary>
        public float X;
        public float VX;
        /// <summary>Ground incline (rad). Positive = nose up hill.</summary>
        public float Slope;
        public SurfaceParams Surface = SurfaceParams.Default;
        public VehicleControls Controls;
        private float _az;

        public const float Dt = 0.01f;

        public FlatGroundHarness(VehicleSimParams p, float totalMass)
        {
            Sim = new VehicleSim(p);
            TotalMass = totalMass;
            float hubs = 0f;
            foreach (var w in Sim.Wheels) hubs += w.HubMass;
            SprungMass = totalMass - hubs;
            Contacts = new WheelContact[Sim.Wheels.Length];
            WheelOnGround = new bool[Sim.Wheels.Length];
            for (int i = 0; i < WheelOnGround.Length; i++) WheelOnGround[i] = true;

            // Start with the hubs just touching at mid travel.
            var w0 = Sim.Wheels[0];
            Z = w0.Tire.Radius + w0.Suspension.Travel * 0.5f;
            Controls.Ignition = true;
        }

        public float HubHeight(int i) => Z - (Sim.Wheels[i].Suspension.Travel - Sim.Wheels[i].Compression);

        public void Step()
        {
            float g = MathX.Gravity;
            float cos = System.MathF.Cos(Slope), sin = System.MathF.Sin(Slope);
            for (int i = 0; i < Contacts.Length; i++)
            {
                var w = Sim.Wheels[i];
                float pen = w.CurrentRadius - HubHeight(i);
                Contacts[i] = new WheelContact
                {
                    Grounded = WheelOnGround[i] && pen > 0f,
                    Penetration = pen,
                    NormalDotStrut = 1f,
                    ForwardDotStrut = 0f,
                    LateralDotStrut = 0f,
                    NormalSpeed = VZ,
                    LongSpeed = VX,
                    LatSpeed = 0f,
                    GravityAlongStrut = -g * cos,
                    ChassisAccelAlongStrut = _az,
                    Surface = Surface,
                };
            }

            Sim.Step(Dt, Controls, Contacts);

            float fz = 0f, fx = 0f;
            foreach (var w in Sim.Wheels)
            {
                fz += w.AvgStrutForce;
                fx += w.AvgLongForce;
            }
            _az = fz / SprungMass - g * cos;
            VZ += _az * Dt;
            Z += VZ * Dt;

            float ax = fx / TotalMass - g * sin;
            VX += ax * Dt;
            X += VX * Dt;
        }

        public void Run(float seconds)
        {
            int steps = (int)(seconds / Dt + 0.5f);
            for (int i = 0; i < steps; i++) Step();
        }

        public void StartEngine()
        {
            Controls.Ignition = true;
            Controls.Starter = true;
            Run(1.5f);
            Controls.Starter = false;
            Run(0.5f);
        }
    }
}
