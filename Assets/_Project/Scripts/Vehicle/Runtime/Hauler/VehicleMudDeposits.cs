using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Mud with volume that stays where it lands. Every lump is a small solid dome fixed to the part it hit, in that
    /// part's own space: on a tyre it is carried by the tyre's ring bone, so it goes round with the wheel, bulges with
    /// the carcass and is pressed flat in the contact patch; on the chassis it belongs to the axle, knuckle, mud flap,
    /// cab or frame piece it struck and moves with that piece.
    ///
    /// Life of a lump: the tread and the sunk part of the sidewall pick mud up while the wheel works in soft ground
    /// and the lump thickens; wheel speed tears thick wet lumps off (thin and dried ones hold on longer) and each one
    /// torn off flies as a clod, part of it landing on a chassis point that faces that wheel; on firm ground the patch
    /// squeezes the tread clean again; wet lumps on the chassis creep downhill and drip when they get too heavy; all
    /// of it dries, turning paler and stiffer.
    ///
    /// Where mud can land on the chassis is found once at start by sampling the model's own triangles around each
    /// wheel (the meshes must be imported readable). Whether a wall stands between the wheel and that point is not
    /// tested: a point only has to be near a wheel and face it.
    /// </summary>
    [DefaultExecutionOrder(64)]
    public sealed class VehicleMudDeposits : MonoBehaviour
    {
        public VehicleController Vehicle;
        public VehicleMud Mud;
        public Transform Model;
        public string[] WheelNames = { "FL", "FR", "ML", "MR", "RL", "RR" };

        [Header("Tyres")]
        [Tooltip("Lumps round the tread, per row (three rows across).")]
        public int TreadAround = 30;
        public int SidewallAround = 16;
        [Tooltip("Thickness gained per second by a tread lump held in deep wet mud (m/s).")]
        public float PickupRate = 0.07f;
        [Tooltip("Thickest a lump gets on a tyre (m).")]
        public float MaxOnTyre = 0.045f;
        [Tooltip("Tread acceleration (m/s^2) at which a 12 mm wet lump starts to tear off.")]
        public float Adhesion = 55f;

        [Header("Chassis")]
        [Tooltip("Landing points per square metre of surface near a wheel.")]
        public float SiteDensity = 60f;
        public int MaxChassisSites = 1600;
        [Tooltip("Share of a thrown lump that lands on the vehicle instead of the ground.")]
        [Range(0f, 1f)] public float CaughtShare = 0.5f;
        public float MaxOnChassis = 0.06f;
        [Tooltip("How fast a thick wet lump creeps downhill on a panel (m/s).")]
        public float CreepSpeed = 0.012f;

        [Header("Look")]
        [Tooltip("Seconds for a lump to dry.")]
        public float DryTime = 240f;
        public Color WetColor = new Color(0.085f, 0.060f, 0.040f);
        public Color DryColor = new Color(0.30f, 0.245f, 0.185f);
        public int MaxClodsPerFrame = 24;

        private struct Site
        {
            public Transform Parent;
            public Vector3 Local, Normal, Creep;      // parent space
            public float Amount, Wet, Size, Spin;
            public bool Tread;
        }

        private Site[] _sites = Array.Empty<Site>();
        private int[] _tyreStart = Array.Empty<int>(), _tyreCount = Array.Empty<int>();
        private int[][] _targets = Array.Empty<int[]>();
        private int _chassisStart;
        private Mesh[] _lump;
        private Material _wet, _dry;
        private readonly Matrix4x4[][] _batch = new Matrix4x4[4][];
        private readonly int[] _batchCount = new int[4];
        private System.Random _rng;
        private int _clods;

        /// <summary>True once landing points exist; <see cref="VehicleMud"/> then leaves the clods and the chassis mud to this component.</summary>
        public bool Active { get; private set; }
        public int LiveLumps { get; private set; }

        private void Start()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            if (Mud == null) Mud = GetComponent<VehicleMud>();
            if (Vehicle == null || Vehicle.Sim == null || Model == null || Mud == null) { enabled = false; return; }
            _rng = new System.Random(GetInstanceID());
            int n = Mathf.Min(WheelNames.Length, Vehicle.Sim.Wheels.Length);
            var all = Model.GetComponentsInChildren<Transform>(true);
            var byName = new Dictionary<string, Transform>(all.Length);
            foreach (Transform t in all) if (!byName.ContainsKey(t.name)) byName.Add(t.name, t);

            var sites = new List<Site>(4096);
            _tyreStart = new int[n];
            _tyreCount = new int[n];
            var hubs = new Vector3[n];
            var radii = new float[n];
            Vector3 fwd = transform.forward, up = transform.up, right = transform.right;
            var ring = new List<Transform>(40);
            for (int i = 0; i < n; i++)
            {
                _tyreStart[i] = sites.Count;
                TireParams tp = Vehicle.Sim.Wheels[i].Tire;
                radii[i] = tp.Radius;
                if (!byName.TryGetValue("wheel_" + WheelNames[i], out Transform wheel)) { hubs[i] = transform.position; continue; }
                hubs[i] = wheel.position;
                ring.Clear();
                string prefix = "ts_" + WheelNames[i] + "_";
                foreach (Transform t in all) if (t.name.StartsWith(prefix, StringComparison.Ordinal)) ring.Add(t);
                float half = tp.Width * 0.5f;
                for (int row = -1; row <= 1; row++)
                    for (int k = 0; k < TreadAround; k++)
                    {
                        float a = (k + 0.5f * (row & 1) + Jitter(0.2f)) * Mathf.PI * 2f / TreadAround;
                        Vector3 radial = fwd * Mathf.Sin(a) - up * Mathf.Cos(a);
                        Vector3 p = hubs[i] + radial * (tp.Radius * 0.985f) + right * (row * half * 0.66f + Jitter(half * 0.12f));
                        sites.Add(MakeSite(Nearest(ring, p, wheel), p, radial, Mathf.Max(0.035f, tp.Width * 0.19f) * (1f + Jitter(0.25f)), true));
                    }
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 0; k < SidewallAround; k++)
                    {
                        float a = (k + Jitter(0.3f)) * Mathf.PI * 2f / SidewallAround;
                        Vector3 radial = fwd * Mathf.Sin(a) - up * Mathf.Cos(a);
                        float r = Mathf.Lerp(tp.RimRadius > 0.05f ? tp.RimRadius * 1.15f : tp.Radius * 0.6f, tp.Radius * 0.93f, 0.35f + 0.6f * (float)_rng.NextDouble());
                        Vector3 p = hubs[i] + radial * r + right * (side * half * 0.93f);
                        sites.Add(MakeSite(Nearest(ring, p, wheel), p, right * side, Mathf.Max(0.035f, tp.Width * 0.17f) * (1f + Jitter(0.25f)), false));
                    }
                _tyreCount[i] = sites.Count - _tyreStart[i];
            }

            _chassisStart = sites.Count;
            var perWheel = new List<int>[n];
            for (int i = 0; i < n; i++) perWheel[i] = new List<int>(256);
            SampleChassis(sites, hubs, radii, perWheel);
            _targets = new int[n][];
            for (int i = 0; i < n; i++) _targets[i] = perWheel[i].ToArray();
            _sites = sites.ToArray();

            // What the truck arrives with: old dried splashes.
            float seed = Mud.InitialBodyMud;
            for (int s = _chassisStart; s < _sites.Length; s++)
                if (_rng.NextDouble() < seed) { _sites[s].Amount = 0.004f + 0.014f * (float)_rng.NextDouble(); _sites[s].Wet = 0f; }

            _lump = new[] { BuildLump(11), BuildLump(47) };
            Shader sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) { enabled = false; return; }
            _wet = MakeMaterial(sh, "MudWet", WetColor, 0.62f);
            _dry = MakeMaterial(sh, "MudDry", DryColor, 0.10f);
            for (int b = 0; b < 4; b++) _batch[b] = new Matrix4x4[Mathf.Max(64, _sites.Length)];
            Active = true;
            Mud.Deposits = this;
        }

        private float Jitter(float range) => ((float)_rng.NextDouble() * 2f - 1f) * range;

        private static Transform Nearest(List<Transform> ring, Vector3 p, Transform fallback)
        {
            Transform best = fallback;
            float bestD = float.MaxValue;
            for (int i = 0; i < ring.Count; i++)
            {
                float d = (ring[i].position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = ring[i]; }
            }
            return best;
        }

        private Site MakeSite(Transform parent, Vector3 world, Vector3 worldNormal, float size, bool tread) => new Site
        {
            Parent = parent,
            Local = parent.InverseTransformPoint(world),
            Normal = parent.InverseTransformDirection(worldNormal).normalized,
            Size = size,
            Spin = (float)_rng.NextDouble() * 360f,
            Tread = tread,
        };

        private static Material MakeMaterial(Shader sh, string name, Color c, float smoothness)
        {
            var m = new Material(sh) { name = name, enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        /// <summary>A lumpy dome, unit radius and height, its rim a little under the surface it sits on.</summary>
        private static Mesh BuildLump(int seed)
        {
            const int rings = 4, segs = 10;
            var rng = new System.Random(seed);
            var v = new List<Vector3> { new Vector3(0f, 1f, 0f) };
            for (int j = 1; j <= rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI * 0.5f;
                for (int k = 0; k < segs; k++)
                {
                    float th = (k + 0.5f * (j & 1)) / segs * Mathf.PI * 2f;
                    float r = Mathf.Sin(phi) * (0.82f + 0.36f * (float)rng.NextDouble());
                    float y = j == rings ? -0.18f : Mathf.Cos(phi) * (0.8f + 0.4f * (float)rng.NextDouble());
                    v.Add(new Vector3(Mathf.Cos(th) * r, y, Mathf.Sin(th) * r));
                }
            }
            var t = new List<int>();
            for (int k = 0; k < segs; k++) { t.Add(0); t.Add(1 + (k + 1) % segs); t.Add(1 + k); }
            for (int j = 0; j < rings - 1; j++)
                for (int k = 0; k < segs; k++)
                {
                    int a = 1 + j * segs + k, b = 1 + j * segs + (k + 1) % segs, c = a + segs, d = b + segs;
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(b); t.Add(d); t.Add(c);
                }
            var m = new Mesh { name = "MudLump" };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void SampleChassis(List<Site> sites, Vector3[] hubs, float[] radii, List<int>[] perWheel)
        {
            int n = hubs.Length;
            var found = new List<(Transform part, Vector3 world, Vector3 normal, int wheel)>(8192);
            var verts = new List<Vector3>(4096);
            var tris = new List<int>(8192);
            float area = 0f;
            int unreadable = 0;
            foreach (MeshFilter mf in Model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                string nm = mf.name;
                if (mesh == null || nm.StartsWith("lens_", StringComparison.Ordinal) || nm.StartsWith("bulb_", StringComparison.Ordinal) || nm.StartsWith("mud_", StringComparison.Ordinal)
                    || nm.StartsWith("needle_", StringComparison.Ordinal) || nm.Contains("glass") || nm.Contains("instrument") || nm.StartsWith("reflector_", StringComparison.Ordinal)) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                var rend = mf.GetComponent<Renderer>();
                if (rend == null) continue;
                Bounds wb = rend.bounds;
                bool near = false;
                for (int i = 0; i < n && !near; i++) near = wb.SqrDistance(hubs[i]) < Sq(radii[i] * 1.7f + 0.75f);
                if (!near) continue;
                mesh.GetVertices(verts);
                Transform tf = mf.transform;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    mesh.GetTriangles(tris, sub);
                    for (int k = 0; k + 2 < tris.Count; k += 3)
                    {
                        Vector3 a = tf.TransformPoint(verts[tris[k]]), b = tf.TransformPoint(verts[tris[k + 1]]), c = tf.TransformPoint(verts[tris[k + 2]]);
                        Vector3 cross = Vector3.Cross(b - a, c - a);
                        float ar = cross.magnitude * 0.5f;
                        if (ar < 1e-7f) continue;
                        Vector3 centre = (a + b + c) / 3f, nrm = cross / (2f * ar);
                        int wheel = -1;
                        float best = float.MaxValue;
                        for (int i = 0; i < n; i++)
                        {
                            Vector3 d = hubs[i] - centre;
                            float reach = radii[i] * 1.7f + 0.75f, d2 = d.sqrMagnitude;
                            if (d2 > reach * reach || d2 >= best) continue;
                            if (centre.y > hubs[i].y + radii[i] * 1.6f + 0.35f) continue;            // mud does not climb onto the bonnet
                            if (Vector3.Dot(nrm, d) < 0.12f * Mathf.Sqrt(d2)) continue;              // the surface has to face the wheel
                            best = d2; wheel = i;
                        }
                        if (wheel < 0) continue;
                        float want = ar * SiteDensity;
                        int count = (int)want + (_rng.NextDouble() < want - (int)want ? 1 : 0);
                        area += ar;
                        for (int q = 0; q < count; q++)
                        {
                            float u = (float)_rng.NextDouble(), w = (float)_rng.NextDouble();
                            if (u + w > 1f) { u = 1f - u; w = 1f - w; }
                            found.Add((tf, a + (b - a) * u + (c - a) * w, nrm, wheel));
                        }
                    }
                }
            }
            if (unreadable > 0 && found.Count == 0)
                Debug.LogWarning("[breaker²] Mud cannot stick to the chassis: the model's meshes are not readable (enable Read/Write on the FBX import, or rebuild the test scene).");
            // Too many: keep an even random share.
            float keep = found.Count > MaxChassisSites ? MaxChassisSites / (float)found.Count : 1f;
            foreach (var f in found)
            {
                if (keep < 1f && _rng.NextDouble() > keep) continue;
                perWheel[f.wheel].Add(sites.Count);
                sites.Add(MakeSite(f.part, f.world, f.normal, 0.045f + 0.06f * (float)_rng.NextDouble(), false));
            }
        }

        private static float Sq(float v) => v * v;

        /// <summary>Wash mud off (rain, a ford, a hose): 1 removes everything.</summary>
        public void Wash(float share)
        {
            float k = 1f - Mathf.Clamp01(share);
            for (int s = 0; s < _sites.Length; s++) _sites[s].Amount *= k;
        }

        private void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            VehicleSim sim = Vehicle.Sim;
            WheelRuntime[] wr = Vehicle.Wheels;
            Vector3 up = transform.up, right = transform.right;
            Vector3 gravity = Physics.gravity.normalized;
            float dry = dt / Mathf.Max(1f, DryTime);
            for (int b = 0; b < 4; b++) _batchCount[b] = 0;
            _clods = 0;
            int live = 0;

            for (int i = 0; i < _tyreStart.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                float radius = ws.CurrentRadius, omega = ws.AngularVelocity;
                float surfaceMud = ws.Grounded && wr[i].Surface != null ? wr[i].Surface.Mud : 0f;
                float churn = 0.35f + Mathf.Min(1.5f, Mathf.Abs(ws.SlipRatio)) + Mathf.Min(0.6f, Mathf.Abs(omega) * radius * 0.1f);
                float accel = omega * omega * radius;
                Vector3 hub = wr[i].HubWorld;
                Vector3 hubVel = Vehicle.Body.GetPointVelocity(hub);
                int end = _tyreStart[i] + _tyreCount[i];
                for (int s = _tyreStart[i]; s < end; s++)
                {
                    ref Site st = ref _sites[s];
                    Vector3 p = st.Parent.TransformPoint(st.Local);
                    Vector3 r = p - hub;
                    float low = -Vector3.Dot(r, up) / Mathf.Max(0.05f, radius);          // 1 = straight under the hub
                    bool pressed = false;
                    if (ws.Grounded)
                    {
                        if (st.Tread && low > 0.86f)
                        {
                            pressed = true;
                            if (surfaceMud > 0.05f) { st.Amount = Mathf.Min(MaxOnTyre, st.Amount + PickupRate * surfaceMud * churn * dt); st.Wet = 1f; }
                            else st.Amount = Mathf.Lerp(st.Amount, Mathf.Min(st.Amount, 0.0025f), 1f - Mathf.Exp(-dt * 25f));    // squeezed out on firm ground
                        }
                        else if (!st.Tread && surfaceMud > 0.25f && low > 1f - 0.55f * surfaceMud)                                  // the sidewall, as deep as the wheel has sunk
                        {
                            st.Amount = Mathf.Min(MaxOnTyre * 0.7f, st.Amount + PickupRate * 0.5f * surfaceMud * churn * dt);
                            st.Wet = 1f;
                        }
                    }
                    if (st.Amount <= 0.0015f) { st.Amount = 0f; continue; }
                    st.Wet = Mathf.Max(0f, st.Wet - dry);
                    // Torn off by speed: a thick wet lump first, a thin dried film almost never.
                    float hold = Adhesion * Mathf.Lerp(3.5f, 1f, st.Wet) * (0.016f / (st.Amount + 0.004f)) * (st.Tread ? 1f : 1.6f);
                    if (!pressed && accel > hold && _rng.NextDouble() < (accel / hold - 1f) * 2.5f * dt)
                    {
                        float take = st.Amount * (0.45f + 0.55f * (float)_rng.NextDouble());
                        st.Amount -= take;
                        Vector3 vel = hubVel + Vector3.Cross(right, r) * omega;
                        Throw(i, p, vel, hubVel, take * (st.Size / 0.07f), st.Wet);
                    }
                    Draw(ref st, p, st.Parent.TransformDirection(st.Normal), pressed, s);
                    live++;
                }
            }

            for (int s = _chassisStart; s < _sites.Length; s++)
            {
                ref Site st = ref _sites[s];
                if (st.Amount <= 0.0015f) { st.Amount = 0f; continue; }
                st.Wet = Mathf.Max(0f, st.Wet - dry);
                Vector3 nrm = st.Parent.TransformDirection(st.Normal);
                if (st.Wet > 0.3f && st.Amount > 0.012f)
                {
                    Vector3 slide = gravity - nrm * Vector3.Dot(gravity, nrm);
                    st.Creep += st.Parent.InverseTransformDirection(slide) * (CreepSpeed * st.Wet * Mathf.Min(2f, st.Amount / 0.025f) * dt);
                    if (st.Creep.sqrMagnitude > 0.08f * 0.08f) st.Creep = st.Creep.normalized * 0.08f;
                }
                Vector3 p = st.Parent.TransformPoint(st.Local + st.Creep);
                if (st.Amount > MaxOnChassis)
                {
                    st.Amount -= 0.014f;                                                                   // too heavy to hang on: it drips
                    if (_clods++ < MaxClodsPerFrame) Mud.EmitClod(0, p, Vehicle.Body.GetPointVelocity(p), 0.05f);
                }
                Draw(ref st, p, nrm, false, s);
                live++;
            }
            LiveLumps = live;

            var bounds = new Bounds(transform.position, new Vector3(30f, 30f, 30f));
            for (int b = 0; b < 4; b++)
            {
                if (_batchCount[b] == 0) continue;
                var rp = new RenderParams(b < 2 ? _wet : _dry)
                {
                    worldBounds = bounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true, layer = gameObject.layer,
                };
                for (int from = 0; from < _batchCount[b]; from += 1023)
                    Graphics.RenderMeshInstanced(rp, _lump[b & 1], 0, _batch[b], Mathf.Min(1023, _batchCount[b] - from), from);
            }
        }

        private void Throw(int wheel, Vector3 p, Vector3 vel, Vector3 hubVel, float amount, float wet)
        {
            if (_clods++ < MaxClodsPerFrame) Mud.EmitClod(wheel, p, vel, Mathf.Clamp(0.02f + amount * 1.6f, 0.02f, 0.09f));
            int[] targets = _targets[wheel];
            if (targets.Length == 0 || _rng.NextDouble() > CaughtShare) return;
            // Where it lands: of a few random points round this wheel, the one most in line with the way it left.
            Vector3 dir = (vel - hubVel).normalized;
            int best = -1;
            float bestDot = 0.25f;
            for (int k = 0; k < 6; k++)
            {
                int s = targets[_rng.Next(targets.Length)];
                ref Site c = ref _sites[s];
                Vector3 to = c.Parent.TransformPoint(c.Local) - p;
                float d = Vector3.Dot(to.normalized, dir);
                if (d > bestDot) { bestDot = d; best = s; }
            }
            if (best < 0) return;
            ref Site hit = ref _sites[best];
            hit.Amount = Mathf.Min(MaxOnChassis + 0.01f, hit.Amount + amount * 0.8f);
            hit.Wet = Mathf.Max(hit.Wet, wet);
        }

        private void Draw(ref Site st, Vector3 p, Vector3 nrm, bool pressed, int index)
        {
            float height = st.Amount * 1.5f + 0.003f;
            float radius = st.Size * (0.65f + Mathf.Min(1.1f, st.Amount * 22f));
            if (pressed) { height *= 0.3f; radius *= 1.3f; }
            Vector3 side = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Quaternion rot = Quaternion.LookRotation(Quaternion.AngleAxis(st.Spin, nrm) * side, nrm);
            int b = (st.Wet > 0.45f ? 0 : 2) + (index & 1);
            _batch[b][_batchCount[b]++] = Matrix4x4.TRS(p, rot, new Vector3(radius, height, radius * (0.8f + 0.4f * ((index * 7 % 10) / 10f))));
        }

        private void OnDestroy()
        {
            if (_wet != null) Destroy(_wet);
            if (_dry != null) Destroy(_dry);
            if (_lump != null) foreach (Mesh m in _lump) if (m != null) Destroy(m);
        }
    }
}
