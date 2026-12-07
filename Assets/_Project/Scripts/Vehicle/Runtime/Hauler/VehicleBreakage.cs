using System;
using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What a hard hit breaks off a vehicle, on top of the dents <see cref="VehicleDamage"/> presses in: the panes of
    /// glass near the hit shatter and drop shards, and the loose parts near it (mirrors, mudflaps, the aerial, number
    /// plate, beacon, steps, and at speed bumpers and wings) come away and fall. Spec:
    /// design/quick-specs/ending-and-breakage-2026-12-06.md.
    /// <para><see cref="VehicleDamage"/> puts this on its vehicle and hands it each hit (<see cref="Hit"/>). What breaks
    /// is this machine's own picture: in co-op each player's game breaks its own glass.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleBreakage : MonoBehaviour
    {
        [Serializable]
        public struct Loose
        {
            [Tooltip("A part whose name (less a p_ pivot prefix) starts with this.")]
            public string Prefix;
            [Tooltip("Severity (closing speed × share, m/s) of one hit that takes it off.")]
            public float From;
        }

        [Header("Glass")]
        [Tooltip("Closing speed (m/s) from which glass near the hit breaks.")]
        public float GlassFrom = 6f;
        [Tooltip("A pane breaks if any of it is this close (m) to the hit, at GlassFrom...")]
        public float GlassReach = 0.9f;
        [Tooltip("...plus this much (m) per m/s of closing speed above GlassFrom...")]
        public float GlassReachPerMs = 0.12f;
        [Tooltip("...up to this (m).")]
        public float GlassReachMax = 2.6f;
        [Tooltip("Shards dropped per square metre of broken glass (3 to 14 a pane).")]
        public float ShardsPerM2 = 26f;
        [Tooltip("Most shards of this vehicle lying about at once.")]
        public int MaxShards = 60;
        [Tooltip("Seconds a shard lies before it goes.")]
        public float ShardLife = 14f;

        [Header("Parts")]
        public Loose[] Parts =
        {
            new Loose { Prefix = "antenna", From = 6f },
            new Loose { Prefix = "mirror_L", From = 7f },
            new Loose { Prefix = "mirror_R", From = 7f },
            new Loose { Prefix = "mirror_head", From = 7f },
            new Loose { Prefix = "beacon", From = 7f },
            new Loose { Prefix = "mudflap", From = 8f },
            new Loose { Prefix = "number_plate", From = 8f },
            new Loose { Prefix = "cab_step", From = 11f },
            new Loose { Prefix = "front_bumper", From = 13f },
            new Loose { Prefix = "rear_bumper", From = 13f },
            new Loose { Prefix = "fender", From = 15f },
        };
        [Tooltip("Parts whose name holds any of these stay on, whatever their prefix: the brackets things hang from.")]
        public string[] Fixed = { "bracket", "hanger", "carrier", "cradle" };
        [Tooltip("A hit shakes a part if the point of contact is within this (m) of it.")]
        public float PartReach = 0.6f;
        [Tooltip("A part also comes off once the shaking it has had adds up to this many times its From.")]
        public float WearToFall = 2.2f;
        [Tooltip("Speed (m/s) a part is thrown out from the vehicle with when it comes off.")]
        public float Kick = 1.6f;
        [Tooltip("A part weighs this (kg per m³ of its box), within 0.5 to 60 kg.")]
        public float Density = 110f;
        [Tooltip("Seconds a fallen part lies before it goes.")]
        public float PartLife = 300f;

        /// <summary>Panes broken and parts lost so far.</summary>
        public int PanesBroken { get; private set; }
        public int PartsLost { get; private set; }

        private sealed class Part
        {
            public Transform Root;
            public Renderer[] Renderers;
            public float From, Wear;
            public bool Gone;
        }

        private readonly List<Part> _parts = new List<Part>();
        private readonly List<Renderer> _glass = new List<Renderer>();
        private readonly Queue<GameObject> _shards = new Queue<GameObject>();
        private Collider[] _own;
        private Rigidbody _body;
        private VehicleElectrics _electrics;
        private VehicleAudio _audio;
        private VehicleDamage _damage;
        private bool _found;
        private static Mesh _shardMesh;

        /// <summary>Debris lies on the vehicles' layer, which the wheels' ground probes leave out, so no wheel rides on a shard.</summary>
        private static int DebrisLayer { get { int l = LayerMask.NameToLayer("Vehicle"); return l >= 0 ? l : 2; } }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _electrics = GetComponent<VehicleElectrics>();
            _audio = GetComponent<VehicleAudio>();
            _damage = GetComponent<VehicleDamage>();
        }

        private Transform ModelRoot()
        {
            var rig = GetComponent<VehicleRig>();
            return rig != null && rig.Model != null ? rig.Model : transform;
        }

        private static bool IsGlass(Material m)
        {
            if (m == null) return false;
            string n = m.name;
            if (n.StartsWith("M_", StringComparison.Ordinal)) n = n.Substring(2);      // the glass the model builder swaps in is M_glass
            return n.StartsWith("glass", StringComparison.OrdinalIgnoreCase) || n.StartsWith("mirror", StringComparison.OrdinalIgnoreCase);
        }

        private static string Bare(string name) => name.StartsWith("p_", StringComparison.Ordinal) ? name.Substring(2) : name;

        private void Find()
        {
            _found = true;
            _own = GetComponentsInChildren<Collider>(true);
            Transform root = ModelRoot();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string nm = r.name;
                if (nm.StartsWith("lens_", StringComparison.Ordinal) || nm.StartsWith("bulb_", StringComparison.Ordinal) || nm.Contains("instrument")
                    || nm.Contains("gauge") || VehicleMudDeposits.InCab(nm)) continue;   // the dials' glass is inside, out of a crash's reach
                foreach (Material m in r.sharedMaterials)
                    if (IsGlass(m)) { _glass.Add(r); break; }
            }
            // Loose parts, outermost first: a part inside another goes with it and is not one of its own.
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                float from = From(t.name);
                if (from <= 0f) continue;
                bool inside = false;
                for (Transform up = t.parent; up != null && up != root; up = up.parent)
                    if (From(up.name) > 0f) { inside = true; break; }
                if (inside) continue;
                Renderer[] rends = t.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;
                _parts.Add(new Part { Root = t, Renderers = rends, From = from });
            }
        }

        /// <summary>The hit it takes to knock off a part by this name, or 0 if it stays on.</summary>
        private float From(string name)
        {
            string bare = Bare(name);
            foreach (string f in Fixed)
                if (bare.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) return 0f;
            foreach (Loose l in Parts)
                if (!string.IsNullOrEmpty(l.Prefix) && bare.StartsWith(l.Prefix, StringComparison.Ordinal)) return l.From;
            return 0f;
        }

        /// <summary>
        /// A hit at <paramref name="at"/>, pushing in along <paramref name="inward"/>, at <paramref name="closing"/> m/s,
        /// this vehicle taking <paramref name="share"/> of it (as for dents).
        /// </summary>
        public void Hit(Vector3 at, Vector3 inward, float closing, float share)
        {
            if (!_found) Find();
            if (closing >= GlassFrom) BreakGlass(at, Mathf.Min(GlassReachMax, GlassReach + GlassReachPerMs * (closing - GlassFrom)), closing);
            float severity = closing * share;
            foreach (Part p in _parts)
            {
                if (p.Gone || p.Root == null) continue;
                if (!Near(p, at, PartReach, out float d)) continue;
                float hit = severity * (1f - 0.5f * d / Mathf.Max(0.01f, PartReach));
                p.Wear += hit;
                if (hit >= p.From || p.Wear >= p.From * WearToFall) Detach(p, inward);
            }
        }

        private static bool Near(Part p, Vector3 at, float reach, out float distance)
        {
            float best = float.MaxValue;
            foreach (Renderer r in p.Renderers)
                if (r != null) best = Mathf.Min(best, r.bounds.SqrDistance(at));
            distance = Mathf.Sqrt(best);
            return best <= reach * reach;
        }

        // ------------------------------------------------------------------ glass

        private void BreakGlass(Vector3 at, float reach, float closing)
        {
            float r2 = reach * reach;
            int panes = 0;
            foreach (Renderer r in _glass)
            {
                if (r == null || !r.enabled || r.bounds.SqrDistance(at) > r2) continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                // Work on this vehicle's own copy (the dents may already have made one; if not, make one).
                if (!mesh.name.EndsWith("_dented", StringComparison.Ordinal) && !mesh.name.EndsWith("_broken", StringComparison.Ordinal))
                {
                    mesh = Instantiate(mesh);
                    mesh.name = mf.sharedMesh.name + "_broken";
                    mf.sharedMesh = mesh;
                }
                Material[] mats = r.sharedMaterials;
                Vector3[] verts = mesh.vertices;
                Transform tf = r.transform;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    if (!IsGlass(mats[s])) continue;
                    int[] tris = mesh.GetTriangles(s);
                    if (tris.Length == 0) continue;
                    int kept = Shatter(tris, verts, tf, at, r2, mats[s], ref panes);
                    if (kept == tris.Length) continue;
                    var keep = new int[kept];
                    Array.Copy(tris, keep, kept);
                    mesh.SetTriangles(keep, s, true);
                }
            }
            if (panes == 0) return;
            PanesBroken += panes;
            if (_audio != null) _audio.Glass(at, Mathf.Clamp01((closing - GlassFrom) / 8f));
        }

        /// <summary>
        /// Break the panes of one glass sub-mesh that come within reach of the hit: the triangles kept are moved to the
        /// front of <paramref name="tris"/> and their count returned. A pane is a set of triangles joined by shared corners.
        /// </summary>
        private int Shatter(int[] tris, Vector3[] verts, Transform tf, Vector3 at, float r2, Material glass, ref int panes)
        {
            int n = tris.Length / 3;
            // Join triangles that share a corner (by position: a seam's split vertices count as one corner).
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            var corner = new Dictionary<Vector3Int, int>(tris.Length);
            for (int k = 0; k < tris.Length; k++)
            {
                Vector3 v = verts[tris[k]] * 2000f;
                var key = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
                if (corner.TryGetValue(key, out int other)) { int a = Root(other), b = Root(k / 3); if (a != b) parent[a] = b; }
                else corner[key] = k / 3;
            }
            // A pane breaks if any corner of it is within reach.
            var broken = new HashSet<int>();
            for (int k = 0; k < tris.Length; k++)
                if ((tf.TransformPoint(verts[tris[k]]) - at).sqrMagnitude <= r2) broken.Add(Root(k / 3));
            if (broken.Count == 0) return tris.Length;

            var area = new Dictionary<int, float>();
            var centre = new Dictionary<int, Vector3>();
            int kept = 0;
            for (int t = 0; t < n; t++)
            {
                int root = Root(t);
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                if (!broken.Contains(root))
                {
                    tris[kept++] = i0; tris[kept++] = i1; tris[kept++] = i2;
                    continue;
                }
                Vector3 a = tf.TransformPoint(verts[i0]), b = tf.TransformPoint(verts[i1]), c = tf.TransformPoint(verts[i2]);
                float w = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                area[root] = (area.TryGetValue(root, out float sa) ? sa : 0f) + w;
                centre[root] = (centre.TryGetValue(root, out Vector3 sc) ? sc : Vector3.zero) + (a + b + c) / 3f * w;
            }
            foreach (int root in broken)
            {
                panes++;
                // A slab of glass counts both faces: half its surface is the pane.
                float a = area.TryGetValue(root, out float sa) ? sa * 0.5f : 0f;
                Vector3 c = a > 0f ? centre[root] / (a * 2f) : at;
                int count = Mathf.Clamp(Mathf.RoundToInt(a * ShardsPerM2), 3, 14);
                float spread = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(a, 0.01f)) * 0.5f, 0.08f, 0.6f);
                for (int s = 0; s < count; s++) Shard(c + UnityEngine.Random.insideUnitSphere * spread, glass);
            }
            return kept;
        }

        private void Shard(Vector3 at, Material glass)
        {
            while (_shards.Count >= Mathf.Max(1, MaxShards))
            {
                GameObject old = _shards.Dequeue();
                if (old != null) Destroy(old);
            }
            var go = new GameObject("glass_shard") { layer = DebrisLayer };       // the wheels do not ride on it
            go.transform.SetPositionAndRotation(at, UnityEngine.Random.rotationUniform);
            float size = UnityEngine.Random.Range(0.025f, 0.075f);
            go.transform.localScale = new Vector3(size, size * UnityEngine.Random.Range(0.6f, 1.4f), size);
            go.AddComponent<MeshFilter>().sharedMesh = ShardMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glass;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1f, 1f, 0.15f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.02f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.5f;
            Vector3 v = _body != null ? _body.GetPointVelocity(at) : Vector3.zero;
            rb.linearVelocity = v + UnityEngine.Random.insideUnitSphere * 1.2f + Vector3.up * 0.4f;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 12f;
            Ignore(col);
            _shards.Enqueue(go);
            Destroy(go, ShardLife * UnityEngine.Random.Range(0.8f, 1.2f));
        }

        /// <summary>A thin, ragged sliver of glass, one unit across.</summary>
        private static Mesh ShardMesh()
        {
            if (_shardMesh != null) return _shardMesh;
            const float h = 0.04f;
            var top = new[] { new Vector3(-0.5f, -0.4f, h), new Vector3(0.45f, -0.5f, h), new Vector3(0.1f, 0.55f, h) };
            var v = new List<Vector3>();
            var t = new List<int>();
            // Front and back faces.
            v.AddRange(top);
            foreach (Vector3 p in top) v.Add(new Vector3(p.x, p.y, -h));
            t.AddRange(new[] { 0, 2, 1, 3, 4, 5 });
            // The three edges.
            for (int e = 0; e < 3; e++)
            {
                int a = e, b = (e + 1) % 3, at = v.Count;
                v.Add(v[a]); v.Add(v[b]); v.Add(v[b + 3]); v.Add(v[a + 3]);
                t.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            }
            _shardMesh = new Mesh { name = "glass_shard" };
            _shardMesh.SetVertices(v);
            _shardMesh.SetTriangles(t, 0);
            _shardMesh.RecalculateNormals();
            _shardMesh.RecalculateBounds();
            return _shardMesh;
        }

        // ------------------------------------------------------------------ parts

        private void Detach(Part p, Vector3 inward)
        {
            p.Gone = true;
            PartsLost++;
            Transform part = p.Root;

            Bounds world = new Bounds(part.position, Vector3.zero);
            bool first = true;
            foreach (Renderer r in p.Renderers)
            {
                if (r == null) continue;
                if (first) { world = r.bounds; first = false; } else world.Encapsulate(r.bounds);
            }
            // Lamps on it are broken, and their light goes out with them.
            if (_electrics != null) _electrics.BreakNear(world.center, world.extents.magnitude);
            foreach (Light l in part.GetComponentsInChildren<Light>(true)) Destroy(l);
            if (_damage != null) _damage.Forget(part);
            // Glass on it is no longer this vehicle's to break.
            _glass.RemoveAll(r => r == null || r.transform.IsChildOf(part));

            Vector3 velocity = _body != null ? _body.GetPointVelocity(world.center) : Vector3.zero;
            part.SetParent(null, true);
            foreach (Transform t in part.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DebrisLayer;   // the wheels do not ride on it

            // A box round it, in its own frame.
            Bounds local = new Bounds();
            first = true;
            foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 inPart = part.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (first) { local = new Bounds(inPart, Vector3.zero); first = false; } else local.Encapsulate(inPart);
                }
            }
            var box = part.gameObject.AddComponent<BoxCollider>();
            box.center = local.center;
            box.size = Vector3.Max(local.size, Vector3.one * 0.03f);
            Ignore(box);

            Vector3 s = Vector3.Scale(box.size, part.lossyScale);
            var rb = part.gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(Mathf.Abs(s.x * s.y * s.z) * Density, 0.5f, 60f);
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.linearVelocity = velocity - inward.normalized * Kick + UnityEngine.Random.insideUnitSphere * 0.5f;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 4f;
            Destroy(part.gameObject, PartLife);
        }

        /// <summary>Debris does not collide with the vehicle it came from.</summary>
        private void Ignore(Collider c)
        {
            if (_own == null) return;
            foreach (Collider o in _own)
                if (o != null && o != c) Physics.IgnoreCollision(c, o, true);
        }
    }
}
