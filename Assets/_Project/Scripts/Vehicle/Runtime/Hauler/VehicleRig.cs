using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Drives the bones of a rigged vehicle model from <see cref="VehicleController"/>: solid axles (heave + roll),
    /// steering knuckles, wheel spin, bogie balancers, prop shafts, and the soft tyres (a ring of bones per tyre
    /// posed by <see cref="TireCarcass"/> from the contact sampler's own casts).
    ///
    /// Bones are found by name (see tools/blender/kamaz_43114/README.md). Nothing here depends on how the FBX
    /// importer oriented the bones: every pose is computed in the vehicle's space from the rest pose captured at
    /// start, with the vehicle's axes being Unity's (+Z forward, +Y up, −X left).
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class VehicleRig : MonoBehaviour
    {
        [Tooltip("Root of the imported model (bones are searched below it).")]
        public Transform Model;
        public VehicleController Vehicle;
        [Tooltip("Wheel bone suffixes in sim wheel order (axle 0 L, axle 0 R, …).")]
        public string[] WheelNames = { "FL", "FR", "ML", "MR", "RL", "RR" };
        public TireCarcassParams Carcass = TireCarcassParams.HaulerOffroad;
        [Tooltip("Pressure ratio per wheel for the visual solver (1 = nominal). Follows WheelSim.StiffnessScale.")]
        public bool UseSimPressure = true;
        [Tooltip("Draw the wheels and tyres this much bigger than the model has them (1 = as modelled): a truck fitted with larger tyres than it was drawn with. The tyre's real size is in its TireConfig; this only makes the picture agree.")]
        public float WheelVisualScale = 1f;

        /// <summary>Rigid motion in vehicle space: x' = Rot·x + Pos.</summary>
        public struct Pose
        {
            public Vector3 Pos;
            public Quaternion Rot;
            public static Pose Identity => new Pose { Pos = Vector3.zero, Rot = Quaternion.identity };
            public static Pose About(Vector3 pivot, Quaternion rot) => new Pose { Rot = rot, Pos = pivot - rot * pivot };
            public static Pose Translate(Vector3 t) => new Pose { Rot = Quaternion.identity, Pos = t };
            /// <summary>a ∘ b: apply b first, then a.</summary>
            public static Pose operator *(Pose a, Pose b) => new Pose { Rot = a.Rot * b.Rot, Pos = a.Rot * b.Pos + a.Pos };
        }

        /// <summary>A bone with its rest pose in vehicle space.</summary>
        public sealed class Bone
        {
            public Transform T;
            public Vector3 RestPos;
            public Quaternion RestRot;
            public Vector3 RestScale;
        }

        private sealed class WheelBones
        {
            public Bone Wheel, Knuckle;
            public Bone HalfAxle;       // swinging half-axle (backbone-tube chassis); null on a solid axle
            public Pose Swing;
            public Bone[] Ring;
            public Vector3[] RingScaleAxis;
            public TireCarcass Solver;
            public float[] Casts;
            public float[] ColumnOffsets;
            public int Rays, Columns;
            public float HalfArc;
            public float LastSpin;
        }

        private readonly Dictionary<string, Transform> _byName = new Dictionary<string, Transform>(512);
        private WheelBones[] _wheels = Array.Empty<WheelBones>();
        private Bone[] _axles = Array.Empty<Bone>();
        private Bone _bogieL, _bogieR;
        private Bone[] _shafts = Array.Empty<Bone>();
        private int[] _shaftAxle = Array.Empty<int>();
        private float[] _dz = Array.Empty<float>();
        private Pose[] _axlePose = Array.Empty<Pose>();
        private bool _ready;

        public bool Ready => _ready;
        /// <summary>Largest tyre deflection of each wheel from the last visual solve (m).</summary>
        public float[] TireDeflection { get; private set; } = Array.Empty<float>();

        public Transform Find(string boneName) => _byName.TryGetValue(boneName, out Transform t) ? t : null;

        public Bone Bind(string boneName)
        {
            Transform t = Find(boneName);
            if (t == null) return null;
            Transform root = transform;
            return new Bone
            {
                T = t,
                RestPos = root.InverseTransformPoint(t.position),
                RestRot = Quaternion.Inverse(root.rotation) * t.rotation,
                RestScale = t.localScale,
            };
        }

        /// <summary>Place a bone at its rest pose moved by <paramref name="p"/> (vehicle space).</summary>
        public void Apply(Bone b, in Pose p)
        {
            if (b == null) return;
            Transform root = transform;
            b.T.SetPositionAndRotation(root.TransformPoint(p.Rot * b.RestPos + p.Pos), root.rotation * p.Rot * b.RestRot);
        }

        /// <summary>
        /// Where the cab has moved to on its mounts (vehicle space). Everything bolted into the cab — steering wheel,
        /// needles, pedals, levers, wipers — is posed through <see cref="ApplyCab"/> so it rides with the cab.
        /// </summary>
        public Pose CabPose = Pose.Identity;

        /// <summary>Like <see cref="Apply"/>, for a bone that lives in the cab.</summary>
        public void ApplyCab(Bone b, in Pose p) => Apply(b, CabPose * p);

        private VehicleCtis _ctis;

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            _ctis = GetComponent<VehicleCtis>();
        }

        private void Start()
        {
            if (Model == null || Vehicle == null || Vehicle.Sim == null)
            {
                Debug.LogError($"{name}: VehicleRig needs a Model and a built VehicleController.", this);
                enabled = false;
                return;
            }
            _byName.Clear();
            foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
                if (!_byName.ContainsKey(t.name)) _byName.Add(t.name, t);

            int n = Mathf.Min(WheelNames.Length, Vehicle.Sim.Wheels.Length);
            _wheels = new WheelBones[n];
            _dz = new float[n];
            TireDeflection = new float[n];
            WheelContactSampler sampler = Vehicle.Sampler;
            int missing = 0;
            for (int i = 0; i < n; i++)
            {
                string w = WheelNames[i];
                var wb = new WheelBones { Wheel = Bind("wheel_" + w) };
                if (wb.Wheel == null) { missing++; _wheels[i] = wb; continue; }
                bool left = (i & 1) == 0;
                wb.Knuckle = Bind("knuckle_" + (left ? "L" : "R")) ?? Bind("knuckle_" + w);
                wb.HalfAxle = Bind("halfaxle_" + w);
                if (Vehicle.Config.Axles[i / 2].SteerFactor == 0f) wb.Knuckle = null;

                var ring = new List<Bone>(Carcass.Sectors);
                for (int k = 0; k < Carcass.Sectors; k++)
                {
                    Bone rb = Bind($"ts_{w}_{k:00}");
                    if (rb == null) break;
                    ring.Add(rb);
                }
                if (ring.Count == Carcass.Sectors)
                {
                    wb.Ring = ring.ToArray();
                    wb.RingScaleAxis = new Vector3[ring.Count];
                    for (int k = 0; k < ring.Count; k++)
                    {
                        // Which of the bone's own axes is the axle: the sidewall bulge scales along it.
                        Vector3 a = Quaternion.Inverse(ring[k].RestRot) * Vector3.right;
                        wb.RingScaleAxis[k] = new Vector3(Mathf.Abs(a.x), Mathf.Abs(a.y), Mathf.Abs(a.z));
                    }
                    wb.Rays = sampler.Radial[i];
                    wb.Columns = sampler.Columns[i];
                    wb.HalfArc = sampler.ArcRad[i];
                    wb.Casts = new float[wb.Rays * wb.Columns];
                    wb.ColumnOffsets = new float[wb.Columns];
                    TireParams tp = Vehicle.Sim.Wheels[i].Tire;
                    float rs = Mathf.Min(sampler.SphereRadius[i], tp.Radius * 0.45f);
                    float halfSpan = Mathf.Max(0f, tp.Width * 0.5f - rs);
                    for (int c = 0; c < wb.Columns; c++)
                    {
                        float u = wb.Columns > 1 ? (float)c / (wb.Columns - 1) * 2f - 1f : 0f;   // sampler: −1..1 towards the wheel's +axle (right)
                        wb.ColumnOffsets[c] = -u * halfSpan;                                    // solver: + = left
                    }
                    wb.Solver = new TireCarcass(tp, Carcass, wb.Columns);
                }
                _wheels[i] = wb;
            }

            int axles = Vehicle.Config.Axles.Length;
            _axles = new Bone[axles];
            _axlePose = new Pose[axles];
            for (int a = 0; a < axles; a++) _axles[a] = Bind("axle_" + (a + 1));
            _bogieL = Bind("bogie_L");
            _bogieR = Bind("bogie_R");

            var shafts = new List<Bone>();
            var shaftAxle = new List<int>();
            foreach (var (bone, axle) in new[] { ("propshaft_front", 0), ("propshaft_mid", 1), ("propshaft_rear", 2) })
            {
                Bone b = Bind(bone);
                if (b != null && axle < axles && _axles[axle] != null) { shafts.Add(b); shaftAxle.Add(axle); }
            }
            _shafts = shafts.ToArray();
            _shaftAxle = shaftAxle.ToArray();

            // Larger tyres than the model was drawn with: the whole wheel grows about its hub. The rim follows the wheel
            // bone; the tyre is skinned to its ring of bones, which are moved out from the hub and grown by the same amount.
            if (WheelVisualScale > 0.01f && Mathf.Abs(WheelVisualScale - 1f) > 0.001f)
                foreach (WheelBones wb in _wheels)
                {
                    if (wb == null || wb.Wheel == null) continue;
                    wb.Wheel.T.localScale = wb.Wheel.RestScale * WheelVisualScale;
                    if (wb.Ring == null) continue;
                    foreach (Bone rb in wb.Ring)
                    {
                        rb.RestPos = wb.Wheel.RestPos + (rb.RestPos - wb.Wheel.RestPos) * WheelVisualScale;
                        if (!rb.T.IsChildOf(wb.Wheel.T)) rb.RestScale *= WheelVisualScale;      // not carried by the wheel bone's own scale
                        rb.T.localScale = rb.RestScale;
                        rb.T.position = transform.TransformPoint(rb.RestPos);
                    }
                }

            if (missing > 0) Debug.LogWarning($"{name}: {missing} wheel bone(s) not found under {Model.name}; check the model's bone names.", this);
            if (SharpWheels) KeepWheelsSharp();
            _ready = true;
        }

        [Tooltip("Leave the wheels and tyres out of per-object motion blur: their spin would smear them into a disc. The world and the camera's own movement still blur.")]
        public bool SharpWheels = true;

        /// <summary>
        /// Rims and hubs ride the wheel bones; the tyres are skinned to their rings of bones. Both are told to write no
        /// motion of their own, so camera motion blur leaves them as they are (everything else keeps its motion vectors).
        /// </summary>
        private void KeepWheelsSharp()
        {
            var wheelBones = new HashSet<Transform>();
            foreach (WheelBones wb in _wheels)
            {
                if (wb == null || wb.Wheel == null) continue;
                wheelBones.Add(wb.Wheel.T);
                if (wb.Ring != null) foreach (Bone rb in wb.Ring) wheelBones.Add(rb.T);
                foreach (Renderer r in wb.Wheel.T.GetComponentsInChildren<Renderer>(true))
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            foreach (SkinnedMeshRenderer s in Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool onWheel = s.rootBone != null && wheelBones.Contains(s.rootBone);
                if (!onWheel)
                    foreach (Transform b in s.bones)
                        if (b != null && wheelBones.Contains(b)) { onWheel = true; break; }
                if (!onWheel) continue;
                s.skinnedMotionVectors = false;
                s.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
        }

        private void LateUpdate()
        {
            if (!_ready) return;
            VehicleSim sim = Vehicle.Sim;
            WheelRuntime[] wr = Vehicle.Wheels;
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);

            // Where each hub is relative to where the model has it at rest (vehicle up axis, metres).
            for (int i = 0; i < _wheels.Length; i++)
            {
                WheelBones wb = _wheels[i];
                if (wb.Wheel == null) continue;
                WheelSim ws = sim.Wheels[i];
                float x = Mathf.Lerp(wr[i].PrevCompression, ws.Compression, alpha);
                float hubY = wr[i].LocalStrutTop.y - (ws.Suspension.Travel - x);
                _dz[i] = hubY - wb.Wheel.RestPos.y;
            }

            // Swinging half-axles: each wheel turns about its own pivot beside the backbone tube, so it rises on an
            // arc and leans as it goes. (+angle about the forward axis lifts the right-hand side.)
            for (int i = 0; i < _wheels.Length; i++)
            {
                WheelBones wb = _wheels[i];
                if (wb.Wheel == null || wb.HalfAxle == null) continue;
                float arm = Mathf.Max(0.3f, Mathf.Abs(wb.Wheel.RestPos.x - wb.HalfAxle.RestPos.x));
                float angle = Mathf.Asin(Mathf.Clamp(_dz[i] / arm, -0.9f, 0.9f)) * Mathf.Rad2Deg * (wb.Wheel.RestPos.x > 0f ? 1f : -1f);
                wb.Swing = Pose.About(wb.HalfAxle.RestPos, Quaternion.AngleAxis(angle, Vector3.forward));
                Apply(wb.HalfAxle, wb.Swing);
            }

            // Solid axles: heave by the mean of the two wheels, roll by their difference.
            for (int a = 0; a < _axles.Length; a++)
            {
                int l = a * 2, r = l + 1;
                if (r >= _wheels.Length || _wheels[l].Wheel == null || _wheels[r].Wheel == null) { _axlePose[a] = Pose.Identity; continue; }
                float track = Mathf.Abs(_wheels[r].Wheel.RestPos.x - _wheels[l].Wheel.RestPos.x);
                float roll = Mathf.Atan2(_dz[l] - _dz[r], Mathf.Max(0.5f, track)) * Mathf.Rad2Deg;
                Vector3 pivot = _axles[a] != null ? _axles[a].RestPos : 0.5f * (_wheels[l].Wheel.RestPos + _wheels[r].Wheel.RestPos);
                // +angle about +Z lifts the right side, so the left-high case is negative.
                _axlePose[a] = Pose.Translate(Vector3.up * (0.5f * (_dz[l] + _dz[r]))) * Pose.About(pivot, Quaternion.AngleAxis(-roll, Vector3.forward));
                Apply(_axles[a], _axlePose[a]);
            }

            // Bogie balancers follow the two rear axles on their side.
            if (_axles.Length >= 3 && _wheels.Length >= 6)
            {
                float span = Mathf.Abs(_wheels[2].Wheel != null && _wheels[4].Wheel != null ? _wheels[2].Wheel.RestPos.z - _wheels[4].Wheel.RestPos.z : 1.32f);
                PoseBalancer(_bogieL, _dz[2], _dz[4], span);
                PoseBalancer(_bogieR, _dz[3], _dz[5], span);
            }

            // Prop shafts aim at their axle.
            for (int s = 0; s < _shafts.Length; s++)
            {
                Bone sh = _shafts[s];
                Bone ax = _axles[_shaftAxle[s]];
                Pose ap = _axlePose[_shaftAxle[s]];
                Vector3 rest = ax.RestPos - sh.RestPos;
                Vector3 now = ap.Rot * ax.RestPos + ap.Pos - sh.RestPos;
                Apply(sh, Pose.About(sh.RestPos, Quaternion.FromToRotation(rest, now)));
            }

            // Knuckles, wheels, tyres.
            for (int i = 0; i < _wheels.Length; i++)
            {
                WheelBones wb = _wheels[i];
                if (wb.Wheel == null) continue;
                WheelSim ws = sim.Wheels[i];
                Pose parent = wb.HalfAxle != null ? wb.Swing : _axlePose[i / 2];
                if (wb.Knuckle != null)
                {
                    float steer = Mathf.LerpAngle(wr[i].PrevSteerAngle, wr[i].SteerAngle, alpha);
                    parent = parent * Pose.About(wb.Knuckle.RestPos, Quaternion.AngleAxis(steer, Vector3.up));
                    Apply(wb.Knuckle, parent);
                }
                float spin = ws.SpinAngle;
                Pose wheel = parent * Pose.About(wb.Wheel.RestPos, Quaternion.AngleAxis(spin * Mathf.Rad2Deg, Vector3.right));
                Apply(wb.Wheel, wheel);
                if (wb.Ring != null) PoseTyre(i, wb, ws, wheel, spin);
            }
        }

        private void PoseBalancer(Bone b, float dzFront, float dzRear, float span)
        {
            if (b == null) return;
            // Front axle of the pair higher → the beam's front end goes up: pitch nose-up is negative about +X.
            float pitch = Mathf.Atan2(dzFront - dzRear, Mathf.Max(0.3f, span)) * Mathf.Rad2Deg;
            Apply(b, Pose.About(b.RestPos, Quaternion.AngleAxis(-pitch, Vector3.right)));
        }

        private void PoseTyre(int i, WheelBones wb, WheelSim ws, in Pose wheel, float spin)
        {
            WheelContactSampler sampler = Vehicle.Sampler;
            int off = sampler.SampleOffset(i);
            for (int k = 0; k < wb.Casts.Length; k++)
                wb.Casts[k] = sampler.SampleHit[off + k] ? sampler.SampleDepth[off + k] : -1f;
            wb.Solver.SetFromFan(wb.Casts, wb.Rays, wb.HalfArc);
            // Tyre lateral force is + towards the contact frame's lateral axis (the wheel's +axle = right); the solver wants + = left.
            // The carcass wants the real air pressure, not the spring rate: a tyre at a fifth of its pressure still has
            // 40 % of its stiffness, but it balloons like a tyre at a fifth of its pressure.
            float pressure = !UseSimPressure ? 1f : _ctis != null && _ctis.System != null ? _ctis.System.Ratio(i) : ws.StiffnessScale;
            wb.Solver.Solve(wb.ColumnOffsets, -ws.AvgLatForce, ws.AvgLongForce, pressure);
            TireDeflection[i] = wb.Solver.MaxDeflection;

            int n = wb.Ring.Length;
            Vector3 left = Vector3.left;
            for (int k = 0; k < n; k++)
            {
                CarcassSector s = wb.Solver.SampleBone(k, spin);
                float a = 2f * Mathf.PI * k / n;
                float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
                Vector3 radial = Vector3.forward * sin - Vector3.up * cos;       // outwards, in the wheel's rest frame
                Vector3 tangent = Vector3.forward * cos + Vector3.up * sin;
                Bone rb = wb.Ring[k];
                Pose local = Pose.Translate(-radial * s.Radial + left * s.Lat + tangent * s.Wind);
                if (Mathf.Abs(s.Roll) > 1e-4f)
                {
                    // +roll lifts the left edge of the tread: turn `left` towards −radial.
                    Vector3 axis = Vector3.Cross(left, -radial);
                    local = local * Pose.About(rb.RestPos, Quaternion.AngleAxis(s.Roll * Mathf.Rad2Deg, axis));
                }
                Apply(rb, wheel * local);
                rb.T.localScale = rb.RestScale + wb.RingScaleAxis[k] * (s.Bulge - 1f);
            }
        }
    }
}
