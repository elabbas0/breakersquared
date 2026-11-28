using System;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Per-wheel suspension tuning. Compression x is 0 at full droop and Travel at full bump.</summary>
    [Serializable]
    public struct SuspensionParams
    {
        /// <summary>Total wheel travel (m).</summary>
        public float Travel;
        /// <summary>Unsprung mass per wheel: hub, brake, half the axle/arms (kg). Tire+rim mass is added from TireParams.</summary>
        public float UnsprungMass;
        /// <summary>Wheel-rate spring stiffness (N/m).</summary>
        public float SpringRate;
        /// <summary>Spring force at full droop (N). Raises ride height without changing rate.</summary>
        public float Preload;
        /// <summary>Damping in bump below the knee speed (N·s/m).</summary>
        public float BumpDamping;
        /// <summary>Damping in rebound below the knee speed (N·s/m).</summary>
        public float ReboundDamping;
        /// <summary>Shaft speed (m/s) where the damper switches to the fast-speed slope (blow-off).</summary>
        public float DamperKneeSpeed;
        /// <summary>Fast-speed slope as a fraction of the slow-speed rate (0..1).</summary>
        public float DamperFastRatio;
        /// <summary>Length of the progressive bump stop before the end of travel (m).</summary>
        public float BumpStopLength;
        /// <summary>Bump stop initial stiffness (N/m); it is progressive (doubles at full squash).</summary>
        public float BumpStopStiffness;
        /// <summary>Anti-roll bar stiffness at the wheel (N/m of left/right compression difference).</summary>
        public float AntiRollStiffness;

        public static SuspensionParams ScoutFront => new SuspensionParams
        {
            Travel = 0.24f,
            UnsprungMass = 30f,
            SpringRate = 28000f,
            Preload = 900f,
            BumpDamping = 2000f,
            ReboundDamping = 3200f,
            DamperKneeSpeed = 0.15f,
            DamperFastRatio = 0.4f,
            BumpStopLength = 0.04f,
            BumpStopStiffness = 300000f,
            AntiRollStiffness = 12000f,
        };

        public static SuspensionParams ScoutRear => new SuspensionParams
        {
            Travel = 0.26f,
            UnsprungMass = 35f,
            SpringRate = 26000f,
            Preload = 700f,
            BumpDamping = 1900f,
            ReboundDamping = 3000f,
            DamperKneeSpeed = 0.15f,
            DamperFastRatio = 0.4f,
            BumpStopLength = 0.04f,
            BumpStopStiffness = 300000f,
            AntiRollStiffness = 6000f,
        };
    }
}
