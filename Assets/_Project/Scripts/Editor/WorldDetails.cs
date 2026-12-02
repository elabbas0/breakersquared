using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The made things of a world that are not buildings: the bridges that carry the metalled road over water, the
    /// signposts at the junctions, the name boards at the yard gates, and the notice boards with their notes.
    /// <para>Lettering is stencilled from a five-by-seven dot alphabet into textures, so a sign says what it says
    /// in the world itself and a note pinned to a board can be made out before it is read.</para>
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        // ------------------------------------------------------------------ meshes of boxes

        /// <summary>Boxes and flat faces gathered into one mesh. Texture coordinates are in metres × <see cref="Tile"/>.</summary>
        private sealed class BoxMesh
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<int> T = new List<int>();
            public float Tile = 0.25f;

            private static readonly Vector3[] Faces =
            {
                Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.forward, Vector3.up,
                Vector3.up, Vector3.forward, Vector3.right, Vector3.down, Vector3.right, Vector3.forward,
                Vector3.forward, Vector3.right, Vector3.up, Vector3.back, Vector3.up, Vector3.right,
            };

            public void Box(Vector3 centre, Quaternion turn, Vector3 size)
            {
                for (int f = 0; f < 6; f++)
                {
                    Vector3 n = Faces[f * 3], u = Faces[f * 3 + 1], v = Faces[f * 3 + 2];
                    float hn = Mathf.Abs(Vector3.Dot(n, size)) * 0.5f, hu = Mathf.Abs(Vector3.Dot(u, size)) * 0.5f, hv = Mathf.Abs(Vector3.Dot(v, size)) * 0.5f;
                    int first = V.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        float su = c == 1 || c == 2 ? 1f : -1f, sv = c >= 2 ? 1f : -1f;
                        V.Add(centre + turn * (n * hn + u * (su * hu) + v * (sv * hv)));
                        N.Add(turn * n);
                        Uv.Add(new Vector2(su * hu, sv * hv) * Tile);
                    }
                    T.Add(first); T.Add(first + 1); T.Add(first + 2); T.Add(first); T.Add(first + 2); T.Add(first + 3);
                }
            }

            /// <summary>One face, seen from the side <paramref name="normal"/> points to, with the whole texture on it.</summary>
            public void Face(Vector3 centre, Vector3 right, Vector3 up, Vector3 normal, float width, float height)
            {
                int first = V.Count;
                // Seen from the side it faces, the picture must run left to right: turn "right" round if it would not.
                if (Vector3.Dot(Vector3.Cross(up, right), normal) < 0f) right = -right;
                Vector3 r = right * (width * 0.5f), u = up * (height * 0.5f);
                V.Add(centre - r - u); V.Add(centre - r + u); V.Add(centre + r + u); V.Add(centre + r - u);
                for (int c = 0; c < 4; c++) N.Add(normal);
                Uv.Add(new Vector2(0f, 0f)); Uv.Add(new Vector2(0f, 1f)); Uv.Add(new Vector2(1f, 1f)); Uv.Add(new Vector2(1f, 0f));
                T.Add(first); T.Add(first + 1); T.Add(first + 2); T.Add(first); T.Add(first + 2); T.Add(first + 3);
            }

            /// <summary>
            /// A round thing standing on its own Y axis: <paramref name="low"/> and <paramref name="high"/> are the radii
            /// at its two ends (different for a cone or a taper). The flat ends go into <paramref name="ends"/> if given
            /// (the cut face of a log is not bark), else into this mesh.
            /// </summary>
            public void Cyl(Vector3 centre, Quaternion turn, float low, float high, float height, int sides = 12, BoxMesh ends = null)
            {
                ends ??= this;
                float half = height * 0.5f, lean = Mathf.Atan2(low - high, height);
                int first = V.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    Vector3 n = turn * new Vector3(c * Mathf.Cos(lean), Mathf.Sin(lean), sn * Mathf.Cos(lean));
                    V.Add(centre + turn * new Vector3(c * low, -half, sn * low));
                    V.Add(centre + turn * new Vector3(c * high, half, sn * high));
                    N.Add(n); N.Add(n);
                    float along = i * Mathf.PI * 2f * Mathf.Max(low, high) / sides;
                    Uv.Add(new Vector2(along, -half) * Tile); Uv.Add(new Vector2(along, half) * Tile);
                }
                for (int i = 0; i < sides; i++)
                {
                    int b0 = first + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                    T.Add(b0); T.Add(t0); T.Add(t1); T.Add(b0); T.Add(t1); T.Add(b1);
                }
                for (int end = 0; end < 2; end++)
                {
                    float r = end == 0 ? low : high, y = end == 0 ? -half : half;
                    if (r < 0.0005f) continue;
                    int mid = ends.V.Count;
                    Vector3 n = turn * (end == 0 ? Vector3.down : Vector3.up);
                    ends.V.Add(centre + turn * new Vector3(0f, y, 0f)); ends.N.Add(n); ends.Uv.Add(Vector2.zero);
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        ends.V.Add(centre + turn * new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r)); ends.N.Add(n);
                        ends.Uv.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r) * ends.Tile);
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        ends.T.Add(mid);
                        if (end == 0) { ends.T.Add(mid + 1 + i); ends.T.Add(mid + 2 + i); }
                        else { ends.T.Add(mid + 2 + i); ends.T.Add(mid + 1 + i); }
                    }
                }
            }

            /// <summary>A flat shape with corners in order round its edge (a gable end), seen from the side <paramref name="normal"/> points to.</summary>
            public void Poly(Vector3[] corners, Vector3 normal)
            {
                int first = V.Count;
                Vector3 u = Vector3.Cross(Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up, normal).normalized, v = Vector3.Cross(normal, u);
                foreach (Vector3 p in corners)
                {
                    V.Add(p); N.Add(normal);
                    Uv.Add(new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) * Tile);
                }
                bool flip = Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), normal) < 0f;
                for (int i = 1; i + 1 < corners.Length; i++)
                {
                    T.Add(first);
                    if (flip) { T.Add(first + i + 1); T.Add(first + i); }
                    else { T.Add(first + i); T.Add(first + i + 1); }
                }
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, Uv);
                m.SetTriangles(T, 0);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }
        }

        private static int _keptMeshes;
        /// <summary>Where the washed-out bridge is to be reached from (set when the bridges are built), or null if no bridge is broken.</summary>
        private static Vector3? _washoutAt;

        /// <summary>Save a made mesh beside the map, so the scene refers to it instead of carrying it.</summary>
        private static void KeepMesh(Mesh mesh)
        {
            if (mesh == null || AssetDatabase.Contains(mesh)) return;
            EnsureFolder($"{MapDir}/{MapName}/Meshes");
            AssetDatabase.CreateAsset(mesh, $"{MapDir}/{MapName}/Meshes/{mesh.name}_{_keptMeshes++}.asset");
        }

        private static GameObject MeshObject(Transform parent, string name, BoxMesh b, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Mesh mesh = b.Build(name);
            KeepMesh(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
            return go;
        }

        /// <summary>A photographed material if its pictures have been fetched, a plain colour if not.</summary>
        private static Material Photo(string name, string id, Color tint, Color plain, float smoothness)
        {
            if (File.Exists($"{PhDir}/Textures/{id}/{id}_diff_1k.jpg"))
            {
                EnsureNatureFolders();
                return NatureMaterial(name, PhColour(id), PhNormal(id), MaskFromArm(id), tint, smoothness, false, 1f);
            }
            return Mat(name, plain, smoothness);
        }

        // ------------------------------------------------------------------ lettering

        private static readonly Dictionary<char, string> Dots = new Dictionary<char, string>
        {
            ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110", ['C'] = "01110100011000010000100001000101110",
            ['D'] = "11110100011000110001100011000111110", ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
            ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001", ['I'] = "01110001000010000100001000010001110",
            ['J'] = "00111000100001000010000101001001100", ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
            ['M'] = "10001110111010110101100011000110001", ['N'] = "10001110011010110011100011000110001", ['O'] = "01110100011000110001100011000101110",
            ['P'] = "11110100011000111110100001000010000", ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
            ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100", ['U'] = "10001100011000110001100011000101110",
            ['V'] = "10001100011000110001100010101000100", ['W'] = "10001100011000110101101011101110001", ['X'] = "10001100010101000100010101000110001",
            ['Y'] = "10001100010101000100001000010000100", ['Z'] = "11111000010001000100010001000011111",
            ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110", ['2'] = "01110100010000100010001000100011111",
            ['3'] = "11110000010000101110000010000111110", ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
            ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000", ['8'] = "01110100011000101110100011000101110",
            ['9'] = "01110100011000101111000010001001100",
            ['.'] = "00000000000000000000000000011000110", [','] = "00000000000000000000001100010001000", [':'] = "00000001100011000000001100011000000",
            ['-'] = "00000000000000011111000000000000000", ['\''] = "00100001000100000000000000000000000", ['!'] = "00100001000010000100001000000000100",
            ['?'] = "01110100010000100010001000000000100", ['/'] = "00001000010001000100010001000010000", ['+'] = "00000001000010011111001000010000000",
        };

        /// <summary>Stamp a line of dot letters into a picture. x and y are the top left, counted from the top; each dot is <paramref name="dot"/> pixels.</summary>
        private static void Stamp(Color32[] px, int w, int h, int x, int y, string text, int dot, Color32 ink)
        {
            foreach (char raw in text)
            {
                char c = char.ToUpperInvariant(raw);
                if (Dots.TryGetValue(c, out string g))
                    for (int row = 0; row < 7; row++)
                        for (int col = 0; col < 5; col++)
                        {
                            if (g[row * 5 + col] != '1') continue;
                            for (int dy = 0; dy < dot; dy++)
                                for (int dx = 0; dx < dot; dx++)
                                {
                                    int qx = x + col * dot + dx, qy = y + row * dot + dy;
                                    if (qx >= 0 && qy >= 0 && qx < w && qy < h) px[(h - 1 - qy) * w + qx] = ink;
                                }
                        }
                x += 6 * dot;
            }
        }

        private static Texture2D SavePicture(string name, Color32[] px, int w, int h)
        {
            string folder = $"{MapDir}/{MapName}/Signs";
            EnsureFolder(folder);
            string path = $"{folder}/{name}.png";
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material PictureMaterial(string name, Texture2D picture, float smoothness)
        {
            Material m = Mat(name, Color.white, smoothness);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", picture);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A painted board with words stencilled on it, weathered. Returns the picture; its size in dots comes back too.</summary>
        private static Texture2D BoardPicture(string name, string[] lines, Color ground, Color ink, out int dotsWide, out int dotsHigh)
        {
            const int dot = 8;
            int longest = 1;
            foreach (string l in lines) longest = Mathf.Max(longest, l.Length);
            dotsWide = longest * 6 - 1 + 8;
            dotsHigh = lines.Length * 9 - 2 + 8;
            int w = dotsWide * dot, h = dotsHigh * dot;
            var px = new Color32[w * h];
            var rng = new System.Random(name.GetHashCode());
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Paint gone thin along the grain, and darker towards the bottom where the rain runs off.
                    float grain = Mathf.PerlinNoise(x * 0.012f, y * 0.21f), blotch = Mathf.PerlinNoise(x * 0.03f + 9f, y * 0.03f);
                    float v = 0.80f + 0.22f * grain - 0.16f * blotch * blotch - 0.10f * (1f - y / (float)h);
                    px[y * w + x] = new Color(ground.r * v, ground.g * v, ground.b * v, 1f);
                }
            for (int k = 0; k < lines.Length; k++)
            {
                int x = (dotsWide - (lines[k].Length * 6 - 1)) / 2 * dot;
                Stamp(px, w, h, x, (4 + k * 9) * dot, lines[k], dot, ink);
            }
            // The stencil never takes evenly.
            for (int i = 0; i < w * h / 40; i++)
            {
                int at = rng.Next(w * h);
                Color32 c = px[at];
                px[at] = new Color32((byte)(c.r * 0.8f), (byte)(c.g * 0.8f), (byte)(c.b * 0.8f), 255);
            }
            return SavePicture(name, px, w, h);
        }

        private static List<string> Wrap(string text, int width)
        {
            var lines = new List<string>();
            foreach (string paragraph in text.Split('\n'))
            {
                string line = "";
                foreach (string word in paragraph.Split(' '))
                {
                    if (line.Length > 0 && line.Length + 1 + word.Length > width) { lines.Add(line); line = ""; }
                    line = line.Length == 0 ? word : line + " " + word;
                }
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>A typed sheet: the heading large, the words under it. What is on it is what the note says when read.</summary>
        private static Texture2D SheetPicture(string name, string title, string body, out float tall)
        {
            const int dot = 3, columns = 30;
            List<string> lines = Wrap(body.ToUpperInvariant(), columns);
            int dotsWide = columns * 6 + 14, dotsHigh = 10 + 16 + 6 + lines.Count * 10 + 8;
            int w = dotsWide * dot, h = dotsHigh * dot;
            tall = dotsHigh / (float)dotsWide;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float damp = Mathf.PerlinNoise(x * 0.011f + 3f, y * 0.011f), fibre = Mathf.PerlinNoise(x * 0.4f, y * 0.4f);
                    float v = 0.93f - 0.14f * damp * damp + 0.04f * fibre;
                    px[y * w + x] = new Color(0.90f * v, 0.86f * v, 0.74f * v, 1f);
                }
            var ink = new Color32(28, 26, 30, 255);
            Stamp(px, w, h, 7 * dot, 10 * dot, title.ToUpperInvariant(), dot * 2, ink);
            for (int x = 7 * dot; x < w - 7 * dot; x++) for (int t = 0; t < dot; t++) px[(h - 1 - (27 * dot + t)) * w + x] = ink;
            for (int k = 0; k < lines.Count; k++) Stamp(px, w, h, 7 * dot, (32 + k * 10) * dot, lines[k], dot, ink);
            return SavePicture(name, px, w, h);
        }

        // ------------------------------------------------------------------ signs and notes

        private static Material _signPost, _signSteel;

        private static void SignMaterials()
        {
            _signPost = Photo("M_SignPost", "weathered_brown_planks", new Color(0.75f, 0.72f, 0.68f), new Color(0.30f, 0.24f, 0.18f), 0.15f);
            _signSteel = Mat("M_SignSteel", new Color(0.22f, 0.23f, 0.24f), 0.45f);
        }

        /// <summary>
        /// A board on two posts with words on the face that looks along <paramref name="facing"/> (the back is bare
        /// wood). <paramref name="dotSize"/> is the size of one dot of the lettering in metres, which sets how big the board is.
        /// </summary>
        private static GameObject SignBoard(Transform parent, string name, Vector3 at, Vector3 facing, string[] lines, Color ground, Color ink, float dotSize, float clearance)
        {
            if (_signPost == null) SignMaterials();
            Texture2D picture = BoardPicture($"{name}_{MapName}", lines, ground, ink, out int dotsWide, out int dotsHigh);
            float width = dotsWide * dotSize, height = dotsHigh * dotSize;
            facing.y = 0f;
            facing.Normalize();
            Quaternion turn = Quaternion.LookRotation(facing, Vector3.up);
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(at, turn);

            var wood = new BoxMesh();
            float top = clearance + height + 0.12f, reach = width * 0.5f - 0.18f;
            // Posts never stand quite true.
            var lean = new System.Random(name.GetHashCode());
            for (int side = -1; side <= 1; side += 2)
            {
                Quaternion tilt = Quaternion.Euler((float)lean.NextDouble() * 3f - 1.5f, 0f, (float)lean.NextDouble() * 4f - 2f);
                wood.Box(tilt * new Vector3(side * reach, top * 0.5f - 0.3f, -0.07f), tilt, new Vector3(0.11f, top + 0.6f, 0.11f));
            }
            wood.Box(new Vector3(0f, clearance + height * 0.5f, 0f), Quaternion.identity, new Vector3(width, height, 0.035f));
            MeshObject(root.transform, "Wood", wood, _signPost);

            var face = new BoxMesh();
            face.Face(new Vector3(0f, clearance + height * 0.5f, 0.019f), Vector3.right, Vector3.up, Vector3.forward, width, height);
            MeshObject(root.transform, "Face", face, PictureMaterial($"M_{name}_{MapName}", picture, 0.12f), false);

            var solid = root.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, top * 0.5f, 0f);
            solid.size = new Vector3(width, top, 0.14f);
            return root;
        }

        /// <summary>
        /// A notice board: planks under a strip of roof, with the notes pinned to it. Each sheet is a
        /// <see cref="WorldNote"/> to be read where it hangs.
        /// </summary>
        private static void NoticeBoard(Transform parent, string name, Vector3 at, Vector3 facing, (string title, string body)[] sheets)
        {
            if (_signPost == null) SignMaterials();
            facing.y = 0f;
            facing.Normalize();
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing, Vector3.up));

            float width = Mathf.Max(1.5f, sheets.Length * 0.5f + 0.3f);
            var wood = new BoxMesh();
            for (int side = -1; side <= 1; side += 2) wood.Box(new Vector3(side * (width * 0.5f + 0.02f), 0.95f, -0.06f), Quaternion.identity, new Vector3(0.11f, 2.5f, 0.11f));
            for (int plank = 0; plank < 5; plank++) wood.Box(new Vector3(0f, 1.02f + plank * 0.2f, 0f), Quaternion.Euler(0f, 0f, plank % 2 == 0 ? 0.4f : -0.3f), new Vector3(width, 0.19f, 0.03f));
            wood.Box(new Vector3(0f, 2.16f, 0.1f), Quaternion.Euler(-14f, 0f, 0f), new Vector3(width + 0.5f, 0.03f, 0.5f));
            MeshObject(root.transform, "Wood", wood, _signPost);
            var solid = root.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, 1.1f, -0.03f);
            solid.size = new Vector3(width + 0.2f, 2.2f, 0.16f);

            var rng = new System.Random(name.GetHashCode());
            for (int k = 0; k < sheets.Length; k++)
            {
                string id = $"Note_{name}_{k}";
                Texture2D picture = SheetPicture($"{id}_{MapName}", sheets[k].title, sheets[k].body, out float tall);
                float w = 0.42f, h = Mathf.Min(0.86f, w * tall);
                var sheet = new GameObject(sheets[k].title);
                sheet.transform.SetParent(root.transform, false);
                sheet.transform.localPosition = new Vector3((k - (sheets.Length - 1) * 0.5f) * 0.5f, 1.92f - h * 0.5f - (float)rng.NextDouble() * 0.06f, 0.022f);
                sheet.transform.localRotation = Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 5f - 2.5f);
                var paper = new BoxMesh();
                paper.Face(Vector3.zero, Vector3.right, Vector3.up, Vector3.forward, w, h);
                Mesh mesh = paper.Build(id);
                KeepMesh(mesh);
                sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = sheet.AddComponent<MeshRenderer>();
                r.sharedMaterial = PictureMaterial($"M_{id}_{MapName}", picture, 0.08f);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var note = sheet.AddComponent<WorldNote>();
                note.Title = sheets[k].title;
                note.Body = sheets[k].body;
            }
        }

        /// <summary>What is pinned up at a site: how the work goes at the depot, and at the others what somebody there thought worth saying.</summary>
        private static (string, string)[] SheetsFor(string site, bool pump)
        {
            var sheets = new List<(string, string)>();
            switch (site)
            {
                case "DEPOT":
                    sheets.Add(("Drivers", "Stop empty in any yard. It has loads for your truck: 4, 5 or 6 takes one.\n\nStop in the yard it is for. They take it off and pay you.\n\nHeavy pays. Far pays."));
                    sheets.Add(("No map", "There never was one. You have a compass, and there is a sign at every junction.\n\nA yard you have found stays on the compass. The scout car spots one from a long way off. From the mast on the hill you see them all.\n\nA load for a yard nobody has found pays a quarter more."));
                    sheets.Add(("The trucks", "F gets you in and out.\n\nHold ALT and point: key, levers, lights, doors, all of it works.\n\nTAB to look at her from outside."));
                    break;
                case "SAWMILL":
                case "LOGGING CAMP":
                case "FIELD CAMP":
                    sheets.Add(("Soft ground", "Low range and diff locks BEFORE the mud, not in it.\n\nKeep her moving. A spinning wheel digs its own hole.\n\nStuck: R hooks the winch to a tree ahead. U pulls. Y pays out. R lets go."));
                    break;
                case "QUARRY":
                case "OLD MINE":
                    sheets.Add(("The river", "The tracks ford it at the shallows. Slow in, steady through, do not stop.\n\nThe road bridges take anything we have."));
                    sheets.Add(("Weight", "Loaded, she stops late and sinks early. Leave room. Soft tyres in the mud, hard tyres on the road."));
                    break;
                case "VILLAGE":
                case "FARM":
                    sheets.Add(("Tyres", "Let them down for mud: a soft tyre floats where a hard one cuts in. Pump them up again for the road or they run hot. The tyre panel is in the cab."));
                    break;
                case "RADIO MAST":
                    sheets.Add(("Lookout", "Every yard in the country can be seen from up here.\n\nThey are on your compass now."));
                    break;
                case "LAKE DOCK":
                    sheets.Add(("The shore", "The ground by the water is clay. It holds a man. It does not hold a truck."));
                    break;
            }
            if (pump) sheets.Add(("Diesel", "Stop by the tank and she fills. Engine can stay running.\n\nNot every yard has a pump. Look at the gauge before you leave, not after."));
            return sheets.ToArray();
        }

        // ------------------------------------------------------------------ bridges

        /// <summary>
        /// A deck on piers for every stretch of metalled road the plan left over water: an asphalt slab between
        /// kerbs, steel rails, girders under it, and columns down into the river bed. Solid to drive on.
        /// </summary>
        private static int BuildBridges(Transform world, Surfaces s)
        {
            Material asphalt = Photo("M_BridgeDeck", "asphalt_02", new Color(0.85f, 0.85f, 0.85f), new Color(0.20f, 0.20f, 0.21f), 0.25f);
            Material concrete = Photo("M_BridgeConcrete", "concrete_wall_006", new Color(0.80f, 0.79f, 0.76f), new Color(0.55f, 0.54f, 0.51f), 0.2f);
            Material steel = Mat("M_BridgeRail", new Color(0.36f, 0.38f, 0.36f), 0.4f);
            Transform bridges = new GameObject("Bridges").transform;
            bridges.SetParent(world, false);
            int count = 0;
            // In the demo the storm has taken the middle out of the longest bridge: that span is built apart, to be put back by the story.
            _washoutAt = null;
            WorldPlan.Path longPath = null;
            int longSpan = -1, longest = 0;
            if (WorldPlan.Bridges)
                foreach (WorldPlan.Path q in Plan.Paths)
                    for (int span = 0; span < q.BridgeFrom.Length; span++)
                        if (q.BridgeTo[span] - q.BridgeFrom[span] > longest) { longest = q.BridgeTo[span] - q.BridgeFrom[span]; longPath = q; longSpan = span; }
            foreach (WorldPlan.Path p in Plan.Paths)
                for (int span = 0; span < p.BridgeFrom.Length; span++)
                {
                    bool broken = p == longPath && span == longSpan && longest > 24;
                    int gapFrom = 0, gapTo = -1;
                    Transform lost = null;
                    BoxMesh deckLost = new BoxMesh(), railLost = new BoxMesh(), frameLost = new BoxMesh();
                    int a = Mathf.Max(1, p.BridgeFrom[span] - 4), b = Mathf.Min(p.X.Length - 2, p.BridgeTo[span] + 4);
                    Transform bridge = new GameObject("Bridge_" + count).transform;
                    bridge.SetParent(bridges, false);
                    BoxMesh deck = new BoxMesh(), frame = new BoxMesh(), rail = new BoxMesh();
                    if (broken)
                    {
                        int mid = (a + b) / 2, half = Mathf.Clamp((b - a) / 6, 4, 9);
                        gapFrom = mid - half; gapTo = mid + half;
                        lost = new GameObject("Span").transform;
                        lost.SetParent(bridge, false);
                    }
                    BoxMesh deckAll = deck, railAll = rail, frameAll = frame;
                    Vector3 At(int k) => new Vector3(p.X[k], WorldY(p.Y[k]) + 0.03f, p.Z[k]);
                    int segment = 0;
                    for (int k = a; k < b; k += 2, segment++)
                    {
                        int next = Mathf.Min(b, k + 2);
                        Vector3 p0 = At(k), p1 = At(next), mid = 0.5f * (p0 + p1), along = p1 - p0;
                        float len = along.magnitude;
                        if (len < 0.1f) continue;
                        Quaternion turn = Quaternion.LookRotation(along / len, Vector3.up);
                        bool gone = broken && k >= gapFrom && k < gapTo;
                        deck = gone ? deckLost : deckAll; rail = gone ? railLost : railAll; frame = gone ? frameLost : frameAll;       // the piers stay standing: only what they carried is gone
                        Vector3 right = turn * Vector3.right, up = turn * Vector3.up;
                        float lap = len + 0.12f;
                        deck.Box(mid - up * 0.25f, turn, new Vector3(9.2f, 0.5f, lap));
                        for (int side = -1; side <= 1; side += 2)
                        {
                            frame.Box(mid + right * (side * 4.35f) + up * 0.11f, turn, new Vector3(0.5f, 0.22f, lap));
                            frame.Box(mid + right * (side * 2.7f) - up * 0.95f, turn, new Vector3(0.55f, 0.9f, lap));
                            rail.Box(p0 + right * (side * 4.42f) + up * 0.62f, turn, new Vector3(0.12f, 0.9f, 0.12f));
                            rail.Box(mid + right * (side * 4.42f) + up * 1.06f, turn, new Vector3(0.10f, 0.10f, lap));
                            rail.Box(mid + right * (side * 4.42f) + up * 0.62f, turn, new Vector3(0.07f, 0.07f, lap));
                        }
                        // A pier every twelve metres, wherever there is a river bed to stand it on.
                        if (segment % 3 == 1)
                        {
                            float bed = WorldY(Plan.HeightAt(mid.x, mid.z)) - 1.2f, under = mid.y - 1.4f;
                            if (under - bed > 0.6f)
                            {
                                Quaternion level = Quaternion.LookRotation(new Vector3(along.x, 0f, along.z).normalized, Vector3.up);
                                frameAll.Box(new Vector3(mid.x, under - 0.3f, mid.z), level, new Vector3(8.4f, 0.6f, 0.9f));
                                for (int side = -1; side <= 1; side += 2)
                                    frameAll.Box(new Vector3(mid.x, 0.5f * (under - 0.6f + bed), mid.z) + level * Vector3.right * (side * 2.7f), level, new Vector3(0.9f, under - 0.6f - bed, 0.9f));
                            }
                        }
                        var solid = new GameObject("Deck");
                        solid.transform.SetParent(gone ? lost : bridge, false);
                        solid.transform.SetPositionAndRotation(mid, turn);
                        solid.isStatic = true;
                        var slab = solid.AddComponent<BoxCollider>();
                        slab.center = new Vector3(0f, -0.25f, 0f);
                        slab.size = new Vector3(9.2f, 0.5f, lap);
                        slab.sharedMaterial = s.Hard;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var guard = solid.AddComponent<BoxCollider>();
                            guard.center = new Vector3(side * 4.42f, 0.55f, 0f);
                            guard.size = new Vector3(0.2f, 1.1f, lap);
                            guard.sharedMaterial = s.Hard;
                        }
                    }
                    MeshObject(bridge, "DeckMesh", deckAll, asphalt);
                    MeshObject(bridge, "Frame", frameAll, concrete);
                    MeshObject(bridge, "Rails", railAll, steel);
                    if (broken)
                    {
                        MeshObject(lost, "DeckMesh", deckLost, asphalt);
                        MeshObject(lost, "Rails", railLost, steel);
                        MeshObject(lost, "Frame", frameLost, concrete);
                        bridge.gameObject.AddComponent<StoryBridge>().Span = lost.gameObject;
                        // The washout, as a place: on the road at the depot's end of the bridge, back from the edge.
                        WorldPlan.Site depot = Plan.Sites[0];
                        float dA = (p.X[a] - depot.X) * (p.X[a] - depot.X) + (p.Z[a] - depot.Z) * (p.Z[a] - depot.Z);
                        float dB = (p.X[b] - depot.X) * (p.X[b] - depot.X) + (p.Z[b] - depot.Z) * (p.Z[b] - depot.Z);
                        int near = dA < dB ? Mathf.Max(1, a - 10) : Mathf.Min(p.X.Length - 2, b + 10);
                        _washoutAt = new Vector3(p.X[near], WorldY(p.Y[near]), p.Z[near]);
                        // A board at each end, beside the road.
                        for (int end = 0; end < 2; end++)
                        {
                            int k = end == 0 ? Mathf.Max(2, a - 6) : Mathf.Min(p.X.Length - 3, b + 6), k2 = end == 0 ? k - 1 : k + 1;
                            Vector3 road = new Vector3(p.X[k], WorldY(p.Y[k]), p.Z[k]), away = new Vector3(p.X[k2] - p.X[k], 0f, p.Z[k2] - p.Z[k]).normalized;
                            Vector3 post = road + Vector3.Cross(Vector3.up, away) * 6.2f;
                            post.y = WorldY(Plan.HeightAt(post.x, post.z));
                            SignBoard(bridges, "BridgeOut_" + end, post, away, new[] { "BRIDGE OUT" }, new Color(0.85f, 0.62f, 0.08f), new Color(0.07f, 0.07f, 0.08f), 0.05f, 1.3f);
                        }
                    }
                    count++;
                }
            return count;
        }

        // ------------------------------------------------------------------ signposts

        /// <summary>
        /// A fingerpost where each site's track leaves the road, naming the site and how far up the track it is, and
        /// a name board at each yard gate. Returns where the fingerposts stand and which site each names, for the job
        /// (passing one is as good as reading it).
        /// </summary>
        private static void BuildSigns(Transform world, out Vector3[] where, out int[] which)
        {
            Transform signs = new GameObject("Signs").transform;
            signs.SetParent(world, false);
            var at = new List<Vector3>();
            var site = new List<int>();
            Color white = new Color(0.86f, 0.85f, 0.80f), black = new Color(0.07f, 0.07f, 0.08f), green = new Color(0.10f, 0.22f, 0.15f);
            foreach (WorldPlan.Path p in Plan.Paths)
            {
                int n = p.X.Length;
                if (p.Paved || p.Site < 0 || n < 60) continue;
                string name = Plan.Sites[p.Site].Name;
                Vector3 Sample(int k) => new Vector3(p.X[k], WorldY(Plan.HeightAt(p.X[k], p.Z[k])), p.Z[k]);

                // At the junction: a few metres up the track, on its right, read by someone turning in.
                int j = n - 8;
                Vector3 here = Sample(j), ahead = Sample(j - 6) - here;
                ahead.y = 0f;
                ahead.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, ahead);
                Vector3 post = here + side * 5.6f;
                post.y = WorldY(Plan.HeightAt(post.x, post.z));
                float km = n * 2f / 1000f;
                string far = km >= 0.95f ? $"{km:0.0} KM".Replace(',', '.') : $"{Mathf.Round(n * 2f / 50f) * 50f:0} M";
                SignBoard(signs, "Sign_" + p.Site, post, -ahead, new[] { name, far }, white, black, 0.03f, 1.5f);
                at.Add(post);
                site.Add(p.Site);

                // At the yard: the name over the gate side, facing whoever comes up the track.
                int g = Mathf.Min(n - 10, 20);
                Vector3 gate = Sample(g), inward = Sample(g - 6) - gate;
                inward.y = 0f;
                inward.Normalize();
                Vector3 board = gate + Vector3.Cross(Vector3.up, inward) * 6.2f;
                board.y = WorldY(Plan.HeightAt(board.x, board.z));
                SignBoard(signs, "Gate_" + p.Site, board, -inward, new[] { name }, green, white, 0.045f, 1.7f);
            }
            where = at.ToArray();
            which = site.ToArray();
        }
    }
}
