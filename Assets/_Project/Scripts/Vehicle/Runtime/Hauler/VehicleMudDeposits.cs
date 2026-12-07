using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Mud with volume that stays where it lands. In a <see cref="MudField"/> whatever is under the mud's surface is
    /// coated (tread, sidewall, and any part of the chassis dragged through it); elsewhere the tread picks it up
    /// from the contact patch. A wheel turning in mud also sprays the chassis round it continuously. Mud is kept on
    /// landing points fixed to the part they are on, in that part's own space: on a tyre a point is carried by the
    /// tyre's ring bone, so it goes round with the wheel, and the tyre's coat bulges with the carcass and is pressed flat
    /// in the contact patch; on the body a point belongs to the axle, knuckle, mud flap, panel or frame piece it is on.
    /// The body's mud is drawn as a skin on each part (VehicleMudSkin.cs): the part's own surface pushed out by the mud
    /// on it, so it follows the panel and wraps its edges.
    ///
    /// Life of the mud: the tread and the sunk part of the sidewall pick mud up while the wheel works in soft ground
    /// and it thickens; wheel speed tears thick wet lumps off (thin and dried ones hold on longer) and each one torn off
    /// flies as a clod, part of it landing on a body point that wheel can throw to; on firm ground the patch squeezes
    /// the tread clean again; too much on a body point drips off; all of it dries, turning paler and stiffer.
    ///
    /// Where mud can be on the body is found once at start from the model's own triangles round each wheel (the meshes
    /// must be imported readable): a face the wheel can throw to (it faces the wheel and a clear line runs from the
    /// tread to it), or a face open to the outside (wading mud). Nothing inside the cab, under the bonnet, or on the
    /// back of a panel. Spec: design/quick-specs/mud-skin-2026-12-07.md.
    /// </summary>
    [DefaultExecutionOrder(64)]
    public sealed partial class VehicleMudDeposits : MonoBehaviour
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
        public float Adhesion = 140f;
        [Tooltip("What firm ground leaves packed in the tread once it has squeezed the rest out (m).")]
        public float PackedOnTread = 0.007f;

        [Header("Chassis")]
        [Tooltip("Landing points per square metre of surface near a wheel.")]
        public float SiteDensity = 60f;
        public int MaxChassisSites = 1600;
        [Tooltip("Share of a thrown lump that lands on the vehicle instead of the ground.")]
        [Range(0f, 1f)] public float CaughtShare = 0.5f;
        public float MaxOnChassis = 0.06f;
        [Tooltip("Splashes per second a wheel churning deep mud at speed lands on the chassis around it.")]
        public float SprayRate = 9f;

        [Header("Look")]
        [Tooltip("Seconds for a lump to dry.")]
        public float DryTime = 240f;
        public Color WetColor = new Color(0.085f, 0.060f, 0.040f);
        public Color DryColor = new Color(0.19f, 0.155f, 0.115f);
        [Tooltip("Mud materials with the proper maps (made by the scene builder). None = plain colours.")]
        public Material WetMaterial, DryMaterial;
        public int MaxClodsPerFrame = 24;

        private struct Site
        {
            public Transform Parent;
            public Vector3 Local, Normal;             // parent space
            public float Amount, Wet, Size, Spin;
            public bool Tread;
            public int Skin;                          // the body part's mud skin it feeds, or −1 (a tyre)
            public float DrawnAmount, DrawnWet;       // what the skin last showed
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
        private int _clods, _frame;
        private float[] _roost = Array.Empty<float>();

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
            _roost = new float[n];
            var hubs = new Vector3[n];
            var radii = new float[n];
            var widths = new float[n];
            var wheels = new Transform[n];
            Vector3 fwd = transform.forward, up = transform.up, right = transform.right;
            var ring = new List<Transform>(40);
            for (int i = 0; i < n; i++)
            {
                _tyreStart[i] = sites.Count;
                TireParams tp = Vehicle.Sim.Wheels[i].Tire;
                radii[i] = tp.Radius;
                widths[i] = tp.Width;
                if (!byName.TryGetValue("wheel_" + WheelNames[i], out Transform wheel)) { hubs[i] = transform.position; continue; }
                hubs[i] = wheel.position;
                wheels[i] = wheel;
                ring.Clear();
                string prefix = "ts_" + WheelNames[i] + "_";
                foreach (Transform t in all) if (t.name.StartsWith(prefix, StringComparison.Ordinal)) ring.Add(t);
                float half = tp.Width * 0.5f;
                for (int row = -1; row <= 1; row++)
                    for (int k = 0; k < TreadAround; k++)
                    {
                        float a = (k + 0.5f * (row & 1) + Jitter(0.2f)) * Mathf.PI * 2f / TreadAround;
                        Vector3 radial = fwd * Mathf.Sin(a) - up * Mathf.Cos(a);
                        Vector3 p = hubs[i] + radial * tp.Radius + right * (row * half * 0.66f + Jitter(half * 0.12f));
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
                BuildShell(i, wheel, hubs[i], tp, fwd, up, right);
            }

            _chassisStart = sites.Count;
            var perWheel = new List<int>[n];
            for (int i = 0; i < n; i++) perWheel[i] = new List<int>(256);
            SampleChassis(sites, hubs, radii, widths, wheels, perWheel, out List<MeshFilter> parts, out List<int>[] eligible, out float[] partArea);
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
            _wet = WetMaterial != null ? new Material(WetMaterial) { enableInstancing = true } : MakeMaterial(sh, "MudWet", WetColor, 0.62f);
            _dry = DryMaterial != null ? new Material(DryMaterial) { enableInstancing = true } : MakeMaterial(sh, "MudDry", DryColor, 0.10f);
            for (int b = 0; b < 4; b++) _batch[b] = new Matrix4x4[Mathf.Max(64, _sites.Length)];
            BuildSkins(parts, eligible, partArea);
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
            Skin = -1,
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

        /// <summary>A splat: a low, uneven pat of mud, its rim a little under the surface it sits on. Unit radius and height.</summary>
        private static Mesh BuildLump(int seed)
        {
            const int rings = 4, segs = 10;
            var rng = new System.Random(seed);
            float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f;
            var v = new List<Vector3> { new Vector3(0f, 1f, 0f) };
            for (int j = 1; j <= rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI * 0.5f;
                for (int k = 0; k < segs; k++)
                {
                    float th = (k + 0.5f * (j & 1)) / segs * Mathf.PI * 2f;
                    // Not a perfect disc: the outline wanders a little towards the rim.
                    float finger = 1f + (0.16f * Mathf.Sin(3f * th + p1) + 0.10f * Mathf.Sin(5f * th + p2)) * (j / (float)rings);
                    float r = Mathf.Sin(phi) * finger * (0.9f + 0.2f * (float)rng.NextDouble());
                    float y = j == rings ? -0.18f : Mathf.Pow(Mathf.Cos(phi), 1.6f) * (0.75f + 0.5f * (float)rng.NextDouble());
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
            var uv = new List<Vector2>(v.Count);
            foreach (Vector3 p in v) uv.Add(new Vector2(p.x * 0.5f + 0.5f, p.z * 0.5f + 0.5f));
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// The cab's inside: dash, seats, trims, controls. A wheel never reaches them, but the sampling does not test for
        /// a wall in between, and in a small car the dash sits within reach of the front wheels.
        /// </summary>
        internal static bool InCab(string nm) =>
            nm.StartsWith("dashboard", StringComparison.Ordinal) || nm.StartsWith("seat", StringComparison.Ordinal) || nm.StartsWith("int_", StringComparison.Ordinal)
            || nm == "console" || nm == "cabin_trim" || nm == "cab_interior" || nm == "floor_mats" || nm.EndsWith("_card", StringComparison.Ordinal)
            || nm.StartsWith("steering_", StringComparison.Ordinal) || nm.StartsWith("pedal_", StringComparison.Ordinal) || nm.StartsWith("tell_", StringComparison.Ordinal)
            || nm.StartsWith("dial_", StringComparison.Ordinal) || nm.Contains("headliner");

        /// <summary>
        /// Where mud can be on the body, from the model's triangles near a wheel: a face that wheel can throw to (it
        /// faces the wheel and a clear line runs from the tread to it) or one open to the outside (wading mud). The
        /// underside below the hubs is left out (nobody sees it). Landing points are spread over those faces; only the
        /// thrown-to ones catch a wheel's spray. Each part's faces are kept for its mud skin.
        /// </summary>
        private void SampleChassis(List<Site> sites, Vector3[] hubs, float[] radii, float[] widths, Transform[] wheels, List<int>[] perWheel,
                                   out List<MeshFilter> parts, out List<int>[] eligible, out float[] partArea)
        {
            int n = hubs.Length;
            Vector3 up = transform.up, axle = transform.right;
            float floor = float.MaxValue;
            for (int i = 0; i < n; i++) floor = Mathf.Min(floor, Vector3.Dot(hubs[i], up));
            parts = new List<MeshFilter>();
            var blockers = new List<MeshFilter>();
            int unreadable = 0;
            foreach (MeshFilter mf in Model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                string nm = mf.name;
                if (mesh == null) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                bool onWheel = nm.StartsWith("rim_", StringComparison.Ordinal) || nm.StartsWith("tire_", StringComparison.Ordinal) || nm.StartsWith("tyre_", StringComparison.Ordinal);
                foreach (Transform w in wheels) if (w != null && mf.transform.IsChildOf(w)) onWheel = true;
                // What stands in the way of mud: the whole vehicle but the wheels it comes off and the hidden clumps.
                if (!onWheel && !nm.StartsWith("mud", StringComparison.Ordinal)) blockers.Add(mf);
                if (nm.StartsWith("lens_", StringComparison.Ordinal) || nm.StartsWith("bulb_", StringComparison.Ordinal) || nm.StartsWith("mud", StringComparison.Ordinal)
                    || nm.StartsWith("needle_", StringComparison.Ordinal) || nm.Contains("glass") || nm.Contains("instrument") || nm.StartsWith("reflector_", StringComparison.Ordinal) || InCab(nm)) continue;
                var rend = mf.GetComponent<Renderer>();
                if (rend == null) continue;
                Bounds wb = rend.bounds;
                bool near = false;
                for (int i = 0; i < n && !near; i++) near = wb.SqrDistance(hubs[i]) < Sq(radii[i] * 1.7f + 0.75f);
                if (near) parts.Add(mf);
            }

            var found = new List<(int part, Vector3 world, Vector3 normal, int wheel)>(8192);
            eligible = new List<int>[parts.Count];
            partArea = new float[parts.Count];
            var verts = new List<Vector3>(4096);
            var tris = new List<int>(8192);
            using (var sight = new MudSight("MudSight_" + GetInstanceID(), blockers))
            {
                for (int p = 0; p < parts.Count; p++)
                {
                    MeshFilter mf = parts[p];
                    Mesh mesh = mf.sharedMesh;
                    mesh.GetVertices(verts);
                    Transform tf = mf.transform;
                    var keep = new List<int>();
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                        mesh.GetTriangles(tris, sub);
                        for (int k = 0; k + 2 < tris.Count; k += 3)
                        {
                            Vector3 a = tf.TransformPoint(verts[tris[k]]), b = tf.TransformPoint(verts[tris[k + 1]]), c = tf.TransformPoint(verts[tris[k + 2]]);
                            Vector3 cross = Vector3.Cross(b - a, c - a);
                            float ar = cross.magnitude * 0.5f;
                            if (ar < 1e-7f) continue;
                            Vector3 centre = (a + b + c) / 3f, nrm = cross / (2f * ar);
                            if (Vector3.Dot(nrm, up) < -0.6f && Vector3.Dot(centre, up) < floor + 0.05f) continue;     // the underside
                            int any = -1, facing = -1;
                            float bestAny = float.MaxValue, bestFacing = float.MaxValue;
                            for (int i = 0; i < n; i++)
                            {
                                Vector3 d = hubs[i] - centre;
                                float reach = radii[i] * 1.7f + 0.75f, d2 = d.sqrMagnitude;
                                if (d2 > reach * reach) continue;
                                if (centre.y > hubs[i].y + radii[i] * 1.6f + 0.35f) continue;            // mud does not climb onto the roof
                                if (d2 < bestAny) { bestAny = d2; any = i; }
                                if (d2 < bestFacing && Vector3.Dot(nrm, d) >= 0.12f * Mathf.Sqrt(d2)) { bestFacing = d2; facing = i; }
                            }
                            if (any < 0) continue;
                            bool thrown = facing >= 0 && Thrown(sight, centre, nrm, hubs[facing], radii[facing], widths[facing], axle);
                            if (!thrown && !sight.Open(centre, nrm, OpenReach)) continue;
                            keep.Add(tris[k]); keep.Add(tris[k + 1]); keep.Add(tris[k + 2]);
                            partArea[p] += ar;
                            float want = ar * SiteDensity;
                            int count = (int)want + (_rng.NextDouble() < want - (int)want ? 1 : 0);
                            for (int q = 0; q < count; q++)
                            {
                                float u = (float)_rng.NextDouble(), w = (float)_rng.NextDouble();
                                if (u + w > 1f) { u = 1f - u; w = 1f - w; }
                                found.Add((p, a + (b - a) * u + (c - a) * w, nrm, thrown ? facing : -1));
                            }
                        }
                    }
                    eligible[p] = keep;
                }
            }
            if (unreadable > 0 && found.Count == 0)
                Debug.LogWarning("[breaker²] Mud cannot stick to the chassis: the model's meshes are not readable (enable Read/Write on the FBX import, or rebuild the test scene).");
            // Too many: keep an even random share.
            float share = found.Count > MaxChassisSites ? MaxChassisSites / (float)found.Count : 1f;
            foreach (var f in found)
            {
                if (share < 1f && _rng.NextDouble() > share) continue;
                if (f.wheel >= 0) perWheel[f.wheel].Add(sites.Count);
                Site site = MakeSite(parts[f.part].transform, f.world, f.normal, 0.045f + 0.06f * (float)_rng.NextDouble(), false);
                site.Skin = f.part;
                sites.Add(site);
            }
        }

        /// <summary>Can mud thrown off this tyre's tread reach <paramref name="point"/>: a clear line from any of three places across the tread facing it.</summary>
        private static bool Thrown(MudSight sight, Vector3 point, Vector3 normal, Vector3 hub, float radius, float width, Vector3 axle)
        {
            Vector3 v = point - hub;
            v -= axle * Vector3.Dot(v, axle);
            if (v.sqrMagnitude < 1e-8f) return false;
            Vector3 target = point + normal * 0.004f, rim = hub + v.normalized * (radius * 0.95f);
            for (int o = -1; o <= 1; o++)
                if (sight.Clear(rim + axle * (o * 0.4f * width), target)) return true;
            return false;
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
            float dry = dt / Mathf.Max(1f, DryTime);
            for (int b = 0; b < 4; b++) _batchCount[b] = 0;
            _clods = 0;
            int live = 0;
            bool fields = MudField.All.Count > 0;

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
                    if (fields && MudField.SurfaceAt(p, out float mudY))
                    {
                        // Soft mud with a real surface: whatever part of the tyre is under it comes up coated.
                        pressed = ws.Grounded && st.Tread && low > 0.86f;
                        if (p.y < mudY + 0.02f)
                        {
                            st.Amount = Mathf.Min(st.Tread ? MaxOnTyre : MaxOnTyre * 0.7f, st.Amount + PickupRate * (st.Tread ? 1f : 0.6f) * churn * dt);
                            st.Wet = 1f;
                        }
                    }
                    else if (ws.Grounded)
                    {
                        if (st.Tread && low > 0.86f)
                        {
                            pressed = true;
                            if (surfaceMud > 0.05f) { st.Amount = Mathf.Min(MaxOnTyre, st.Amount + PickupRate * surfaceMud * churn * dt); st.Wet = 1f; }
                            else st.Amount = Mathf.Lerp(st.Amount, Mathf.Min(st.Amount, PackedOnTread), 1f - Mathf.Exp(-dt * 6f));    // squeezed out on firm ground; the grooves stay packed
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
                    if (_shell == null || _shell[i] == null) Draw(ref st, p, st.Parent.TransformDirection(st.Normal), pressed, s);      // the shell draws the tyre's mud
                    live++;
                }

                // The roost: a wheel turning in mud sprays the chassis round it all the time, not only when a lump tears off.
                int[] targets = _targets[i];
                float rim = Mathf.Abs(omega) * radius;
                if (surfaceMud > 0.05f && rim > 0.4f && targets.Length > 0)
                {
                    _roost[i] += SprayRate * surfaceMud * Mathf.Clamp01(rim / 4f) * (1f + Mathf.Min(2f, Mathf.Abs(ws.SlipRatio))) * dt;
                    while (_roost[i] >= 1f)
                    {
                        _roost[i] -= 1f;
                        ref Site hit = ref _sites[targets[_rng.Next(targets.Length)]];
                        hit.Amount = Mathf.Min(MaxOnChassis, hit.Amount + 0.002f + 0.006f * (float)_rng.NextDouble());
                        hit.Wet = 1f;
                    }
                }
            }

            _frame++;
            for (int s = _chassisStart; s < _sites.Length; s++)
            {
                ref Site st = ref _sites[s];
                // Dragged through it: any part of the chassis under the mud's surface comes out plastered (a quarter of the points each frame).
                if (fields && ((s + _frame) & 3) == 0)
                {
                    Vector3 at = st.Parent.TransformPoint(st.Local);
                    if (MudField.SurfaceAt(at, out float mudY) && at.y < mudY)
                    {
                        st.Amount = Mathf.Min(MaxOnChassis, st.Amount + PickupRate * 2f * dt);
                        st.Wet = 1f;
                    }
                }
                if (st.Amount <= 0.0015f) { st.Amount = 0f; continue; }
                st.Wet = Mathf.Max(0f, st.Wet - dry);
                if (st.Amount > MaxOnChassis)
                {
                    st.Amount -= 0.014f;                                                                   // too heavy to hang on: it drips
                    Vector3 p = st.Parent.TransformPoint(st.Local);
                    if (_clods++ < MaxClodsPerFrame) Mud.EmitClod(0, p, Vehicle.Body.GetPointVelocity(p), 0.05f);
                }
                live++;
            }
            LiveLumps = live;
            UpdateSkins();                                                                                 // the body's mud is drawn by its skins

            for (int i = 0; i < _tyreStart.Length; i++) UpdateShell(i, sim.Wheels[i].Grounded, wr[i].HubWorld, up, sim.Wheels[i].CurrentRadius);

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
            // Mud on a truck is a coat, not a row of lumps: thin, wide, overlapping its neighbours.
            float height = st.Amount * 0.55f + 0.002f;
            float radius = st.Size * (1.1f + Mathf.Min(1.7f, st.Amount * 40f));
            if (pressed) { height *= 0.3f; radius *= 1.3f; }
            Vector3 side = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Quaternion rot = Quaternion.LookRotation(Quaternion.AngleAxis(st.Spin, nrm) * side, nrm);
            int b = (st.Wet > 0.45f ? 0 : 2) + (index & 1);
            _batch[b][_batchCount[b]++] = Matrix4x4.TRS(p, rot, new Vector3(radius, height, radius * (0.8f + 0.4f * ((index * 7 % 10) / 10f))));
        }

        // ------------------------------------------------------------------ the tyre's coat
        // Mud on a tyre is not spots: it packs the tread and builds into one thick, lumpy coat round the whole wheel.
        // Each tyre has a shell of its own shape lying just under its surface; where there is mud the shell is pushed
        // out through the rubber by as much as there is, so a clean tyre shows none and a packed one is buried.

        private const int ShellAround = 44, ShellAcross = 7;
        private Mesh[] _shell;
        private MeshRenderer[] _shellRend;
        private Transform[] _shellBone;
        private Vector3[][] _shellBase, _shellOut;
        private float[][] _shellLump;
        private float[] _shellScale;
        private Vector3[] _shellVerts;
        private bool[] _shellWet;

        private void BuildShell(int i, Transform wheel, Vector3 hub, TireParams tp, Vector3 fwd, Vector3 up, Vector3 right)
        {
            if (_shell == null)
            {
                int n = _tyreStart.Length;
                _shell = new Mesh[n]; _shellRend = new MeshRenderer[n]; _shellBone = new Transform[n];
                _shellBase = new Vector3[n][]; _shellOut = new Vector3[n][]; _shellLump = new float[n][];
                _shellScale = new float[n]; _shellWet = new bool[n];
                _shellVerts = new Vector3[ShellAround * ShellAcross];
            }
            float half = tp.Width * 0.5f, R = tp.Radius;
            float rIn = Mathf.Max(tp.RimRadius > 0.05f ? tp.RimRadius * 1.12f : 0f, R * 0.6f);
            float mid = Mathf.Lerp(rIn, R, 0.62f);
            float[] lat = { -1f, -1.04f, -0.84f, 0f, 0.84f, 1.04f, 1f };
            float[] rad = { rIn, mid, R * 0.975f, R, R * 0.975f, mid, rIn };
            float[] outSide = { -1f, -0.92f, -0.5f, 0f, 0.5f, 0.92f, 1f }, outRad = { 0f, 0.38f, 0.86f, 1f, 0.86f, 0.38f, 0f };
            int count = ShellAround * ShellAcross;
            var basePos = new Vector3[count];
            var outDir = new Vector3[count];
            var lump = new float[count];
            var uv = new Vector2[count];
            for (int s = 0; s < ShellAround; s++)
            {
                float a = s / (float)ShellAround * Mathf.PI * 2f;
                Vector3 radial = fwd * Mathf.Sin(a) - up * Mathf.Cos(a);
                for (int b = 0; b < ShellAcross; b++)
                {
                    int k = s * ShellAcross + b;
                    basePos[k] = wheel.InverseTransformPoint(hub + radial * rad[b] + right * (lat[b] * half));
                    outDir[k] = wheel.InverseTransformDirection((right * outSide[b] + radial * outRad[b]).normalized).normalized;
                    // Lumps: big ones round the wheel, smaller ones across it. It wraps, so the last sector meets the first.
                    float u = Mathf.Cos(a) * 2.2f, v = Mathf.Sin(a) * 2.2f;
                    lump[k] = 0.45f + 1.1f * Mathf.PerlinNoise(u + 7.3f * (i + 1) + b * 0.61f, v + 3.1f + b * 0.47f) * (0.75f + 0.5f * Mathf.PerlinNoise(s * 0.9f + i, b * 1.7f));
                    uv[k] = new Vector2(s / (float)ShellAround * 5f, b / (float)(ShellAcross - 1) * 1.2f);
                }
            }
            var tris = new int[ShellAround * (ShellAcross - 1) * 6];
            int t = 0;
            for (int s = 0; s < ShellAround; s++)
                for (int b = 0; b < ShellAcross - 1; b++)
                {
                    int i00 = s * ShellAcross + b, i01 = i00 + 1, i10 = (s + 1) % ShellAround * ShellAcross + b, i11 = i10 + 1;
                    tris[t++] = i00; tris[t++] = i01; tris[t++] = i10;
                    tris[t++] = i10; tris[t++] = i01; tris[t++] = i11;
                }
            var mesh = new Mesh { name = "TyreMud_" + WheelNames[i] };
            mesh.MarkDynamic();
            mesh.SetVertices(basePos);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            var go = new GameObject("TyreMud_" + WheelNames[i]) { layer = gameObject.layer };
            go.transform.SetParent(wheel, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.enabled = false;
            _shell[i] = mesh; _shellRend[i] = mr; _shellBone[i] = wheel;
            _shellBase[i] = basePos; _shellOut[i] = outDir; _shellLump[i] = lump;
            _shellScale[i] = Mathf.Max(0.01f, wheel.lossyScale.x);
        }

        /// <summary>Mud at angle <paramref name="a"/> round the wheel in one row of sites laid out evenly round it (interpolated).</summary>
        private float Around(int first, int count, float a, float offset, ref float wet)
        {
            float f = a / (Mathf.PI * 2f) * count - offset;
            int k0 = Mathf.FloorToInt(f);
            float frac = f - k0;
            k0 = ((k0 % count) + count) % count;
            int k1 = (k0 + 1) % count;
            wet += Mathf.Lerp(_sites[first + k0].Wet, _sites[first + k1].Wet, frac);
            return Mathf.Lerp(_sites[first + k0].Amount, _sites[first + k1].Amount, frac);
        }

        private void UpdateShell(int i, bool grounded, Vector3 hub, Vector3 up, float radius)
        {
            if (_shell == null || _shell[i] == null || _wet == null) return;
            int start = _tyreStart[i], treadRows = start, side = start + 3 * TreadAround;
            Vector3[] basePos = _shellBase[i], outDir = _shellOut[i];
            float[] lump = _shellLump[i];
            Transform bone = _shellBone[i];
            float inv = 1f / _shellScale[i], total = 0f, wetSum = 0f;
            for (int s = 0; s < ShellAround; s++)
            {
                float a = s / (float)ShellAround * Mathf.PI * 2f, wet = 0f;
                // Across the tyre: inner sidewall, its shoulder, three rows of tread, the other shoulder and sidewall.
                float left = Around(treadRows, TreadAround, a, 0.5f, ref wet), centre = Around(treadRows + TreadAround, TreadAround, a, 0f, ref wet), rightRow = Around(treadRows + 2 * TreadAround, TreadAround, a, 0.5f, ref wet);
                float wallL = Around(side, SidewallAround, a, 0f, ref wet), wallR = Around(side + SidewallAround, SidewallAround, a, 0f, ref wet);
                wetSum += wet * 0.2f;
                // Pressed flat where the tyre stands on the ground.
                Vector3 treadWorld = bone.TransformPoint(basePos[s * ShellAcross + 3]);
                bool pressed = grounded && -Vector3.Dot(treadWorld - hub, up) > 0.86f * radius;
                float squash = pressed ? 0.3f : 1f;
                for (int b = 0; b < ShellAcross; b++)
                {
                    float amount = b == 0 ? wallL * 0.8f : b == 1 ? 0.5f * (wallL + left) : b == 2 ? left : b == 3 ? centre : b == 4 ? rightRow : b == 5 ? 0.5f * (wallR + rightRow) : wallR * 0.8f;
                    if (b >= 2 && b <= 4) amount *= squash;
                    total += amount;
                    int k = s * ShellAcross + b;
                    // 12 mm under the rubber with no mud on it; a full coat stands some 7 cm proud.
                    _shellVerts[k] = basePos[k] + outDir[k] * ((amount * 1.9f * lump[k] - 0.012f) * inv);
                }
            }
            MeshRenderer mr = _shellRend[i];
            bool show = total > 0.02f;
            if (mr.enabled != show) mr.enabled = show;
            if (!show) return;
            bool wetNow = wetSum / ShellAround > (_shellWet[i] ? 0.35f : 0.55f);
            if (mr.sharedMaterial == null || wetNow != _shellWet[i]) { _shellWet[i] = wetNow; mr.sharedMaterial = wetNow ? _wet : _dry; }
            Mesh mesh = _shell[i];
            mesh.SetVertices(_shellVerts);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (_wet != null) Destroy(_wet);
            if (_dry != null) Destroy(_dry);
            if (_lump != null) foreach (Mesh m in _lump) if (m != null) Destroy(m);
            DestroySkins();
        }
    }
}
