using System;
using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What a collision leaves on a vehicle: the body panels pressed in round the point of contact, the lamps in the dent
    /// broken, a crash heard where it happened, and the driver jolted by a hard enough stop. The push itself is PhysX's.
    /// Spec: design/quick-specs/crash-damage-2026-12-03.md.
    /// <para>One of these puts itself on every vehicle when a scene loads. Dents are made in each part's own mesh (a copy,
    /// taken at the first hit), so a door or a bonnet carries its dent as it swings.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleDamage : MonoBehaviour
    {
        [Header("When")]
        [Tooltip("Closing speed (m/s) below which a contact leaves no mark: parking knocks and kerbs.")]
        public float DentFrom = 2.2f;
        [Tooltip("A moving thing lighter than this (kg) leaves no dent: a person, a crate.")]
        public float LightestDenting = 100f;
        [Tooltip("Seconds between dents on this vehicle, so scraping along a wall does not grind the body away.")]
        public float Cooldown = 0.12f;

        [Header("How deep and how wide")]
        [Tooltip("Dent depth (m) per m/s of closing speed above DentFrom, before the share.")]
        public float DepthPerMs = 0.022f;
        [Tooltip("Deepest one hit can press (m).")]
        public float MaxDepth = 0.24f;
        [Tooltip("Farthest any point of the body is ever pushed from where the model has it (m), however many hits.")]
        public float MaxTotal = 0.38f;
        public float BaseRadius = 0.30f;
        [Tooltip("Dent radius grows by this much (m) per m/s of closing speed.")]
        public float RadiusPerMs = 0.035f;
        public float MaxRadius = 0.95f;
        [Tooltip("The lighter vehicle takes more: share = 2·other/(self+other), clamped to this range. A wall or tree counts as 1.")]
        public Vector2 Share = new Vector2(0.25f, 1.6f);
        [Tooltip("How much the dented metal buckles sideways into folds, as a fraction of the dent's depth.")]
        [Range(0f, 1.5f)] public float Wrinkle = 0.25f;
        [Tooltip("Size of the folds (m).")]
        public float FoldSize = 0.22f;
        [Tooltip("At its first dent a panel's mesh is refined until no edge is longer than this (m), so a dent bends a surface instead of pulling one corner of a big triangle into a spike.")]
        public float Refine = 0.07f;
        [Tooltip("Most vertices a refined panel may have.")]
        public int RefineCap = 60000;

        [Header("What else")]
        [Tooltip("Closing speed (m/s) from which lamps inside the dent break.")]
        public float LampBreakFrom = 4f;
        [Tooltip("Closing speed (m/s) above DentFrom at which the crash is at full volume.")]
        public float SoundFull = 12f;
        [Tooltip("Fraction of this vehicle's own change of speed that reaches the belted driver (PlayerCondition.Struck).")]
        [Range(0f, 1f)] public float DriverHurt = 0.6f;

        /// <summary>Hits that left a dent, for anything that wants to know how knocked about the vehicle is.</summary>
        public int Dents { get; private set; }
        /// <summary>Deepest any point of the body has been pushed in so far (m).</summary>
        public float Worst { get; private set; }

        private sealed class Panel
        {
            public MeshFilter Filter;
            public Renderer Renderer;
            public Mesh Mesh;               // our own copy, made at the first hit
            public Vector3[] Rest;          // the model's vertices
            public Vector3[] Now;
            public Vector3[] RestNormals;
            public bool[] Moved;
            public int[] Place;             // for each vertex, the first vertex at the same point (split vertices share it)
        }

        private readonly List<Panel> _panels = new List<Panel>();
        private Rigidbody _body;
        private VehicleElectrics _electrics;
        private VehicleAudio _audio;
        private NetVehicle _net;
        private VehicleBreakage _breakage;
        private VehicleMudDeposits _mud;
        private float _next;
        private bool _found;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToVehicles();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToVehicles();

        private static void AddToVehicles()
        {
            foreach (VehicleController v in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
                if (v.GetComponent<VehicleDamage>() == null) v.gameObject.AddComponent<VehicleDamage>();
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _electrics = GetComponent<VehicleElectrics>();
            _audio = GetComponent<VehicleAudio>();
            _net = GetComponent<NetVehicle>();
            _breakage = GetComponent<VehicleBreakage>();
            if (_breakage == null) _breakage = gameObject.AddComponent<VehicleBreakage>();
        }

        /// <summary>A part that has come off the vehicle (<see cref="VehicleBreakage"/>): its panels take no more of its dents.</summary>
        public void Forget(Transform part)
        {
            _panels.RemoveAll(p => p.Filter == null || p.Filter.transform.IsChildOf(part));
        }

        /// <summary>The body's rigid parts that can take a dent: not glass, lamps, dials, the cab's inside, mud or glare.</summary>
        private void FindPanels()
        {
            _found = true;
            var rig = GetComponent<VehicleRig>();
            Transform root = rig != null && rig.Model != null ? rig.Model : transform;
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                string nm = mf.name;
                if (mesh == null || !mesh.isReadable) continue;
                if (nm.StartsWith("lens_", StringComparison.Ordinal) || nm.StartsWith("bulb_", StringComparison.Ordinal) || nm.StartsWith("mud", StringComparison.Ordinal)
                    || nm.StartsWith("needle_", StringComparison.Ordinal) || nm.StartsWith("reflector_", StringComparison.Ordinal) || nm.StartsWith("glare", StringComparison.OrdinalIgnoreCase)
                    || nm.Contains("glass") || nm.Contains("window") || nm.Contains("mirror_face") || nm.Contains("instrument") || VehicleMudDeposits.InCab(nm)) continue;
                var rend = mf.GetComponent<Renderer>();
                if (rend == null) continue;
                _panels.Add(new Panel { Filter = mf, Renderer = rend });
            }
        }

        private void OnCollisionEnter(Collision c)
        {
            if (Time.time < _next || c.contactCount == 0 || _body == null) return;

            // The strongest contact of the hit, and how fast the two were closing along it.
            ContactPoint best = c.GetContact(0);
            float bestSep = float.MaxValue;
            for (int i = 0; i < c.contactCount; i++)
            {
                ContactPoint p = c.GetContact(i);
                if (p.separation < bestSep) { bestSep = p.separation; best = p; }
            }
            Vector3 n = best.normal;
            if (Vector3.Dot(n, _body.worldCenterOfMass - best.point) < 0f) n = -n;          // pointing into this vehicle
            float closing = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n));
            if (closing < DentFrom) return;
            _next = Time.time + Cooldown;

            Rigidbody other = c.rigidbody;
            if (other != null && !other.isKinematic && other.mass < LightestDenting) return;   // a body thrown against it, a crate
            float share = 1f;
            if (other != null && !other.isKinematic)
                share = Mathf.Clamp(2f * other.mass / (_body.mass + other.mass), Share.x, Share.y);

            float depth = Mathf.Min(MaxDepth, DepthPerMs * (closing - DentFrom) * share);
            float radius = Mathf.Min(MaxRadius, BaseRadius + RadiusPerMs * closing);
            Dent(best.point, n, depth, radius);

            if (closing >= LampBreakFrom && _electrics != null) _electrics.BreakNear(best.point, radius * 0.8f);
            if (_breakage != null) _breakage.Hit(best.point, n, closing, share);
            float strength = Mathf.Clamp01((closing - DentFrom) / Mathf.Max(0.1f, SoundFull));
            if (_audio != null) _audio.Crash(best.point, strength);

            // The driver: only this peer's player, only if they are in this vehicle, from its own change of speed.
            float dv = c.impulse.magnitude / Mathf.Max(1f, _body.mass);
            if (DriverHurt > 0f && PlayerCondition.Instance != null && _net != null)
            {
                PlayerRig rig = PlayerCondition.Instance.GetComponent<PlayerRig>();
                if (rig == null) rig = FindFirstObjectByType<PlayerRig>();
                if (rig != null && rig.Current == _net) PlayerCondition.Instance.Struck(dv * DriverHurt);
            }
        }

        /// <summary>
        /// Press the body in round <paramref name="at"/> along <paramref name="inward"/> by up to <paramref name="depth"/>,
        /// fading to nothing at <paramref name="radius"/>. Public for the editor's remote and for anything that hits a
        /// vehicle without a collider (a falling load).
        /// </summary>
        public void Dent(Vector3 at, Vector3 inward, float depth, float radius)
        {
            if (depth <= 0.0005f || radius <= 0.01f) return;
            if (!_found) FindPanels();
            inward.Normalize();
            float r2 = radius * radius;
            bool any = false;
            foreach (Panel p in _panels)
            {
                if (p.Filter == null || p.Renderer == null) continue;
                if (p.Renderer.bounds.SqrDistance(at) > r2) continue;
                if (p.Mesh == null && !Own(p, Refine, RefineCap)) continue;
                Transform tf = p.Filter.transform;
                bool moved = false;
                for (int i = 0; i < p.Now.Length; i++)
                {
                    if (!Press(tf, ref p.Now[i], p.Rest[i], at, inward, depth, radius)) continue;
                    p.Moved[i] = true;
                    moved = true;
                    Worst = Mathf.Max(Worst, (p.Now[i] - p.Rest[i]).magnitude * tf.lossyScale.x);
                }
                if (!moved) continue;
                any = true;
                p.Mesh.SetVertices(p.Now);
                p.Mesh.normals = DentNormals(p);
                p.Mesh.RecalculateBounds();
            }
            if (any) Dents++;
            // The mud on the body is pressed with the metal under it.
            if (_mud == null) _mud = GetComponent<VehicleMudDeposits>();
            if (_mud != null) _mud.Dented(this, at, inward, depth, radius);
        }

        /// <summary>
        /// One point of something fixed to a part (in <paramref name="tf"/>'s space; <paramref name="rest"/> where the
        /// model has it, <paramref name="now"/> where it is) pressed by a dent: in by <paramref name="depth"/> at
        /// <paramref name="at"/>, fading to nothing at <paramref name="radius"/>, and buckled sideways into folds.
        /// False if the dent does not reach it. The panels and the mud on them both move by this.
        /// </summary>
        internal bool Press(Transform tf, ref Vector3 now, Vector3 rest, Vector3 at, Vector3 inward, float depth, float radius)
        {
            Vector3 world = tf.TransformPoint(now);
            float d2 = (world - at).sqrMagnitude;
            if (d2 >= radius * radius) return false;
            float w = 0.5f * (1f + Mathf.Cos(Mathf.PI * Mathf.Sqrt(d2) / radius));
            // Pressed in, and buckled: metal folds sideways into creases rather than sinking smooth.
            Vector3 restWorld = tf.TransformPoint(rest);
            Vector3 fold = transform.TransformDirection(Fold(transform.InverseTransformPoint(restWorld) / FoldSize)) * (Wrinkle * depth * w);
            Vector3 local = tf.InverseTransformPoint(world + inward * (depth * w) + fold);
            Vector3 off = local - rest;
            float most = MaxTotal / Mathf.Max(1e-4f, tf.lossyScale.x);
            if (off.sqrMagnitude > most * most) local = rest + off.normalized * most;
            now = local;
            return true;
        }

        /// <summary>
        /// Normals after a dent: worked out afresh where the metal moved, the model's own everywhere else. Where the
        /// model's surface was smooth (split vertices at one point with nearly the same normal: a UV seam, not an edge),
        /// those vertices are given one shared normal, so the dent shows no seam.
        /// </summary>
        private static Vector3[] DentNormals(Panel p)
        {
            p.Mesh.RecalculateNormals();
            Vector3[] normals = p.Mesh.normals;
            var shared = new Dictionary<int, Vector3>();
            for (int i = 0; i < normals.Length; i++)
            {
                if (!p.Moved[i]) { normals[i] = p.RestNormals[i]; continue; }
                int at = p.Place[i];
                if (Vector3.Dot(p.RestNormals[i], p.RestNormals[at]) < 0.8f) continue;          // a real edge: keep its own side
                shared[at] = (shared.TryGetValue(at, out Vector3 s) ? s : Vector3.zero) + normals[i];
            }
            for (int i = 0; i < normals.Length; i++)
                if (p.Moved[i] && Vector3.Dot(p.RestNormals[i], p.RestNormals[p.Place[i]]) >= 0.8f && shared.TryGetValue(p.Place[i], out Vector3 s))
                    normals[i] = s.normalized;
            return normals;
        }

        private static bool Own(Panel p, float refine, int cap)
        {
            Mesh shared = p.Filter.sharedMesh;
            if (shared == null || !shared.isReadable) return false;
            Mesh own = Instantiate(shared);
            own.name = shared.name + "_dented";
            float scale = Mathf.Max(1e-4f, p.Filter.transform.lossyScale.x);
            MeshRefine.Split(own, refine / scale, cap);
            own.MarkDynamic();
            p.Filter.sharedMesh = own;
            p.Mesh = own;
            p.Rest = own.vertices;
            p.Now = (Vector3[])p.Rest.Clone();
            p.RestNormals = own.normals;
            if (p.RestNormals == null || p.RestNormals.Length != p.Rest.Length) p.RestNormals = new Vector3[p.Rest.Length];
            p.Moved = new bool[p.Rest.Length];
            p.Place = new int[p.Rest.Length];
            var first = new Dictionary<Vector3Int, int>(p.Rest.Length);
            for (int i = 0; i < p.Rest.Length; i++)
            {
                Vector3 v = p.Rest[i] * 10000f;
                var key = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
                if (!first.TryGetValue(key, out int f)) first[key] = f = i;
                p.Place[i] = f;
            }
            return true;
        }

        /// <summary>Smooth noise in three directions (each −1..1), the same for any vertex at the same place: the creases of the fold.</summary>
        private static Vector3 Fold(Vector3 p) => new Vector3(Value(p), Value(p + new Vector3(31.7f, 11.3f, 5.1f)), Value(p + new Vector3(-7.9f, 23.5f, 17.2f)));

        private static float Value(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float L(int i, int j, int k) => Lattice(x + i, y + j, z + k);
            float a = Mathf.Lerp(Mathf.Lerp(L(0, 0, 0), L(1, 0, 0), fx), Mathf.Lerp(L(0, 1, 0), L(1, 1, 0), fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(L(0, 0, 1), L(1, 0, 1), fx), Mathf.Lerp(L(0, 1, 1), L(1, 1, 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }

        private static float Lattice(int x, int y, int z)
        {
            int h = x * 73856093 ^ y * 19349663 ^ z * 83492791;
            h ^= h >> 13; h *= 1274126177; h ^= h >> 16;
            return (h & 0xFFFF) / 32767.5f - 1f;
        }
    }
}
