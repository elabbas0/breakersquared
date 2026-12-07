using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// What grows and lies on a generated world: ground materials, trees, undergrowth, rocks.
    /// <para>The photographs are Poly Haven's (CC0; fetched by tools/assets/fetch_polyhaven.pl into
    /// ThirdParty/PolyHaven): ground, bark, and the twig and leaf sheets of their tree scans. Their tree models
    /// themselves are film assets of millions of polygons, so the trees are built here instead: a trunk and limbs as
    /// tapering tubes in real bark, the foliage as cards cut from those sheets, at three levels of detail, the
    /// farthest a few dozen triangles. Small things (fern, shrub, rocks, stump) are their models as they are.</para>
    /// Everything made is kept under Generated/Nature and reused; delete that folder to rebuild it.
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private const string PhDir = Root + "/ThirdParty/PolyHaven";
        private const string NatureDir = Root + "/Generated/Nature";

        public static bool NatureAssetsPresent => File.Exists($"{PhDir}/Textures/forrest_ground_01/forrest_ground_01_diff_1k.jpg");

        // ------------------------------------------------------------------ textures

        /// <summary>Decode an image file as it is, whatever its import settings. The caller destroys the texture.</summary>
        private static Texture2D Decode(string path)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!t.LoadImage(File.ReadAllBytes(path))) { Object.DestroyImmediate(t); return null; }
            return t;
        }

        private static Texture2D WritePng(string path, Color[] px, int w, int h, bool colour, bool cutout)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.sRGBTexture = colour;
                ti.alphaIsTransparency = cutout;
                if (cutout) { ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.35f; ti.wrapMode = TextureWrapMode.Clamp; }
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Texture2D NormalMap(string path)
        {
            if (!File.Exists(path)) return null;
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>HDRP's mask map (metal, occlusion, detail, smoothness) from Poly Haven's packed occlusion/roughness/metal.</summary>
        private static Texture2D MaskFromArm(string id)
        {
            // With the photograph of the surface height (displacement) to hand, it goes in the blue channel, where the
            // terrain reads it to blend layers by height. A mask made before that was fetched is left alone and a new one written beside it.
            string dispPath = $"{PhDir}/Textures/{id}/{id}_disp_1k.jpg";
            bool tall = File.Exists(dispPath);
            string outPath = $"{NatureDir}/Textures/{id}_{(tall ? "maskh" : "mask")}.png";
            if (File.Exists(outPath)) return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            Texture2D arm = Decode($"{PhDir}/Textures/{id}/{id}_arm_1k.jpg");
            if (arm == null) return null;
            Color[] px = arm.GetPixels();
            int w = arm.width, h = arm.height;
            Texture2D disp = tall ? Decode(dispPath) : null;
            Color[] high = disp != null && disp.width == w && disp.height == h ? disp.GetPixels() : null;
            for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].b, px[i].r, high != null ? high[i].r : 0.5f, 1f - px[i].g);
            if (disp != null) Object.DestroyImmediate(disp);
            Object.DestroyImmediate(arm);
            return WritePng(outPath, px, w, h, false, false);
        }

        /// <summary>
        /// A foliage sheet with its cut-out in the alpha channel. The sheets come with the cut-out as a separate image,
        /// or in the colour image's own alpha, or (where a sheet has neither) only as black round the twigs.
        /// </summary>
        private static Texture2D Cutout(string name, string colourPath, string alphaPath)
        {
            string outPath = $"{NatureDir}/Textures/{name}_cut.png";
            if (File.Exists(outPath)) return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            Texture2D colour = Decode(colourPath);
            if (colour == null) return null;
            Color[] px = colour.GetPixels();
            int w = colour.width, h = colour.height;
            Texture2D alpha = alphaPath != null ? Decode(alphaPath) : null;
            if (alpha != null && alpha.width == w && alpha.height == h)
            {
                Color[] a = alpha.GetPixels();
                for (int i = 0; i < px.Length; i++) px[i].a = a[i].r;
            }
            else
            {
                float mean = 0f;
                for (int i = 0; i < px.Length; i += 37) mean += px[i].a;
                if (mean / (px.Length / 37) > 0.97f)
                    for (int i = 0; i < px.Length; i++) px[i].a = Mathf.SmoothStep(0.03f, 0.11f, Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)));
            }
            if (alpha != null) Object.DestroyImmediate(alpha);
            Object.DestroyImmediate(colour);
            // What is cut away is black in these sheets, and at any distance the black bleeds into thin blades and
            // needles and turns them to soot. Give the cut-away part the colour of what is kept.
            double r = 0, g = 0, bl = 0, count = 0;
            for (int i = 0; i < px.Length; i++)
                if (px[i].a > 0.6f) { r += px[i].r; g += px[i].g; bl += px[i].b; count++; }
            if (count > 0)
            {
                var mean = new Color((float)(r / count), (float)(g / count), (float)(bl / count));
                for (int i = 0; i < px.Length; i++)
                    if (px[i].a < 0.6f) { float keep = px[i].a / 0.6f; px[i] = new Color(Mathf.Lerp(mean.r, px[i].r, keep), Mathf.Lerp(mean.g, px[i].g, keep), Mathf.Lerp(mean.b, px[i].b, keep), px[i].a); }
            }
            return WritePng(outPath, px, w, h, true, true);
        }

        private static Texture2D PhColour(string id) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{PhDir}/Textures/{id}/{id}_diff_1k.jpg");
        private static Texture2D PhNormal(string id) => NormalMap($"{PhDir}/Textures/{id}/{id}_nor_gl_1k.jpg");

        // ------------------------------------------------------------------ materials

        private static Material NatureMaterial(string name, Texture2D colour, Texture2D normal, Texture2D mask, Color tint, float smoothness, bool cutout, float tile = 1f)
        {
            string path = $"{NatureDir}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("HDRP/Lit")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", tint);
            if (colour != null) m.SetTexture("_BaseColorMap", colour);
            if (normal != null) { m.SetTexture("_NormalMap", normal); m.SetFloat("_NormalScale", 1f); }
            if (mask != null) { m.SetTexture("_MaskMap", mask); m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f); }
            else m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            foreach (string map in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) m.SetTextureScale(map, new Vector2(tile, tile));
            if (cutout)
            {
                m.SetFloat("_AlphaCutoffEnable", 1f);
                m.SetFloat("_AlphaCutoff", 0.35f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                // Neither mirrored nor flipped: these cards carry normals of their own (up for grass, outward from the
                // crown for boughs), and seen from behind a mirrored one points into the ground and the card goes black.
                m.SetFloat("_DoubleSidedNormalMode", 2f);
                m.SetVector("_DoubleSidedConstants", new Vector4(1f, 1f, 1f, 0f));
                m.SetFloat("_CullMode", 0f);
                m.SetFloat("_CullModeForward", 0f);
            }
            m.enableInstancing = true;
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A mud material from a photograph, for the mud fields and for what sticks to the trucks.</summary>
        private static Material PhotoMud(string name, Color tint, float wet, float tile)
        {
            if (!NatureAssetsPresent) return null;
            EnsureNatureFolders();
            Material m = NatureMaterial(name, PhColour("brown_mud_03"), PhNormal("brown_mud_03"), MaskFromArm("brown_mud_03"), tint, 0.2f, false, tile);
            m.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(0.02f, 0.10f, wet));
            m.SetFloat("_SmoothnessRemapMax", Mathf.Lerp(0.30f, 0.80f, wet));
            m.SetFloat("_NormalScale", 1.6f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void EnsureNatureFolders()
        {
            EnsureFolder(Root + "/Generated");
            foreach (string d in new[] { NatureDir, NatureDir + "/Textures", NatureDir + "/Materials", NatureDir + "/Prefabs", NatureDir + "/Layers" }) EnsureFolder(d);
        }

        private static TerrainLayer GroundLayer(string id, float tileMetres, Color tint)
        {
            string path = $"{NatureDir}/Layers/{id}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer { name = id };
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = PhColour(id);
            layer.normalMapTexture = PhNormal(id);
            layer.maskMapTexture = MaskFromArm(id);
            layer.tileSize = new Vector2(tileMetres, tileMetres);
            layer.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f);
            layer.normalScale = 1f;
            layer.metallic = 0f;
            layer.smoothness = 0.2f;
            // The photographs of wet ground are as smooth as glass in places; looking toward a low sun a whole yard
            // of it flares white. Ground is never that smooth for long.
            layer.maskMapRemapMin = new Vector4(0f, 0f, 0f, 0f);
            layer.maskMapRemapMax = new Vector4(1f, 1f, 1f, id == "brown_mud_03" ? 0.55f : 0.38f);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        // ------------------------------------------------------------------ building meshes

        private sealed class MeshBuf
        {
            public readonly List<Vector3> V = new List<Vector3>(4096), N = new List<Vector3>(4096);
            public readonly List<Vector2> Uv = new List<Vector2>(4096);
            public readonly List<int> Bark = new List<int>(4096), Leaf = new List<int>(8192);

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, Uv);
                m.subMeshCount = 2;
                m.SetTriangles(Bark, 0);
                m.SetTriangles(Leaf, 1);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>A tapering tube along a run of points: trunk, limb or twig.</summary>
        private static void Tube(MeshBuf b, IList<Vector3> pts, IList<float> radii, int sides, float vPerMetre)
        {
            int first = b.V.Count, rings = pts.Count;
            Vector3 x = Vector3.right;
            float run = 0f;
            for (int j = 0; j < rings; j++)
            {
                Vector3 t = (pts[Mathf.Min(rings - 1, j + 1)] - pts[Mathf.Max(0, j - 1)]).normalized;
                x = x - t * Vector3.Dot(x, t);
                if (x.sqrMagnitude < 1e-4f) x = Vector3.Cross(t, Vector3.forward);
                x.Normalize();
                Vector3 z = Vector3.Cross(x, t);
                if (j > 0) run += (pts[j] - pts[j - 1]).magnitude;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f;
                    Vector3 n = x * Mathf.Cos(a) + z * Mathf.Sin(a);
                    b.V.Add(pts[j] + n * radii[j]);
                    b.N.Add(n);
                    b.Uv.Add(new Vector2(k / (float)sides * 2f, run * vPerMetre));
                }
            }
            for (int j = 0; j < rings - 1; j++)
                for (int k = 0; k < sides; k++)
                {
                    int a = first + j * (sides + 1) + k, c = a + sides + 1;
                    b.Bark.Add(a); b.Bark.Add(c); b.Bark.Add(a + 1);
                    b.Bark.Add(a + 1); b.Bark.Add(c); b.Bark.Add(c + 1);
                }
        }

        /// <summary>
        /// A card of foliage: a strip from <paramref name="origin"/> along <paramref name="dir"/>, lying in the plane
        /// whose normal is <paramref name="face"/>, sagging under its own weight. It is lit as if it faced
        /// <paramref name="shade"/> all over, which is what makes a crown of flat cards read as a rounded mass.
        /// </summary>
        private static void Card(MeshBuf b, Vector3 origin, Vector3 dir, Vector3 face, float length, float width, Rect uv, Vector3 shade, int segments, float sag)
        {
            Vector3 right = Vector3.Cross(face, dir).normalized;
            int first = b.V.Count;
            for (int k = 0; k <= segments; k++)
            {
                float t = k / (float)segments;
                Vector3 p = origin + dir * (length * t) + Vector3.down * (sag * length * t * t);
                b.V.Add(p - right * (width * 0.5f)); b.N.Add(shade); b.Uv.Add(new Vector2(uv.xMin, Mathf.Lerp(uv.yMin, uv.yMax, t)));
                b.V.Add(p + right * (width * 0.5f)); b.N.Add(shade); b.Uv.Add(new Vector2(uv.xMax, Mathf.Lerp(uv.yMin, uv.yMax, t)));
            }
            for (int k = 0; k < segments; k++)
            {
                int a = first + k * 2;
                b.Leaf.Add(a); b.Leaf.Add(a + 2); b.Leaf.Add(a + 1);
                b.Leaf.Add(a + 1); b.Leaf.Add(a + 2); b.Leaf.Add(a + 3);
            }
        }

        /// <summary>A region of a 1024-pixel sheet (pixels, y down, as seen in an image viewer) as texture coordinates, its foot at the bottom.</summary>
        private static Rect Sheet(float x0, float y0, float x1, float y1) => new Rect(x0 / 1024f, 1f - y1 / 1024f, (x1 - x0) / 1024f, (y1 - y0) / 1024f);

        // Where the boughs are on each sheet (read off the images).
        private static readonly Rect[] FirBoughs = { Sheet(315, 405, 660, 800), Sheet(648, 462, 982, 852), Sheet(668, 38, 962, 382), Sheet(192, 44, 442, 322) };
        private static readonly Rect PineTwig = Sheet(32, 42, 228, 452);
        private static readonly Rect LeafSprig = Sheet(688, 38, 892, 692);
        private static readonly Rect[] GrassTufts = { Sheet(204, 758, 502, 906), Sheet(604, 772, 832, 882), Sheet(258, 902, 502, 1012), Sheet(588, 888, 802, 1016) };

        /// <summary>A spruce or fir: a straight trunk, whorls of drooping boughs from near the ground to the tip, narrowing to a point.</summary>
        private static Mesh FirMesh(int seed, float height, int lod)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var b = new MeshBuf();
            float baseR = 0.011f * height + 0.07f;
            int sides = lod == 0 ? 7 : lod == 1 ? 5 : 4, rings = lod == 0 ? 7 : 3;
            var pts = new List<Vector3>();
            var rad = new List<float>();
            for (int j = 0; j <= rings; j++) { float u = j / (float)rings; pts.Add(new Vector3(0f, height * u - (j == 0 ? 0.3f : 0f), 0f)); rad.Add(Mathf.Lerp(baseR * (j == 0 ? 1.5f : 1f), 0.015f, u)); }
            Tube(b, pts, rad, sides, 0.45f);

            float step = lod == 0 ? 1f : lod == 1 ? 1.45f : 5.5f, size = lod == 0 ? 1f : lod == 1 ? 1.55f : 2.1f;
            float y = height * 0.13f, turn = R() * 6.28f;
            while (y < height * 0.985f)
            {
                float u = y / height;
                int count = lod == 2 ? 3 : Mathf.RoundToInt(Mathf.Lerp(5.4f, 3f, u));
                float reach = (0.17f * height * Mathf.Pow(1f - u, 0.8f) + 0.3f) * size;
                float droop = Mathf.Lerp(28f, -12f, u) * Mathf.Deg2Rad;
                for (int k = 0; k < count; k++)
                {
                    float a = turn + (k + 0.3f * (R() - 0.5f)) / count * 6.28f;
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var around = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Vector3 dir = (outward * Mathf.Cos(droop) + Vector3.down * Mathf.Sin(droop)).normalized;
                    Vector3 from = new Vector3(0f, y + (R() - 0.5f) * 0.2f, 0f) + outward * (Mathf.Lerp(baseR, 0.02f, u) * 0.6f);
                    float len = reach * (0.82f + 0.36f * R());
                    Vector3 shade = (outward * 0.75f + Vector3.up * 0.6f).normalized;
                    Card(b, from, dir, Vector3.Cross(dir, around), len, len * 0.78f, FirBoughs[rng.Next(FirBoughs.Length)], shade, lod == 0 ? 2 : 1, 0.16f);
                    // Seen from the side a flat bough is a line: a second card on edge gives it depth.
                    if (lod == 0) Card(b, from, dir, around, len * 0.9f, len * 0.5f, FirBoughs[rng.Next(FirBoughs.Length)], shade, 1, 0.16f);
                }
                turn += 2.4f;
                y += Mathf.Lerp(0.6f, 0.3f, u) * step * (0.9f + 0.2f * R()) * (height / 20f);
            }
            return b.Build($"Fir_{seed}_L{lod}");
        }

        /// <summary>A pine: a long bare trunk, a little bent, carrying a ragged crown of limbs with tufts of needles at their ends.</summary>
        private static Mesh PineMesh(int seed, float height, int lod)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var b = new MeshBuf();
            float baseR = 0.012f * height + 0.08f;
            var lean = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * (0.09f * height);
            int sides = lod == 0 ? 7 : lod == 1 ? 5 : 4, rings = lod == 0 ? 7 : 3;
            Vector3 Trunk(float u) => lean * (u * u) + Vector3.up * (height * u);
            var pts = new List<Vector3>();
            var rad = new List<float>();
            for (int j = 0; j <= rings; j++) { float u = j / (float)rings; pts.Add(Trunk(u) - (j == 0 ? Vector3.up * 0.3f : Vector3.zero)); rad.Add(Mathf.Lerp(baseR * (j == 0 ? 1.5f : 1f), 0.03f, u)); }
            Tube(b, pts, rad, sides, 0.4f);

            int limbs = lod == 0 ? 16 : lod == 1 ? 13 : 6;
            float size = lod == 0 ? 1f : lod == 1 ? 1.5f : 2.2f;
            for (int i = 0; i < limbs; i++)
            {
                float u = Mathf.Lerp(0.52f, 0.98f, (i + R()) / limbs), a = R() * 6.28f, rise = Mathf.Lerp(10f, 55f, u) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (outward * Mathf.Cos(rise) + Vector3.up * Mathf.Sin(rise)).normalized;
                float len = height * Mathf.Lerp(0.20f, 0.07f, (u - 0.5f) * 2f) * (0.8f + 0.5f * R());
                Vector3 root = Trunk(u), tip = root + dir * len + Vector3.up * (len * 0.12f);
                if (lod < 2) Tube(b, new[] { root, root + dir * (len * 0.5f) + Vector3.up * (len * 0.03f), tip }, new[] { baseR * 0.22f * (1.2f - u), baseR * 0.13f, 0.012f }, lod == 0 ? 5 : 3, 0.6f);
                int tufts = lod == 0 ? 11 : lod == 1 ? 7 : 3;
                for (int k = 0; k < tufts; k++)
                {
                    Vector3 at = Vector3.Lerp(root, tip, 0.35f + 0.65f * (k / (float)tufts)) + Jitter(rng) * (0.3f * size);
                    Vector3 d = (dir + Jitter(rng) * 0.9f + Vector3.up * 0.25f).normalized;
                    Vector3 face = Vector3.Cross(d, Jitter(rng)).normalized;
                    float l = (1.25f + 0.7f * R()) * size * (height / 18f);
                    Card(b, at, d, face, l, l * 0.72f, PineTwig, ((at - Trunk(0.8f)).normalized * 0.7f + Vector3.up * 0.6f).normalized, 1, 0.05f);
                }
            }
            return b.Build($"Pine_{seed}_L{lod}");
        }

        private static Vector3 Jitter(System.Random rng) => new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 2f;

        /// <summary>A birch or other small broadleaf: a slim trunk dividing into rising limbs, the leaves in sprays about their ends.</summary>
        private static Mesh BroadleafMesh(int seed, float height, int lod)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var b = new MeshBuf();
            float baseR = 0.011f * height + 0.05f;
            var lean = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * (0.12f * height);
            int sides = lod == 0 ? 6 : 4, rings = lod == 0 ? 6 : 3;
            Vector3 Trunk(float u) => lean * (u * u) + Vector3.up * (height * 0.8f * u);
            var pts = new List<Vector3>();
            var rad = new List<float>();
            for (int j = 0; j <= rings; j++) { float u = j / (float)rings; pts.Add(Trunk(u) - (j == 0 ? Vector3.up * 0.3f : Vector3.zero)); rad.Add(Mathf.Lerp(baseR * (j == 0 ? 1.4f : 1f), 0.03f, u)); }
            Tube(b, pts, rad, sides, 0.5f);

            int limbs = lod == 0 ? 11 : lod == 1 ? 10 : 5;
            float size = lod == 0 ? 1f : lod == 1 ? 1.5f : 2.3f;
            Vector3 heart = Trunk(0.85f);
            for (int i = 0; i < limbs; i++)
            {
                float u = Mathf.Lerp(0.35f, 1f, (i + R()) / limbs), a = R() * 6.28f, rise = Mathf.Lerp(25f, 70f, u) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (outward * Mathf.Cos(rise) + Vector3.up * Mathf.Sin(rise)).normalized;
                float len = height * Mathf.Lerp(0.30f, 0.16f, u) * (0.8f + 0.4f * R());
                Vector3 root = Trunk(u), tip = root + dir * len;
                if (lod < 2) Tube(b, new[] { root, Vector3.Lerp(root, tip, 0.5f) + outward * (len * 0.06f), tip }, new[] { baseR * 0.35f * (1.15f - u), baseR * 0.16f, 0.01f }, lod == 0 ? 5 : 3, 0.6f);
                int sprays = lod == 0 ? 20 : lod == 1 ? 9 : 4;
                for (int k = 0; k < sprays; k++)
                {
                    Vector3 at = Vector3.Lerp(root, tip, 0.35f + 0.65f * R()) + Jitter(rng) * (0.5f * size);
                    Vector3 d = (dir * 0.4f + Jitter(rng) + Vector3.down * 0.35f).normalized;          // birch sprays hang
                    Vector3 face = Vector3.Cross(d, Jitter(rng)).normalized;
                    float l = (0.9f + 0.6f * R()) * size * (height / 12f);
                    Card(b, at, d, face, l, l * 0.42f, LeafSprig, ((at - heart).normalized * 0.8f + Vector3.up * 0.5f).normalized, 1, 0.08f);
                }
            }
            return b.Build($"Broadleaf_{seed}_L{lod}");
        }

        /// <summary>Undergrowth: sprays of leaves rising from one root.</summary>
        private static Mesh BushMesh(int seed, int lod)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var b = new MeshBuf();
            int sprays = lod == 0 ? 26 : 10;
            for (int k = 0; k < sprays; k++)
            {
                float a = R() * 6.28f, rise = Mathf.Lerp(20f, 80f, R()) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 d = (outward * Mathf.Cos(rise) + Vector3.up * Mathf.Sin(rise)).normalized;
                float l = (0.8f + 0.8f * R()) * (lod == 0 ? 1f : 1.5f);
                Card(b, outward * (0.15f * R()), d, Vector3.Cross(d, Jitter(rng)).normalized, l, l * 0.45f, LeafSprig, (outward * 0.6f + Vector3.up * 0.8f).normalized, 1, 0.25f);
            }
            return b.Build($"Bush_{seed}_L{lod}");
        }

        /// <summary>A tuft of grass: three cards standing through each other.</summary>
        private static Mesh GrassMesh()
        {
            var b = new MeshBuf();
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI / 3f + 0.2f;
                var along = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Card(b, -Vector3.up * 0.03f, Vector3.up, along, 0.55f, 0.95f, GrassTufts[k % GrassTufts.Length], Vector3.up, 1, 0f);
            }
            Mesh m = b.Build("GrassTuft");
            m.subMeshCount = 1;
            m.SetTriangles(b.Leaf, 0);
            return m;
        }

        // ------------------------------------------------------------------ the far forest

        /// <summary>
        /// A picture of a tree for its far stand-in: the mesh drawn from the side, here, triangle by triangle, with the
        /// foliage sheet's cut-out and a little light from above. No camera and no renderer are involved, so it comes
        /// out the same on every machine.
        /// </summary>
        private static Texture2D BakeImpostor(string name, Mesh mesh, string foliagePng, Color bark, Color leafTint)
        {
            string outPath = $"{NatureDir}/Textures/{name}_far.png";
            Texture2D sheet = Decode(foliagePng);
            if (sheet == null) return null;
            Color[] src = sheet.GetPixels();
            int sw = sheet.width, sh = sheet.height;
            Object.DestroyImmediate(sheet);
            const int w = 256, h = 512;
            Bounds b = mesh.bounds;
            float top = Mathf.Max(0.1f, b.max.y), half = Mathf.Max(0.1f, Mathf.Max(Mathf.Max(-b.min.x, b.max.x), Mathf.Max(-b.min.z, b.max.z)));
            var colour = new Color[w * h];
            var depth = new float[w * h];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.MinValue;
            Vector3[] v = mesh.vertices, nrm = mesh.normals;
            Vector2[] uv = mesh.uv;
            Vector3 light = new Vector3(0.35f, 0.8f, 0.5f).normalized;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] tris = mesh.GetTriangles(sub);
                bool leaf = sub == 1;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
                    Vector2 a = new Vector2((v[ia].x + half) / (2f * half) * w, v[ia].y / top * h), bb = new Vector2((v[ib].x + half) / (2f * half) * w, v[ib].y / top * h), c = new Vector2((v[ic].x + half) / (2f * half) * w, v[ic].y / top * h);
                    float area = (bb.x - a.x) * (c.y - a.y) - (bb.y - a.y) * (c.x - a.x);
                    if (Mathf.Abs(area) < 1e-4f) continue;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(bb.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(bb.x, c.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(bb.y, c.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(bb.y, c.y))));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = x + 0.5f, py = y + 0.5f;
                            float wa = ((bb.x - px) * (c.y - py) - (bb.y - py) * (c.x - px)) / area, wb = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area, wc = 1f - wa - wb;
                            if (wa < 0f || wb < 0f || wc < 0f) continue;
                            float z = v[ia].z * wa + v[ib].z * wb + v[ic].z * wc;
                            int p = y * w + x;
                            if (z <= depth[p]) continue;
                            Color col = bark;
                            if (leaf)
                            {
                                Vector2 q = uv[ia] * wa + uv[ib] * wb + uv[ic] * wc;
                                Color texel = src[Mathf.Clamp((int)(q.y * sh), 0, sh - 1) * sw + Mathf.Clamp((int)(q.x * sw), 0, sw - 1)];
                                if (texel.a < 0.35f) continue;
                                col = new Color(texel.r * leafTint.r, texel.g * leafTint.g, texel.b * leafTint.b);
                            }
                            Vector3 n = (nrm[ia] * wa + nrm[ib] * wb + nrm[ic] * wc).normalized;
                            float shade = (0.62f + 0.38f * Mathf.Max(0f, Vector3.Dot(n, light))) * Mathf.Lerp(0.8f, 1.05f, py / h);
                            colour[p] = new Color(col.r * shade, col.g * shade, col.b * shade, 1f);
                            depth[p] = z;
                        }
                }
            }
            // Carry the colour out past the edge of the tree, so its outline does not darken when the picture is shrunk.
            for (int pass = 0; pass < 3; pass++)
            {
                var next = (Color[])colour.Clone();
                for (int y = 1; y < h - 1; y++)
                    for (int x = 1; x < w - 1; x++)
                    {
                        int p = y * w + x;
                        if (colour[p].a > 0f || depth[p] > float.MinValue) continue;
                        Color sum = Color.clear;
                        int count = 0;
                        foreach (int q in new[] { p - 1, p + 1, p - w, p + w })
                            if (colour[q].a > 0f || colour[q].r + colour[q].g + colour[q].b > 0f) { sum += colour[q]; count++; }
                        if (count > 0) next[p] = new Color(sum.r / count, sum.g / count, sum.b / count, 0f);
                    }
                colour = next;
            }
            return WritePng(outPath, colour, w, h, true, true);
        }

        /// <summary>The far stand-in itself: two cards through each other, as wide and as tall as the tree, lit from above like a crown.</summary>
        private static Mesh FarCard(Mesh tree)
        {
            Bounds b = tree.bounds;
            float top = Mathf.Max(0.1f, b.max.y), half = Mathf.Max(0.1f, Mathf.Max(Mathf.Max(-b.min.x, b.max.x), Mathf.Max(-b.min.z, b.max.z)));
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int k = 0; k < 2; k++)
            {
                Vector3 along = k == 0 ? Vector3.right : Vector3.forward, face = k == 0 ? Vector3.forward : Vector3.right;
                int first = v.Count;
                v.Add(-along * half); v.Add(along * half); v.Add(-along * half + Vector3.up * top); v.Add(along * half + Vector3.up * top);
                Vector3 normal = (face * 0.35f + Vector3.up * 0.94f).normalized;
                for (int i = 0; i < 4; i++) n.Add(normal);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f));
                t.Add(first); t.Add(first + 2); t.Add(first + 1);
                t.Add(first + 1); t.Add(first + 2); t.Add(first + 3);
            }
            var m = new Mesh { name = tree.name + "_Far" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ prefabs

        public sealed class Nature
        {
            public TerrainLayer[] Layers;
            public Material Terrain, Water, Mud, MudWater;
            /// <summary>Trees by WorldPlan kind, each as scenery and as a solid thing (index kind·2 + solid).</summary>
            public GameObject[] Trees;
            /// <summary>The far stand-in for each of <see cref="Trees"/> (none for the undergrowth), and what it is drawn in.</summary>
            public Mesh[] Cards;
            public Material[] CardMaterials;
            public GameObject[] Rocks, Litter;
            public GameObject Fern, Shrub, Grass;
        }

        private static GameObject LodPrefab(string name, Mesh[] lods, Material[] mats, float[] screen, float trunkRadius, float trunkHeight, System.Action<Mesh> keep, Material far = null)
        {
            string path = $"{NatureDir}/Prefabs/{name}.prefab";
            var root = new GameObject(name);
            var group = root.AddComponent<LODGroup>();
            var levels = new LOD[lods.Length];
            for (int i = 0; i < lods.Length; i++)
            {
                keep(lods[i]);
                var go = new GameObject("LOD" + i);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = lods[i];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = lods[i].subMeshCount > 1 ? mats : new[] { far != null && i == lods.Length - 1 ? far : mats[mats.Length - 1] };
                if (i == lods.Length - 1 && lods.Length > 1) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;      // the far forest casts no shadows
                levels[i] = new LOD(screen[i], new Renderer[] { mr });
            }
            group.SetLODs(levels);
            group.RecalculateBounds();
            if (trunkRadius > 0f)
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.direction = 1;
                cap.radius = trunkRadius;
                cap.height = trunkHeight;
                cap.center = new Vector3(0f, trunkHeight * 0.5f, 0f);
            }
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>One of Poly Haven's small models as a prefab: set on the ground, brought to a real size, in a material of ours.</summary>
        private static GameObject ModelPrefab(string id, float size, bool cutout, float cullAt)
        {
            string dir = $"{PhDir}/Models/{id}", path = $"{NatureDir}/Prefabs/{id}.prefab";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/{id}_1k.fbx");
            if (source == null) return null;
            Texture2D colour = cutout ? Cutout(id, $"{dir}/textures/{id}_diff_1k.jpg", $"{dir}/textures/{id}_alpha_1k.png")
                                      : AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/textures/{id}_diff_1k.jpg");
            Material mat = NatureMaterial("M_" + id, colour, NormalMap($"{dir}/textures/{id}_nor_gl_1k.exr"), null, Color.white, cutout ? 0.25f : 0.15f, cutout);
            var root = new GameObject(id);
            var model = (GameObject)Object.Instantiate(source, root.transform);
            model.name = "Model";
            var rends = model.GetComponentsInChildren<MeshRenderer>();
            if (rends.Length == 0) { Object.DestroyImmediate(root); return null; }
            Bounds bounds = rends[0].bounds;
            foreach (MeshRenderer r in rends)
            {
                bounds.Encapsulate(r.bounds);
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
            // Whatever units and origin the file came in: its largest side becomes `size`, and it stands on the origin.
            float scale = size / Mathf.Max(0.001f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            model.transform.localScale *= scale;
            model.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(cullAt, rends) });
            group.RecalculateBounds();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Make (or reload) everything a world is dressed with.</summary>
        private static Nature BuildNature()
        {
            EnsureNatureFolders();
            var n = new Nature();
            string meshPath = NatureDir + "/Meshes.asset";
            AssetDatabase.DeleteAsset(meshPath);
            var holder = new Mesh { name = "Meshes" };
            holder.vertices = new[] { Vector3.zero, Vector3.right, Vector3.forward };
            holder.triangles = new[] { 0, 2, 1 };
            AssetDatabase.CreateAsset(holder, meshPath);
            void Keep(Mesh m) => AssetDatabase.AddObjectToAsset(m, meshPath);

            // Ground, in WorldPlan's layer order. The size is how many metres one copy of the photograph covers.
            n.Layers = new[]
            {
                GroundLayer("forrest_ground_01", 5f, new Color(0.50f, 0.54f, 0.40f)), GroundLayer("forest_ground_04", 5f, new Color(0.46f, 0.50f, 0.40f)), GroundLayer("leafy_grass", 4f, new Color(0.52f, 0.70f, 0.40f)),
                GroundLayer("brown_mud_dry", 4f, new Color(0.66f, 0.60f, 0.52f)), GroundLayer("brown_mud_03", 3f, new Color(0.62f, 0.56f, 0.50f)), GroundLayer("rock_face_03", 9f, Color.white),
                GroundLayer("gravelly_sand", 3.5f, new Color(0.62f, 0.62f, 0.62f)), GroundLayer("asphalt_02", 5f, new Color(0.85f, 0.85f, 0.85f)),
            };
            string terrainPath = NatureDir + "/Materials/M_Terrain.mat";
            n.Terrain = AssetDatabase.LoadAssetAtPath<Material>(terrainPath);
            if (n.Terrain == null)
            {
                Shader lit = Shader.Find("HDRP/TerrainLit");
                if (lit != null)
                {
                    n.Terrain = new Material(lit) { name = "M_Terrain" };
                    AssetDatabase.CreateAsset(n.Terrain, terrainPath);
                }
            }
            if (n.Terrain != null)
            {
                n.Terrain.EnableKeyword("_TERRAIN_8_LAYERS");            // eight ground layers, not the four it draws by default
                // Layers meet by height, not by cross-fade: where two overlap, the one standing higher shows.
                n.Terrain.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
                n.Terrain.SetFloat("_EnableHeightBlend", 1f);
                n.Terrain.SetFloat("_HeightTransition", 0.12f);
                n.Terrain.enableInstancing = true;
                EditorUtility.SetDirty(n.Terrain);
            }

            // Water: one sheet for every lake and river (they all stand at the same level).
            string waterPath = NatureDir + "/Materials/M_Water.mat";
            n.Water = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
            if (n.Water == null) { n.Water = new Material(Shader.Find("HDRP/Lit")) { name = "M_Water" }; AssetDatabase.CreateAsset(n.Water, waterPath); }
            n.Water.SetColor("_BaseColor", new Color(0.030f, 0.055f, 0.055f, 0.88f));
            n.Water.SetFloat("_Smoothness", 0.96f);
            n.Water.SetFloat("_Metallic", 0f);
            n.Water.SetFloat("_SurfaceType", 1f);
            n.Water.SetFloat("_BlendMode", 0f);
            n.Water.SetFloat("_ZWrite", 0f);
            n.Water.SetFloat("_TransparentZWrite", 0f);
            n.Water.SetFloat("_EnableFogOnTransparent", 1f);
            n.Water.SetOverrideTag("RenderType", "Transparent");
            n.Water.renderQueue = 2900;                                  // under the smoke and the glass
            HaulerGlassMaterials.ValidateHdrp(n.Water);
            EditorUtility.SetDirty(n.Water);

            n.Mud = PhotoMud("M_Mud_Bog", new Color(0.62f, 0.56f, 0.50f), 0.55f, 0.45f);
            n.MudWater = MudLook.Water();                               // slurry, not a black mirror (design/quick-specs/rut-water-look-2026-12-07.md)

            // Bark and foliage.
            Material firBark = NatureMaterial("M_Bark_Fir", PhColour("bark_brown_02"), PhNormal("bark_brown_02"), MaskFromArm("bark_brown_02"), new Color(0.75f, 0.70f, 0.66f), 0.1f, false);
            Material pineBark = NatureMaterial("M_Bark_Pine", PhColour("pine_bark"), PhNormal("pine_bark"), MaskFromArm("pine_bark"), Color.white, 0.1f, false);
            Material birchBark = NatureMaterial("M_Bark_Birch", PhColour("bark_willow"), PhNormal("bark_willow"), MaskFromArm("bark_willow"), new Color(1.25f, 1.25f, 1.22f), 0.1f, false);
            string fol = PhDir + "/Foliage";
            Material firTwig = NatureMaterial("M_Twig_Fir", Cutout("fir_twig", $"{fol}/fir_tree_01/fir_tree_01_twig_diff_1k.png", $"{fol}/fir_tree_01/fir_tree_01_twig_alpha_1k.png"),
                                              NormalMap($"{fol}/fir_tree_01/fir_tree_01_twig_nor_gl_1k.png"), null, new Color(0.80f, 0.92f, 0.80f), 0.06f, true);
            Material pineTwig = NatureMaterial("M_Twig_Pine", Cutout("pine_twig", $"{fol}/pine_tree_01/pine_tree_01_twig_diff_1k.png", null),
                                               NormalMap($"{fol}/pine_tree_01/pine_tree_01_twig_nor_gl_1k.png"), null, Color.white, 0.06f, true);
            Material leaves = NatureMaterial("M_Leaves", Cutout("leaf_sprig", $"{fol}/tree_small_02/tree_small_02_leaves_diff_1k.png", $"{fol}/tree_small_02/tree_small_02_leaves_alpha_1k.png"),
                                             NormalMap($"{fol}/tree_small_02/tree_small_02_leaves_nor_gl_1k.png"), null, new Color(0.85f, 0.95f, 0.75f), 0.08f, true);
            Material grass = NatureMaterial("M_Grass", Cutout("grass_tufts", $"{fol}/grass_medium_01/grass_medium_01_diff_1k.jpg", $"{fol}/grass_medium_01/grass_medium_01_alpha_1k.png"),
                                            null, null, new Color(1.0f, 1.08f, 0.82f), 0.05f, true);

            // Each tree: the full mesh close to, a lighter one further off, and beyond that two cards carrying its picture.
            // The same cards are what ForestImpostors draws out to the horizon.
            // The full tree to about seventy metres, the lighter one to the edge of the real trees; the card is for the far forest.
            float[] far = { 0.20f, 0.03f, 0.012f };
            n.Trees = new GameObject[8];
            n.Cards = new Mesh[8];
            n.CardMaterials = new Material[8];
            string made = NatureDir + "/Textures";
            void Species(int slot, string name, System.Func<int, int, Mesh> make, int seed, Material bark, Material foliage, string sheet, Color barkColour, Color leafTint, float trunk, float trunkHeight)
            {
                Mesh pictured = make(seed, 1);
                Texture2D picture = BakeImpostor(name, pictured, $"{made}/{sheet}_cut.png", barkColour, leafTint);
                Material farMat = picture != null ? NatureMaterial($"M_{name}_Far", picture, null, null, Color.white, 0.08f, true) : foliage;
                for (int solid = 0; solid < 2; solid++)
                {
                    int s = seed + solid;
                    Mesh near = make(s, 0), mid = make(s, 1), card = FarCard(mid);
                    n.Trees[slot + solid] = LodPrefab(name + (solid == 1 ? "_Solid" : ""), new[] { near, mid, card }, new[] { bark, foliage }, far, solid == 1 ? trunk : 0f, trunkHeight, Keep, farMat);
                    n.Cards[slot + solid] = card;
                    n.CardMaterials[slot + solid] = farMat;
                }
            }
            Species(0, "Fir", (s, l) => FirMesh(s, 21f + (s & 1) * 2f, l), 11, firBark, firTwig, "fir_twig", new Color(0.20f, 0.16f, 0.13f), new Color(0.80f, 0.92f, 0.80f), 0.28f, 6f);
            Species(2, "Pine", (s, l) => PineMesh(s, 19f + (s & 1), l), 23, pineBark, pineTwig, "pine_twig", new Color(0.33f, 0.22f, 0.15f), Color.white, 0.30f, 8f);
            Species(4, "Birch", (s, l) => BroadleafMesh(s, 12f + (s & 1), l), 37, birchBark, leaves, "leaf_sprig", new Color(0.62f, 0.60f, 0.56f), new Color(0.85f, 0.95f, 0.75f), 0.17f, 5f);
            Mesh[] bush = { BushMesh(51, 0), BushMesh(51, 1) };
            n.Trees[6] = LodPrefab("Bush", bush, new[] { birchBark, leaves }, new[] { 0.25f, 0.03f }, 0f, 0f, Keep);
            n.Trees[7] = n.Trees[6];

            Mesh tuft = GrassMesh();
            Keep(tuft);
            var grassGo = new GameObject("GrassTuft");
            grassGo.AddComponent<MeshFilter>().sharedMesh = tuft;
            var gr = grassGo.AddComponent<MeshRenderer>();
            gr.sharedMaterial = grass;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            n.Grass = PrefabUtility.SaveAsPrefabAsset(grassGo, NatureDir + "/Prefabs/GrassTuft.prefab");
            Object.DestroyImmediate(grassGo);

            var rocks = new List<GameObject>();
            foreach ((string id, float size) in new[] { ("rock_07", 1.3f), ("rock_09", 1.0f), ("rock_moss_set_01", 2.2f) })
            {
                GameObject p = ModelPrefab(id, size, false, 0.02f);
                if (p != null) rocks.Add(p);
            }
            n.Rocks = rocks.ToArray();
            var litter = new List<GameObject>();
            foreach ((string id, float size) in new[] { ("tree_stump_01", 0.9f), ("dry_branches_medium_01", 1.6f) })
            {
                GameObject p = ModelPrefab(id, size, false, 0.03f);
                if (p != null) litter.Add(p);
            }
            n.Litter = litter.ToArray();
            n.Fern = ModelPrefab("fern_02", 0.8f, true, 0.04f);
            n.Shrub = ModelPrefab("shrub_03", 1.1f, true, 0.04f);
            AssetDatabase.SaveAssets();
            return n;
        }
    }
}
