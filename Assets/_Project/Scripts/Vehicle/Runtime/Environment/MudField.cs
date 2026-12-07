using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A body of soft mud lying over firm ground: a height field the tyres press into. A wheel carves a rut down to
    /// wherever its tread is (never below the firm floor), most of what it moves is shoved out to the sides and
    /// ahead as berms, walls steeper than wet mud can hold slump, and over minutes the ruts ooze shut again.
    /// <para>What the truck feels: ploughing fresh mud costs the full rolling resistance of the surface under the
    /// wheel; a wheel following a rut that is already cut moves almost nothing and rolls far more easily
    /// (<see cref="Plough"/>, read by <see cref="VehicleController"/>).</para>
    /// <para>The mud bears a rolling tyre <see cref="Sink"/> below its resting surface (<see cref="Bear"/>); a tyre
    /// that spins digs that level down, to the floor at worst (design/quick-specs/mud-bearing-2026-12-07.md).</para>
    /// <para>The firm floor is found once at start by casting down through the field, so the mud is as deep as the
    /// pit under it and thins out to nothing over the ramps. The object sits at the mud's resting level; its
    /// MeshFilter is filled here. Local to each player's game.</para>
    /// </summary>
    [DefaultExecutionOrder(-40)]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class MudField : MonoBehaviour
    {
        public static readonly List<MudField> All = new List<MudField>(2);

        [Tooltip("Extent along local x and z (m), centred on this object.")]
        public Vector2 Size = new Vector2(10f, 38f);
        [Tooltip("Grid spacing (m). A tyre should cover at least three cells across.")]
        [Range(0.05f, 0.5f)] public float Cell = 0.125f;
        [Tooltip("How far down to look for the firm floor (m).")]
        public float MaxDepth = 1.2f;
        [Tooltip("What counts as firm ground. Vehicles must be excluded.")]
        public LayerMask FloorMask = ~0;

        [Header("Behaviour")]
        [Tooltip("How rough the surface lies and how torn the ruts are (1 = as set, 0 = smooth).")]
        [Range(0f, 2.5f)] public float Rough = 1f;
        [Tooltip("Share of the mud a wheel moves that is pushed aside; the rest is packed down.")]
        [Range(0f, 1f)] public float Displaced = 0.72f;
        [Tooltip("Steepest slope (rise over run) the mud holds before it slumps.")]
        public float Repose = 1.1f;
        [Tooltip("Highest a berm can pile above the resting level (m).")]
        public float MaxBerm = 0.22f;
        [Tooltip("Seconds for a rut to ooze about two thirds shut. 0 = ruts stay.")]
        public float HealTime = 300f;
        [Tooltip("Rolling resistance in a rut that is already cut, as a share of the surface's own.")]
        [Range(0.05f, 1f)] public float RutResistance = 0.4f;
        [Tooltip("Mud clings: drag on each wheel standing in it, as a share of the load on that wheel, per m/s (x) and per (m/s)² (y). This is what stops a truck charging through; with the defaults fresh deep mud is walking pace, a cut rut two or three times that.")]
        public Vector2 Cling = new Vector2(0.075f, 0.028f);
        [Tooltip("Depth of mud at which the cling is in full (m). Shallower mud clings in proportion.")]
        public float ClingDepth = 0.4f;
        [Tooltip("Share of the cling that remains in a rut already cut.")]
        [Range(0f, 1f)] public float RutCling = 0.35f;
        [Tooltip("Force holding the truck back per square metre of mud its axles and belly are pushing through (N/m²). Deep mud is a body, not a surface: once the wheels are in to the hubs the chassis ploughs it.")]
        public float BellyDrag = 38000f;
        [Tooltip("How far below the hubs the lowest part of the chassis hangs (m): axle beams and differentials.")]
        public float BellyBelowHub = 0.16f;

        [Header("Bearing (design/quick-specs/mud-bearing-2026-12-07.md)")]
        [Tooltip("How far a rolling tyre sinks into fresh mud before the mud bears it (m). Below that it is carried, never deeper than the firm floor.")]
        [Range(0.02f, 0.8f)] public float Sink = 0.18f;
        [Tooltip("How far a spinning tyre digs the mud it stands on down, per metre its tread slips over the ground beyond DigFrom (m/m).")]
        [Range(0f, 0.3f)] public float DigRate = 0.025f;
        [Tooltip("Slip of the tread over the ground (m/s) a tyre may have before it digs. Ordinary traction slip stays under it.")]
        public float DigFrom = 1.5f;
        [Tooltip("Load on a tyre per metre of its width (N/m) at which it sinks the full Sink. A lighter tyre sinks less, a heavier one more (as the square root), between half and one and a half times Sink.")]
        public float SinkLoad = 40000f;
        [Tooltip("Most the belly and axles ploughing mud can hold a truck back, as a share of its weight.")]
        [Range(0f, 0.5f)] public float BellyMax = 0.15f;

        [Header("Look")]
        [Tooltip("Height of the clods mud breaks into where it has been churned and thrown up (m).")]
        public float ClodHeight = 0.11f;
        [Tooltip("How broken the surface lies before anything has driven on it (0 = smooth, 1 = all clods).")]
        [Range(0f, 1f)] public float RestChurn = 0.6f;
        [Tooltip("How broken the bottom of a rut is left under a tyre (0 = pressed smooth, 1 = all clods). Lumps standing through the water in a rut keep it from reading as a flat strip.")]
        [Range(0f, 1f)] public float TreadClods = 0.5f;
        [Tooltip("Water standing in the mud, as a depth below the resting surface (m): it shows wherever a rut or a hollow is cut deeper than this. 0 = no water.")]
        public float WaterDepth = 0.12f;
        [Tooltip("Material of that water. None = no water.")]
        public Material WaterMaterial;
        [Tooltip("How deep the old wheel tracks lie in it before anything has driven on it (1 = as set, 0 = none): a track that has been used is two ruts and what was thrown out of them, never a level sheet.")]
        [Range(0f, 2f)] public float OldRuts = 1f;

        [Header("In a big world")]
        [Tooltip("What the wheels are on while they are in this mud, whatever the ground under it is made of. None = whatever the ground says.")]
        public SurfaceConfig Surface;
        [Tooltip("Do not build the field until a truck or the camera is near. A map with dozens of these would otherwise spend seconds surveying them all at start.")]
        public bool Lazy;
        public float WakeRange = 240f;

        private sealed class Track
        {
            public VehicleController Vehicle;
            public Vector3[] LastHub;
            public float[] Plough;
            public Vector3 LastBelly;
            public bool HasBelly;
            public float BellyArea;
        }

        private int _nx, _nz;
        private float[] _h, _rest, _floor, _pan;
        private bool[] _fixed;
        private float[] _churn, _clod, _show;
        private Vector3[] _verts, _normals;
        private Mesh _mesh;
        private bool _dirty;
        private float _awake, _relaxDebt, _rescan;
        private readonly List<Track> _tracks = new List<Track>(4);
        private System.Random _rng;

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        private void Start()
        {
            if (!Lazy) Build();
        }

        private float _wakeCheck;

        /// <summary>Someone is close enough to see this mud or drive into it.</summary>
        private bool Wanted()
        {
            Vector3 here = transform.position;
            float range = WakeRange + 0.5f * Size.y;
            Camera cam = Camera.main;
            if (cam != null && (cam.transform.position - here).sqrMagnitude < range * range) return true;
            foreach (VehicleController v in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
                if ((v.transform.position - here).sqrMagnitude < range * range) return true;
            return false;
        }

        private void Build()
        {
            _rng = new System.Random(1931);
            _nx = Mathf.Max(2, Mathf.RoundToInt(Size.x / Cell) + 1);
            _nz = Mathf.Max(2, Mathf.RoundToInt(Size.y / Cell) + 1);
            int n = _nx * _nz;
            _h = new float[n];
            _rest = new float[n];
            _floor = new float[n];
            _pan = new float[n];
            _fixed = new bool[n];
            _churn = new float[n];
            _clod = new float[n];
            _show = new float[n];
            _verts = new Vector3[n];
            _normals = new Vector3[n];
            var uv = new Vector2[n];
            float seedX = Mathf.Abs(transform.position.x * 0.37f + transform.position.z * 0.61f) % 500f;      // no two fields lie alike
            Transform tf = transform;
            for (int iz = 0; iz < _nz; iz++)
                for (int ix = 0; ix < _nx; ix++)
                {
                    int i = iz * _nx + ix;
                    float x = ix * Cell - Size.x * 0.5f, z = iz * Cell - Size.y * 0.5f;
                    // Firm ground under this point. Something that can move (a log, a truck) is not the floor.
                    float floor = -MaxDepth;
                    Vector3 from = tf.TransformPoint(new Vector3(x, 0.3f, z));
                    if (Physics.Raycast(from, -tf.up, out RaycastHit hit, 0.3f + MaxDepth, FloorMask, QueryTriggerInteraction.Ignore))
                        floor = hit.rigidbody == null ? tf.InverseTransformPoint(hit.point).y : float.NaN;
                    _floor[i] = floor;
                    // Never glass-flat: slow swells and small lumps.
                    // Mud is never a level sheet: it lies in swells, lumps and clods.
                    float lie = Rough * ((Mathf.PerlinNoise(x * 0.55f + 31f + seedX, z * 0.55f + 7f) - 0.5f) * 0.13f + (Mathf.PerlinNoise(x * 1.9f + 3f + seedX, z * 1.9f + 57f) - 0.5f) * 0.085f
                                       + (Mathf.PerlinNoise(x * 5.3f + 13f, z * 5.3f + 91f + seedX) - 0.5f) * 0.04f);
                    // And a track that has been driven is two wandering ruts, each with its bank of thrown-out mud, deeper in some stretches than others.
                    float worn = 0f;
                    if (OldRuts > 0f && Size.x > 4f)
                    {
                        float wander = 0.45f * Mathf.Sin(z * 0.11f + seedX) + 0.5f * (Mathf.PerlinNoise(z * 0.06f + seedX, 3f) - 0.5f);
                        float depth = OldRuts * (0.05f + 0.13f * Mathf.PerlinNoise(z * 0.085f + 11f, seedX)) * Mathf.Clamp01(Mathf.PerlinNoise(z * 0.035f + seedX, 19f) * 2.6f - 0.5f);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float off = Mathf.Abs(x - (side * 0.98f + wander + 0.12f * side * Mathf.PerlinNoise(z * 0.2f, side + 5f)));
                            float rut = Mathf.Exp(-off * off / (2f * 0.21f * 0.21f));
                            lie += depth * (-rut + 0.42f * Mathf.Exp(-(off - 0.52f) * (off - 0.52f) / (2f * 0.17f * 0.17f)));
                            worn = Mathf.Max(worn, rut * Mathf.Clamp01(depth * 12f));
                        }
                    }
                    _rest[i] = lie;
                    _show[i] = worn;                    // kept for a moment: the clods are pressed flat where the old ruts run
                    uv[i] = new Vector2(x * 0.5f, z * 0.5f);
                }
            // Points over something movable take the depth of their neighbourhood: the deepest firm floor found.
            float deepest = 0f;
            for (int i = 0; i < n; i++) if (!float.IsNaN(_floor[i]) && _floor[i] < deepest) deepest = _floor[i];
            for (int i = 0; i < n; i++)
            {
                if (float.IsNaN(_floor[i])) _floor[i] = deepest;
                _fixed[i] = _floor[i] > -0.012f;                    // no mud to speak of here: firm ground at the surface
                if (_fixed[i]) _rest[i] = Mathf.Min(_rest[i], _floor[i]) - 0.02f;     // tucked under the ground that covers it
                else _rest[i] = Mathf.Max(_rest[i], _floor[i] + 0.01f);
                _h[i] = _rest[i];
                _pan[i] = Mathf.Max(_floor[i], _rest[i] - Sink);
                // Clods: where mud is churned it stands up in lumps a hand to a forearm across, ridged, never the same twice.
                float cx = (i % _nx) * Cell, cz = (i / _nx) * Cell;
                float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(cx * 2.9f + 17f, cz * 2.9f + 41f) * 2f - 1f);
                _clod[i] = ridge * ridge * 0.75f + Mathf.PerlinNoise(cx * 6.5f + 5f, cz * 6.5f + 73f) * 0.45f - 0.4f;
                _churn[i] = RestChurn * (0.4f + 0.6f * Mathf.PerlinNoise(cx * 0.35f + 9f, cz * 0.35f + 2f)) * (1f - 0.65f * _show[i]);
            }

            var tris = new int[(_nx - 1) * (_nz - 1) * 6];
            int t = 0;
            for (int iz = 0; iz < _nz - 1; iz++)
                for (int ix = 0; ix < _nx - 1; ix++)
                {
                    int a = iz * _nx + ix, b = a + 1, c = a + _nx, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            _mesh = new Mesh { name = "MudField", indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            Rebuild();
            _mesh.SetUVs(0, uv);
            _mesh.SetTriangles(tris, 0);
            _mesh.bounds = new Bounds(new Vector3(0f, 0.5f * (MaxBerm - MaxDepth), 0f), new Vector3(Size.x, MaxBerm + MaxDepth, Size.y));
            GetComponent<MeshFilter>().sharedMesh = _mesh;

            // Water lies under the surface right across the field and is seen wherever the mud is cut down to it.
            if (WaterMaterial != null && WaterDepth > 0.01f)
            {
                var water = new GameObject("Water") { layer = gameObject.layer };
                water.transform.SetParent(tf, false);
                water.transform.localPosition = new Vector3(0f, -WaterDepth, 0f);
                float hx = Size.x * 0.5f, hz = Size.y * 0.5f;
                var quad = new Mesh { name = "MudWater" };
                quad.vertices = new[] { new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz), new Vector3(-hx, 0f, hz), new Vector3(hx, 0f, hz) };
                quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                quad.uv = new[] { new Vector2(0f, 0f), new Vector2(Size.x, 0f), new Vector2(0f, Size.y), new Vector2(Size.x, Size.y) };
                quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                water.AddComponent<MeshFilter>().sharedMesh = quad;
                var wr = water.AddComponent<MeshRenderer>();
                wr.sharedMaterial = WaterMaterial;
                wr.shadowCastingMode = ShadowCastingMode.Off;
                _waterMesh = quad;
            }
        }

        private Mesh _waterMesh;
        private void OnDestroy() { if (_mesh != null) Destroy(_mesh); if (_waterMesh != null) Destroy(_waterMesh); }

        // ------------------------------------------------------------------ queries

        /// <summary>World height of the mud surface over <paramref name="world"/>, if there is mud there in any field.</summary>
        public static bool SurfaceAt(Vector3 world, out float y)
        {
            for (int f = 0; f < All.Count; f++)
                if (All[f].Sample(world, out y)) return true;
            y = 0f;
            return false;
        }

        /// <summary>
        /// Where the mud bears a tyre: if a field lies under the tyre's tread, how far (m, along the field's up) the
        /// tyre's bottom is below the highest level the mud bears under its footprint, and that up. False when no
        /// field is under it; <paramref name="penetration"/> is then 0. Negative = the tyre is above that level.
        /// </summary>
        public static bool Bear(Vector3 hubWorld, Vector3 axleWorld, float radius, float width, float load, out float penetration, out Vector3 upWorld)
        {
            for (int f = 0; f < All.Count; f++)
                if (All[f].BearOne(hubWorld, axleWorld, radius, width, load, out penetration, out upWorld)) return true;
            penetration = 0f;
            upWorld = Vector3.up;
            return false;
        }

        private bool BearOne(Vector3 hubWorld, Vector3 axleWorld, float radius, float width, float load, out float penetration, out Vector3 upWorld)
        {
            penetration = 0f;
            upWorld = transform.up;
            if (_pan == null) return false;
            Transform tf = transform;
            Vector3 hub = tf.InverseTransformPoint(hubWorld);
            float hx = hub.x + Size.x * 0.5f, hz = hub.z + Size.y * 0.5f;
            if (hx < 0f || hz < 0f || hx > Size.x || hz > Size.y) return false;
            Vector3 a3 = tf.InverseTransformDirection(axleWorld);
            var a = new Vector2(a3.x, a3.z);
            if (a.sqrMagnitude < 0.01f) return false;                              // on its side: the casts deal with it
            a.Normalize();
            var fw = new Vector2(-a.y, a.x);
            float halfW = width * 0.5f, halfL = radius / 3f, reach = halfW + halfL;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((hx - reach) / Cell)), x1 = Mathf.Min(_nx - 1, Mathf.CeilToInt((hx + reach) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((hz - reach) / Cell)), z1 = Mathf.Min(_nz - 1, Mathf.CeilToInt((hz + reach) / Cell));
            // The pan is where the mud bears a tyre loaded to SinkLoad; a lighter one stands higher on it, a heavier one lower.
            float sinkShare = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, load) / Mathf.Max(0.05f, width) / Mathf.Max(1f, SinkLoad)), 0.5f, 1.5f);
            float above = Sink * (1f - sinkShare);
            float best = float.NegativeInfinity;
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    int i = iz * _nx + ix;
                    if (_fixed[i]) continue;
                    float ox = ix * Cell - hx, oz = iz * Cell - hz;
                    if (Mathf.Abs(ox * a.x + oz * a.y) > halfW || Mathf.Abs(ox * fw.x + oz * fw.y) > halfL) continue;
                    { float level = Mathf.Max(_floor[i], _pan[i] + above); if (level > best) best = level; }
                }
            if (float.IsNegativeInfinity(best)) return false;
            penetration = best - (hub.y - radius);
            return true;
        }

        /// <summary>
        /// How much mud wheel <paramref name="wheel"/> of <paramref name="vehicle"/> is ploughing: 0 = running in a
        /// cut rut, 1 = fresh mud to its full depth, more against a berm. Below 0 = the wheel is not in a field.
        /// </summary>
        public static float Plough(VehicleController vehicle, int wheel, out float rutResistance, out SurfaceConfig surface)
        {
            for (int f = 0; f < All.Count; f++)
            {
                MudField field = All[f];
                for (int k = 0; k < field._tracks.Count; k++)
                {
                    Track tr = field._tracks[k];
                    if (tr.Vehicle != vehicle || tr.Plough == null || wheel >= tr.Plough.Length || tr.Plough[wheel] < 0f) continue;
                    rutResistance = field.RutResistance;
                    surface = field.Surface;
                    return tr.Plough[wheel];
                }
            }
            rutResistance = 1f;
            surface = null;
            return -1f;
        }

        private bool Sample(Vector3 world, out float y)
        {
            y = 0f;
            if (_h == null) return false;
            Vector3 p = transform.InverseTransformPoint(world);
            float gx = (p.x + Size.x * 0.5f) / Cell, gz = (p.z + Size.y * 0.5f) / Cell;
            if (gx < 0f || gz < 0f || gx > _nx - 1 || gz > _nz - 1) return false;
            int ix = Mathf.Min(_nx - 2, (int)gx), iz = Mathf.Min(_nz - 2, (int)gz);
            int i = iz * _nx + ix;
            if (_fixed[i] && _fixed[i + 1] && _fixed[i + _nx] && _fixed[i + _nx + 1]) return false;
            float fx = gx - ix, fz = gz - iz;
            float h = Mathf.Lerp(Mathf.Lerp(_h[i], _h[i + 1], fx), Mathf.Lerp(_h[i + _nx], _h[i + _nx + 1], fx), fz);
            y = transform.TransformPoint(new Vector3(p.x, h, p.z)).y;
            return true;
        }

        // ------------------------------------------------------------------ wheels

        private void FixedUpdate()
        {
            if (_h == null) return;
            float dt = Time.fixedDeltaTime;
            _rescan -= dt;
            if (_rescan <= 0f)
            {
                _rescan = 2f;
                _tracks.RemoveAll(tr => tr.Vehicle == null);
                foreach (VehicleController v in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
                {
                    bool known = false;
                    for (int k = 0; k < _tracks.Count && !known; k++) known = _tracks[k].Vehicle == v;
                    if (!known) _tracks.Add(new Track { Vehicle = v });
                }
            }

            float blend = 1f - Mathf.Exp(-dt / 0.12f);
            for (int k = 0; k < _tracks.Count; k++)
            {
                Track tr = _tracks[k];
                VehicleController v = tr.Vehicle;
                if (v == null || !v.isActiveAndEnabled || v.Sim == null || v.Wheels == null) continue;
                VehicleSim sim = v.Sim;
                WheelRuntime[] wr = v.Wheels;
                int n = Mathf.Min(sim.Wheels.Length, wr.Length);
                if (tr.Plough == null || tr.Plough.Length != n)
                {
                    tr.Plough = new float[n];
                    tr.LastHub = new Vector3[n];
                    for (int i = 0; i < n; i++) { tr.Plough[i] = -1f; tr.LastHub[i] = wr[i].HubWorld; }
                }
                Vector3 up = v.transform.up, right = v.transform.right;
                for (int i = 0; i < n; i++)
                {
                    WheelSim ws = sim.Wheels[i];
                    Vector3 hub = wr[i].HubWorld;
                    Vector3 move = hub - tr.LastHub[i];
                    tr.LastHub[i] = hub;
                    if (move.sqrMagnitude > 1f) move = Vector3.zero;                 // placed somewhere else, not driven there
                    Vector3 axle = Quaternion.AngleAxis(wr[i].SteerAngle, up) * right;
                    float volume = Carve(hub, axle, ws.CurrentRadius, ws.Tire.Width, ws.Tire.ShoulderDrop, move, out float thick, out float dist, out float sunk);
                    if (thick <= 0f) { tr.Plough[i] = -1f; continue; }
                    float now = tr.Plough[i] < 0f ? 1f : tr.Plough[i];              // a wheel arriving meets fresh mud
                    if (dist > 0.0005f)
                    {
                        // Cross-section of mud cut per metre travelled, against the tyre's width times what a rolling tyre cuts:
                        // the mud's depth, or as far as it sinks before the mud bears it.
                        float cut = volume / dist / (ws.Tire.Width * Mathf.Max(0.05f, Mathf.Min(thick, Sink)));
                        now = Mathf.Lerp(now, Mathf.Min(1.3f, cut), blend);
                    }
                    tr.Plough[i] = now;

                    // The mud's hold on a wheel standing in it: grows with speed, with how deep the wheel is in, and with
                    // the weight on it (a loaded wheel is pressed into the mud, a light one rides it).
                    if (v.Body != null && ws.Grounded && dt > 0f)
                    {
                        Vector3 flat = move - up * Vector3.Dot(move, up);
                        float speed = flat.magnitude / dt;
                        float load = Mathf.Max(0f, ws.AvgStrutForce);
                        if (speed > 0.05f && load > 0f)
                        {
                            float deep = Mathf.Clamp01(sunk / Mathf.Max(0.05f, ClingDepth));        // by how far the tyre is in, not how deep the mud is
                            float share = deep * Mathf.Lerp(RutCling, 1f, Mathf.Clamp01(now)) * (Cling.x * speed + Cling.y * speed * speed);
                            float force = Mathf.Min(load * share, load * 1.5f);
                            v.Body.AddForceAtPosition(flat / (speed * dt) * -force, hub, ForceMode.Force);
                        }
                    }

                    // A tyre spinning over the mud digs down what bears it; a rolling one only packs it.
                    if (ws.Grounded && dt > 0f && DigRate > 0f)
                    {
                        Vector3 fwd = Vector3.Cross(-up, axle);
                        float slip = Mathf.Abs(ws.AngularVelocity * ws.RollingRadius - Vector3.Dot(move, fwd) / dt);
                        if (slip > DigFrom) Dig(hub, axle, ws.CurrentRadius, ws.Tire.Width, DigRate * (slip - DigFrom) * dt);
                    }
                }
                if (n >= 4 && BellyDrag > 0f && v.Body != null) Belly(tr, v, wr, n, up, blend);
            }
        }

        /// <summary>Press one tyre into the field. Returns the volume it moved (m³).</summary>
        private float Carve(Vector3 hubWorld, Vector3 axleWorld, float radius, float width, float shoulderDrop, Vector3 moveWorld, out float thick, out float dist, out float sunk)
        {
            thick = 0f;
            dist = 0f;
            sunk = 0f;
            Transform tf = transform;
            Vector3 hub = tf.InverseTransformPoint(hubWorld);
            float halfW = width * 0.5f, reach = Mathf.Max(radius, halfW);
            float hx = hub.x + Size.x * 0.5f, hz = hub.z + Size.y * 0.5f;
            if (hx < -reach || hz < -reach || hx > Size.x + reach || hz > Size.y + reach) return 0f;
            int cx = Mathf.Clamp(Mathf.RoundToInt(hx / Cell), 0, _nx - 1), cz = Mathf.Clamp(Mathf.RoundToInt(hz / Cell), 0, _nz - 1);
            int centre = cz * _nx + cx;
            if (_fixed[centre]) return 0f;
            thick = Mathf.Max(0.02f, _rest[centre] - _floor[centre]);
            sunk = Mathf.Max(0f, _rest[centre] - (hub.y - radius));               // how far the tyre is in below the resting surface
            if (hub.y - radius > MaxBerm + 0.02f) return 0f;                         // in the air above it

            Vector3 a3 = tf.InverseTransformDirection(axleWorld);
            var a = new Vector2(a3.x, a3.z);
            if (a.sqrMagnitude < 0.01f) return 0f;                                   // lying on its side
            a.Normalize();
            var f = new Vector2(-a.y, a.x);
            Vector3 m3 = tf.InverseTransformDirection(moveWorld);
            var mv = new Vector2(m3.x, m3.z);
            dist = mv.magnitude;
            Vector2 heading = dist > 1e-5f ? mv / dist : Vector2.zero;
            float bow = dist > 1e-5f ? 0.25f : 0f;                                    // share shoved ahead of a moving wheel
            float chord = hub.y < radius ? Mathf.Sqrt(Mathf.Max(0f, radius * radius - hub.y * hub.y)) : 0f;

            int x0 = Mathf.Max(0, Mathf.FloorToInt((hx - reach) / Cell)), x1 = Mathf.Min(_nx - 1, Mathf.CeilToInt((hx + reach) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((hz - reach) / Cell)), z1 = Mathf.Min(_nz - 1, Mathf.CeilToInt((hz + reach) / Cell));
            float moved = 0f;
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    int i = iz * _nx + ix;
                    if (_fixed[i]) continue;
                    float ox = ix * Cell - hx, oz = iz * Cell - hz;
                    float l = ox * a.x + oz * a.y, al = Mathf.Abs(l);
                    if (al > halfW) continue;
                    float e = al / halfW;
                    float r = radius - shoulderDrop * e * e;
                    float ff = ox * f.x + oz * f.y;
                    if (Mathf.Abs(ff) >= r) continue;
                    // A tyre does not leave a smooth trough: the tread tears the bottom of the rut into ridges and clods.
                    float torn = Rough * 0.03f * ((float)_rng.NextDouble() - 0.35f);
                    float bottom = Mathf.Max(_floor[i], hub.y - Mathf.Sqrt(r * r - ff * ff) + torn);
                    float d = _h[i] - bottom;
                    if (d <= 0f) continue;
                    _h[i] = bottom;
                    _churn[i] = Mathf.Min(_churn[i], TreadClods);   // under the tyre the clods are pressed down, torn lumps of tread left standing
                    moved += d;
                    float push = d * Displaced;
                    float side = al < 0.02f ? ((ix + iz) & 1) == 0 ? 1f : -1f : Mathf.Sign(l);
                    float outL = side * (halfW + Cell * (0.6f + 1.6f * (float)_rng.NextDouble()));
                    Deposit(hx + a.x * outL + f.x * ff, hz + a.y * outL + f.y * ff, push * (1f - bow));
                    if (bow > 0f)
                    {
                        float ahead = chord + Cell * (0.5f + (float)_rng.NextDouble());
                        Deposit(hx + a.x * l + heading.x * ahead, hz + a.y * l + heading.y * ahead, push * bow);
                    }
                }
            if (moved > 0f) Touched(x0, x1, z0, z1);
            return moved * Cell * Cell;
        }

        /// <summary>Lower the level the mud bears a tyre on, under its tread, by <paramref name="depth"/> (m); never below the floor.</summary>
        private void Dig(Vector3 hubWorld, Vector3 axleWorld, float radius, float width, float depth)
        {
            Transform tf = transform;
            Vector3 hub = tf.InverseTransformPoint(hubWorld);
            float hx = hub.x + Size.x * 0.5f, hz = hub.z + Size.y * 0.5f;
            Vector3 a3 = tf.InverseTransformDirection(axleWorld);
            var a = new Vector2(a3.x, a3.z);
            if (a.sqrMagnitude < 0.01f) return;
            a.Normalize();
            var fw = new Vector2(-a.y, a.x);
            float halfW = width * 0.5f, halfL = radius / 3f, reach = halfW + halfL;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((hx - reach) / Cell)), x1 = Mathf.Min(_nx - 1, Mathf.CeilToInt((hx + reach) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((hz - reach) / Cell)), z1 = Mathf.Min(_nz - 1, Mathf.CeilToInt((hz + reach) / Cell));
            if (x1 < x0 || z1 < z0) return;
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    int i = iz * _nx + ix;
                    if (_fixed[i]) continue;
                    float ox = ix * Cell - hx, oz = iz * Cell - hz;
                    if (Mathf.Abs(ox * a.x + oz * a.y) > halfW || Mathf.Abs(ox * fw.x + oz * fw.y) > halfL) continue;
                    _pan[i] = Mathf.Max(_floor[i], _pan[i] - depth);
                }
            Touched(x0, x1, z0, z1);
        }

        // Only the part of the field that has been disturbed is kept flowing.
        private int _ax0 = int.MaxValue, _ax1 = -1, _az0 = int.MaxValue, _az1 = -1;

        private void Touched(int x0, int x1, int z0, int z1)
        {
            _dirty = true;
            _awake = Mathf.Max(30f, HealTime * 3f);
            const int pad = 8;
            _ax0 = Mathf.Max(0, Mathf.Min(_ax0, x0 - pad)); _ax1 = Mathf.Min(_nx - 1, Mathf.Max(_ax1, x1 + pad));
            _az0 = Mathf.Max(0, Mathf.Min(_az0, z0 - pad)); _az1 = Mathf.Min(_nz - 1, Mathf.Max(_az1, z1 + pad));
        }

        /// <summary>
        /// The chassis between the wheels: when the truck is in deep enough for its axles to reach the mud, they plane
        /// it flat between the ruts and the mud holds the truck back in proportion to what is being pushed.
        /// </summary>
        private void Belly(Track tr, VehicleController v, WheelRuntime[] wr, int n, Vector3 up, float blend)
        {
            Vector3 front = 0.5f * (wr[0].HubWorld + wr[1].HubWorld), rear = 0.5f * (wr[n - 2].HubWorld + wr[n - 1].HubWorld);
            Vector3 centreW = 0.5f * (front + rear) - up * BellyBelowHub;
            Vector3 move = centreW - tr.LastBelly;
            bool first = !tr.HasBelly;
            tr.LastBelly = centreW;
            tr.HasBelly = true;
            if (first || move.sqrMagnitude > 1f) return;

            Transform tf = transform;
            Vector3 c = tf.InverseTransformPoint(centreW);
            Vector3 f3 = tf.InverseTransformDirection(front - rear);
            var f = new Vector2(f3.x, f3.z);
            float halfLen = 0.5f * f.magnitude + 0.3f;
            if (halfLen < 0.5f) return;
            f.Normalize();
            var a = new Vector2(f.y, -f.x);
            float halfWid = 0.30f * Vector3.Distance(wr[0].HubWorld, wr[1].HubWorld);      // inside the wheels: they cut their own ruts
            float cx = c.x + Size.x * 0.5f, cz = c.z + Size.y * 0.5f, reach = halfLen + halfWid;
            if (cx < -reach || cz < -reach || cx > Size.x + reach || cz > Size.y + reach) { tr.BellyArea = 0f; return; }
            float slope = f3.y / Mathf.Max(0.5f, 2f * (halfLen - 0.3f));                   // the chassis is not level: nose up or down
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - reach) / Cell)), x1 = Mathf.Min(_nx - 1, Mathf.CeilToInt((cx + reach) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((cz - reach) / Cell)), z1 = Mathf.Min(_nz - 1, Mathf.CeilToInt((cz + reach) / Cell));
            float moved = 0f;
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    int i = iz * _nx + ix;
                    if (_fixed[i]) continue;
                    float ox = ix * Cell - cx, oz = iz * Cell - cz;
                    float along = ox * f.x + oz * f.y, across = ox * a.x + oz * a.y;
                    if (Mathf.Abs(along) > halfLen || Mathf.Abs(across) > halfWid) continue;
                    float bottom = Mathf.Max(_floor[i], c.y + along * slope);
                    float d = _h[i] - bottom;
                    if (d <= 0f) continue;
                    _h[i] = bottom;
                    _churn[i] = Mathf.Min(_churn[i], 0.2f);
                    moved += d;
                    // Squeezed out sideways, under and past the wheels.
                    float outA = (across >= 0f ? 1f : -1f) * (halfWid + Cell * (1f + 3f * (float)_rng.NextDouble()));
                    Deposit(cx + f.x * along + a.x * outA, cz + f.y * along + a.y * outA, d * Displaced * 0.6f);
                }
            if (moved > 0f) Touched(x0, x1, z0, z1);

            Vector3 flat = move - up * Vector3.Dot(move, up);
            float dist = flat.magnitude;
            float area = dist > 0.0005f ? Mathf.Min(1.2f, moved * Cell * Cell / dist) : 0f;       // cross-section being pushed (m²)
            tr.BellyArea = Mathf.Lerp(tr.BellyArea, area, blend);
            if (tr.BellyArea < 0.002f || dist < 0.0005f) return;
            float force = Mathf.Min(BellyDrag * tr.BellyArea, v.Body.mass * -Physics.gravity.y * BellyMax);       // it holds a truck back hard; it does not anchor it
            v.Body.AddForceAtPosition(-flat / dist * force, centreW, ForceMode.Force);
        }

        private void Deposit(float gxMetres, float gzMetres, float height)
        {
            int ix = Mathf.RoundToInt(gxMetres / Cell), iz = Mathf.RoundToInt(gzMetres / Cell);
            if (ix < 0 || iz < 0 || ix >= _nx || iz >= _nz) return;
            int i = iz * _nx + ix;
            if (_fixed[i]) return;
            _h[i] = Mathf.Min(MaxBerm, _h[i] + height);
            _churn[i] = Mathf.Min(1f, _churn[i] + height * 30f);          // what is thrown up lands as clods
        }

        // ------------------------------------------------------------------ flow and drawing

        private void Update()
        {
            if (_h == null)
            {
                // Not built yet: look now and then for someone coming.
                if (!Lazy || Time.time < _wakeCheck) return;
                _wakeCheck = Time.time + 1f + 0.5f * (GetInstanceID() & 3);
                if (Wanted()) Build();
                return;
            }
            if (_awake <= 0f) return;
            _relaxDebt += Time.deltaTime;
            const float step = 1f / 20f;
            if (_relaxDebt < step) return;
            float dt = Mathf.Min(_relaxDebt, 0.2f);
            _relaxDebt = 0f;
            _awake -= dt;
            if (_awake <= 0f) { _ax0 = _az0 = int.MaxValue; _ax1 = _az1 = -1; return; }      // settled: nothing is kept flowing until it is disturbed again
            Relax(dt);
        }

        /// <summary>Slump anything steeper than the mud holds, and let ruts and berms creep back to the resting level.</summary>
        private void Relax(float dt)
        {
            float maxStep = Repose * Cell;
            float heal = HealTime > 0f ? 1f - Mathf.Exp(-dt / HealTime) : 0f;
            bool changed = false;
            if (_ax1 < _ax0 || _az1 < _az0) return;
            for (int iz = _az0; iz <= _az1; iz++)
                for (int ix = _ax0; ix <= _ax1; ix++)
                {
                    int i = iz * _nx + ix;
                    if (_fixed[i]) continue;
                    float h = _h[i];
                    if (ix + 1 < _nx && !_fixed[i + 1])
                    {
                        float d = h - _h[i + 1];
                        if (d > maxStep) { float m = (d - maxStep) * 0.25f; h -= m; _h[i + 1] += m; changed = true; }
                        else if (d < -maxStep) { float m = (-d - maxStep) * 0.25f; h += m; _h[i + 1] -= m; changed = true; }
                    }
                    if (iz + 1 < _nz && !_fixed[i + _nx])
                    {
                        float d = h - _h[i + _nx];
                        if (d > maxStep) { float m = (d - maxStep) * 0.25f; h -= m; _h[i + _nx] += m; changed = true; }
                        else if (d < -maxStep) { float m = (-d - maxStep) * 0.25f; h += m; _h[i + _nx] -= m; changed = true; }
                    }
                    if (heal > 0f) _churn[i] += (RestChurn * 0.5f - _churn[i]) * heal;       // clods slump back into the mass as it settles
                    float back = (_rest[i] - h) * heal;
                    if (back > 1e-6f || back < -1e-6f) { h += back; changed = true; }
                    if (h < _floor[i]) h = _floor[i];
                    _h[i] = h;
                    // What a tyre dug out under itself oozes back with the rut.
                    float pan = Mathf.Max(_floor[i], _rest[i] - Sink);
                    if (_pan[i] < pan) _pan[i] += (pan - _pan[i]) * heal;
                }
            if (changed) _dirty = true;
        }

        private void LateUpdate()
        {
            if (_dirty && _mesh != null) Rebuild();
        }

        private void Rebuild()
        {
            _dirty = false;
            // What is seen is the mud's level with its clods standing on it.
            float clods = ClodHeight * Rough;
            for (int i = 0; i < _show.Length; i++) _show[i] = _fixed[i] ? _h[i] : _h[i] + _churn[i] * _clod[i] * clods;
            float inv = 1f / (2f * Cell);
            for (int iz = 0; iz < _nz; iz++)
                for (int ix = 0; ix < _nx; ix++)
                {
                    int i = iz * _nx + ix;
                    _verts[i] = new Vector3(ix * Cell - Size.x * 0.5f, _show[i], iz * Cell - Size.y * 0.5f);
                    float dx = (_show[ix + 1 < _nx ? i + 1 : i] - _show[ix > 0 ? i - 1 : i]) * inv;
                    float dz = (_show[iz + 1 < _nz ? i + _nx : i] - _show[iz > 0 ? i - _nx : i]) * inv;
                    _normals[i] = new Vector3(-dx, 1f, -dz).normalized;
                }
            _mesh.SetVertices(_verts);
            _mesh.SetNormals(_normals);
        }
    }
}
