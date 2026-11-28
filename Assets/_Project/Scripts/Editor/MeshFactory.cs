using System.Collections.Generic;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>Procedural meshes for test geometry (rocks, wedges). Editor-only.</summary>
    public static class MeshFactory
    {
        /// <summary>Lumpy rock: subdivided icosahedron with value-noise displacement, unit-ish radius.</summary>
        public static Mesh Rock(int seed, float roughness = 0.35f)
        {
            var rng = new System.Random(seed);
            List<Vector3> verts;
            List<int> tris;
            Icosphere(1, out verts, out tris);

            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            Vector3 squash = new Vector3(
                0.8f + (float)rng.NextDouble() * 0.5f,
                0.55f + (float)rng.NextDouble() * 0.35f,
                0.8f + (float)rng.NextDouble() * 0.5f);
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 v = verts[i];
                float n = Mathf.PerlinNoise(ox + v.x * 1.7f + v.y * 0.6f, oy + v.z * 1.7f - v.y * 0.4f);
                float r = 1f + (n - 0.5f) * 2f * roughness;
                verts[i] = Vector3.Scale(v * r, squash);
            }

            // Flat-shaded (unshared vertices) so the facets read as rock.
            var fv = new Vector3[tris.Count];
            var fi = new int[tris.Count];
            for (int i = 0; i < tris.Count; i++) { fv[i] = verts[tris[i]]; fi[i] = i; }
            var mesh = new Mesh { name = "Rock_" + seed };
            mesh.vertices = fv;
            mesh.triangles = fi;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Triangular prism ramp: rises along +Z from height 0 at z=0 to <paramref name="height"/> at z=length.</summary>
        public static Mesh Wedge(float width, float length, float height)
        {
            float w = width * 0.5f;
            Vector3 a0 = new Vector3(-w, 0, 0), a1 = new Vector3(w, 0, 0);
            Vector3 b0 = new Vector3(-w, 0, length), b1 = new Vector3(w, 0, length);
            Vector3 c0 = new Vector3(-w, height, length), c1 = new Vector3(w, height, length);
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
            {
                int i = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2)
            {
                int i = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            Quad(a0, c0, c1, a1);   // slope
            Quad(a0, a1, b1, b0);   // bottom
            Quad(b0, b1, c1, c0);   // back face
            Tri(a0, b0, c0);        // left side
            Tri(a1, c1, b1);        // right side
            var mesh = new Mesh { name = $"Wedge_{width:0.#}x{length:0.#}x{height:0.##}" };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Icosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            tris = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                var next = new List<int>();
                List<Vector3> vv = verts;
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    vv.Add(((vv[a] + vv[b]) * 0.5f).normalized);
                    cache[key] = vv.Count - 1;
                    return vv.Count - 1;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
        }
    }
}
