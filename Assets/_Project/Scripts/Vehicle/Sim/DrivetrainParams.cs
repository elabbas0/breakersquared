using System;

namespace Breaker.Vehicle.Sim
{
    public enum DiffType
    {
        /// <summary>Equal torque split, wheels free to differ in speed.</summary>
        Open = 0,
        /// <summary>Open until the driver engages the lock, then rigid (selectable locker).</summary>
        Locker = 1,
        /// <summary>Always rigid (spool / welded).</summary>
        Welded = 2,
        /// <summary>Clutch-type LSD: bounded locking torque = preload + bias × input torque.</summary>
        LimitedSlip = 3,
    }

    /// <summary>Transfer case mode (part-time 4WD) — ignored for permanent drive layouts.</summary>
    public enum TransferMode
    {
        TwoHigh = 0,
        FourHigh = 1,
        FourLow = 2,
    }

    [Serializable]
    public struct AxleParams
    {
        /// <summary>Wheel indices into the vehicle's wheel array.</summary>
        public int LeftWheel;
        public int RightWheel;
        /// <summary>Relative share of drive torque when this axle is driven (normalised over driven axles). 0 = never driven.</summary>
        public float DriveShare;
        /// <summary>Driven in 2H (part-time 4WD) — usually the rear axle.</summary>
        public bool PrimaryDrive;
        public DiffType Differential;
        /// <summary>LSD locking torque at zero input (N·m).</summary>
        public float LsdPreload;
        /// <summary>LSD additional locking torque per N·m of axle input torque.</summary>
        public float LsdBias;
        /// <summary>Max brake torque per wheel at full pedal (N·m).</summary>
        public float BrakeTorque;
        /// <summary>Max handbrake torque per wheel (N·m). 0 = no handbrake on this axle.</summary>
        public float HandbrakeTorque;
    }

    [Serializable]
    public struct DrivetrainParams
    {
        /// <summary>True: 2H/4H/4L transfer case with the centre locked in 4H/4L. False: permanent drive to all driven axles.</summary>
        public bool PartTime4WD;
        /// <summary>Permanent drive only: centre/inter-axle differential behaviour.</summary>
        public DiffType CenterDiff;
        /// <summary>Transfer case low range reduction. ≤ 1 = no low range.</summary>
        public float LowRangeRatio;
        /// <summary>Fraction of clutch torque reacted into the chassis about its forward axis (engine torque roll).</summary>
        public float EngineTorqueReaction;
        /// <summary>Lumped driveline drag at the driveshaft (N·m): gearbox churning, bearings.</summary>
        public float DrivelineDrag;

        public static DrivetrainParams ScoutPartTime => new DrivetrainParams
        {
            PartTime4WD = true,
            CenterDiff = DiffType.Open,
            LowRangeRatio = 2.48f,
            EngineTorqueReaction = 1f,
            DrivelineDrag = 6f,
        };
    }
}
