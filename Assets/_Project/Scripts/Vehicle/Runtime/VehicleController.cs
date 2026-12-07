using System;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>Latched driver input. Analog values are levels; the counters are edge events consumed by the next physics tick.</summary>
    public struct DriverInput
    {
        public float Steer;     // -1..1, + = right
        public float Throttle;  // 0..1
        public float Brake;     // 0..1
        public float Clutch;    // 0..1
        public float Handbrake; // 0..1
        public bool Starter;
        public int ShiftUp;
        public int ShiftDown;
        public bool ToggleIgnition;
        public bool ToggleDiffLock;
        public bool ToggleClutchAssist;
        public int SelectTransfer; // -1 = no change, else (int)TransferMode
    }

    /// <summary>Per-wheel Unity-side state, exposed read-only for telemetry/overlay.</summary>
    public struct WheelRuntime
    {
        public int Axle;
        public bool Left;
        public Vector3 LocalStrutTop;   // chassis space, hub position at full bump
        public float SteerAngle;        // deg
        public Vector3 HubWorld;
        public Vector3 StrutUpWorld;
        public ContactPatch Patch;
        public Vector3 PrevStrutTopVelocity;
        public float PrevCompression;
        public float PrevSteerAngle;
        public float SurfaceGrip;
        /// <summary>How far from the roads the wheel last measured (0 by a road, 1 deep in the wild), and where.</summary>
        public float Wild;
        public Vector3 WildAt;
        public bool WildMeasured;
        /// <summary>The wheel is on something hard (asphalt, concrete, rock) rather than loose or soft ground.</summary>
        public bool Hard;
        /// <summary>Surface under the deepest sample (null = default). Read .name only in debug UI (it allocates).</summary>
        public SurfaceConfig Surface;
    }

    /// <summary>
    /// Owns one <see cref="VehicleSim"/> and drives a Rigidbody chassis with it at the fixed physics rate.
    /// Order per tick: steering → full-wheel casts → sim (sub-stepped) → forces. Zero allocations per tick.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(-50)]
    public sealed class VehicleController : MonoBehaviour
    {
        [SerializeField] private VehicleConfig config;
        [SerializeField] private SurfaceDatabase surfaces;
        [Tooltip("Wheel visual roots in wheel order (axle 0 L, axle 0 R, …). Positioned and spun by this component.")]
        [SerializeField] private Transform[] wheelVisuals = Array.Empty<Transform>();
        [Tooltip("Layers the tires collide with. The vehicle's own layer must be excluded.")]
        [SerializeField] private LayerMask groundMask = ~(1 << 8);
        [SerializeField] private bool engineRunningOnStart = false;
        [Tooltip("Driver eye point for the first-person camera.")]
        [SerializeField] private Transform seat;

        public VehicleConfig Config => config;
        public VehicleSim Sim { get; private set; }
        public WheelRuntime[] Wheels { get; private set; } = Array.Empty<WheelRuntime>();
        public WheelContactSampler Sampler { get; private set; }
        public Rigidbody Body { get; private set; }
        public Transform Seat => seat;
        public bool Ignition { get; private set; } = true;
        /// <summary>Set while the tank is dry: the engine gets no fuel whatever the key says.</summary>
        [NonSerialized] public bool FuelStarved;
        public TransferMode Transfer { get; private set; } = TransferMode.TwoHigh;
        public bool DiffLock { get; private set; }
        public float SteerInput { get; private set; }
        public VehicleControls LastControls { get; private set; }
        /// <summary>Forward speed of the chassis (m/s).</summary>
        public float ForwardSpeed { get; private set; }
        public float StepMilliseconds { get; private set; }

        private DriverInput _input;
        private WheelSampleSetup[] _setups;
        private ContactPatch[] _patches;
        private WheelContact[] _contacts;
        private float _steerAngle;
        private float _wheelbaseRefZ;
        private Vector3 _spawnPos;
        private Quaternion _spawnRot;
        private readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            _spawnPos = transform.position;
            _spawnRot = transform.rotation;
            if (config == null)
            {
                Debug.LogError($"{name}: VehicleController has no VehicleConfig.", this);
                enabled = false;
                return;
            }
            Build();
        }

        private void OnDestroy()
        {
            Sampler?.Dispose();
            Sampler = null;
        }

        /// <summary>(Re)create the sim from the config. Called on Awake; call again after editing configs in play mode.</summary>
        public void Build()
        {
            Sampler?.Dispose();

            VehicleSimParams p = config.BuildSimParams();
            Sim = new VehicleSim(p);
            int n = config.WheelCount;

            Wheels = new WheelRuntime[n];
            _setups = new WheelSampleSetup[n];
            _patches = new ContactPatch[n];
            _contacts = new WheelContact[n];

            var radial = new int[n];
            var cols = new int[n];
            var arc = new float[n];
            var sphere = new float[n];
            float rearMost = float.MaxValue;
            float unsprung = 0f;

            for (int a = 0; a < config.Axles.Length; a++)
            {
                AxleSetup ax = config.Axles[a];
                if (ax.SteerFactor == 0f) rearMost = Mathf.Min(rearMost, ax.PositionZ);
                for (int side = 0; side < 2; side++)
                {
                    int i = a * 2 + side;
                    bool left = side == 0;
                    Wheels[i] = new WheelRuntime
                    {
                        Axle = a,
                        Left = left,
                        LocalStrutTop = new Vector3(left ? -ax.HalfTrack : ax.HalfTrack, ax.StrutTopHeight, ax.PositionZ),
                    };
                    TireConfig tc = ax.Tire;
                    radial[i] = tc != null ? tc.RadialSamples : 19;
                    cols[i] = tc != null ? tc.LateralColumns : 3;
                    arc[i] = tc != null ? tc.SampleArcDegrees : 90f;
                    sphere[i] = tc != null ? tc.SampleSphereRadius : 0.08f;
                    unsprung += Sim.Wheels[i].HubMass;
                }
            }
            _wheelbaseRefZ = rearMost == float.MaxValue ? 0f : rearMost;

            Sampler = new WheelContactSampler(radial, cols, arc, sphere);

            // Rigid body = sprung mass, explicit COM/inertia (never auto from colliders).
            Body.mass = Mathf.Max(50f, config.TotalMass - unsprung);
            Body.automaticCenterOfMass = false;
            Body.centerOfMass = config.CenterOfMass;
            Body.automaticInertiaTensor = false;
            Vector3 b = config.InertiaBoxSize;
            float m = Body.mass / 12f;
            Body.inertiaTensor = new Vector3(m * (b.y * b.y + b.z * b.z), m * (b.x * b.x + b.z * b.z), m * (b.x * b.x + b.y * b.y));
            Body.inertiaTensorRotation = Quaternion.identity;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.maxAngularVelocity = 50f;

            Sim.Reset(engineRunningOnStart);
            Ignition = true;
            for (int i = 0; i < n; i++)
            {
                Wheels[i].PrevCompression = Sim.Wheels[i].Compression;
                Wheels[i].PrevStrutTopVelocity = Vector3.zero;
            }
        }

        /// <summary>Called by the input source every frame.</summary>
        public void SetInput(in DriverInput input)
        {
            // Keep edge events until the physics tick consumes them.
            int up = _input.ShiftUp + input.ShiftUp;
            int down = _input.ShiftDown + input.ShiftDown;
            bool ign = _input.ToggleIgnition | input.ToggleIgnition;
            bool diff = _input.ToggleDiffLock | input.ToggleDiffLock;
            bool assist = _input.ToggleClutchAssist | input.ToggleClutchAssist;
            int transfer = input.SelectTransfer >= 0 ? input.SelectTransfer : _input.SelectTransfer;
            _input = input;
            _input.ShiftUp = up;
            _input.ShiftDown = down;
            _input.ToggleIgnition = ign;
            _input.ToggleDiffLock = diff;
            _input.ToggleClutchAssist = assist;
            _input.SelectTransfer = transfer;
        }

        /// <summary>Teleport upright at the spawn point (or in place if <paramref name="inPlace"/>).</summary>
        public void ResetVehicle(bool inPlace)
        {
            Vector3 pos = inPlace ? Body.position + Vector3.up * 1.0f : _spawnPos;
            Quaternion rot = inPlace
                ? Quaternion.Euler(0f, Body.rotation.eulerAngles.y, 0f)
                : _spawnRot;
            Body.position = pos;
            Body.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            bool running = Sim.Engine.Running;
            Sim.Reset(running);
            for (int i = 0; i < Wheels.Length; i++) Wheels[i].PrevStrutTopVelocity = Vector3.zero;
        }

        /// <summary>Developer builds: stand the vehicle upright somewhere else, facing <paramref name="yaw"/> (the editor's remote, for pictures).</summary>
        /// <summary>Dev only: the engine running at once (as after a good start), for the editor remote.</summary>
        public void DevStartEngine()
        {
            if (!BreakerBuild.Dev || Sim == null || Sim.Engine.Running) return;
            if (!Ignition) _input.ToggleIgnition = true;
            Sim.Reset(true);
        }

        /// <summary>Dev only: stand the vehicle at <paramref name="pos"/> facing <paramref name="yaw"/>, at rest.</summary>
        public void DevTeleport(Vector3 pos, float yaw)
        {
            if (!BreakerBuild.Dev || Sim == null) return;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            Body.position = pos;
            Body.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Sim.Reset(Sim.Engine.Running);
            for (int i = 0; i < Wheels.Length; i++) Wheels[i].PrevStrutTopVelocity = Vector3.zero;
        }

        private void FixedUpdate()
        {
            if (Sim == null) return;
            _watch.Restart();
            float dt = Time.fixedDeltaTime;

            Vector3 pos = Body.position;
            Quaternion rot = Body.rotation;
            Vector3 up = rot * Vector3.up;
            Vector3 right = rot * Vector3.right;
            Vector3 forward = rot * Vector3.forward;
            ForwardSpeed = Vector3.Dot(Body.linearVelocity, forward);

            ConsumeEvents();
            UpdateSteering(dt);

            // ---- 1. Wheel frames + full-wheel casts ----
            for (int i = 0; i < Wheels.Length; i++)
            {
                ref WheelRuntime wr = ref Wheels[i];
                WheelSim ws = Sim.Wheels[i];
                wr.PrevCompression = ws.Compression;
                wr.PrevSteerAngle = wr.SteerAngle;
                Vector3 hubLocal = wr.LocalStrutTop - Vector3.up * (ws.Suspension.Travel - ws.Compression);
                wr.HubWorld = pos + rot * hubLocal;
                wr.StrutUpWorld = up;

                Quaternion steer = Quaternion.AngleAxis(wr.SteerAngle, up);
                Vector3 axle = steer * right;
                Vector3 down = -up; // strut axis has no camber in M1, so 'down' is already in the wheel plane
                _setups[i] = new WheelSampleSetup
                {
                    Hub = wr.HubWorld,
                    Axle = axle,
                    Down = down,
                    Forward = Vector3.Cross(down, axle),
                    Radius = ws.CurrentRadius,
                    Width = ws.Tire.Width,
                    ShoulderDrop = ws.Tire.ShoulderDrop,
                };
            }
            Sampler.Sample(_setups, groundMask, _patches);

            // ---- 2. Contact kinematics → scalar sim input ----
            Vector3 g = Physics.gravity;
            for (int i = 0; i < Wheels.Length; i++)
            {
                ref WheelRuntime wr = ref Wheels[i];
                ref ContactPatch cp = ref _patches[i];
                // Mud bears a tyre some way down (design/quick-specs/mud-bearing-2026-12-07.md): where that level is
                // above what the casts found, the tyre stands on the mud, not on the bed under it.
                if (MudField.All.Count > 0)
                {
                    WheelSampleSetup su = _setups[i];
                    if (MudField.Bear(su.Hub, su.Axle, su.Radius, su.Width, Sim.Wheels[i].AvgStrutForce, out float pen, out Vector3 mudUp) && pen > 0f && (!cp.Grounded || pen > cp.Penetration))
                    {
                        Vector3 lat = su.Axle - mudUp * Vector3.Dot(su.Axle, mudUp);
                        if (lat.sqrMagnitude > 1e-6f)
                        {
                            lat.Normalize();
                            cp.Grounded = true;
                            cp.Penetration = pen;
                            cp.Normal = mudUp;
                            cp.Point = su.Hub + su.Down * (su.Radius - pen);
                            cp.Lateral = lat;
                            cp.Forward = Vector3.Cross(lat, mudUp);
                            // Collider and body stay those of the bed below (none if the casts found nothing): what the
                            // wheel is on comes from the field's surface all the same (MudField.Plough below).
                            cp.HitCount = Mathf.Max(1, cp.HitCount);
                        }
                    }
                }
                wr.Patch = cp;

                Vector3 strutTopWorld = pos + rot * wr.LocalStrutTop;
                Vector3 vTop = Body.GetPointVelocity(strutTopWorld);
                float accelU = Vector3.Dot((vTop - wr.PrevStrutTopVelocity) / dt, up);
                wr.PrevStrutTopVelocity = vTop;
                wr.Surface = null;

                var c = new WheelContact
                {
                    Grounded = cp.Grounded,
                    GravityAlongStrut = Vector3.Dot(g, up),
                    ChassisAccelAlongStrut = Mathf.Clamp(accelU, -60f, 60f),
                    Surface = SurfaceParams.Default,
                };

                if (cp.Grounded)
                {
                    Vector3 vContact = Body.GetPointVelocity(cp.Point);
                    Vector3 vHub = Body.GetPointVelocity(wr.HubWorld);
                    if (cp.Body != null)
                    {
                        vContact -= cp.Body.GetPointVelocity(cp.Point);
                        vHub -= cp.Body.GetPointVelocity(wr.HubWorld);
                    }
                    c.Penetration = cp.Penetration;
                    c.NormalDotStrut = Vector3.Dot(cp.Normal, up);
                    c.ForwardDotStrut = Vector3.Dot(cp.Forward, up);
                    c.LateralDotStrut = Vector3.Dot(cp.Lateral, up);
                    c.NormalSpeed = Vector3.Dot(vHub, cp.Normal);
                    c.LongSpeed = Vector3.Dot(vContact, cp.Forward);
                    c.LatSpeed = Vector3.Dot(vContact, cp.Lateral);

                    // A terrain is one collider: what it is made of comes from its painted layers, not its physics material.
                    if (!TerrainSurfaces.TryResolve(cp.Collider, cp.Point, out wr.Surface))
                        wr.Surface = surfaces != null ? surfaces.Resolve(cp.Collider) : null;
                    // Soft mud that deforms. In it the wheel is on mud whatever lies under, and ploughing fresh mud costs
                    // the surface's full resistance, a rut already cut far less.
                    float plough = MudField.Plough(this, i, out float rut, out SurfaceConfig mud);
                    if (plough >= 0f && mud != null) wr.Surface = mud;
                    if (wr.Surface != null) c.Surface = wr.Surface.Params;
                    if (plough >= 0f && wr.Surface != null && wr.Surface.Mud > 0.5f)
                        c.Surface.RollingResistance *= Mathf.Lerp(rut, 1f, Mathf.Clamp01(plough)) * (1f + 0.5f * Mathf.Max(0f, plough - 1f));
                }
                // What kind of ground it is to slide on, and what the rain has done to it.
                bool hard = Weather.IsHard(wr.Surface);
                wr.Hard = hard;
                if (c.Surface.Loose <= 0f && !hard) c.Surface.Loose = Mathf.Clamp01((0.82f - c.Surface.Grip) / 0.3f);
                // Natural ground far from any road is hard going: across the forest is never the short way.
                if (wr.Surface != null && wr.Surface.Wild && cp.Grounded)
                {
                    RoadNetwork roads = RoadNetwork.Instance;
                    if (roads != null)
                    {
                        if (!wr.WildMeasured || (cp.Point - wr.WildAt).sqrMagnitude > 1f)
                        {
                            wr.Wild = roads.Wildness(cp.Point);
                            wr.WildAt = cp.Point;
                            wr.WildMeasured = true;
                        }
                        float w = wr.Wild;
                        if (w > 0f)
                        {
                            float bumps = Mathf.Min(1f + roads.WildSpeedDrag * c.LongSpeed * c.LongSpeed, roads.WildDragCap);
                            c.Surface.RollingResistance *= Mathf.Lerp(1f, roads.WildResistance * bumps, w);
                            c.Surface.Grip *= Mathf.Lerp(1f, roads.WildGrip, w);
                            c.Surface.Loose = Mathf.Clamp01(c.Surface.Loose + roads.WildLoose * w);
                        }
                    }
                }
                float wet = Weather.Wetness;
                if (wet > 0f)
                {
                    c.Surface.Grip *= 1f - wet * (hard ? 0.30f : 0.22f);
                    if (!hard) c.Surface.RollingResistance *= 1f + 0.45f * wet;
                }
                wr.SurfaceGrip = c.Surface.Grip;
                _contacts[i] = c;
            }

            // ---- 3. Sim ----
            var controls = new VehicleControls
            {
                Throttle = _input.Throttle,
                Brake = _input.Brake,
                Clutch = _input.Clutch,
                Handbrake = _input.Handbrake,
                Starter = _input.Starter,
                Ignition = Ignition && !FuelStarved,
                Transfer = Transfer,
                DiffLock = DiffLock,
                CenterDiffLock = DiffLock,
            };
            LastControls = controls;
            Sim.Step(dt, controls, _contacts);

            // ---- 4. Forces on the chassis ----
            float appH = config.ForceApplicationHeight;
            for (int i = 0; i < Wheels.Length; i++)
            {
                ref WheelRuntime wr = ref Wheels[i];
                WheelSim ws = Sim.Wheels[i];
                ref ContactPatch cp = ref _patches[i];

                // Strut: along the strut axis at the hub (line of action is the strut, so any point on it works).
                Body.AddForceAtPosition(up * ws.AvgStrutForce, wr.HubWorld, ForceMode.Force);

                if (!cp.Grounded) continue;
                Vector3 contactForce = cp.Normal * ws.AvgNormalForce + cp.Forward * ws.AvgLongForce + cp.Lateral * ws.AvgLatForce;
                // The strut-axis part went through the hub (and is already in AvgStrutForce).
                Vector3 inPlane = contactForce - up * Vector3.Dot(contactForce, up);
                Vector3 at = Vector3.LerpUnclamped(cp.Point, wr.HubWorld, appH);
                Body.AddForceAtPosition(inPlane, at, ForceMode.Force);
                Body.AddTorque(cp.Normal * ws.AvgAligningTorque, ForceMode.Force);

                if (cp.Body != null && !cp.Body.isKinematic)
                    cp.Body.AddForceAtPosition(-contactForce, cp.Point, ForceMode.Force);
            }

            // Engine torque reaction rolls the body (longitudinal engine).
            Body.AddTorque(-forward * (Sim.ClutchTorque * config.Drivetrain.EngineTorqueReaction), ForceMode.Force);

            ApplyAero(rot);

            _watch.Stop();
            StepMilliseconds = (float)_watch.Elapsed.TotalMilliseconds;
        }

        private void ConsumeEvents()
        {
            float clutch = _input.Clutch;
            for (; _input.ShiftUp > 0; _input.ShiftUp--) Sim.RequestShift(+1, clutch, ForwardSpeed);
            for (; _input.ShiftDown > 0; _input.ShiftDown--) Sim.RequestShift(-1, clutch, ForwardSpeed);
            if (_input.ToggleIgnition) { Ignition = !Ignition; _input.ToggleIgnition = false; }
            if (_input.ToggleDiffLock) { DiffLock = !DiffLock; _input.ToggleDiffLock = false; }
            if (_input.ToggleClutchAssist)
            {
                Sim.Transmission.ClutchAssist = !Sim.Transmission.ClutchAssist;
                _input.ToggleClutchAssist = false;
            }
            if (_input.SelectTransfer >= 0)
            {
                var mode = (TransferMode)Mathf.Clamp(_input.SelectTransfer, 0, 2);
                // Low range engages only when (nearly) stopped, like a real transfer case.
                bool lowChange = (mode == TransferMode.FourLow) != (Transfer == TransferMode.FourLow);
                // Permanent drive has no 2H/4H choice, only a high and a low range (TwoHigh / FourLow).
                bool allowed = config.Drivetrain.PartTime4WD || mode != TransferMode.FourHigh;
                if (allowed && (!lowChange || Mathf.Abs(ForwardSpeed) < 1.5f)) Transfer = mode;
                _input.SelectTransfer = -1;
            }
        }

        private void UpdateSteering(float dt)
        {
            SteerInput = Mathf.Clamp(_input.Steer, -1f, 1f);
            float speedFactor = Mathf.Lerp(1f, config.HighSpeedSteerFactor,
                Mathf.Abs(ForwardSpeed) / Mathf.Max(1f, config.HighSpeedReference));
            float target = SteerInput * config.MaxSteerAngle * speedFactor;
            _steerAngle = Mathf.MoveTowards(_steerAngle, target, config.SteerSpeed * dt);

            for (int a = 0; a < config.Axles.Length; a++)
            {
                AxleSetup ax = config.Axles[a];
                float angle = _steerAngle * ax.SteerFactor * Mathf.Deg2Rad;
                Steering.Ackermann(angle, Mathf.Abs(ax.PositionZ - _wheelbaseRefZ), ax.HalfTrack * 2f, config.Ackermann,
                    out float left, out float right);
                Wheels[a * 2].SteerAngle = left * Mathf.Rad2Deg;
                Wheels[a * 2 + 1].SteerAngle = right * Mathf.Rad2Deg;
            }
        }

        private void ApplyAero(Quaternion rot)
        {
            // Relative air velocity; the wind field (M8) will be subtracted here.
            Vector3 v = Body.linearVelocity;
            Vector3 local = Quaternion.Inverse(rot) * v;
            float q = 0.5f * config.AirDensity;
            var f = new Vector3(
                -q * config.SideDragCoefficient * config.SideArea * local.x * Mathf.Abs(local.x),
                0f,
                -q * config.DragCoefficient * config.FrontalArea * local.z * Mathf.Abs(local.z));
            Body.AddForce(rot * f, ForceMode.Force);
        }

        private void LateUpdate()
        {
            if (Sim == null) return;
            // Rigidbody interpolation renders one tick behind; interpolate wheel state the same way.
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            for (int i = 0; i < Wheels.Length && i < wheelVisuals.Length; i++)
            {
                Transform t = wheelVisuals[i];
                if (t == null) continue;
                WheelSim ws = Sim.Wheels[i];
                ref WheelRuntime wr = ref Wheels[i];
                float x = Mathf.Lerp(wr.PrevCompression, ws.Compression, alpha);
                float steer = Mathf.Lerp(wr.PrevSteerAngle, wr.SteerAngle, alpha);
                t.localPosition = wr.LocalStrutTop - Vector3.up * (ws.Suspension.Travel - x);
                t.localRotation = Quaternion.Euler(0f, steer, 0f) * Quaternion.Euler(ws.SpinAngle * Mathf.Rad2Deg, 0f, 0f);
            }
        }

        public float SpeedKmh => ForwardSpeed * 3.6f;

        /// <summary>Network correction: switch states that only the owning peer's driver can change.</summary>
        public void NetApply(bool ignition, TransferMode transfer, bool diffLock)
        {
            Ignition = ignition;
            Transfer = transfer;
            DiffLock = diffLock;
        }

        /// <summary>The input the next physics tick will use (levels as last set; edge counters not yet consumed).</summary>
        public DriverInput CurrentInput => _input;

        /// <summary>Layers the tyres collide with.</summary>
        public LayerMask GroundMask => groundMask;

        /// <summary>Wheel visual roots (read-only use).</summary>
        public Transform[] WheelVisuals => wheelVisuals;

        /// <summary>Editor/builder hook: assign references without reflection.</summary>
        public void EditorAssign(VehicleConfig cfg, SurfaceDatabase db, Transform[] visuals, Transform seatAnchor, LayerMask mask)
        {
            config = cfg;
            surfaces = db;
            wheelVisuals = visuals;
            seat = seatAnchor;
            groundMask = mask;
        }

        /// <summary>Gear/assist summary for HUDs.</summary>
        public string GearLabel => Sim != null ? Sim.Transmission.GearLabel : "-";
    }
}
