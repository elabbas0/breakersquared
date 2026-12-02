using Breaker.Vehicle;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The truckers' hut at the depot, built to the brief in <c>design/levels/truckers-hut.md</c>: a tarred
    /// weatherboard hut under a tin roof, lined with pine, where the day starts. Stove in the back corner, a table
    /// for four under the lamp, the key board by the door (<see cref="KeyBoard"/>), tea, stew, a flask and
    /// sandwiches (<see cref="HutComforts"/>). Everyone spawns at a place by the table.
    /// <para>The hut's own frame: the floor's middle at the origin and its top at height 0, the door in the wall
    /// at −Z, 6.2 m long (X) by 4.6 m deep (Z), the ridge along X.</para>
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private static Vector3[] _hutPlaces;
        private static Quaternion[] _hutFacing;

        // Walls are two skins on a centre plane: boards outside, lining inside.
        private const float HutOuter = 0.09f, HutInner = 0.04f;

        /// <summary>A plain painted material whose colour follows the code (Mat alone keeps what it first made).</summary>
        private static Material HutPaint(string name, Color colour, float smoothness, float metallic = 0f)
        {
            Material m = Mat(name, colour, smoothness);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material HutGlow(string name, Color colour, float nits)
        {
            Material m = HutPaint(name, colour, 0.4f);
            m.SetColor("_EmissiveColor", colour.linear * nits);
            m.SetColor("_EmissiveColorLDR", colour);
            m.SetFloat("_EmissiveIntensity", nits);
            m.SetFloat("_UseEmissiveIntensity", 1f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material HutGlass(string name)
        {
            Material m = Mat(name, Color.white, 0.95f);
            m.SetColor("_BaseColor", new Color(0.78f, 0.86f, 0.88f, 0.16f));
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_TransparentZWrite", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_CullMode", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A snapshot gone brown on the wall: a lorry on a road under hills.</summary>
        private static Texture2D HutPhotograph(string name, float seed)
        {
            const int w = 192, h = 128;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float hill = 52f + 26f * Mathf.PerlinNoise(x * 0.022f + seed, seed * 3f);
                    float v = y > hill ? Mathf.Lerp(0.78f, 0.92f, (y - hill) / 60f) : y > 44 ? 0.34f + 0.10f * Mathf.PerlinNoise(x * 0.2f, y * 0.2f + seed) : 0.52f + 0.12f * Mathf.PerlinNoise(x * 0.05f + seed, y * 0.3f);
                    int tx = x - (int)(seed * 7f) % 24;
                    bool bed = tx >= 46 && tx < 118 && y >= 46 && y < 64, cab = tx >= 118 && tx < 146 && y >= 46 && y < 76, glass = tx >= 126 && tx < 142 && y >= 61 && y < 71;
                    if (bed) v = 0.22f;
                    if (cab) v = 0.30f;
                    if (glass) v = 0.62f;
                    foreach (int cx in new[] { 62, 82, 134 })
                        if ((tx - cx) * (tx - cx) + (y - 42) * (y - 42) < 90) v = 0.10f;
                    v += 0.05f * (Mathf.PerlinNoise(x * 0.9f, y * 0.9f + seed) - 0.5f);
                    if (x < 7 || y < 7 || x >= w - 7 || y >= h - 7) v = 0.90f;
                    px[y * w + x] = new Color(v, v * 0.88f, v * 0.70f, 1f);
                }
            return SavePicture(name + "_" + MapName, px, w, h);
        }

        /// <summary>The district on the wall: contours, a river, the places a driver is sent to, pencil on the paper.</summary>
        private static Texture2D HutMap(string name)
        {
            const int w = 432, h = 312;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float height = Mathf.PerlinNoise(x * 0.009f + 4f, y * 0.009f + 1f) + 0.4f * Mathf.PerlinNoise(x * 0.03f, y * 0.03f + 7f);
                    float band = Mathf.Abs(Mathf.Repeat(height * 9f, 1f) - 0.5f), river = Mathf.Abs(Mathf.PerlinNoise(x * 0.006f + 9f, y * 0.006f + 2f) - 0.5f);
                    float stain = Mathf.PerlinNoise(x * 0.012f + 20f, y * 0.012f);
                    Color c = new Color(0.86f, 0.82f, 0.68f) * (0.9f + 0.1f * stain);
                    if (height > 0.8f) c = Color.Lerp(c, new Color(0.74f, 0.72f, 0.56f), 0.5f);
                    if (band < 0.035f) c = Color.Lerp(c, new Color(0.52f, 0.38f, 0.24f), 0.55f);
                    if (river < 0.012f) c = new Color(0.36f, 0.50f, 0.62f);
                    if (x % 72 == 0 || y % 72 == 0) c = Color.Lerp(c, new Color(0.3f, 0.3f, 0.3f), 0.25f);
                    if (x < 5 || y < 5 || x >= w - 5 || y >= h - 5) c = new Color(0.2f, 0.2f, 0.2f);
                    c.a = 1f;
                    px[y * w + x] = c;
                }
            var ink = new Color32(30, 28, 26, 255);
            var red = new Color32(170, 40, 30, 255);
            Stamp(px, w, h, 14, 12, "NORTH DISTRICT   SHEET 7", 2, ink);
            (string, int, int)[] places = { ("DEPOT", 90, 230), ("SAWMILL", 250, 250), ("VILLAGE", 300, 150), ("QUARRY", 70, 110), ("CAMP", 190, 80), ("MAST", 350, 60) };
            foreach ((string place, int x, int y) in places)
            {
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++) px[(h - 1 - (y + dy)) * w + x + dx] = ink;
                Stamp(px, w, h, x + 8, y - 6, place, 2, ink);
            }
            // The foreman's pencil: a ring round the depot, a cross where the bridge went.
            for (int a = 0; a < 360; a++)
            {
                int x = 90 + (int)(15f * Mathf.Cos(a * Mathf.Deg2Rad)), y = 230 + (int)(15f * Mathf.Sin(a * Mathf.Deg2Rad));
                px[(h - 1 - y) * w + x] = red; px[(h - 1 - y) * w + x + 1] = red;
            }
            for (int k = -8; k <= 8; k++)
                for (int t = 0; t < 2; t++)
                {
                    px[(h - 1 - (170 + k)) * w + 215 + k + t] = red;
                    px[(h - 1 - (170 - k)) * w + 215 + k + t] = red;
                }
            return SavePicture(name + "_" + MapName, px, w, h);
        }

        private static void BuildHut(Transform yard, Vector3 at, Quaternion facing, Surfaces s)
        {
            const float w = 6.2f, d = 4.6f, h = 2.4f, rise = 1.15f, over = 0.42f, ground = -0.12f;
            const float doorAt = -1.7f, doorW = 0.95f, doorH = 2.02f;
            float doorL = doorAt - doorW * 0.5f, doorR = doorAt + doorW * 0.5f;

            Material tar = Photo("M_Hut2_Boards", "weathered_brown_planks", new Color(0.92f, 0.80f, 0.68f), new Color(0.20f, 0.16f, 0.13f), 0.12f);
            Material pine = Photo("M_Hut2_Pine", "raw_plank_wall", new Color(1.0f, 0.90f, 0.72f), new Color(0.70f, 0.58f, 0.40f), 0.2f);
            Material deal = Photo("M_Hut2_Deal", "raw_plank_wall", new Color(0.72f, 0.58f, 0.42f), new Color(0.50f, 0.40f, 0.28f), 0.25f);
            Material floorBoards = Photo("M_Hut2_Floor", "raw_plank_wall", new Color(0.78f, 0.66f, 0.52f), new Color(0.36f, 0.30f, 0.22f), 0.2f);
            Material tin = Photo("M_Hut2_Tin", "corrugated_iron_02", new Color(1.0f, 1.02f, 1.05f), new Color(0.40f, 0.41f, 0.42f), 0.3f);
            Material stone = Photo("M_Hut2_Plinth", "concrete_wall_006", new Color(0.95f, 0.94f, 0.92f), new Color(0.45f, 0.44f, 0.42f), 0.15f);
            Material rag = Photo("M_Hut2_Rug", "hessian_380", new Color(0.62f, 0.40f, 0.30f), new Color(0.42f, 0.28f, 0.22f), 0.05f);
            Material bark = Photo("M_Hut2_Bark", "bark_brown_02", new Color(0.75f, 0.70f, 0.64f), new Color(0.30f, 0.24f, 0.18f), 0.08f);
            Material drum = Photo("M_Hut2_Barrel", "rusty_metal_02", new Color(0.42f, 0.55f, 0.66f), new Color(0.22f, 0.30f, 0.38f), 0.3f);
            Material trim = HutPaint("M_Hut2_Trim", new Color(0.80f, 0.78f, 0.70f), 0.3f);
            Material green = HutPaint("M_Hut2_Green", new Color(0.10f, 0.25f, 0.16f), 0.35f);
            Material iron = HutPaint("M_Hut2_Iron", new Color(0.05f, 0.05f, 0.055f), 0.42f, 0.6f);
            Material steel = HutPaint("M_Hut2_Steel", new Color(0.55f, 0.56f, 0.57f), 0.6f, 0.9f);
            Material brass = HutPaint("M_Hut2_Brass", new Color(0.72f, 0.56f, 0.24f), 0.65f, 0.9f);
            Material enamel = HutPaint("M_Hut2_Enamel", new Color(0.84f, 0.82f, 0.76f), 0.7f);
            Material blue = HutPaint("M_Hut2_Blue", new Color(0.16f, 0.26f, 0.42f), 0.65f);
            Material red = HutPaint("M_Hut2_Red", new Color(0.58f, 0.12f, 0.09f), 0.5f);
            Material cloth = HutPaint("M_Hut2_Curtain", new Color(0.56f, 0.24f, 0.18f), 0.05f);
            Material navy = HutPaint("M_Hut2_Navy", new Color(0.08f, 0.10f, 0.15f), 0.1f);
            Material orange = HutPaint("M_Hut2_Orange", new Color(0.86f, 0.36f, 0.06f), 0.15f);
            Material rubber = HutPaint("M_Hut2_Rubber", new Color(0.03f, 0.03f, 0.03f), 0.3f);
            Material cut = HutPaint("M_Hut2_CutWood", new Color(0.78f, 0.62f, 0.40f), 0.1f);
            Material paper = HutPaint("M_Hut2_Paper", new Color(0.80f, 0.74f, 0.60f), 0.1f);
            Material bakelite = HutPaint("M_Hut2_Bakelite", new Color(0.14f, 0.07f, 0.04f), 0.6f);
            Material glass = HutGlass("M_Hut2_Glass");
            Material bulb = HutGlow("M_Hut2_Bulb", new Color(1f, 0.80f, 0.52f), 4200f);
            Material ember = HutGlow("M_Hut2_Ember", new Color(1f, 0.38f, 0.08f), 520f);

            Transform hut = new GameObject("Hut").transform;
            hut.SetParent(yard, false);
            hut.SetPositionAndRotation(at - Vector3.up * ground, facing);          // the floor a step above the yard
            Quaternion id = Quaternion.identity, alongX = Quaternion.Euler(0f, 0f, 90f), alongZ = Quaternion.Euler(90f, 0f, 0f);

            // What is solid: boxes in the hut's own frame.
            void Solid(Vector3 centre, Vector3 size)
            {
                var c = hut.gameObject.AddComponent<BoxCollider>();
                c.center = centre;
                c.size = size;
                c.sharedMaterial = s.Hard;
            }

            var boards = new BoxMesh { Tile = 0.5f };          // outside skin
            var lining = new BoxMesh { Tile = 0.5f };          // inside skin
            var white = new BoxMesh();                         // frames, corner boards, barge boards
            var panes = new BoxMesh();
            var drapes = new BoxMesh();
            var timber = new BoxMesh { Tile = 0.6f };          // furniture and roof timbers
            var black = new BoxMesh();
            var metal = new BoxMesh();
            var shine = new BoxMesh();
            var cups = new BoxMesh();

            // A wall runs along X (front, back) or along Z (the two ends). "a" is the place along it, "off" the way out of the room.
            Vector3 P(bool x, float plane, float side, float a, float y, float off) => x ? new Vector3(a, y, plane + side * off) : new Vector3(plane + side * off, y, a);
            Vector3 S(bool x, float along, float tall, float thick) => x ? new Vector3(along, tall, thick) : new Vector3(thick, tall, along);
            void Piece(bool x, float plane, float side, float a0, float a1, float y0, float y1)
            {
                if (a1 - a0 < 0.001f || y1 - y0 < 0.001f) return;
                float grow = x ? HutOuter : 0f;                 // the long walls cover the ends of the short ones
                boards.Box(P(x, plane, side, (a0 + a1) * 0.5f, (y0 + y1) * 0.5f, HutOuter * 0.5f), id, S(x, a1 - a0 + (a0 < -w * 0.49f || a1 > w * 0.49f ? grow * 2f : 0f), y1 - y0, HutOuter));
                lining.Box(P(x, plane, side, (a0 + a1) * 0.5f, (y0 + y1) * 0.5f, -HutInner * 0.5f), id, S(x, a1 - a0, y1 - y0, HutInner));
            }
            void Wall(bool x, float plane, float side, float a0, float a1, params (float at, float wide, float lo, float hi)[] holes)
            {
                float from = a0;
                foreach ((float c, float wide, float lo, float hi) in holes)
                {
                    Piece(x, plane, side, from, c - wide * 0.5f, 0f, h);
                    Piece(x, plane, side, c - wide * 0.5f, c + wide * 0.5f, 0f, lo);
                    Piece(x, plane, side, c - wide * 0.5f, c + wide * 0.5f, hi, h);
                    from = c + wide * 0.5f;
                }
                Piece(x, plane, side, from, a1, 0f, h);
            }
            void Window(bool x, float plane, float side, float c, float wide, float lo, float hi)
            {
                float mid = (lo + hi) * 0.5f, tall = hi - lo;
                for (int e = -1; e <= 1; e += 2)
                {
                    // Outside frame, inside architrave, and the lining of the opening itself.
                    white.Box(P(x, plane, side, c + e * (wide * 0.5f + 0.035f), mid, HutOuter + 0.012f), id, S(x, 0.07f, tall + 0.14f, 0.03f));
                    white.Box(P(x, plane, side, c, mid + e * (tall * 0.5f + 0.035f), HutOuter + 0.012f), id, S(x, wide + 0.14f, 0.07f, 0.03f));
                    white.Box(P(x, plane, side, c + e * (wide * 0.5f + 0.03f), mid, -HutInner - 0.008f), id, S(x, 0.06f, tall + 0.12f, 0.02f));
                    white.Box(P(x, plane, side, c, mid + e * (tall * 0.5f + 0.03f), -HutInner - 0.008f), id, S(x, wide + 0.12f, 0.06f, 0.02f));
                    white.Box(P(x, plane, side, c + e * (wide * 0.5f - 0.011f), mid, 0.025f), id, S(x, 0.022f, tall, HutOuter + HutInner));
                    white.Box(P(x, plane, side, c, mid + e * (tall * 0.5f - 0.011f), 0.025f), id, S(x, wide, 0.022f, HutOuter + HutInner));
                    // Curtains, drawn back.
                    drapes.Box(P(x, plane, side, c + e * (wide * 0.5f - 0.04f), mid + 0.06f, -HutInner - 0.06f), id, S(x, 0.26f, tall + 0.06f, 0.035f));
                }
                white.Box(P(x, plane, side, c, mid, 0.03f), id, S(x, 0.03f, tall, 0.035f));          // glazing bars
                white.Box(P(x, plane, side, c, mid, 0.03f), id, S(x, wide, 0.03f, 0.035f));
                white.Box(P(x, plane, side, c, lo - 0.02f, HutOuter + 0.04f), id, S(x, wide + 0.2f, 0.04f, 0.11f));          // the sill, outside and in
                white.Box(P(x, plane, side, c, lo - 0.015f, -HutInner - 0.05f), id, S(x, wide + 0.14f, 0.03f, 0.11f));
                metal.Box(P(x, plane, side, c, hi + 0.11f, -HutInner - 0.06f), id, S(x, wide + 0.34f, 0.018f, 0.018f));      // curtain rod
                panes.Box(P(x, plane, side, c, mid, 0.03f), id, S(x, wide, tall, 0.006f));
            }

            // ---------------------------------------------------------------- the shell
            const float winFront = 1.3f, winFrontW = 1.4f, winLo = 0.95f, winHi = 1.9f, winSide = 0.2f, winSideW = 1.1f;
            Wall(true, -d * 0.5f, -1f, -w * 0.5f, w * 0.5f, (doorAt, doorW, 0f, doorH), (winFront, winFrontW, winLo, winHi));
            Wall(true, d * 0.5f, 1f, -w * 0.5f, w * 0.5f);
            Wall(false, -w * 0.5f, -1f, -d * 0.5f, d * 0.5f);
            Wall(false, w * 0.5f, 1f, -d * 0.5f, d * 0.5f, (winSide, winSideW, winLo, 1.85f));
            Window(true, -d * 0.5f, -1f, winFront, winFrontW, winLo, winHi);
            Window(false, w * 0.5f, 1f, winSide, winSideW, winLo, 1.85f);
            for (int e = -1; e <= 1; e += 2)
            {
                // Gable ends, outside and in.
                float xo = e * (w * 0.5f + HutOuter), xi = e * (w * 0.5f - HutInner);
                boards.Poly(new[] { new Vector3(xo, h, -d * 0.5f - HutOuter), new Vector3(xo, h, d * 0.5f + HutOuter), new Vector3(xo, h + rise + 0.045f, 0f) }, Vector3.right * e);
                lining.Poly(new[] { new Vector3(xi, h, -d * 0.5f), new Vector3(xi, h, d * 0.5f), new Vector3(xi, h + rise, 0f) }, Vector3.left * e);
                // Corner boards.
                for (int f = -1; f <= 1; f += 2)
                    white.Box(new Vector3(e * (w * 0.5f + HutOuter + 0.005f), h * 0.5f, f * (d * 0.5f + HutOuter + 0.005f)), id, new Vector3(0.11f, h, 0.11f));
            }
            // The door frame, the threshold, and the door standing open against the wall outside.
            for (int e = -1; e <= 1; e += 2)
                white.Box(new Vector3(doorAt + e * (doorW * 0.5f + 0.035f), doorH * 0.5f, -d * 0.5f - 0.025f), id, new Vector3(0.07f, doorH, 0.17f));
            white.Box(new Vector3(doorAt, doorH + 0.035f, -d * 0.5f - 0.025f), id, new Vector3(doorW + 0.14f, 0.07f, 0.17f));
            timber.Box(new Vector3(doorAt, 0.012f, -d * 0.5f - 0.025f), id, new Vector3(doorW, 0.025f, 0.17f));
            {
                Quaternion swing = Quaternion.Euler(0f, -8f, 0f);
                Vector3 hinge = new Vector3(doorL - 0.04f, 0f, -d * 0.5f - HutOuter - 0.04f), leaf = hinge + swing * new Vector3(-doorW * 0.5f, doorH * 0.5f, 0f);
                var door = new BoxMesh { Tile = 0.5f };
                door.Box(leaf, swing, new Vector3(doorW, doorH, 0.04f));
                foreach (float y in new[] { -0.75f, 0f, 0.75f }) door.Box(leaf + swing * new Vector3(0f, y, -0.032f), swing, new Vector3(doorW - 0.06f, 0.11f, 0.025f));
                door.Box(leaf + swing * new Vector3(0f, 0.375f, -0.032f), swing * Quaternion.Euler(0f, 0f, 40f), new Vector3(0.95f, 0.09f, 0.022f));
                door.Box(leaf + swing * new Vector3(0f, -0.375f, -0.032f), swing * Quaternion.Euler(0f, 0f, 40f), new Vector3(0.95f, 0.09f, 0.022f));
                MeshObject(hut, "Door", door, green);
                black.Box(leaf + swing * new Vector3(-doorW * 0.5f + 0.09f, -0.02f, -0.06f), swing, new Vector3(0.03f, 0.16f, 0.05f));          // the latch
                for (int k = -1; k <= 1; k += 2) black.Box(leaf + swing * new Vector3(doorW * 0.5f - 0.14f, k * 0.75f, -0.05f), swing, new Vector3(0.3f, 0.04f, 0.012f));
            }

            // Plinth and floor.
            var footing = new BoxMesh();
            footing.Box(new Vector3(0f, -0.16f, 0f), id, new Vector3(w + 0.36f, 0.32f, d + 0.36f));
            MeshObject(hut, "Plinth", footing, stone);
            var floor = new BoxMesh { Tile = 0.6f };
            floor.Box(new Vector3(0f, -0.005f, 0f), id, new Vector3(w - 0.08f, 0.03f, d - 0.08f));
            floor.Box(new Vector3(doorAt, -0.11f, -d * 0.5f - 0.18f - 0.3f), id, new Vector3(1.3f, 0.14f, 0.6f));          // the step
            MeshObject(hut, "Floor", floor, floorBoards);
            Solid(new Vector3(0f, -0.155f, 0f), new Vector3(w + 0.36f, 0.33f, d + 0.36f));
            Solid(new Vector3(doorAt, -0.11f, -d * 0.5f - 0.48f), new Vector3(1.3f, 0.14f, 0.6f));

            // The roof: tin on boards on rafters, ties across, a ridge cap, barge boards and fascias.
            float pitch = Mathf.Atan2(rise, d * 0.5f), run = Mathf.Sqrt(rise * rise + d * d * 0.25f), deg = pitch * Mathf.Rad2Deg;
            var sheet = new BoxMesh { Tile = 0.4f };
            var sark = new BoxMesh { Tile = 0.5f };
            for (int e = -1; e <= 1; e += 2)
            {
                Quaternion tilt = Quaternion.Euler(e * deg, 0f, 0f);
                Vector3 down = new Vector3(0f, -Mathf.Sin(pitch), e * Mathf.Cos(pitch)), up = new Vector3(0f, Mathf.Cos(pitch), e * Mathf.Sin(pitch));
                Vector3 mid = new Vector3(0f, h + rise * 0.5f, e * d * 0.25f), slab = mid + down * (over * 0.5f);
                sheet.Box(slab + up * 0.075f, tilt, new Vector3(w + 0.9f, 0.03f, run + over));
                sark.Box(slab + up * 0.04f, tilt, new Vector3(w + 0.86f, 0.03f, run + over - 0.02f));
                for (float x = -2.8f; x <= 2.81f; x += 0.8f) timber.Box(mid + new Vector3(x, 0f, 0f) - up * 0.03f, tilt, new Vector3(0.06f, 0.11f, run));
                for (int g = -1; g <= 1; g += 2) white.Box(slab + new Vector3(g * (w * 0.5f + 0.45f), 0f, 0f) + up * 0.01f, tilt, new Vector3(0.03f, 0.17f, run + over + 0.02f));
                white.Box(mid + down * (run * 0.5f + over) + up * 0.0f, tilt, new Vector3(w + 0.9f, 0.15f, 0.03f));
                sheet.Box(new Vector3(0f, h + rise, 0f) + down * 0.11f + up * 0.1f, tilt, new Vector3(w + 0.94f, 0.025f, 0.24f));
            }
            MeshObject(hut, "RoofTin", sheet, tin);
            MeshObject(hut, "RoofBoards", sark, pine);
            foreach (float x in new[] { -2.0f, -0.55f, 0.9f, 2.35f })
            {
                timber.Box(new Vector3(x, h + 0.065f, 0f), id, new Vector3(0.09f, 0.13f, d - 0.06f));
                timber.Box(new Vector3(x, h + 0.13f + (rise - 0.2f) * 0.5f, 0f), id, new Vector3(0.08f, rise - 0.2f, 0.08f));
            }
            timber.Box(new Vector3(0f, h + rise - 0.09f, 0f), id, new Vector3(w - 0.1f, 0.12f, 0.07f));
            Solid(new Vector3(0f, h * 0.5f, d * 0.5f + 0.025f), new Vector3(w + 0.18f, h, HutOuter + HutInner));
            Solid(new Vector3(-w * 0.5f - 0.025f, h * 0.5f, 0f), new Vector3(HutOuter + HutInner, h, d));
            Solid(new Vector3(w * 0.5f + 0.025f, h * 0.5f, 0f), new Vector3(HutOuter + HutInner, h, d));
            Solid(new Vector3((-w * 0.5f + doorL) * 0.5f, h * 0.5f, -d * 0.5f - 0.025f), new Vector3(doorL + w * 0.5f, h, HutOuter + HutInner));
            Solid(new Vector3((doorR + w * 0.5f) * 0.5f, h * 0.5f, -d * 0.5f - 0.025f), new Vector3(w * 0.5f - doorR, h, HutOuter + HutInner));
            Solid(new Vector3(doorAt, (doorH + h) * 0.5f, -d * 0.5f - 0.025f), new Vector3(doorW, h - doorH, HutOuter + HutInner));
            Solid(new Vector3(0f, h + 0.55f, 0f), new Vector3(w + 0.8f, 0.2f, d + 0.8f));

            // ---------------------------------------------------------------- the stove corner
            Vector3 stove = new Vector3(-w * 0.5f + 0.75f, 0f, d * 0.5f - 0.75f);
            var hearth = new BoxMesh();
            hearth.Box(stove + new Vector3(-0.05f, 0.03f, 0.05f), id, new Vector3(1.15f, 0.04f, 1.15f));
            // Tin sheet on the two walls behind it, against the heat.
            MeshObject(hut, "Hearth", hearth, stone);
            var shield = new BoxMesh { Tile = 0.4f };
            shield.Box(new Vector3(-w * 0.5f + HutInner + 0.006f, 0.75f, stove.z + 0.05f), id, new Vector3(0.008f, 1.4f, 1.15f));
            shield.Box(new Vector3(stove.x - 0.05f, 0.75f, d * 0.5f - HutInner - 0.006f), id, new Vector3(1.15f, 1.4f, 0.008f));
            MeshObject(hut, "HeatShield", shield, tin, false);
            for (int k = 0; k < 3; k++)
            {
                float a = k * 120f * Mathf.Deg2Rad + 0.5f;
                black.Box(stove + new Vector3(Mathf.Cos(a) * 0.2f, 0.13f, Mathf.Sin(a) * 0.2f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 12f), new Vector3(0.05f, 0.18f, 0.05f));
            }
            black.Cyl(stove + new Vector3(0f, 0.25f, 0f), id, 0.20f, 0.24f, 0.08f, 16);
            black.Cyl(stove + new Vector3(0f, 0.41f, 0f), id, 0.24f, 0.28f, 0.24f, 16);
            black.Cyl(stove + new Vector3(0f, 0.545f, 0f), id, 0.285f, 0.285f, 0.03f, 16);          // the belly band
            black.Cyl(stove + new Vector3(0f, 0.67f, 0f), id, 0.28f, 0.24f, 0.22f, 16);
            black.Cyl(stove + new Vector3(0f, 0.795f, 0f), id, 0.31f, 0.31f, 0.03f, 18);            // the top plate
            Vector3 mouth = new Vector3(1f, 0f, -1f).normalized;
            Quaternion toRoom = Quaternion.LookRotation(mouth, Vector3.up);
            black.Box(stove + mouth * 0.265f + Vector3.up * 0.42f, toRoom, new Vector3(0.22f, 0.2f, 0.04f));               // the fire door
            black.Box(stove + mouth * 0.255f + Vector3.up * 0.26f, toRoom, new Vector3(0.16f, 0.05f, 0.06f));              // the ash door
            black.Box(stove + mouth * 0.30f + Vector3.up * 0.42f + toRoom * new Vector3(0.09f, 0f, 0f), toRoom, new Vector3(0.02f, 0.07f, 0.03f));
            var fire = new BoxMesh();
            for (int k = -1; k <= 1; k++) fire.Box(stove + mouth * 0.287f + Vector3.up * 0.42f + toRoom * new Vector3(k * 0.05f - 0.02f, 0f, 0f), toRoom, new Vector3(0.028f, 0.11f, 0.004f));
            MeshObject(hut, "Embers", fire, ember, false);
            Vector3 flue = stove + new Vector3(0f, 0f, 0.2f);
            black.Cyl(flue + Vector3.up * 2.16f, id, 0.065f, 0.065f, 2.7f, 12);
            black.Cyl(flue + Vector3.up * 0.84f, id, 0.085f, 0.07f, 0.06f, 12);
            black.Cyl(flue + Vector3.up * 3.56f, id, 0.15f, 0.02f, 0.1f, 12);                        // the cowl
            black.Cyl(flue + Vector3.up * (h + rise * (1f - flue.z / (d * 0.5f)) + 0.12f), id, 0.13f, 0.08f, 0.1f, 12);    // the collar where it leaves the roof
            // Kettle and stew pot on the plate.
            Vector3 kettle = stove + new Vector3(0.14f, 0.81f, -0.06f), pot = stove + new Vector3(-0.12f, 0.81f, -0.10f);
            shine.Cyl(kettle + Vector3.up * 0.055f, id, 0.085f, 0.06f, 0.11f, 14);
            shine.Cyl(kettle + Vector3.up * 0.118f, id, 0.045f, 0.04f, 0.015f, 12);
            shine.Box(kettle + new Vector3(0.09f, 0.07f, 0f), Quaternion.Euler(0f, 0f, 40f), new Vector3(0.09f, 0.022f, 0.022f));
            black.Box(kettle + new Vector3(0f, 0.19f, 0f), id, new Vector3(0.11f, 0.012f, 0.014f));
            for (int e = -1; e <= 1; e += 2) black.Box(kettle + new Vector3(e * 0.055f, 0.155f, 0f), id, new Vector3(0.008f, 0.07f, 0.012f));
            cups.Cyl(pot + Vector3.up * 0.07f, id, 0.115f, 0.12f, 0.14f, 16);
            cups.Cyl(pot + Vector3.up * 0.146f, id, 0.125f, 0.11f, 0.014f, 16);
            black.Cyl(pot + Vector3.up * 0.165f, id, 0.016f, 0.02f, 0.025f, 8);
            for (int e = -1; e <= 1; e += 2) black.Box(pot + new Vector3(e * 0.135f, 0.11f, 0f), id, new Vector3(0.04f, 0.012f, 0.05f));
            Solid(stove + new Vector3(0f, 0.42f, 0f), new Vector3(0.6f, 0.84f, 0.6f));
            // The wood box, full, and the poker beside it.
            Vector3 box = new Vector3(stove.x + 0.95f, 0f, d * 0.5f - HutInner - 0.27f);
            timber.Box(box + new Vector3(0f, 0.03f, 0f), id, new Vector3(0.7f, 0.03f, 0.46f));
            for (int e = -1; e <= 1; e += 2)
            {
                timber.Box(box + new Vector3(e * 0.34f, 0.22f, 0f), id, new Vector3(0.025f, 0.4f, 0.46f));
                timber.Box(box + new Vector3(0f, 0.22f, e * 0.218f), id, new Vector3(0.7f, 0.4f, 0.025f));
            }
            var logs = new BoxMesh { Tile = 1.5f };
            var logEnds = new BoxMesh();
            var rng = new System.Random(71);
            float Rand(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            for (int row = 0; row < 3; row++)
                for (int k = 0; k < 3 - row % 2; k++)
                    logs.Cyl(box + new Vector3(Rand(-0.02f, 0.02f), 0.13f + row * 0.125f, -0.13f + k * 0.13f + (row % 2) * 0.065f), alongX * Quaternion.Euler(0f, Rand(-6f, 6f), 0f), 0.06f, Rand(0.052f, 0.064f), Rand(0.5f, 0.6f), 8, logEnds);
            black.Cyl(box + new Vector3(0.45f, 0.4f, 0.12f), Quaternion.Euler(8f, 0f, -6f), 0.008f, 0.008f, 0.8f, 6);
            Solid(box + new Vector3(0f, 0.25f, 0f), new Vector3(0.72f, 0.5f, 0.48f));

            // ---------------------------------------------------------------- the table under the lamp
            Vector3 table = new Vector3(0.9f, 0f, 0.3f);
            timber.Box(table + new Vector3(0f, 0.745f, 0f), id, new Vector3(1.75f, 0.045f, 0.82f));
            timber.Box(table + new Vector3(0f, 0.68f, 0f), id, new Vector3(1.5f, 0.09f, 0.62f));          // the apron
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2) timber.Box(table + new Vector3(a * 0.76f, 0.36f, b * 0.32f), id, new Vector3(0.075f, 0.72f, 0.075f));
            for (int b = -1; b <= 1; b += 2)
            {
                timber.Box(table + new Vector3(0f, 0.44f, b * 0.74f), id, new Vector3(1.7f, 0.04f, 0.3f));
                timber.Box(table + new Vector3(0f, 0.2f, b * 0.74f), id, new Vector3(1.4f, 0.05f, 0.05f));
                for (int a = -1; a <= 1; a += 2) timber.Box(table + new Vector3(a * 0.72f, 0.21f, b * 0.74f), id, new Vector3(0.05f, 0.42f, 0.26f));
                Solid(table + new Vector3(0f, 0.23f, b * 0.74f), new Vector3(1.7f, 0.46f, 0.3f));
            }
            Solid(table + new Vector3(0f, 0.385f, 0f), new Vector3(1.75f, 0.77f, 0.82f));
            float top = 0.7675f;
            Vector3[] seats =
            {
                table + new Vector3(-0.45f, 0f, -1f), table + new Vector3(0.45f, 0f, -1f), table + new Vector3(-0.45f, 0f, 1f), table + new Vector3(0.45f, 0f, 1f),
            };
            for (int i = 0; i < seats.Length; i++)
            {
                Vector3 mug = new Vector3(seats[i].x + (i % 2 == 0 ? 0.08f : -0.05f), top, table.z + seats[i].z * 0.26f);
                BoxMesh into = i == 1 ? shine : cups;
                into.Cyl(mug + Vector3.up * 0.045f, id, 0.036f, 0.042f, 0.09f, 12);
                into.Box(mug + new Vector3(0.05f, 0.045f, 0f), id, new Vector3(0.022f, 0.05f, 0.012f));
            }
            // The teapot on its board, the sugar tin, a spoon, yesterday's paper.
            Vector3 teapot = table + new Vector3(-0.05f, top, 0.02f);
            timber.Box(teapot + new Vector3(0f, 0.008f, 0f), id, new Vector3(0.24f, 0.016f, 0.24f));
            var pots = new BoxMesh();
            pots.Cyl(teapot + Vector3.up * 0.075f, id, 0.085f, 0.07f, 0.12f, 14);
            pots.Cyl(teapot + Vector3.up * 0.142f, id, 0.05f, 0.04f, 0.016f, 12);
            pots.Cyl(teapot + Vector3.up * 0.158f, id, 0.012f, 0.016f, 0.02f, 8);
            pots.Box(teapot + new Vector3(0.105f, 0.085f, 0f), Quaternion.Euler(0f, 0f, 42f), new Vector3(0.1f, 0.024f, 0.024f));
            pots.Box(teapot + new Vector3(-0.115f, 0.08f, 0f), id, new Vector3(0.016f, 0.08f, 0.018f));
            for (int e = -1; e <= 1; e += 2) pots.Box(teapot + new Vector3(-0.1f, 0.08f + e * 0.04f, 0f), id, new Vector3(0.04f, 0.014f, 0.018f));
            MeshObject(hut, "Teapot", pots, blue, false);
            shine.Cyl(table + new Vector3(0.3f, top + 0.045f, 0.12f), id, 0.04f, 0.04f, 0.09f, 12);
            shine.Box(table + new Vector3(0.36f, top + 0.004f, -0.1f), Quaternion.Euler(0f, 35f, 0f), new Vector3(0.11f, 0.004f, 0.016f));
            Texture2D news = SheetPicture("HutPaper", "THE NORTHERN POST", "FROST TO HOLD ALL WEEK. TIMBER PRICES UP AGAIN. THE BRIDGE AT THE NARROWS IS STILL OUT, AND NO WORD FROM THE COUNTY ON WHEN.", out float newsTall);
            var sheetOfNews = new BoxMesh();
            Quaternion askew = Quaternion.Euler(0f, 14f, 0f);
            sheetOfNews.Face(table + new Vector3(-0.56f, top + 0.004f, -0.08f), askew * Vector3.right, askew * Vector3.forward, Vector3.up, 0.30f, 0.30f * newsTall);
            MeshObject(hut, "Newspaper", sheetOfNews, PictureMaterial("M_Hut2_News_" + MapName, news, 0.1f), false);
            // A rag rug between the table and the door.
            var rug = new BoxMesh { Tile = 1.2f };
            rug.Box(new Vector3(-1.3f, 0.016f, -0.9f), Quaternion.Euler(0f, 4f, 0f), new Vector3(1.5f, 0.012f, 0.95f));
            MeshObject(hut, "Rug", rug, rag, false);

            // The lamp: an enamel shade on a flex from the tie beam, and the light it gives.
            Vector3 lampAt = new Vector3(table.x, 1.86f, table.z);
            black.Cyl(new Vector3(lampAt.x, (h + lampAt.y) * 0.5f + 0.04f, lampAt.z), id, 0.006f, 0.006f, h - lampAt.y - 0.08f, 6);
            var shade = new BoxMesh();
            shade.Cyl(lampAt + Vector3.up * 0.0f, id, 0.20f, 0.05f, 0.11f, 18);
            shade.Cyl(lampAt + Vector3.up * 0.08f, id, 0.045f, 0.03f, 0.06f, 10);
            MeshObject(hut, "LampShade", shade, green, false);
            var shadeIn = new BoxMesh();
            shadeIn.Cyl(lampAt + Vector3.down * 0.054f, id, 0.195f, 0.195f, 0.002f, 18);
            MeshObject(hut, "LampShadeInside", shadeIn, enamel, false);
            var glow = new BoxMesh();
            glow.Cyl(lampAt + Vector3.down * 0.085f, id, 0.02f, 0.032f, 0.06f, 10);
            MeshObject(hut, "LampBulb", glow, bulb, false);
            Light Lamp(string name, Vector3 where, Color colour, float candela, float range, bool shadows)
            {
                var go = new GameObject(name);
                go.transform.SetParent(hut, false);
                go.transform.localPosition = where;
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = colour;
                l.range = range;
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
                if (go.GetComponent<HDAdditionalLightData>() == null) go.AddComponent<HDAdditionalLightData>();
                l.lightUnit = LightUnit.Candela;
                l.intensity = candela;
                return l;
            }
            Lamp("LampLight", lampAt + Vector3.down * 0.16f, new Color(1f, 0.80f, 0.56f), 190f, 7.5f, true);
            Lamp("StoveLight", stove + mouth * 0.45f + Vector3.up * 0.42f, new Color(1f, 0.45f, 0.14f), 9f, 2.6f, false);

            // ---------------------------------------------------------------- the back wall: shelves
            float wallIn = d * 0.5f - HutInner;
            Vector3 lower = new Vector3(1.0f, 1.25f, wallIn - 0.125f), upper = new Vector3(1.0f, 1.68f, wallIn - 0.11f);
            timber.Box(lower, id, new Vector3(3.0f, 0.028f, 0.25f));
            timber.Box(upper, id, new Vector3(3.0f, 0.028f, 0.22f));
            foreach (float x in new[] { -0.3f, 1.0f, 2.3f })
            {
                timber.Box(new Vector3(x, lower.y - 0.1f, wallIn - 0.1f), id, new Vector3(0.03f, 0.17f, 0.2f));
                timber.Box(new Vector3(x, upper.y - 0.1f, wallIn - 0.09f), id, new Vector3(0.03f, 0.17f, 0.18f));
            }
            float onLower = lower.y + 0.014f, onUpper = upper.y + 0.014f;
            // Flask, sandwiches in paper and string, the wireless, a storm lantern.
            Vector3 flaskAt = new Vector3(0.0f, onLower, lower.z);
            var flaskBody = new BoxMesh();
            flaskBody.Cyl(flaskAt + Vector3.up * 0.11f, id, 0.045f, 0.045f, 0.22f, 12);
            MeshObject(hut, "FlaskBody", flaskBody, green, false);
            shine.Cyl(flaskAt + Vector3.up * 0.245f, id, 0.042f, 0.036f, 0.05f, 12);
            shine.Cyl(flaskAt + Vector3.up * 0.005f, id, 0.047f, 0.047f, 0.01f, 12);
            Vector3 breadAt = new Vector3(0.45f, onLower, lower.z);
            var parcel = new BoxMesh();
            parcel.Box(breadAt + Vector3.up * 0.04f, Quaternion.Euler(0f, 12f, 0f), new Vector3(0.2f, 0.08f, 0.15f));
            parcel.Box(breadAt + new Vector3(0.03f, 0.11f, 0f), Quaternion.Euler(0f, -8f, 0f), new Vector3(0.18f, 0.06f, 0.14f));
            MeshObject(hut, "Sandwich parcels", parcel, paper, false);
            var radio = new BoxMesh();
            Vector3 radioAt = new Vector3(1.25f, onLower, lower.z);
            radio.Box(radioAt + Vector3.up * 0.1f, id, new Vector3(0.34f, 0.2f, 0.13f));
            MeshObject(hut, "Wireless", radio, bakelite, false);
            cups.Box(radioAt + new Vector3(-0.06f, 0.1f, -0.067f), id, new Vector3(0.17f, 0.14f, 0.006f));          // the speaker cloth
            for (int k = 0; k < 2; k++) shine.Cyl(radioAt + new Vector3(0.09f, 0.06f + k * 0.08f, -0.072f), alongZ, 0.018f, 0.018f, 0.016f, 10);
            shine.Cyl(radioAt + new Vector3(0.14f, 0.36f, 0.03f), Quaternion.Euler(0f, 0f, -14f), 0.003f, 0.003f, 0.34f, 5);
            Vector3 lantern = new Vector3(2.1f, onLower, lower.z);
            black.Cyl(lantern + Vector3.up * 0.03f, id, 0.065f, 0.055f, 0.06f, 12);
            panes.Cyl(lantern + Vector3.up * 0.13f, id, 0.04f, 0.05f, 0.14f, 12);
            black.Cyl(lantern + Vector3.up * 0.22f, id, 0.055f, 0.03f, 0.05f, 12);
            for (int e = -1; e <= 1; e += 2) black.Box(lantern + new Vector3(e * 0.07f, 0.16f, 0f), id, new Vector3(0.006f, 0.24f, 0.006f));
            black.Box(lantern + new Vector3(0f, 0.285f, 0f), id, new Vector3(0.146f, 0.006f, 0.006f));
            // The upper shelf: tins, ledgers, the first-aid box.
            Material[] labels = { red, blue, enamel, green };
            var tins = new[] { new BoxMesh(), new BoxMesh(), new BoxMesh(), new BoxMesh() };
            for (int k = 0; k < 7; k++)
            {
                float r = Rand(0.038f, 0.055f), tall = Rand(0.09f, 0.15f);
                tins[k % 4].Cyl(new Vector3(-0.3f + k * 0.135f + Rand(-0.01f, 0.01f), onUpper + tall * 0.5f, upper.z + Rand(-0.02f, 0.02f)), id, r, r, tall, 12, shine);
            }
            for (int k = 0; k < 4; k++) MeshObject(hut, "Tins" + k, tins[k], labels[k], false);
            for (int k = 0; k < 4; k++)
            {
                float lean = k == 3 ? 14f : 0f;
                (k % 2 == 0 ? tins[0] : tins[1]).Box(new Vector3(0.9f + k * 0.052f + (k == 3 ? 0.03f : 0f), onUpper + 0.12f, upper.z), Quaternion.Euler(0f, 0f, -lean), new Vector3(0.042f, 0.24f, 0.17f));
            }
            var aid = new BoxMesh();
            Vector3 aidAt = new Vector3(2.0f, onUpper + 0.09f, upper.z);
            aid.Box(aidAt, id, new Vector3(0.3f, 0.18f, 0.12f));
            MeshObject(hut, "FirstAid", aid, enamel, false);
            var cross = new BoxMesh();
            cross.Box(aidAt + new Vector3(0f, 0f, -0.062f), id, new Vector3(0.09f, 0.03f, 0.004f));
            cross.Box(aidAt + new Vector3(0f, 0f, -0.062f), id, new Vector3(0.03f, 0.09f, 0.0045f));
            MeshObject(hut, "FirstAidCross", cross, red, false);

            // ---------------------------------------------------------------- the west wall: what hangs there
            float westIn = -w * 0.5f + HutInner + 0.012f;
            void Hang(string name, Texture2D picture, float z, float y, float wide, float tall, bool framed)
            {
                var face = new BoxMesh();
                face.Face(new Vector3(westIn + 0.012f, y, z), Vector3.forward, Vector3.up, Vector3.right, wide, tall);
                MeshObject(hut, name, face, PictureMaterial($"M_Hut2_{name}_{MapName}", picture, 0.15f), false);
                if (!framed) return;
                for (int e = -1; e <= 1; e += 2)
                {
                    black.Box(new Vector3(westIn + 0.008f, y + e * (tall * 0.5f + 0.012f), z), id, new Vector3(0.022f, 0.024f, wide + 0.048f));
                    black.Box(new Vector3(westIn + 0.008f, y, z + e * (wide * 0.5f + 0.012f)), id, new Vector3(0.022f, tall, 0.024f));
                }
            }
            Hang("Map", HutMap("HutMap"), -0.05f, 1.5f, 0.92f, 0.92f * 312f / 432f, true);
            Hang("Photograph1", HutPhotograph("HutPhoto1", 2.3f), 0.72f, 1.72f, 0.3f, 0.2f, true);
            Hang("Photograph2", HutPhotograph("HutPhoto2", 5.1f), 0.78f, 1.42f, 0.3f, 0.2f, true);
            Texture2D month = SheetPicture("HutCalendar", "NOVEMBER", "1 2 3 4 5 6 7\n8 9 10 11 12 13 14\n15 16 17 18 19 20 21\n22 23 24 25 26 27 28\n29 30\n\nHALVORSEN HAULAGE\nANY LOAD, ANY ROAD", out float monthTall);
            Hang("Calendar", month, -0.82f, 1.5f, 0.3f, 0.3f * monthTall, false);
            // Coat rail by the door: a donkey jacket, a hi-vis coat, a hard hat; boots on the tray under them.
            timber.Box(new Vector3(westIn + 0.004f, 1.78f, -1.5f), id, new Vector3(0.025f, 0.09f, 1.15f));
            var coatsA = new BoxMesh();
            var coatsB = new BoxMesh();
            for (int k = 0; k < 4; k++)
            {
                float z = -1.95f + k * 0.3f;
                metal.Box(new Vector3(westIn + 0.05f, 1.78f, z), Quaternion.Euler(0f, 0f, 25f), new Vector3(0.08f, 0.014f, 0.014f));
                if (k >= 2) continue;
                BoxMesh coat = k == 1 ? coatsB : coatsA;
                coat.Box(new Vector3(westIn + 0.085f, 1.28f, z), Quaternion.Euler(0f, Rand(-6f, 6f), 3f), new Vector3(0.11f, 0.92f, 0.26f));
                coat.Box(new Vector3(westIn + 0.10f, 1.34f, z - 0.16f), Quaternion.Euler(4f, 0f, 5f), new Vector3(0.09f, 0.7f, 0.1f));
                coat.Box(new Vector3(westIn + 0.10f, 1.34f, z + 0.16f), Quaternion.Euler(-4f, 0f, 5f), new Vector3(0.09f, 0.7f, 0.1f));
            }
            MeshObject(hut, "Coats", coatsA, navy, false);
            MeshObject(hut, "HiVis", coatsB, orange, false);
            var hat = new BoxMesh();
            hat.Cyl(new Vector3(westIn + 0.13f, 1.76f, -1.35f), id, 0.115f, 0.08f, 0.1f, 14);
            hat.Cyl(new Vector3(westIn + 0.13f, 1.708f, -1.35f), id, 0.14f, 0.14f, 0.012f, 14);
            MeshObject(hut, "HardHat", hat, HutPaint("M_Hut2_HatYellow", new Color(0.85f, 0.68f, 0.10f), 0.55f), false);
            metal.Box(new Vector3(westIn + 0.2f, 0.025f, -1.55f), id, new Vector3(0.34f, 0.02f, 0.8f));
            var boots = new BoxMesh();
            for (int k = 0; k < 4; k++)
            {
                Vector3 b = new Vector3(westIn + 0.2f, 0.035f, -1.86f + k * 0.2f + (k >= 2 ? 0.06f : 0f));
                boots.Box(b + new Vector3(0.02f, 0.05f, 0f), id, new Vector3(0.27f, 0.1f, 0.1f));
                boots.Box(b + new Vector3(-0.06f, 0.2f, 0f), Quaternion.Euler(0f, 0f, k == 3 ? 10f : 2f), new Vector3(0.11f, 0.3f, 0.1f));
            }
            MeshObject(hut, "Boots", boots, rubber, false);

            // ---------------------------------------------------------------- the key board
            Vector3 keys = new Vector3(-0.6f, 1.45f, -d * 0.5f + HutInner + 0.015f);
            timber.Box(keys, id, new Vector3(0.98f, 0.44f, 0.03f));
            timber.Box(keys + new Vector3(0f, 0.235f, 0.01f), id, new Vector3(1.04f, 0.03f, 0.06f));
            string[] names = { "BANZ", "FORILLA", "GROG" };
            var board = hut.gameObject.AddComponent<KeyBoard>();
            board.Rings = new Transform[names.Length];
            board.Names = names;
            Texture2D lettering = BoardPicture("KeyBoard", new[] { "BANZ   FORILLA   GROG" }, new Color(0.80f, 0.77f, 0.68f), new Color(0.10f, 0.10f, 0.11f), out int dotsWide, out int dotsHigh);
            var label = new BoxMesh();
            label.Face(keys + new Vector3(0f, 0.12f, 0.017f), Vector3.right, Vector3.up, Vector3.forward, 0.88f, 0.88f * dotsHigh / dotsWide);
            MeshObject(hut, "KeyNames", label, PictureMaterial("M_KeyBoard_" + MapName, lettering, 0.1f), false);
            for (int i = 0; i < names.Length; i++)
            {
                Vector3 hook = keys + new Vector3((i - 1) * 0.30f, -0.03f, 0.022f);
                metal.Cyl(hook + new Vector3(0f, 0.02f, 0.008f), alongZ, 0.006f, 0.006f, 0.03f, 6);
                var ring = new GameObject("Keys_" + names[i]);
                ring.transform.SetParent(hut, false);
                ring.transform.localPosition = hook + new Vector3(0f, -0.03f, 0.012f);
                var bunch = new BoxMesh();
                for (int k = 0; k < 10; k++)
                {
                    // The ring itself, in ten short pieces.
                    float a = k * 36f;
                    bunch.Box(Quaternion.Euler(0f, 0f, a) * new Vector3(0.028f, 0f, 0f), Quaternion.Euler(0f, 0f, a), new Vector3(0.005f, 0.02f, 0.005f));
                }
                bunch.Box(new Vector3(0.012f, -0.065f, 0f), Quaternion.Euler(0f, 0f, 12f), new Vector3(0.014f, 0.07f, 0.004f));
                bunch.Box(new Vector3(0.022f, -0.092f, 0f), Quaternion.Euler(0f, 0f, 12f), new Vector3(0.012f, 0.012f, 0.004f));
                bunch.Box(new Vector3(-0.004f, -0.06f, 0.004f), Quaternion.Euler(0f, 0f, -6f), new Vector3(0.012f, 0.06f, 0.004f));
                MeshObject(ring.transform, "Ring", bunch, brass, false);
                var tag = new BoxMesh();
                tag.Box(new Vector3(-0.022f, -0.07f, 0.006f), Quaternion.Euler(0f, 0f, -14f), new Vector3(0.034f, 0.055f, 0.005f));
                MeshObject(ring.transform, "Tag", tag, i == 0 ? red : i == 1 ? blue : green, false);
                board.Rings[i] = ring.transform;
            }

            // ---------------------------------------------------------------- outside
            float frontOut = -d * 0.5f - HutOuter;
            Texture2D firm = BoardPicture("HutSign", new[] { "HALVORSEN HAULAGE" }, new Color(0.12f, 0.28f, 0.18f), new Color(0.86f, 0.82f, 0.70f), out int signWide, out int signHigh);
            // It stands on the roof over the door, strutted back to the tin: under the eave nobody could read it.
            float signW = 3.2f, signH = signW * signHigh / signWide, signY = h + 0.2f + signH * 0.5f, signZ = -d * 0.5f - 0.05f;
            var sign = new BoxMesh();
            sign.Box(new Vector3(0f, signY, signZ), id, new Vector3(signW + 0.12f, signH + 0.1f, 0.035f));
            MeshObject(hut, "SignBack", sign, trim);
            for (int e = -1; e <= 1; e += 2)
            {
                metal.Box(new Vector3(e * 1.3f, signY - 0.12f, signZ + 0.05f), id, new Vector3(0.035f, signH + 0.4f, 0.035f));
                metal.Box(new Vector3(e * 1.3f, signY + 0.1f, signZ + 0.42f), Quaternion.Euler(-38f, 0f, 0f), new Vector3(0.03f, 0.03f, 0.95f));
            }
            var signFace = new BoxMesh();
            signFace.Face(new Vector3(0f, signY, signZ - 0.019f), Vector3.right, Vector3.up, Vector3.back, signW, signH);
            MeshObject(hut, "Sign", signFace, PictureMaterial("M_Hut2_Sign_" + MapName, firm, 0.2f), false);
            // The bench under the window.
            Vector3 seat = new Vector3(winFront, ground, frontOut - 0.26f);
            timber.Box(seat + new Vector3(0f, 0.45f, 0f), id, new Vector3(1.6f, 0.05f, 0.34f));
            for (int e = -1; e <= 1; e += 2) timber.Box(seat + new Vector3(e * 0.68f, 0.21f, 0f), id, new Vector3(0.06f, 0.43f, 0.3f));
            timber.Box(seat + new Vector3(0f, 0.2f, 0f), id, new Vector3(1.3f, 0.06f, 0.05f));
            Solid(seat + new Vector3(0f, 0.24f, 0f), new Vector3(1.6f, 0.48f, 0.34f));
            // The water barrel at the corner, under the end of the gutterless eave.
            Vector3 barrel = new Vector3(w * 0.5f - 0.2f, ground, frontOut - 0.42f);
            var butt = new BoxMesh { Tile = 0.8f };
            butt.Cyl(barrel + Vector3.up * 0.45f, id, 0.29f, 0.29f, 0.9f, 18);
            MeshObject(hut, "Barrel", butt, drum);
            foreach (float y in new[] { 0.02f, 0.31f, 0.60f, 0.89f }) metal.Cyl(barrel + Vector3.up * y, id, 0.30f, 0.30f, 0.025f, 18);
            Solid(barrel + Vector3.up * 0.45f, new Vector3(0.56f, 0.9f, 0.56f));
            // Firewood stacked against the east end, a tin sheet over it.
            float endOut = w * 0.5f + HutOuter;
            for (int row = 0; row < 5; row++)
                for (int k = 0; k < 13; k++)
                {
                    float z = -1.9f + k * 0.2f + (row % 2) * 0.1f + Rand(-0.015f, 0.015f);
                    if (z > 1.95f) continue;
                    logs.Cyl(new Vector3(endOut + 0.25f + Rand(-0.03f, 0.03f), ground + 0.1f + row * 0.165f, z), alongX * Quaternion.Euler(0f, Rand(-4f, 4f), 0f), Rand(0.075f, 0.095f), Rand(0.075f, 0.095f), Rand(0.4f, 0.46f), 8, logEnds);
                }
            sheet = new BoxMesh { Tile = 0.4f };
            sheet.Box(new Vector3(endOut + 0.3f, ground + 0.95f, 0f), Quaternion.Euler(0f, 0f, -9f), new Vector3(0.7f, 0.02f, 4.1f));
            MeshObject(hut, "WoodpileCover", sheet, tin);
            for (int e = -1; e <= 1; e += 2) timber.Box(new Vector3(endOut + 0.56f, ground + 0.48f, e * 1.98f), id, new Vector3(0.07f, 0.96f, 0.07f));
            MeshObject(hut, "Logs", logs, bark);
            MeshObject(hut, "LogEnds", logEnds, cut, false);
            Solid(new Vector3(endOut + 0.3f, ground + 0.48f, 0f), new Vector3(0.6f, 0.96f, 4.1f));
            // A shovel against the wall, a chopping block with the axe in it, the aerial.
            Vector3 shovel = new Vector3(-0.75f, ground, frontOut - 0.1f);
            timber.Cyl(shovel + new Vector3(0f, 0.72f, -0.06f), Quaternion.Euler(-8f, 0f, 3f), 0.018f, 0.018f, 1.1f, 8);
            metal.Box(shovel + new Vector3(-0.03f, 0.15f, -0.14f), Quaternion.Euler(-8f, 0f, 3f), new Vector3(0.21f, 0.3f, 0.012f));
            Vector3 block = new Vector3(w * 0.5f + 1.5f, ground, -1.6f);
            logs = new BoxMesh { Tile = 1.5f };
            logEnds = new BoxMesh();
            logs.Cyl(block + Vector3.up * 0.2f, id, 0.24f, 0.22f, 0.4f, 12, logEnds);
            MeshObject(hut, "Block", logs, bark);
            MeshObject(hut, "BlockTop", logEnds, cut, false);
            timber.Cyl(block + new Vector3(0.1f, 0.68f, 0f), Quaternion.Euler(0f, 0f, -24f), 0.016f, 0.016f, 0.6f, 8);
            metal.Box(block + new Vector3(-0.015f, 0.44f, 0f), Quaternion.Euler(0f, 0f, -24f), new Vector3(0.05f, 0.14f, 0.03f));
            Solid(block + Vector3.up * 0.2f, new Vector3(0.42f, 0.4f, 0.42f));
            Vector3 mast = new Vector3(w * 0.5f + HutOuter + 0.03f, 0f, -1.2f);
            metal.Cyl(mast + Vector3.up * 2.9f, id, 0.016f, 0.012f, 3.4f, 6);
            for (int k = 0; k < 3; k++) metal.Box(mast + new Vector3(0f, 4.0f + k * 0.22f, 0f), id, new Vector3(0.012f, 0.012f, 0.9f - k * 0.2f));

            MeshObject(hut, "Boards", boards, tar);
            MeshObject(hut, "Lining", lining, pine);
            MeshObject(hut, "Trim", white, trim);
            MeshObject(hut, "Glass", panes, glass, false);
            MeshObject(hut, "Curtains", drapes, cloth, false);
            MeshObject(hut, "Timber", timber, deal);
            MeshObject(hut, "Iron", black, iron);
            MeshObject(hut, "Steel", metal, steel, false);
            MeshObject(hut, "Tinware", shine, steel, false);
            MeshObject(hut, "Enamel", cups, enamel, false);

            // What the hut has for the crew, as places to reach for (HutComforts makes them usable).
            void Marker(string name, Vector3 local)
            {
                var m = new GameObject(name);
                m.transform.SetParent(hut, false);
                m.transform.localPosition = local;
            }
            Marker("Tea", teapot + Vector3.up * 0.1f);
            Marker("Stove", stove + new Vector3(0f, 0.5f, 0f));
            Marker("Stew", pot + Vector3.up * 0.1f);
            Marker("Flask", flaskAt + Vector3.up * 0.14f);
            Marker("Sandwiches", breadAt + Vector3.up * 0.06f);
            hut.gameObject.AddComponent<HutComforts>();

            // Where the crew stands when the day starts: by the table, turned to it.
            _hutPlaces = new Vector3[seats.Length];
            _hutFacing = new Quaternion[seats.Length];
            for (int i = 0; i < seats.Length; i++)
            {
                Vector3 stand = new Vector3(seats[i].x, 0.03f, seats[i].z > table.z ? table.z + 1.25f : table.z - 1.25f);
                _hutPlaces[i] = hut.TransformPoint(stand);
                Vector3 look = hut.TransformPoint(new Vector3(table.x, 0f, table.z)) - _hutPlaces[i];
                look.y = 0f;
                _hutFacing[i] = Quaternion.LookRotation(look.normalized, Vector3.up);
            }
        }
    }
}
