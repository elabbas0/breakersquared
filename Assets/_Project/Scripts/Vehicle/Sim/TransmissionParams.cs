using System;

namespace Breaker.Vehicle.Sim
{
    public enum TransmissionType
    {
        Manual = 0,
        Automatic = 1,
    }

    /// <summary>Automatic gear selector positions.</summary>
    public enum AutoSelector
    {
        Park = 0,
        Reverse = 1,
        Neutral = 2,
        Drive = 3,
    }

    [Serializable]
    public struct TransmissionParams
    {
        /// <summary>Default type. The session start screen can override it per player.</summary>
        public TransmissionType Type;
        public float[] ForwardRatios;
        /// <summary>Reverse ratio (positive number; the sign is applied internally).</summary>
        public float ReverseRatio;
        public float FinalDrive;

        // ---- Manual ----
        /// <summary>Torque capacity of the fully engaged clutch (N·m).</summary>
        public float ClutchMaxTorque;
        /// <summary>Pedal position (0 = released, 1 = floored) below which the clutch is fully engaged.</summary>
        public float ClutchEngagedPedal;
        /// <summary>Pedal position above which the clutch is fully disengaged.</summary>
        public float ClutchDisengagedPedal;
        /// <summary>Minimum pedal to change into a gear without grinding.</summary>
        public float ShiftClutchThreshold;

        // ---- Automatic ----
        public float ShiftTime;
        public float MinTimeBetweenShifts;
        public float UpshiftRpmLight;
        public float UpshiftRpmFull;
        public float DownshiftRpmLight;
        public float DownshiftRpmFull;
        /// <summary>Torque converter stall speed (RPM) at full throttle against a stopped turbine.</summary>
        public float ConverterStallRpm;
        /// <summary>Torque multiplication at stall (≈ 1.8–2.5).</summary>
        public float ConverterStallTorqueRatio;
        /// <summary>Speed ratio where multiplication ends (≈ 0.85).</summary>
        public float ConverterCouplingPoint;
        /// <summary>Lowest gear where the lock-up clutch may engage.</summary>
        public int LockupMinGear;
        public float LockupCapacity;

        public int GearCount => ForwardRatios != null ? ForwardRatios.Length : 0;

        public static TransmissionParams Scout => new TransmissionParams
        {
            Type = TransmissionType.Manual,
            ForwardRatios = new[] { 3.95f, 2.30f, 1.48f, 1.00f, 0.82f },
            ReverseRatio = 3.70f,
            FinalDrive = 4.10f,
            ClutchMaxTorque = 420f,
            ClutchEngagedPedal = 0.15f,
            ClutchDisengagedPedal = 0.80f,
            ShiftClutchThreshold = 0.60f,
            ShiftTime = 0.35f,
            MinTimeBetweenShifts = 0.8f,
            UpshiftRpmLight = 2300f,
            UpshiftRpmFull = 5800f,
            DownshiftRpmLight = 1200f,
            DownshiftRpmFull = 3000f,
            ConverterStallRpm = 2300f,
            ConverterStallTorqueRatio = 2.0f,
            ConverterCouplingPoint = 0.85f,
            LockupMinGear = 3,
            LockupCapacity = 500f,
        };
    }
}
