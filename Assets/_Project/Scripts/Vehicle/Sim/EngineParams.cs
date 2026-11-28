using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    [Serializable]
    public struct EngineParams
    {
        /// <summary>Net wide-open-throttle torque (N·m) vs RPM.</summary>
        public UniformCurve TorqueCurve;
        /// <summary>Friction + pumping torque (N·m, positive) vs RPM. The value at 0 RPM is compression breakaway.</summary>
        public UniformCurve FrictionCurve;
        /// <summary>Crank + flywheel inertia (kg·m²).</summary>
        public float Inertia;
        public float IdleRpm;
        /// <summary>Below this RPM a running engine dies (unless the starter is held).</summary>
        public float StallRpm;
        /// <summary>Rev limiter cut-in RPM.</summary>
        public float LimiterRpm;
        /// <summary>Starter torque at the crank at 0 RPM (N·m). Falls linearly to 0 at StarterNoLoadRpm.</summary>
        public float StarterTorque;
        public float StarterNoLoadRpm;
        /// <summary>Cranking RPM at which combustion catches (with ignition and fuel).</summary>
        public float CatchRpm;
        /// <summary>Idle controller proportional gain (throttle per normalised RPM error).</summary>
        public float IdleGainP;
        /// <summary>Idle controller integral gain (1/s).</summary>
        public float IdleGainI;
        /// <summary>Maximum throttle the idle controller may add.</summary>
        public float IdleMaxThrottle;

        /// <summary>2.7 L petrol I4, ≈ 120 kW / 240 N·m (scout car).</summary>
        public static EngineParams ScoutPetrol => new EngineParams
        {
            TorqueCurve = new UniformCurve(7000f,
                80f, 120f, 165f, 195f, 215f, 228f, 236f, 240f, 238f, 232f, 222f, 208f, 190f, 165f, 130f),
            FrictionCurve = new UniformCurve(7000f,
                40f, 14f, 12f, 13f, 14f, 16f, 18f, 20f, 23f, 26f, 29f, 33f, 37f, 42f, 48f),
            Inertia = 0.20f,
            IdleRpm = 850f,
            StallRpm = 380f,
            LimiterRpm = 6300f,
            StarterTorque = 90f,
            StarterNoLoadRpm = 400f,
            CatchRpm = 200f,
            IdleGainP = 2.0f,
            IdleGainI = 1.5f,
            IdleMaxThrottle = 0.35f,
        };
    }
}
