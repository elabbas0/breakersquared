using System;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Plain tunable data for a tire + rim. Embedded in TireConfig ScriptableObjects. Units: SI.</summary>
    [Serializable]
    public struct TireParams
    {
        // ---- Geometry / mass ----
        /// <summary>Unloaded outer radius (m) at nominal pressure.</summary>
        public float Radius;
        /// <summary>Tread width (m).</summary>
        public float Width;
        /// <summary>Rim flange radius (m). Deflection beyond Radius − RimRadius makes the rim hit the ground.</summary>
        public float RimRadius;
        /// <summary>Extra radius loss at the outermost tread columns (m), models the rounded shoulder.</summary>
        public float ShoulderDrop;
        /// <summary>Rotating mass of tire + rim (kg).</summary>
        public float Mass;
        /// <summary>Spin inertia (kg·m²). 0 = derive from Mass and Radius.</summary>
        public float Inertia;

        // ---- Vertical ----
        /// <summary>Radial (vertical) stiffness at nominal pressure (N/m). Passenger/AT tires ≈ 180–300 kN/m.</summary>
        public float RadialStiffness;
        /// <summary>Radial damping (N·s/m).</summary>
        public float RadialDamping;
        /// <summary>Stiffness once the rim contacts the ground (N/m).</summary>
        public float RimStiffness;
        /// <summary>Effective rolling radius = Radius − deflection × this (≈ 1/3).</summary>
        public float RollingRadiusFactor;

        // ---- Friction ----
        public MagicFormulaParams Longitudinal;
        public MagicFormulaParams Lateral;
        /// <summary>Reference load Fz0 (N) at which PeakMu applies.</summary>
        public float NominalLoad;
        /// <summary>μ drop per unit of (Fz/Fz0 − 1). 0 = no load sensitivity. Typical 0.05–0.15.</summary>
        public float LoadSensitivity;

        // ---- Transient ----
        /// <summary>Longitudinal relaxation length (m). Smaller = snappier, stiffer at standstill.</summary>
        public float RelaxationLengthLong;
        /// <summary>Lateral relaxation length (m). Roughly one tire radius.</summary>
        public float RelaxationLengthLat;
        /// <summary>Extra slip-velocity damping at low speed (N·s/m, at nominal load) to kill the standstill tire-spring oscillation. Aim for ζ≈0.5: c ≈ 0.5·sqrt(k_patch·m_corner).</summary>
        public float LowSpeedDamping;
        /// <summary>Speed (m/s) below which low-speed damping fades in.</summary>
        public float LowSpeedThreshold;

        // ---- Misc ----
        /// <summary>Pneumatic trail at zero slip (m), for self-aligning torque.</summary>
        public float PneumaticTrail;
        /// <summary>Rolling resistance coefficient (Crr) on the reference surface.</summary>
        public float RollingResistance;
        /// <summary>Nominal inflation pressure (bar). Used by tire damage (M5).</summary>
        public float NominalPressure;

        public float EffectiveInertia => Inertia > 0f ? Inertia : 0.6f * Math.Max(1f, Mass) * Radius * Radius;

        /// <summary>Deflection at which the rim starts touching the ground.</summary>
        public float SidewallHeight => Math.Max(0.01f, Radius - RimRadius);

        /// <summary>235/75 R15 all-terrain tire on a steel rim (scout car).</summary>
        public static TireParams ScoutAllTerrain => new TireParams
        {
            Radius = 0.368f,
            Width = 0.235f,
            RimRadius = 0.19f,
            ShoulderDrop = 0.012f,
            Mass = 24f,
            Inertia = 0f,
            RadialStiffness = 220000f,
            RadialDamping = 350f,
            RimStiffness = 2000000f,
            RollingRadiusFactor = 0.33f,
            Longitudinal = new MagicFormulaParams(0.12f, 1.55f, 0.10f, 1.05f),
            Lateral = new MagicFormulaParams(0.16f, 1.35f, -0.20f, 1.00f),
            NominalLoad = 4000f,
            LoadSensitivity = 0.10f,
            RelaxationLengthLong = 0.12f,
            RelaxationLengthLat = 0.35f,
            LowSpeedDamping = 15000f,
            LowSpeedThreshold = 3f,
            PneumaticTrail = 0.03f,
            RollingResistance = 0.015f,
            NominalPressure = 2.4f,
        };

        /// <summary>
        /// 425/85 R21 off-road tyre on a 310-533 disc wheel with central tyre inflation (hauler truck, KamAZ-43114).
        /// Radial stiffness is set so the laden wheel load (25 kN) gives the manufacturer's 630 → 590 mm static radius.
        /// </summary>
        public static TireParams HaulerOffroad => new TireParams
        {
            Radius = 0.630f,
            Width = 0.425f,
            RimRadius = 0.295f,
            ShoulderDrop = 0.011f,
            Mass = 150f,
            Inertia = 0f,
            RadialStiffness = 640000f,
            RadialDamping = 2200f,
            RimStiffness = 6000000f,
            RollingRadiusFactor = 0.33f,
            Longitudinal = new MagicFormulaParams(0.16f, 1.50f, 0.10f, 0.95f),
            Lateral = new MagicFormulaParams(0.19f, 1.30f, -0.20f, 0.90f),
            NominalLoad = 25000f,
            LoadSensitivity = 0.08f,
            RelaxationLengthLong = 0.22f,
            RelaxationLengthLat = 0.60f,
            LowSpeedDamping = 95000f,
            LowSpeedThreshold = 3f,
            PneumaticTrail = 0.05f,
            RollingResistance = 0.02f,
            NominalPressure = 4.3f,
        };
    }
}
