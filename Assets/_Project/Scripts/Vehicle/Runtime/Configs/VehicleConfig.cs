using System;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>One axle: geometry, which tire/suspension it uses, steering, drive and brakes.</summary>
    [Serializable]
    public struct AxleSetup
    {
        public string Name;
        [Tooltip("Axle position along chassis Z (m, + = forward).")]
        public float PositionZ;
        [Tooltip("Half the track width: wheel centre distance from the chassis centreline (m).")]
        public float HalfTrack;
        [Tooltip("Chassis-local Y of the wheel centre at FULL BUMP (m). Hub Y at rest ≈ this − (travel − static compression).")]
        public float StrutTopHeight;
        public TireConfig Tire;
        public SuspensionConfig Suspension;

        [Header("Steering")]
        [Tooltip("Multiplier on the driver's steer angle. 1 = front steer, 0 = fixed, negative = rear steer.")]
        public float SteerFactor;

        [Header("Drive")]
        [Tooltip("Relative drive torque share when driven. 0 = never driven.")]
        public float DriveShare;
        [Tooltip("Driven in 2H on part-time 4WD.")]
        public bool PrimaryDrive;
        public DiffType Differential;
        public float LsdPreload;
        public float LsdBias;

        [Header("Brakes (per wheel, N·m)")]
        public float BrakeTorque;
        public float HandbrakeTorque;
    }

    [CreateAssetMenu(menuName = "Breaker/Vehicle/Vehicle Config", fileName = "Vehicle_")]
    public sealed class VehicleConfig : ScriptableObject
    {
        [Header("Mass")]
        [Tooltip("Total vehicle mass incl. wheels (kg). The rigidbody gets total − unsprung.")]
        public float TotalMass = 1550f;
        [Tooltip("Centre of mass in chassis space (m).")]
        public Vector3 CenterOfMass = new Vector3(0f, 0.35f, 0.1f);
        [Tooltip("Inertia is computed as a solid box of this size with the sprung mass (m).")]
        public Vector3 InertiaBoxSize = new Vector3(1.8f, 1.3f, 4.3f);

        [Header("Axles (wheel order = axle 0 L, axle 0 R, axle 1 L, …)")]
        public AxleSetup[] Axles = Array.Empty<AxleSetup>();

        [Header("Powertrain")]
        public EngineConfig Engine;
        public TransmissionConfig Transmission;
        public DrivetrainParams Drivetrain = DrivetrainParams.ScoutPartTime;
        [Tooltip("Manual only: the sim operates the clutch for shifts and low RPM. Toggle in play mode with C.")]
        public bool ClutchAssist = true;

        [Header("Steering")]
        [Tooltip("Maximum road-wheel angle at low speed (deg).")]
        public float MaxSteerAngle = 34f;
        [Tooltip("How fast the wheels follow the steering input (deg/s).")]
        public float SteerSpeed = 120f;
        [Tooltip("Steer angle multiplier at HighSpeedReference (keyboard/gamepad only, 1 = none).")]
        public float HighSpeedSteerFactor = 0.35f;
        public float HighSpeedReference = 30f;
        [Range(0f, 1f)] public float Ackermann = 0.8f;

        [Header("Aerodynamics (wind arrives in M8)")]
        public float DragCoefficient = 0.45f;
        public float FrontalArea = 2.6f;
        public float SideDragCoefficient = 0.9f;
        public float SideArea = 6.5f;
        public float AirDensity = 1.225f;

        [Header("Simulation")]
        [Range(1, 32)] public int Substeps = 8;
        [Range(1, 32)] public int SolverIterations = 8;
        [Tooltip("Where in-plane tire forces act: 0 = contact patch, 1 = wheel centre. Lower = more body roll.")]
        [Range(0f, 1f)] public float ForceApplicationHeight = 0.3f;

        public int WheelCount => Axles != null ? Axles.Length * 2 : 0;

        /// <summary>Converts the authoring data into pure sim parameters.</summary>
        public VehicleSimParams BuildSimParams(TransmissionType? transmissionOverride = null)
        {
            int n = WheelCount;
            var p = new VehicleSimParams
            {
                Tires = new TireParams[n],
                Suspensions = new SuspensionParams[n],
                Axles = new AxleParams[Axles.Length],
                Engine = Engine != null ? Engine.Params : EngineParams.ScoutPetrol,
                Transmission = Transmission != null ? Transmission.Params : TransmissionParams.Scout,
                Drivetrain = Drivetrain,
                ClutchAssist = ClutchAssist,
                Substeps = Substeps,
                SolverIterations = SolverIterations,
            };
            p.TransmissionType = transmissionOverride ?? p.Transmission.Type;

            for (int a = 0; a < Axles.Length; a++)
            {
                AxleSetup ax = Axles[a];
                TireParams tire = ax.Tire != null ? ax.Tire.Params : TireParams.ScoutAllTerrain;
                SuspensionParams susp = ax.Suspension != null ? ax.Suspension.Params : SuspensionParams.ScoutFront;
                int l = a * 2, r = a * 2 + 1;
                p.Tires[l] = p.Tires[r] = tire;
                p.Suspensions[l] = p.Suspensions[r] = susp;
                p.Axles[a] = new AxleParams
                {
                    LeftWheel = l,
                    RightWheel = r,
                    DriveShare = ax.DriveShare,
                    PrimaryDrive = ax.PrimaryDrive,
                    Differential = ax.Differential,
                    LsdPreload = ax.LsdPreload,
                    LsdBias = ax.LsdBias,
                    BrakeTorque = ax.BrakeTorque,
                    HandbrakeTorque = ax.HandbrakeTorque,
                };
            }
            return p;
        }
    }
}
