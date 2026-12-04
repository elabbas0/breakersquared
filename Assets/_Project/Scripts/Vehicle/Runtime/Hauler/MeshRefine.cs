using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Splits a mesh's long edges until none is longer than a given length, so it can be bent smoothly (a dent needs
    /// vertices to bend). Each edge is split at its middle once, whichever triangles share it, so no cracks open; a
    /// UV seam (two vertex pairs at the same points) is split at the same points on both sides. Positions, normals,
    /// tangents, colours and every UV channel are carried over. Spec: design/quick-specs/handling-and-wild-ground-2026-12-04.md.
    /// </summary>
    public static class MeshRefine
    {
        /// <summary>Refine <paramref name="mesh"/> in place: up to six passes, stopping before it would pass <paramref name="cap"/> vertices.</summary>
        public static void Split(Mesh mesh, float maxEdge, int cap)
        {
            if (mesh == null || maxEdge <= 0f) return;
            var pos = new List<Vector3>(); mesh.GetVertices(pos);
            var nrm = new List<Vector3>(); mesh.GetNormals(nrm);
            var tan = new List<Vector4>(); mesh.GetTangents(tan);
            var col = new List<Color>(); mesh.GetColors(col);
            var uvs = new List<Vector4>[4];
            for (int c = 0; c < 4; c++)
            {
                if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + c)) continue;
                uvs[c] = new List<Vector4>();
                mesh.GetUVs(c, uvs[c]);
            }
            int subs = mesh.subMeshCount;
            var tris = new List<int>[subs];
            for (int s = 0; s < subs; s++) tris[s] = new List<int>(mesh.GetTriangles(s));

            float max2 = maxEdge * maxEdge;
            bool any = false;
            for (int pass = 0; pass < 6; pass++)
            {
                var mid = new Dictionary<long, int>();
                bool split = false;
                for (int s = 0; s < subs && pos.Count < cap; s++)
                {
                    List<int> t = tris[s];
                    var next = new List<int>(t.Count * 2);
                    for (int k = 0; k + 2 < t.Count; k += 3)
                    {
                        int a = t[k], b = t[k + 1], c = t[k + 2];
                        int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                        int n = (ab >= 0 ? 1 : 0) + (bc >= 0 ? 1 : 0) + (ca >= 0 ? 1 : 0);
                        if (n == 0) { next.Add(a); next.Add(b); next.Add(c); continue; }
                        split = true;
                        if (n == 3)
                        {
                            Tri(next, a, ab, ca); Tri(next, ab, b, bc); Tri(next, ca, bc, c); Tri(next, ab, bc, ca);
                            continue;
                        }
                        // Turn the triangle so its first edge is split and, with two splits, its second too.
                        for (int r = 0; r < 3 && !(ab >= 0 && (n == 1 || bc >= 0)); r++)
                        {
                            (a, b, c) = (b, c, a);
                            (ab, bc, ca) = (bc, ca, ab);
                        }
                        if (n == 1) { Tri(next, a, ab, c); Tri(next, ab, b, c); }
                        else { Tri(next, ab, b, bc); Tri(next, a, ab, bc); Tri(next, a, bc, c); }
                    }
                    tris[s] = next;
                }
                if (!split) break;
                any = true;

                int Mid(int i, int j)
                {
                    if ((pos[i] - pos[j]).sqrMagnitude <= max2) return -1;
                    long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
                    if (mid.TryGetValue(key, out int m)) return m;
                    if (pos.Count >= cap) return -1;
                    m = pos.Count;
                    pos.Add((pos[i] + pos[j]) * 0.5f);
                    if (nrm.Count > 0) nrm.Add((nrm[i] + nrm[j]).normalized);
                    if (tan.Count > 0) { Vector4 tv = (tan[i] + tan[j]) * 0.5f; Vector3 d = ((Vector3)tv).normalized; tan.Add(new Vector4(d.x, d.y, d.z, tan[i].w)); }
                    if (col.Count > 0) col.Add((col[i] + col[j]) * 0.5f);
                    for (int c = 0; c < 4; c++) if (uvs[c] != null) uvs[c].Add((uvs[c][i] + uvs[c][j]) * 0.5f);
                    mid[key] = m;
                    return m;
                }
            }
            if (!any) return;

            if (pos.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(pos);
            if (nrm.Count == pos.Count) mesh.SetNormals(nrm);
            if (tan.Count == pos.Count) mesh.SetTangents(tan);
            if (col.Count == pos.Count) mesh.SetColors(col);
            for (int c = 0; c < 4; c++) if (uvs[c] != null && uvs[c].Count == pos.Count) mesh.SetUVs(c, uvs[c]);
            for (int s = 0; s < subs; s++) mesh.SetTriangles(tris[s], s, false);
            mesh.RecalculateBounds();
        }

        private static void Tri(List<int> into, int a, int b, int c)
        {
            into.Add(a); into.Add(b); into.Add(c);
        }
    }
}
