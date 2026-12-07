using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Breaker.Vehicle
{
    // The body's mud: a skin per part that follows the panel and wraps its edges. Spec: design/quick-specs/mud-skin-2026-12-07.md.
    public sealed partial class VehicleMudDeposits
    {
        [Header("The body's mud skin")]
        [Tooltip("Longest edge of the skin (m): finer gives rounder splashes and more vertices.")]
        public float SkinEdge = 0.06f;
        [Tooltip("Most skin vertices on this vehicle; its parts share them by area.")]
        public int SkinVertexBudget = 45000;
        [Tooltip("How far a clean skin lies under the paint (m).")]
        public float SkinBury = 0.003f;
        [Tooltip("Thickness of the coat per unit of mud on a landing point.")]
        public float CoatPerAmount = 0.45f;
        [Tooltip("Thickest the coat gets (m).")]
        public float MaxCoat = 0.045f;
        [Tooltip("How much overlapping splashes add to the thickest of them (0: none, 1: all).")]
        [Range(0f, 1f)] public float OverlapShare = 0.35f;
        [Tooltip("How far round an edge mud may wrap: the cosine between the skin's face and the landing point's (−0.3 ≈ 107°). Never through to the back of a thin panel.")]
        [Range(-0.8f, 0.5f)] public float WrapLimit = -0.3f;
        [Tooltip("Fastest a part's skin is redrawn (s) while mud lands on it; drying alone redraws it once a second.")]
        public float SkinRefresh = 0.1f;
        [Tooltip("Parts redrawn at most per frame.")]
        public int SkinsPerFrame = 3;
        [Tooltip("Length of the line that tells whether a face is open to the outside (m).")]
        public float OpenReach = 2f;

        private sealed class Skin
        {
            public Transform Part;
            public Renderer PartRenderer;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3[] Rest, Base, Normal, Out;
            public int[] Tris;
            public int[] InfStart, InfSite;
            public float[] InfDist;                 // metres, already divided by the splash's lobe there
            public int[] Sites;                     // the landing points on this part
            public float Scale;
            public bool Wet, Dirty, WetDirty;
            public float Last = -10f;
        }

        private Skin[] _skins = Array.Empty<Skin>();
        private int _skinCursor;
        private float[] _coatR = Array.Empty<float>(), _coatH = Array.Empty<float>();

        /// <summary>
        /// Builds a skin for each part from the triangles mud can reach on it (<paramref name="eligible"/>: index triples
        /// into the part's mesh): welded, split down to <see cref="SkinEdge"/>, and each vertex told which landing points
        /// can reach it.
        /// </summary>
        private void BuildSkins(List<MeshFilter> parts, List<int>[] eligible, float[] area)
        {
            float total = 0f;
            for (int p = 0; p < parts.Count; p++) total += area[p];
            _skins = new Skin[parts.Count];
            var onPart = new List<int>[parts.Count];
            for (int p = 0; p < parts.Count; p++) onPart[p] = new List<int>();
            for (int s = _chassisStart; s < _sites.Length; s++) if (_sites[s].Skin >= 0) onPart[_sites[s].Skin].Add(s);
            for (int p = 0; p < parts.Count; p++)
            {
                if (eligible[p] == null || eligible[p].Count == 0 || onPart[p].Count == 0) continue;
                int cap = Mathf.Max(600, Mathf.RoundToInt(SkinVertexBudget * area[p] / Mathf.Max(1e-4f, total)));
                _skins[p] = BuildSkin(parts[p], eligible[p], onPart[p].ToArray(), cap);
            }
            _coatR = new float[_sites.Length];
            _coatH = new float[_sites.Length];
        }

        private Skin BuildSkin(MeshFilter part, List<int> tris, int[] sites, int cap)
        {
            Transform tf = part.transform;
            float scale = Mathf.Max(1e-4f, tf.lossyScale.x);
            var verts = new List<Vector3>();
            part.sharedMesh.GetVertices(verts);

            // Welded: one vertex per point, so the coat has no cracks where the model has a hard edge. Two faces back to
            // back (a panel's two sides) keep a vertex each.
            var pos = new List<Vector3>(tris.Count);
            var acc = new List<Vector3>(tris.Count);
            var index = new List<int>(tris.Count);
            var at = new Dictionary<Vector3Int, List<int>>(tris.Count);
            for (int k = 0; k + 2 < tris.Count; k += 3)
            {
                Vector3 a = verts[tris[k]], b = verts[tris[k + 1]], c = verts[tris[k + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                Vector3 fn = face.normalized;
                foreach (Vector3 v in new[] { a, b, c })
                {
                    Vector3 q = v * (10000f * scale);
                    var key = new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z));
                    if (!at.TryGetValue(key, out List<int> list)) at[key] = list = new List<int>(2);
                    int w = -1;
                    foreach (int j in list) if (Vector3.Dot(acc[j].normalized, fn) > -0.2f) { w = j; break; }
                    if (w < 0) { w = pos.Count; pos.Add(v); acc.Add(Vector3.zero); list.Add(w); }
                    acc[w] += face;
                    index.Add(w);
                }
            }
            var normals = new List<Vector3>(acc.Count);
            foreach (Vector3 n in acc) normals.Add(n.normalized);
            var mesh = new Mesh { name = "MudSkin_" + part.name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(pos);
            mesh.SetNormals(normals);
            mesh.SetTriangles(index, 0);
            MeshRefine.Split(mesh, SkinEdge / scale, Mathf.Max(cap, pos.Count));

            var skin = new Skin { Part = tf, PartRenderer = part.GetComponent<Renderer>(), Mesh = mesh, Scale = scale, Sites = sites, Dirty = true };
            skin.Rest = mesh.vertices;
            skin.Base = (Vector3[])skin.Rest.Clone();
            skin.Tris = mesh.triangles;
            skin.Normal = new Vector3[skin.Rest.Length];
            FaceNormals(skin.Base, skin.Tris, skin.Normal);
            skin.Out = new Vector3[skin.Rest.Length];
            for (int v = 0; v < skin.Out.Length; v++) skin.Out[v] = skin.Base[v] - skin.Normal[v] * (SkinBury / scale);

            // Box-mapped texture, half a metre a tile, from the side each vertex faces.
            var uv = new Vector2[skin.Rest.Length];
            for (int v = 0; v < uv.Length; v++)
            {
                Vector3 n = skin.Normal[v], p = skin.Rest[v] * (scale * 2f);
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                uv[v] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            }
            mesh.vertices = skin.Out;
            mesh.normals = skin.Normal;
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.MarkDynamic();
            Influences(skin);

            // "mudskin": skipped by the dents (they press it themselves, through Dented) and not one of VehicleMud's clumps.
            var go = new GameObject("mudskin") { layer = part.gameObject.layer };
            go.transform.SetParent(tf, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _dry;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.enabled = false;
            skin.Renderer = mr;
            return skin;
        }

        /// <summary>For each skin vertex, the landing points whose splash can reach it, and how far (over its lobe).</summary>
        private void Influences(Skin skin)
        {
            int n = skin.Rest.Length;
            float scale = skin.Scale, cell = 0.25f / scale;
            var grid = new Dictionary<Vector3Int, List<int>>();
            foreach (int s in skin.Sites)
            {
                Vector3 q = _sites[s].Local / cell;
                var key = new Vector3Int(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y), Mathf.FloorToInt(q.z));
                if (!grid.TryGetValue(key, out List<int> list)) grid[key] = list = new List<int>(4);
                list.Add(s);
            }
            var start = new int[n + 1];
            var site = new List<int>(n * 6);
            var dist = new List<float>(n * 6);
            Vector3 up = skin.Part.InverseTransformDirection(transform.up), side = skin.Part.InverseTransformDirection(transform.right);
            for (int v = 0; v < n; v++)
            {
                start[v] = site.Count;
                Vector3 p = skin.Rest[v], q = p / cell;
                int cx = Mathf.FloorToInt(q.x), cy = Mathf.FloorToInt(q.y), cz = Mathf.FloorToInt(q.z);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!grid.TryGetValue(new Vector3Int(cx + dx, cy + dy, cz + dz), out List<int> list)) continue;
                            foreach (int s in list)
                            {
                                ref Site st = ref _sites[s];
                                Vector3 d = (p - st.Local) * scale;
                                float m = d.magnitude, reach = st.Size * 2.8f * 1.3f;
                                if (m >= reach) continue;
                                if (Vector3.Dot(skin.Normal[v], st.Normal) < WrapLimit) continue;    // round an edge, not through a panel
                                // The splash's rim wobbles in three lobes, set by the point's own spin.
                                Vector3 t1 = Quaternion.AngleAxis(st.Spin, st.Normal) * Vector3.Cross(st.Normal, Mathf.Abs(Vector3.Dot(st.Normal, up)) < 0.9f ? up : side).normalized;
                                Vector3 t2 = Vector3.Cross(st.Normal, t1);
                                float th = Mathf.Atan2(Vector3.Dot(d, t2), Vector3.Dot(d, t1));
                                float p1 = st.Spin * 0.0349f, p2 = st.Spin * 0.0911f + 1.3f, p3 = st.Spin * 0.1513f + 2.9f;
                                float lobe = 1f + 0.16f * Mathf.Sin(3f * th + p1) + 0.09f * Mathf.Sin(5f * th + p2) + 0.04f * Mathf.Sin(7f * th + p3);
                                site.Add(s);
                                dist.Add(m / lobe);
                            }
                        }
            }
            start[n] = site.Count;
            skin.InfStart = start;
            skin.InfSite = site.ToArray();
            skin.InfDist = dist.ToArray();
        }

        /// <summary>Area-weighted vertex normals of a welded mesh.</summary>
        private static void FaceNormals(Vector3[] pos, int[] tris, Vector3[] normals)
        {
            Array.Clear(normals, 0, normals.Length);
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                Vector3 f = Vector3.Cross(pos[tris[k + 1]] - pos[tris[k]], pos[tris[k + 2]] - pos[tris[k]]);
                normals[tris[k]] += f; normals[tris[k + 1]] += f; normals[tris[k + 2]] += f;
            }
            for (int v = 0; v < normals.Length; v++) normals[v] = normals[v].normalized;
        }

        /// <summary>After the chassis points are updated: mark the parts whose mud changed, and redraw a few of those due.</summary>
        private void UpdateSkins()
        {
            if (_skins.Length == 0) return;
            for (int s = _chassisStart; s < _sites.Length; s++)
            {
                ref Site st = ref _sites[s];
                if (st.Skin < 0 || _skins[st.Skin] == null) continue;
                if (Mathf.Abs(st.Amount - st.DrawnAmount) > 0.0005f) _skins[st.Skin].Dirty = true;
                else if (st.Amount > 0f && Mathf.Abs(st.Wet - st.DrawnWet) > 0.05f) _skins[st.Skin].WetDirty = true;
            }
            float now = Time.time;
            int left = Mathf.Max(1, SkinsPerFrame);
            for (int k = 0; k < _skins.Length && left > 0; k++)
            {
                int i = (_skinCursor + k) % _skins.Length;
                Skin skin = _skins[i];
                if (skin == null || skin.Part == null) continue;
                bool due = (skin.Dirty && now - skin.Last >= SkinRefresh) || (skin.WetDirty && now - skin.Last >= 1f);
                if (!due) continue;
                Redraw(skin);
                skin.Last = now;
                left--;
                _skinCursor = (i + 1) % _skins.Length;
            }
        }

        private void Redraw(Skin skin)
        {
            foreach (int s in skin.Sites)
            {
                ref Site st = ref _sites[s];
                st.DrawnAmount = st.Amount;
                st.DrawnWet = st.Wet;
                _coatR[s] = st.Size * (1.1f + Mathf.Min(1.7f, st.Amount * 40f));
                _coatH[s] = st.Amount > 0f ? st.Amount * CoatPerAmount + 0.002f : 0f;
            }
            skin.Dirty = skin.WetDirty = false;
            float inv = 1f / skin.Scale, coat = 0f, wetCoat = 0f;
            bool any = false;
            int[] start = skin.InfStart, site = skin.InfSite;
            float[] dist = skin.InfDist;
            for (int v = 0; v < skin.Base.Length; v++)
            {
                float most = 0f, sum = 0f, wet = 0f;
                for (int k = start[v]; k < start[v + 1]; k++)
                {
                    int s = site[k];
                    float h = _coatH[s];
                    if (h <= 0f) continue;
                    float x = dist[k] / _coatR[s];
                    if (x >= 1f) continue;
                    float c = h * (1f - SmoothStep(0.5f, 1f, x));
                    if (c > most) most = c;
                    sum += c;
                    wet += c * _sites[s].Wet;
                }
                float t = Mathf.Min(MaxCoat, most + OverlapShare * (sum - most));
                float off = t > 0.0002f ? Mathf.Max(t, 0.0015f) : -SkinBury;
                if (t > 0.0002f) { any = true; coat += sum; wetCoat += wet; }
                skin.Out[v] = skin.Base[v] + skin.Normal[v] * (off * inv);
            }
            if (skin.Renderer.enabled != any) skin.Renderer.enabled = any;
            if (!any) return;
            // Wet or dry by most of the mud on the part, as the tyres' coat (some give either way, so it does not flicker).
            bool wetNow = wetCoat / Mathf.Max(1e-6f, coat) > (skin.Wet ? 0.35f : 0.55f);
            if (wetNow != skin.Wet || skin.Renderer.sharedMaterial == null) { skin.Wet = wetNow; skin.Renderer.sharedMaterial = wetNow ? _wet : _dry; }
            skin.Mesh.vertices = skin.Out;
            skin.Mesh.RecalculateNormals();
            skin.Mesh.RecalculateBounds();
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>A dent (from <see cref="VehicleDamage"/>): the skin under it is pressed exactly as the panel is, so the mud stays on the metal.</summary>
        internal void Dented(VehicleDamage damage, Vector3 at, Vector3 inward, float depth, float radius)
        {
            if (!Active) return;
            float r2 = radius * radius;
            foreach (Skin skin in _skins)
            {
                if (skin == null || skin.Part == null) continue;
                if (skin.PartRenderer != null && skin.PartRenderer.bounds.SqrDistance(at) > r2) continue;
                bool moved = false;
                for (int v = 0; v < skin.Base.Length; v++)
                    if (damage.Press(skin.Part, ref skin.Base[v], skin.Rest[v], at, inward, depth, radius)) moved = true;
                if (!moved) continue;
                FaceNormals(skin.Base, skin.Tris, skin.Normal);
                skin.Dirty = true;
                skin.Last = -10f;
                if (!skin.Renderer.enabled)
                {
                    // Clean: keep the hidden skin under the dented paint.
                    for (int v = 0; v < skin.Out.Length; v++) skin.Out[v] = skin.Base[v] - skin.Normal[v] * (SkinBury / skin.Scale);
                    skin.Mesh.vertices = skin.Out;
                    skin.Mesh.RecalculateBounds();
                }
            }
        }

        private void DestroySkins()
        {
            foreach (Skin skin in _skins)
                if (skin != null && skin.Mesh != null) Destroy(skin.Mesh);
        }
    }
}
