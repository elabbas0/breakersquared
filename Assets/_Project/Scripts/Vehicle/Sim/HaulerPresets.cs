using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Code defaults for the 6×6 hauler (KamAZ-43114 class): 10.85 L V8 diesel, 5-speed with a two-range transfer case,
    /// permanent drive to all three axles with a lockable centre differential, leaf springs all round.
    /// Published figures: 176 kW at 2200 rpm, 912 N·m at 1100–1500 rpm, gearbox 7.82/4.03/2.50/1.53/1.00, reverse 7.38,
    /// transfer 0.917/1.692, axle 6.53. Everything else is tuning.
    /// </summary>
    public static class HaulerPresets
    {
        public static EngineParams Engine => new EngineParams
        {
            // 0..3000 rpm in 250 rpm steps
            TorqueCurve = new UniformCurve(3000f,
                300f, 520f, 700f, 820f, 890f, 912f, 912f, 880f, 820f, 760f, 640f, 300f, 0f),
            FrictionCurve = new UniformCurve(3000f,
                150f, 70f, 62f, 66f, 72f, 80f, 90f, 102f, 116f, 132f, 150f, 170f, 190f),
            Inertia = 2.6f,
            IdleRpm = 620f,
            StallRpm = 280f,
            LimiterRpm = 2550f,          // governor
            StarterTorque = 520f,
            StarterNoLoadRpm = 240f,
            CatchRpm = 150f,
            IdleGainP = 2.2f,
            IdleGainI = 1.4f,
            IdleMaxThrottle = 0.4f,
        };

        public static TransmissionParams Transmission => new TransmissionParams
        {
            Type = TransmissionType.Manual,
            ForwardRatios = new[] { 7.82f, 4.03f, 2.50f, 1.53f, 1.00f },
            ReverseRatio = 7.38f,
            FinalDrive = 6.53f * 0.917f,      // axle ratio × transfer high range
            ClutchMaxTorque = 1700f,
            ClutchEngagedPedal = 0.15f,
            ClutchDisengagedPedal = 0.80f,
            ShiftClutchThreshold = 0.60f,
            ShiftTime = 0.55f,                 // long-throw unsynchronised feel
            MinTimeBetweenShifts = 1.0f,
            UpshiftRpmLight = 1500f,
            UpshiftRpmFull = 2300f,
            DownshiftRpmLight = 900f,
            DownshiftRpmFull = 1400f,
            ConverterStallRpm = 1400f,
            ConverterStallTorqueRatio = 2.0f,
            ConverterCouplingPoint = 0.85f,
            LockupMinGear = 3,
            LockupCapacity = 2000f,
        };

        /// <summary>Permanent six-wheel drive; the centre differential locks with the diff-lock control; low range = 1.692 / 0.917.</summary>
        public static DrivetrainParams Drivetrain => new DrivetrainParams
        {
            PartTime4WD = false,
            CenterDiff = DiffType.Locker,
            LowRangeRatio = 1.692f / 0.917f,
            EngineTorqueReaction = 0.6f,
            DrivelineDrag = 45f,
        };

        /// <summary>Front axle, per wheel. Laden wheel load 25 kN gives ≈ 0.10 m static compression.</summary>
        public static SuspensionParams SuspensionFront => new SuspensionParams
        {
            Travel = 0.26f,
            UnsprungMass = 290f,
            SpringRate = 130000f,
            Preload = 8600f,                // keeps the unladen ride height the stiffer spring gave (about 0.10 m static),
            BumpDamping = 7600f,
            ReboundDamping = 13500f,
            DamperKneeSpeed = 0.25f,
            DamperFastRatio = 0.45f,
            BumpStopLength = 0.05f,
            BumpStopStiffness = 1800000f,
            AntiRollStiffness = 30000f,
        };

        /// <summary>Bogie axles, per wheel: stiff inverted leaf pack, no dampers on the real truck (leaf friction only).</summary>
        public static SuspensionParams SuspensionBogie => new SuspensionParams
        {
            Travel = 0.26f,
            UnsprungMass = 330f,
            SpringRate = 95000f,           // softened; the preload keeps the ride height (about 0.11 m unladen)
            Preload = 5100f,
            BumpDamping = 9400f,
            ReboundDamping = 12800f,
            DamperKneeSpeed = 0.25f,
            DamperFastRatio = 0.5f,
            BumpStopLength = 0.05f,
            BumpStopStiffness = 2200000f,
            AntiRollStiffness = 15000f,
        };
    }

    /// <summary>
    /// Tungsten-halogen filament: it does not switch, it heats and cools. Brightness lags the supply with a time
    /// constant that depends on bulb size, output follows voltage to the power 3.4, and a dim filament is redder.
    /// One instance per lamp circuit. Allocation-free.
    /// </summary>
    public struct LampFilament
    {
        /// <summary>Normalised filament temperature, 0 = cold, 1 = rated.</summary>
        public float Heat;

        /// <summary>Advance by dt. <paramref name="powered"/> = circuit closed; <paramref name="voltageRatio"/> = supply / rated (1 = nominal).</summary>
        public void Step(float dt, bool powered, float voltageRatio, float riseTime, float fallTime)
        {
            float target = powered ? Math.Max(0f, voltageRatio) : 0f;
            float tau = target > Heat ? riseTime : fallTime;
            Heat += (target - Heat) * (1f - MathF.Exp(-dt / Math.Max(1e-3f, tau)));
            if (Heat < 1e-4f) Heat = 0f;
        }

        /// <summary>Light output relative to rated (≈ temperature^3.4 over the useful range).</summary>
        public float Output => MathF.Pow(MathX.Clamp(Heat, 0f, 1.3f), 3.4f);

        /// <summary>Colour temperature (K): ≈ 2950 K at rated voltage, falling towards a dull red as it cools.</summary>
        public float Kelvin => 1000f + 1950f * MathX.Clamp(Heat, 0f, 1.25f);

        /// <summary>Approximate black-body colour (linear RGB, max component 1) for a colour temperature.</summary>
        public static void KelvinToRgb(float kelvin, out float r, out float g, out float b)
        {
            float t = MathX.Clamp(kelvin, 1000f, 6500f) / 100f;
            r = 1f;
            g = MathX.Clamp01((99.4708f * MathF.Log(t) - 161.1196f) / 255f);
            b = t <= 19f ? 0f : MathX.Clamp01((138.5177f * MathF.Log(t - 10f) - 305.0448f) / 255f);
            // sRGB-ish to linear
            g = MathF.Pow(g, 2.2f);
            b = MathF.Pow(b, 2.2f);
        }
    }

    /// <summary>Thermal flasher unit: lamps on first, ≈ 1.4 Hz.</summary>
    public struct Flasher
    {
        public float Phase;
        public bool On;

        public void Step(float dt, bool active, float hertz = 1.4f)
        {
            if (!active) { Phase = 0f; On = false; return; }
            Phase += dt * hertz;
            if (Phase >= 1f) Phase -= MathF.Floor(Phase);
            On = Phase < 0.5f;
        }
    }

    /// <summary>
    /// Air brake supply as one lumped reservoir: the compressor fills it while the engine runs, every brake
    /// application spends some, and below the spring-brake threshold the parking brakes come on by themselves.
    /// </summary>
    public sealed class PneumaticSystem
    {
        /// <summary>Reservoir pressure (bar gauge).</summary>
        public float Pressure;
        public float CutOut = 8.0f;
        public float CutIn = 6.5f;
        /// <summary>Below this the spring brakes cannot be held off.</summary>
        public float SpringBrakeThreshold = 4.5f;
        /// <summary>Low-pressure warning lamp threshold.</summary>
        public float WarningThreshold = 5.0f;
        /// <summary>Fill rate at rated engine speed (bar/s).</summary>
        public float FillRate = 0.22f;
        public float RatedRpm = 2200f;
        /// <summary>Pressure spent by one full brake application (bar).</summary>
        public float PerApplication = 0.28f;
        public float LeakPerSecond = 0.0008f;
        public bool Loading { get; private set; } = true;

        private float _lastBrake;
        private bool _lastPark;

        public PneumaticSystem(float initialPressure) => Pressure = initialPressure;

        public void Step(float dt, bool engineRunning, float rpm, float brakePedal, bool parkApplied)
        {
            if (Pressure >= CutOut) Loading = false;
            else if (Pressure <= CutIn) Loading = true;
            if (engineRunning && Loading)
                Pressure += FillRate * MathX.Clamp(rpm / RatedRpm, 0.2f, 1.2f) * dt;

            float rise = brakePedal - _lastBrake;
            if (rise > 0f) Pressure -= PerApplication * rise;
            _lastBrake = brakePedal;
            if (_lastPark && !parkApplied) Pressure -= 0.35f;      // releasing the spring brakes fills their chambers
            _lastPark = parkApplied;

            Pressure -= LeakPerSecond * dt;
            Pressure = MathX.Clamp(Pressure, 0f, CutOut + 0.2f);
        }

        public bool LowPressure => Pressure < WarningThreshold;
        public bool SpringBrakesOn => Pressure < SpringBrakeThreshold;
        /// <summary>Share of full service-brake force available (0..1).</summary>
        public float ServiceBrakeFactor => MathX.Clamp01(Pressure / 5.5f);
    }

    /// <summary>
    /// Mud on one wheel and on the body. A tyre in soft ground packs its tread; a packed tread has less bite until
    /// spin throws the mud off (which is also what plasters the chassis). Levels are 0..1.
    /// </summary>
    public sealed class MudState
    {
        public readonly float[] Wheel;
        /// <summary>Mud thrown off each wheel this step (for particles), in level units per second.</summary>
        public readonly float[] Thrown;
        public float Body;
        public float PickupRate = 0.9f;
        public float ShedRate = 0.0016f;
        public float DryShedPerSecond = 0.004f;
        public float BodyGain = 0.05f;
        /// <summary>Grip lost by a fully packed tread on a firm surface.</summary>
        public float PackedGripLoss = 0.30f;

        public MudState(int wheels)
        {
            Wheel = new float[wheels];
            Thrown = new float[wheels];
        }

        /// <param name="surfaceMud">0 = firm, 1 = deep wet mud under this wheel.</param>
        /// <param name="angularVelocity">Wheel spin (rad/s).</param>
        public void StepWheel(int i, float dt, bool grounded, float surfaceMud, float angularVelocity, float slipRatio, float radius)
        {
            float m = Wheel[i];
            float w = Math.Abs(angularVelocity);
            if (grounded && surfaceMud > 0f)
            {
                float churn = 0.25f + Math.Min(1.5f, Math.Abs(slipRatio)) + Math.Min(1f, w * radius * 0.2f);
                m += PickupRate * surfaceMud * churn * (surfaceMud - m * 0.6f > 0f ? 1f : 0.15f) * dt;
            }
            // Centrifugal shedding: proportional to ω²R, much weaker while the tyre is still being fed.
            float shed = (ShedRate * w * w * radius * (1f - 0.75f * (grounded ? surfaceMud : 0f)) + DryShedPerSecond) * m;
            float lost = Math.Min(m, shed * dt);
            m -= lost;
            Thrown[i] = lost / Math.Max(1e-5f, dt);
            Wheel[i] = MathX.Clamp01(m);
            Body = MathX.Clamp01(Body + BodyGain * lost);
        }

        /// <summary>Grip multiplier for a wheel: a packed tread slips on firm ground; in mud the surface already limits it.</summary>
        public float GripScale(int i, float surfaceMud) => 1f - PackedGripLoss * Wheel[i] * (1f - 0.7f * MathX.Clamp01(surfaceMud));
    }
}
