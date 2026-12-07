using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The lie of a 10 km × 10 km world, worked out from a seed and nothing else: heights, water, where the forest
    /// stands, a metalled road across the map, dirt tracks out to a handful of sites, the mud on those tracks, and
    /// every tree. It is plain arithmetic with no engine in it, so the same plan can be made and checked outside
    /// Unity; <c>WorldBuilder</c> turns it into terrain.
    /// <para>The land: slow highs and lows decide where the hills and the mountains are; the hills are shaped by a
    /// noise whose slopes damp its own detail (so they look worn, not lumpy); valleys follow winding lines, and where
    /// a valley floor comes down to the water level the line is a river; hollows in the lowlands are lakes. All the
    /// water stands at one level.</para>
    /// Coordinates: x and z in metres, −5000..5000, the route network roughly through the middle. Heights are in
    /// metres above the terrain's own zero; water stands at <see cref="WaterLevel"/>.
    /// </summary>
    public sealed class WorldPlan
    {
        public const float WaterLevel = 100f, MaxHeight = 600f;
        /// <summary>The world being made: its edge (m), half of that, the nodes along an edge, and the metres between nodes. Set by the Configure methods.</summary>
        public static float Size = 10000f, Half = 5000f, Step = 10000f / 4096f;
        public static int Grid = 4097;
        /// <summary>How big the lie of the land is drawn (1 = the 10 km world; smaller packs the same country into less room) and how tall.</summary>
        public static float Macro = 1f, Relief = 1f;
        /// <summary>How many sites at most, how far apart they must stand, how far in from the edge, and how many wet stretches at most.</summary>
        public static int MaxSites = 10, MaxMuds = 90, MudGap = 55;
        /// <summary>How wet a stretch must be to turn to mud (0..1; lower = more mud).</summary>
        public static float MudThreshold = 0.24f;
        public static float SiteSpacing = 1700f, Margin = 700f, LinkReach = 3600f;
        /// <summary>The metalled road crosses water on bridges (the builder makes the decks) instead of causeways.</summary>
        public static bool Bridges;
        /// <summary>
        /// A site the depot's side must reach by a ford as well as by the bridge (empty = none). The demo's story takes
        /// the bridge out on the first morning and sends the scout car up to the radio mast across the river: without
        /// a ford, no road or track on the depot's side reaches it. See design/quick-specs/demo-ford-2026-12-06.md.
        /// </summary>
        public static string FordTo = "";
        /// <summary>Metres the ford keeps from a bridge (from any road over water), so that it is a crossing of its own and clear of the piers.</summary>
        public static float FordClear = 90f;
        private bool[] _byBridge;
        private static float Cell = 24f;
        private static int Coarse = 417;
        private static bool Demo;
        private static string[] SiteNames => Demo ? DemoSites : AllSites;

        /// <summary>The 10 km world.</summary>
        public static void ConfigureWorld()
        {
            Size = 10000f; Grid = 4097; Macro = 1f; Relief = 1f; MaxSites = 10; MaxMuds = 160; MudGap = 55; SiteSpacing = 1700f; Margin = 700f; LinkReach = 3600f;
            Bridges = false; Cell = 24f; Demo = false; FordTo = "";
            Derive();
        }

        /// <summary>The 3 km demo: the same country drawn small, six sites, the road over the river on a bridge.</summary>
        public static void ConfigureDemo()
        {
            Size = 3000f; Grid = 2049; Macro = 0.40f; Relief = 0.55f; MaxSites = 6; MaxMuds = 60; MudGap = 30; SiteSpacing = 640f; Margin = 300f; LinkReach = 1500f;
            Bridges = true; Cell = 12f; Demo = true; FordTo = "RADIO MAST";
            Derive();
        }

        private static void Derive()
        {
            Half = Size * 0.5f;
            Step = Size / (Grid - 1);
            Coarse = (int)(Size / Cell) + 1;
        }

        public const int LayerForest = 0, LayerNeedles = 1, LayerGrass = 2, LayerDirt = 3, LayerWet = 4, LayerRock = 5, LayerGravel = 6, LayerAsphalt = 7, Layers = 8;
        public const int TreeFir = 0, TreePine = 1, TreeBirch = 2, TreeBush = 3;

        public struct Site { public string Name; public float X, Z, Y; }
        /// <summary>A road or a track, sampled every two metres. <see cref="Site"/> is the site a track runs out to from the network (−1 = none: the metalled road, or a track between two sites); such a track starts in the yard and ends at the junction.</summary>
        public sealed class Path { public bool Paved; public float[] X, Z, Y; public int Site = -1; public int[] BridgeFrom = new int[0], BridgeTo = new int[0]; /** <summary>The track across the river at a ford (<see cref="FordTo"/>).</summary> */ public bool Ford; }
        public struct Mud { public float X, Z, Y, Yaw, Pitch, Length, Width, Depth; }
        public struct Tree { public float X, Z, Scale, Turn; public byte Kind; public bool Solid; }

        public readonly int Seed;
        /// <summary>Height at each grid node (index z·Grid + x).</summary>
        public float[] H;
        /// <summary>0..255 at each node: asphalt, dirt track, tree cover, mud bed, gravel pad.</summary>
        public byte[] Paved, Dirt, Forest, Wet, Pad;
        public readonly List<Site> Sites = new List<Site>();
        public readonly List<Path> Paths = new List<Path>();
        public readonly List<Mud> Muds = new List<Mud>();
        public readonly List<Tree> Trees = new List<Tree>();

        private float[] _roadDist;          // metres from each node to the nearest road or track centre line (large = none)
        private Random _rng;

        public static WorldPlan Generate(int seed, Action<string, float> progress = null)
        {
            var w = new WorldPlan(seed);
            void Say(string what, float done) { progress?.Invoke(what, done); }
            Say("heights", 0.02f); w.RaiseLand();
            Say("sites", 0.30f); w.ChooseSites();
            Say("roads", 0.36f); w.LayRoads();
            Say("mud", 0.62f); w.LayMud();
            Say("forest", 0.68f); w.GrowForest();
            Say("trees", 0.84f); w.PlantTrees();
            Say("done", 1f);
            return w;
        }

        private WorldPlan(int seed) { Seed = seed; _rng = new Random(seed * 7919 + 13); }

        // ------------------------------------------------------------------ noise

        private static float Hash01(int x, int z, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + z * 668265263) ^ (uint)(s * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Value noise 0..1 with its slopes.</summary>
        private static float Noise(float x, float z, int s, out float dx, out float dz)
        {
            int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
            float fx = x - ix, fz = z - iz;
            float ux = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f), uz = fz * fz * fz * (fz * (fz * 6f - 15f) + 10f);
            float dux = 30f * fx * fx * (fx * (fx - 2f) + 1f), duz = 30f * fz * fz * (fz * (fz - 2f) + 1f);
            float a = Hash01(ix, iz, s), b = Hash01(ix + 1, iz, s), c = Hash01(ix, iz + 1, s), d = Hash01(ix + 1, iz + 1, s);
            float k1 = b - a, k2 = c - a, k4 = a - b - c + d;
            dx = dux * (k1 + k4 * uz);
            dz = duz * (k2 + k4 * ux);
            return a + k1 * ux + k2 * uz + k4 * ux * uz;
        }

        private static float Fbm(float x, float z, int octaves, int s)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Noise(x, z, s + i * 17, out _, out _);
                norm += amp;
                amp *= 0.5f;
                float nx = 1.62f * x - 1.18f * z + 11.3f;
                z = 1.18f * x + 1.62f * z + 7.1f;
                x = nx;
            }
            return sum / norm;
        }

        /// <summary>Noise whose detail dies away on its own slopes: ridges stay sharp, flanks run smooth, as if worn by water.</summary>
        private static float Worn(float x, float z, int octaves, int s)
        {
            float sum = 0f, amp = 1f, norm = 0f, dx = 0f, dz = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n = Noise(x, z, s + i * 31, out float ndx, out float ndz);
                dx += ndx; dz += ndz;
                sum += amp * n / (1f + dx * dx + dz * dz);
                norm += amp;
                amp *= 0.5f;
                float nx = 1.6f * x - 1.2f * z;
                z = 1.2f * x + 1.6f * z;
                x = nx;
            }
            return sum / norm;
        }

        private static float Smooth(float a, float b, float v)
        {
            float t = (v - a) / (b - a);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return t * t * (3f - 2f * t);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        // ------------------------------------------------------------------ land

        /// <summary>Height of the land at a point, in metres above the water (negative = under it), before any road is cut.</summary>
        public float Elevation(float x, float z)
        {
            int s = Seed * 131;
            // Bend the map a little so nothing runs in straight lines.
            float m = Macro;
            float wx = x + 520f * m * (Fbm(x / (1100f * m) + 11f, z / (1100f * m) + 3f, 3, s + 1) - 0.5f);
            float wz = z + 520f * m * (Fbm(x / (1100f * m) + 47f, z / (1100f * m) + 29f, 3, s + 2) - 0.5f);

            float high = Smooth(0.42f, 0.66f, Fbm(wx / (5200f * m), wz / (5200f * m), 4, s + 3));              // 0 lowland .. 1 upland
            float hills = Worn(wx / (1500f * m), wz / (1500f * m), 6, s + 4) * 2.1f;                              // 0..~1.1
            float ridge = 1f - MathF.Abs(2f * Fbm(wx / (2600f * m), wz / (2600f * m), 4, s + 5) - 1f);
            ridge = ridge * ridge * ridge * ridge;
            float land = 3f + Relief * (30f * hills + high * (55f * hills + 250f * ridge * (0.35f + 0.65f * hills)));

            // Valleys follow winding lines; the land falls towards them from both sides.
            float line = MathF.Abs(2f * Fbm(wx / (3400f * m) + 5f, wz / (3400f * m) + 9f, 3, s + 6) - 1f);
            float valley = Smooth(0f, 0.34f, line);
            land *= 0.07f + 0.93f * valley * MathF.Sqrt(valley);
            // Where the valley floor is down at the water, the line is a river.
            float river = (1f - Smooth(0.010f, 0.034f, line)) * Smooth(11f, 5f, land / MathF.Max(0.5f, Relief));
            // Hollows in the lowlands hold lakes.
            float lake = Smooth(0.40f, 0.31f, Fbm(wx / (2300f * m) + 3f, wz / (2300f * m) + 8f, 3, s + 7)) * (1f - high);
            float e = Lerp(land, -5.5f, lake);
            e = Lerp(e, MathF.Min(e, -2.4f), river);

            // Small ground: swells and hummocks, on dry land only.
            float dry = Smooth(-0.5f, 3f, e);
            e += (Fbm(x / 42f, z / 42f, 3, s + 8) - 0.5f) * 2.2f * dry;
            e += (Fbm(x / 9f, z / 9f, 2, s + 9) - 0.5f) * 0.4f * dry;
            return e;
        }

        private void RaiseLand()
        {
            H = new float[Grid * Grid];
            Parallel.For(0, Grid, iz =>
            {
                float z = -Half + iz * Step;
                int row = iz * Grid;
                for (int ix = 0; ix < Grid; ix++)
                {
                    float h = WaterLevel + Elevation(-Half + ix * Step, z);
                    H[row + ix] = h < 0f ? 0f : h > MaxHeight ? MaxHeight : h;
                }
            });
        }

        public float HeightAt(float x, float z)
        {
            float gx = (x + Half) / Step, gz = (z + Half) / Step;
            gx = gx < 0f ? 0f : gx > Grid - 1.001f ? Grid - 1.001f : gx;
            gz = gz < 0f ? 0f : gz > Grid - 1.001f ? Grid - 1.001f : gz;
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            int i = iz * Grid + ix;
            return Lerp(Lerp(H[i], H[i + 1], fx), Lerp(H[i + Grid], H[i + Grid + 1], fx), fz);
        }

        /// <summary>Rise over run at a node.</summary>
        public float SlopeAt(int ix, int iz)
        {
            int x0 = ix > 0 ? ix - 1 : ix, x1 = ix < Grid - 1 ? ix + 1 : ix, z0 = iz > 0 ? iz - 1 : iz, z1 = iz < Grid - 1 ? iz + 1 : iz;
            float dx = (H[iz * Grid + x1] - H[iz * Grid + x0]) / ((x1 - x0) * Step), dz = (H[z1 * Grid + ix] - H[z0 * Grid + ix]) / ((z1 - z0) * Step);
            return MathF.Sqrt(dx * dx + dz * dz);
        }

        private float R(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        // ------------------------------------------------------------------ sites

        private static readonly string[] AllSites = { "DEPOT", "SAWMILL", "QUARRY", "VILLAGE", "LOGGING CAMP", "FARM", "LAKE DOCK", "RADIO MAST", "FIELD CAMP", "OLD MINE" };
        private static readonly string[] DemoSites = { "DEPOT", "SAWMILL", "VILLAGE", "QUARRY", "LOGGING CAMP", "RADIO MAST" };

        /// <summary>Is there room for a yard here: dry, nearly level, no water close by?</summary>
        private bool Buildable(float x, float z, out float y, float top = 70f)
        {
            y = HeightAt(x, z);
            float e = y - WaterLevel;
            if (e < 4f || e > top) return false;
            for (int k = 0; k < 8; k++)
            {
                float a = k * MathF.PI / 4f, cx = MathF.Cos(a), cz = MathF.Sin(a);
                if (MathF.Abs(HeightAt(x + cx * 32f, z + cz * 32f) - y) > 2.6f) return false;
                if (HeightAt(x + cx * 75f, z + cz * 75f) - WaterLevel < 1.5f) return false;
            }
            return true;
        }

        private void ChooseSites()
        {
            Pad = new byte[Grid * Grid];
            // The depot first, as near the middle as there is room for it.
            for (float reach = Half * 0.06f; Sites.Count == 0 && reach < Half * 0.8f; reach += Half * 0.06f)
                for (int tries = 0; tries < 400 && Sites.Count == 0; tries++)
                {
                    float x = R(-reach, reach), z = R(-reach, reach);
                    if (Buildable(x, z, out float y)) Sites.Add(new Site { Name = SiteNames[0], X = x, Z = z, Y = y });
                }
            if (Sites.Count == 0) Sites.Add(new Site { Name = SiteNames[0], X = 0f, Z = 0f, Y = MathF.Max(HeightAt(0f, 0f), WaterLevel + 4f) });
            for (int tries = 0; tries < 60000 && Sites.Count < Math.Min(MaxSites, SiteNames.Length) - (Demo ? 1 : 0); tries++)
            {
                float x = R(-Half + Margin, Half - Margin), z = R(-Half + Margin, Half - Margin);
                bool crowded = false;
                foreach (Site s in Sites) if ((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) < SiteSpacing * SiteSpacing) { crowded = true; break; }
                if (crowded || !Buildable(x, z, out float y)) continue;
                Sites.Add(new Site { Name = SiteNames[Sites.Count], X = x, Z = z, Y = y });
            }
            if (Demo && Sites.Count < SiteNames.Length)
            {
                // The mast stands on the highest ground there is room on: from there the whole country can be seen.
                float bx = 0f, bz = 0f, by = -1f;
                for (int tries = 0; tries < 30000; tries++)
                {
                    float x = R(-Half + Margin, Half - Margin), z = R(-Half + Margin, Half - Margin);
                    bool crowded = false;
                    foreach (Site s in Sites) if ((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) < 0.3f * SiteSpacing * SiteSpacing) { crowded = true; break; }
                    if (crowded || !Buildable(x, z, out float y, 130f) || y <= by) continue;
                    bx = x; bz = z; by = y;
                }
                if (by > 0f) Sites.Add(new Site { Name = SiteNames[SiteNames.Length - 1], X = bx, Z = bz, Y = by });
            }
            // Level a yard at each: flat to 34 m, run out into the land by 55 m, gravelled.
            foreach (Site s in Sites)
            {
                int r = (int)(58f / Step) + 1, cx = (int)((s.X + Half) / Step), cz = (int)((s.Z + Half) / Step);
                for (int iz = Math.Max(0, cz - r); iz <= Math.Min(Grid - 1, cz + r); iz++)
                    for (int ix = Math.Max(0, cx - r); ix <= Math.Min(Grid - 1, cx + r); ix++)
                    {
                        float dx = -Half + ix * Step - s.X, dz = -Half + iz * Step - s.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                        float w = 1f - Smooth(34f, 55f, d);
                        if (w <= 0f) continue;
                        int i = iz * Grid + ix;
                        H[i] = Lerp(H[i], s.Y, w);
                        Pad[i] = (byte)(255f * (1f - Smooth(30f, 37f, d)));
                    }
            }
        }

        // ------------------------------------------------------------------ roads

        private float[] _ch, _cs;
        private bool[] _net, _near;

        /// <summary>Smallest key first.</summary>
        private sealed class Heap
        {
            private int[] _item = new int[1024];
            private float[] _key = new float[1024];
            public int Count { get; private set; }

            public void Enqueue(int item, float key)
            {
                if (Count == _item.Length) { Array.Resize(ref _item, Count * 2); Array.Resize(ref _key, Count * 2); }
                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (_key[parent] <= key) break;
                    _item[i] = _item[parent]; _key[i] = _key[parent];
                    i = parent;
                }
                _item[i] = item; _key[i] = key;
            }

            public void Dequeue(out int item, out float key)
            {
                item = _item[0]; key = _key[0];
                Count--;
                int last = _item[Count];
                float lastKey = _key[Count];
                int i = 0;
                while (true)
                {
                    int child = 2 * i + 1;
                    if (child >= Count) break;
                    if (child + 1 < Count && _key[child + 1] < _key[child]) child++;
                    if (_key[child] >= lastKey) break;
                    _item[i] = _item[child]; _key[i] = _key[child];
                    i = child;
                }
                _item[i] = last; _key[i] = lastKey;
            }
        }

        private int CoarseNode(float x, float z)
        {
            int cx = Math.Clamp((int)MathF.Round((x + Half) / Cell), 0, Coarse - 1), cz = Math.Clamp((int)MathF.Round((z + Half) / Cell), 0, Coarse - 1);
            return cz * Coarse + cx;
        }

        /// <summary>
        /// Cheapest way from <paramref name="from"/> to <paramref name="to"/> (or, with to &lt; 0, to anything already on
        /// the network). With <paramref name="ford"/> the network is no help over water: the way may not cross on a bridge.
        /// </summary>
        private List<int> Route(int from, int to, bool paved, bool ford = false)
        {
            int n = Coarse * Coarse;
            var cost = new float[n];
            var came = new int[n];
            Array.Fill(cost, float.MaxValue);
            Array.Fill(came, -1);
            var open = new Heap();
            cost[from] = 0f;
            open.Enqueue(from, 0f);
            int tx = to >= 0 ? to % Coarse : 0, tz = to >= 0 ? to / Coarse : 0, found = -1;
            while (open.Count > 0)
            {
                open.Dequeue(out int a, out float key);
                int ax = a % Coarse, az = a / Coarse;
                if (to >= 0 ? a == to : _net[a] && a != from) { found = a; break; }
                float ga = cost[a];
                if (to >= 0 && key > ga + 0.3f * Cell * MathF.Sqrt((ax - tx) * (ax - tx) + (az - tz) * (az - tz)) + 0.01f) continue;      // stale
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int bx = ax + dx, bz = az + dz;
                        if (bx < 2 || bz < 2 || bx >= Coarse - 2 || bz >= Coarse - 2) { if (!(to >= 0 && bx == tx && bz == tz)) continue; }
                        if (bx < 0 || bz < 0 || bx >= Coarse || bz >= Coarse) continue;
                        int b = bz * Coarse + bx;
                        float d = Cell * (dx != 0 && dz != 0 ? 1.4142f : 1f);
                        float grade = MathF.Abs(_ch[b] - _ch[a]) / d, wet = _ch[b] - WaterLevel;
                        float g = grade / (paved ? 0.06f : 0.12f);
                        float c = d * (1f + MathF.Min(60f, (paved ? 9f : 5f) * g * g));
                        c += d * (paved ? 2f : 1.5f) * MathF.Min(1f, _cs[b] / (paved ? 0.25f : 0.35f));       // a road along a hillside is cut and fill all the way
                        if (wet < (paved ? 0.8f : 0.3f)) c += d * (paved ? 5f : 3f);                       // a causeway or a ford
                        if (wet < -1.4f) c += d * (paved ? 14f : 30f);
                        if (ford && _byBridge[b]) c += d * 1000f;                                            // the bridge is what the ford is for doing without: keep well clear of it and its piers
                        else if (_net[b]) c *= 0.3f;                                                         // an existing road is the cheapest road
                        float gb = ga + c;
                        if (gb >= cost[b]) continue;
                        cost[b] = gb;
                        came[b] = a;
                        float h = to >= 0 ? 0.3f * Cell * MathF.Sqrt((bx - tx) * (bx - tx) + (bz - tz) * (bz - tz)) : 0f;
                        open.Enqueue(b, gb + h);
                    }
            }
            var path = new List<int>();
            for (int k = found; k >= 0; k = came[k]) path.Add(k);
            path.Reverse();
            return path;
        }

        private void LayRoads()
        {
            int n = Coarse * Coarse;
            _ch = new float[n];
            _cs = new float[n];
            _net = new bool[n];
            Parallel.For(0, Coarse, cz =>
            {
                for (int cx = 0; cx < Coarse; cx++)
                {
                    float x = -Half + cx * Cell, z = -Half + cz * Cell;
                    _ch[cz * Coarse + cx] = HeightAt(x, z);
                    float gx = (HeightAt(x + 12f, z) - HeightAt(x - 12f, z)) / 24f, gz = (HeightAt(x, z + 12f) - HeightAt(x, z - 12f)) / 24f;
                    _cs[cz * Coarse + cx] = MathF.Sqrt(gx * gx + gz * gz);
                }
            });

            // The metalled road: in at the west edge, past the depot, out at the east edge.
            Site depot = Sites[0];
            int Edge(int cx)
            {
                int best = -1;
                float bestScore = float.MaxValue;
                for (int cz = Coarse / 8; cz < Coarse - Coarse / 8; cz++)
                {
                    int i = cz * Coarse + cx;
                    float wet = _ch[i] - WaterLevel;
                    if (wet < 3f) continue;
                    float score = MathF.Abs(-Half + cz * Cell - depot.Z) + _cs[i] * 6000f + wet * 6f;
                    if (score < bestScore) { bestScore = score; best = i; }
                }
                return best >= 0 ? best : (Coarse / 2) * Coarse + cx;
            }
            int west = Edge(3), east = Edge(Coarse - 4), gate = CoarseNode(depot.X, depot.Z - 72f);
            var raw = new List<(List<int> nodes, bool paved, int site)>();
            void Add(List<int> nodes, bool paved, int site = -1)
            {
                if (nodes.Count < 2) return;
                foreach (int k in nodes) _net[k] = true;
                raw.Add((nodes, paved, site));
            }
            List<int> first = Route(west, gate, true), second = Route(gate, east, true);
            if (first.Count > 1 && second.Count > 1) { first.AddRange(second.GetRange(1, second.Count - 1)); Add(first, true); }
            else { Add(first, true); Add(second, true); }
            _net[gate] = true;

            // A track from every site to the nearest road there is by then.
            for (int k = 0; k < Sites.Count; k++)
                Add(Route(CoarseNode(Sites[k].X, Sites[k].Z), -1, false), false, k);
            // And a few tracks straight between neighbours, so there is more than one way round.
            int extra = 0;
            for (int a = 1; a < Sites.Count && extra < 5; a++)
            {
                int nearest = -1;
                float best = LinkReach * LinkReach;
                for (int b = 1; b < Sites.Count; b++)
                {
                    if (b == a) continue;
                    float d = (Sites[a].X - Sites[b].X) * (Sites[a].X - Sites[b].X) + (Sites[a].Z - Sites[b].Z) * (Sites[a].Z - Sites[b].Z);
                    if (d < best) { best = d; nearest = b; }
                }
                if (nearest > a) { Add(Route(CoarseNode(Sites[a].X, Sites[a].Z), CoarseNode(Sites[nearest].X, Sites[nearest].Z), false), false); extra++; }
            }

            // The ford, last, so that every road and track before it comes out as it did without it. The cheapest way from
            // the depot to the site, not on the bridge; of that, only the stretch off the network: from the last road
            // before the water to the first after it. Through the water a track is laid just under the surface.
            int ford = -1;
            int fordSite = SiteNames.Length > 0 && FordTo.Length > 0 ? Sites.FindIndex(s => s.Name == FordTo) : -1;
            if (fordSite > 0)
            {
                // The ground within FordClear of a road over water: the bridges.
                _byBridge = new bool[n];
                int clear = (int)MathF.Ceiling(FordClear / Cell);
                for (int k = 0; k < n; k++)
                {
                    if (!_net[k] || _ch[k] - WaterLevel >= 0.3f) continue;
                    int kx = k % Coarse, kz = k / Coarse;
                    for (int dz = -clear; dz <= clear; dz++)
                        for (int dx = -clear; dx <= clear; dx++)
                            if (dx * dx + dz * dz <= clear * clear && kx + dx >= 0 && kz + dz >= 0 && kx + dx < Coarse && kz + dz < Coarse)
                                _byBridge[(kz + dz) * Coarse + kx + dx] = true;
                }
                List<int> way = Route(CoarseNode(Sites[0].X, Sites[0].Z), CoarseNode(Sites[fordSite].X, Sites[fordSite].Z), false, true);
                int w = way.FindIndex(k => _ch[k] - WaterLevel < 0.3f);
                if (w >= 0)
                {
                    int a = w, b = w;
                    while (a > 0 && !_net[way[a]]) a--;
                    while (b < way.Count - 1 && !_net[way[b]]) b++;
                    ford = raw.Count;
                    Add(way.GetRange(a, b - a + 1), false);
                }
            }

            for (int r = 0; r < raw.Count; r++) { Path p = Refine(raw[r].nodes, raw[r].paved); p.Site = raw[r].site; p.Ford = r == ford; Paths.Add(p); }
            // Which ground is near a road: trees there are solid, the rest of the forest is scenery.
            _near = new bool[n];
            foreach (Path p in Paths)
                for (int k = 0; k < p.X.Length; k += 4)
                {
                    int cx = (int)MathF.Round((p.X[k] + Half) / Cell), cz = (int)MathF.Round((p.Z[k] + Half) / Cell);
                    int near = (int)MathF.Ceiling(48f / Cell);
                    for (int dz = -near; dz <= near; dz++)
                        for (int dx = -near; dx <= near; dx++)
                            if (cx + dx >= 0 && cz + dz >= 0 && cx + dx < Coarse && cz + dz < Coarse) _near[(cz + dz) * Coarse + cx + dx] = true;
                }
            Grade();
        }

        /// <summary>Round the corners off a run of coarse cells and step along it every two metres.</summary>
        private Path Refine(List<int> nodes, bool paved)
        {
            var px = new List<float>(nodes.Count);
            var pz = new List<float>(nodes.Count);
            foreach (int k in nodes) { px.Add(-Half + (k % Coarse) * Cell); pz.Add(-Half + (k / Coarse) * Cell); }
            if (paved)
            {
                // A metalled road does not stop short of the edge of the map.
                if (px[0] < -Half + 200f) { px.Insert(0, -Half); pz.Insert(0, pz[0]); }
                if (px[px.Count - 1] > Half - 200f) { px.Add(Half); pz.Add(pz[pz.Count - 1]); }
            }
            for (int pass = 0; pass < 3; pass++)
            {
                var qx = new List<float>(px.Count * 2) { px[0] };
                var qz = new List<float>(pz.Count * 2) { pz[0] };
                for (int i = 0; i < px.Count - 1; i++)
                {
                    qx.Add(Lerp(px[i], px[i + 1], 0.25f)); qz.Add(Lerp(pz[i], pz[i + 1], 0.25f));
                    qx.Add(Lerp(px[i], px[i + 1], 0.75f)); qz.Add(Lerp(pz[i], pz[i + 1], 0.75f));
                }
                qx.Add(px[px.Count - 1]); qz.Add(pz[pz.Count - 1]);
                px = qx; pz = qz;
            }
            var ox = new List<float> { px[0] };
            var oz = new List<float> { pz[0] };
            float carry = 0f;
            for (int i = 0; i < px.Count - 1; i++)
            {
                float dx = px[i + 1] - px[i], dz = pz[i + 1] - pz[i], len = MathF.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) continue;
                for (float t = 2f - carry; t <= len; t += 2f) { ox.Add(px[i] + dx * t / len); oz.Add(pz[i] + dz * t / len); }
                carry = (carry + len) % 2f;
            }
            int n = ox.Count;
            // The cells it was found on leave it in straight runs and 45° corners: ease it into curves.
            for (int pass = 0; pass < 3; pass++)
            {
                var sx = new float[n];
                var sz = new float[n];
                int bend = (int)((paved ? 22 : 9) * MathF.Sqrt(Cell / 24f));
                for (int i = 0; i < n; i++)
                {
                    int lo = Math.Max(0, i - bend), hi = Math.Min(n - 1, i + bend), span = Math.Min(i - lo, hi - i);
                    float ax = 0f, az = 0f;
                    for (int k = i - span; k <= i + span; k++) { ax += ox[k]; az += oz[k]; }
                    sx[i] = ax / (2 * span + 1); sz[i] = az / (2 * span + 1);
                }
                for (int i = 0; i < n; i++) { ox[i] = sx[i]; oz[i] = sz[i]; }
            }
            var y = new float[n];
            for (int i = 0; i < n; i++) y[i] = HeightAt(ox[i], oz[i]);
            // Where a metalled road is over water it goes on a bridge: note the runs, bank to bank.
            var from = new List<int>();
            var to = new List<int>();
            if (paved && Bridges)
            {
                for (int i = 8; i < n - 8; i++)
                {
                    if (y[i] >= WaterLevel + 0.15f) continue;
                    int a = i;
                    while (i < n - 9 && (y[i] < WaterLevel + 0.15f || y[i + 1] < WaterLevel + 0.15f || y[i + 2] < WaterLevel + 0.15f)) i++;
                    a = Math.Max(6, a - 4);
                    int b = Math.Min(n - 7, i + 4);
                    if (from.Count > 0 && a - to[to.Count - 1] < 12) to[to.Count - 1] = b; else { from.Add(a); to.Add(b); }
                }
            }
            float clear = paved ? (Bridges ? 2.1f : 1.3f) : -0.45f;
            // An even grade: the road cuts through rises and fills hollows. A metalled road is evened out over a longer run.
            int reach = paved ? 34 : 14;
            var tmp = new float[n];
            for (int pass = 0; pass < 3; pass++)
            {
                float sum = 0f;
                int count = 0, lo = 0, hi = -1;
                for (int i = 0; i < n; i++)
                {
                    while (hi < Math.Min(n - 1, i + reach)) { hi++; sum += y[hi]; count++; }
                    while (lo < i - reach) { sum -= y[lo]; lo++; count--; }
                    tmp[i] = sum / count;
                }
                Array.Copy(tmp, y, n);
                // Over water a metalled road runs on a causeway; a track goes through at a ford.
                float floor = WaterLevel + clear;
                if (pass < 2) for (int i = 0; i < n; i++) if (y[i] < floor) y[i] = floor;
            }
            for (int i = 0; i < n; i++) y[i] = MathF.Max(y[i], WaterLevel + clear - 0.1f);
            return new Path { Paved = paved, X = ox.ToArray(), Z = oz.ToArray(), Y = y, BridgeFrom = from.ToArray(), BridgeTo = to.ToArray() };
        }

        private const float PavedCore = 4.6f, PavedEdge = 12f, DirtCore = 3.1f, DirtEdge = 8.5f;

        /// <summary>Cut every road into the land and note where it runs.</summary>
        private void Grade()
        {
            int n = Grid * Grid;
            _roadDist = new float[n];
            Array.Fill(_roadDist, 1e9f);
            var target = new float[n];
            var kind = new byte[n];
            // Tracks first, so that where a metalled road meets one the road wins.
            for (int pass = 0; pass < 2; pass++)
                foreach (Path p in Paths)
                {
                    if (p.Paved != (pass == 1)) continue;
                    float edge = p.Paved ? PavedEdge : DirtEdge;
                    int r = (int)(edge / Step) + 1;
                    for (int k = 0; k < p.X.Length; k++)
                    {
                        bool bridge = false;
                        for (int b = 0; b < p.BridgeFrom.Length; b++) if (k >= p.BridgeFrom[b] && k <= p.BridgeTo[b]) bridge = true;
                        int cx = (int)((p.X[k] + Half) / Step), cz = (int)((p.Z[k] + Half) / Step);
                        for (int iz = Math.Max(0, cz - r); iz <= Math.Min(Grid - 1, cz + r); iz++)
                            for (int ix = Math.Max(0, cx - r); ix <= Math.Min(Grid - 1, cx + r); ix++)
                            {
                                float dx = -Half + ix * Step - p.X[k], dz = -Half + iz * Step - p.Z[k], d = MathF.Sqrt(dx * dx + dz * dz);
                                if (d > edge) continue;
                                int i = iz * Grid + ix;
                                // Under a deck the land is left as it lies; only note the road is there, so nothing grows up through it.
                                if (bridge) { if (kind[i] == 0 && d < _roadDist[i]) _roadDist[i] = d; continue; }
                                bool mine = kind[i] == (p.Paved ? 2 : 1);
                                if (!p.Paved && kind[i] == 2) continue;
                                if (mine && d >= _roadDist[i]) continue;
                                _roadDist[i] = d;
                                target[i] = p.Y[k];
                                kind[i] = (byte)(p.Paved ? 2 : 1);
                            }
                    }
                }
            Paved = new byte[n];
            Dirt = new byte[n];
            Parallel.For(0, Grid, iz =>
            {
                for (int ix = 0; ix < Grid; ix++)
                {
                    int i = iz * Grid + ix;
                    if (kind[i] == 0) continue;
                    bool paved = kind[i] == 2;
                    float d = _roadDist[i], core = paved ? PavedCore : DirtCore, edge = paved ? PavedEdge : DirtEdge;
                    H[i] = Lerp(H[i], target[i], 1f - Smooth(core, edge, d));
                    float on = 1f - Smooth(core - 0.9f, core + 0.9f, d);
                    if (paved) Paved[i] = (byte)(255f * on); else Dirt[i] = (byte)(255f * on);
                    // A gravel shoulder beside the asphalt.
                    if (paved && Pad[i] == 0) Pad[i] = (byte)(200f * (1f - Smooth(core + 0.5f, core + 3.2f, d)) * (1f - on));
                }
            });
        }

        // ------------------------------------------------------------------ mud

        /// <summary>
        /// Mud on the tracks. Wherever a track runs level enough it may go soft: more often on low ground, but a
        /// track through forest holds water anywhere. A stretch of mud follows the track round its bends, is wide in
        /// one place and narrow in the next, deep here and shallow there, and has no straight edge anywhere; the
        /// ground round it is wet for a way before the mud begins, and the tracks are damp in patches between.
        /// </summary>
        private void LayMud()
        {
            Wet = new byte[Grid * Grid];
            int index = 0;
            foreach (Path p in Paths)
            {
                index++;
                // No mud on the ford: it is wet enough, and the forest that is grown after the mud then comes out as before.
                if (p.Paved || p.Ford) continue;
                int n = p.X.Length;
                int next = 30 + _rng.Next(40);                    // samples are 2 m apart
                while (next < n - 40 && Muds.Count < MaxMuds)
                {
                    int half = 11 + _rng.Next(12), a = next - half, b = next + half;         // 44..90 m
                    if (a < 8 || b > n - 9) { next += 12; continue; }
                    float ax = p.X[a], az = p.Z[a], bx = p.X[b], bz = p.Z[b];
                    float len = MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                    float ux = (bx - ax) / len, uz = (bz - az) / len;
                    float lo = 0f, hi = 0f;                           // how far the track swings to either side of the straight line
                    for (int k = a; k <= b; k++)
                    {
                        float side = (p.X[k] - ax) * uz - (p.Z[k] - az) * ux;
                        lo = MathF.Min(lo, side); hi = MathF.Max(hi, side);
                    }
                    float mid = 0.5f * (lo + hi);
                    float cx = 0.5f * (ax + bx) + uz * mid, cz = 0.5f * (az + bz) - ux * mid, y = 0.5f * (p.Y[a] + p.Y[b]), above = y - WaterLevel;
                    float grade = MathF.Abs(p.Y[b] - p.Y[a]) / len;
                    bool nearSite = false;
                    foreach (Site s in Sites) if ((s.X - cx) * (s.X - cx) + (s.Z - cz) * (s.Z - cz) < 95f * 95f) nearSite = true;
                    bool nearPaved = Paved[Node(cx, cz)] > 0 || Paved[Node(ax, az)] > 0 || Paved[Node(bx, bz)] > 0;
                    // Low ground is wetter; some stretches are simply bad.
                    float wetness = Smooth(26f, 3f, above) * 0.75f + 0.25f * (float)_rng.NextDouble();
                    if (hi - lo < 6.5f && grade < 0.075f && above > 1.2f && !nearSite && !nearPaved && wetness > MudThreshold)
                    {
                        var m = new Mud
                        {
                            X = cx, Z = cz, Y = y, Length = len + 4f, Width = hi - lo + 10.5f, Depth = Lerp(0.34f, 0.66f, wetness) * R(0.85f, 1.15f),
                            Yaw = MathF.Atan2(ux, uz) * 57.29578f, Pitch = -MathF.Atan2(p.Y[b] - p.Y[a], len) * 57.29578f,
                        };
                        Muds.Add(m);
                        Dig(m, p, a, b, ux, uz, (p.Y[b] - p.Y[a]) / len);
                        next = b + MudGap + _rng.Next(MudGap);
                    }
                    else next += 12;
                }
                Damp(p, index);
            }
        }

        private int Node(float x, float z)
        {
            int ix = Math.Clamp((int)MathF.Round((x + Half) / Step), 0, Grid - 1), iz = Math.Clamp((int)MathF.Round((z + Half) / Step), 0, Grid - 1);
            return iz * Grid + ix;
        }

        /// <summary>
        /// The bed the mud lies in, along the track from sample <paramref name="a"/> to <paramref name="b"/>. The
        /// track is first brought onto the one plane the mud's surface lies in, then the bed is cut below it: its
        /// width and depth wander along its length and its edge is ragged, so the mud meets the land in an uneven
        /// shoreline; both ends ramp out. The ground beside it and leading up to it is painted wet.
        /// </summary>
        private void Dig(Mud m, Path p, int a, int b, float ux, float uz, float slope)
        {
            int s = Seed * 131 + Muds.Count * 977, lead = 7;
            int k0 = Math.Max(0, a - lead), k1 = Math.Min(p.X.Length - 1, b + lead);
            float reach = m.Length * 0.5f + 2f * lead + 8f;
            int r = (int)(reach / Step) + 2, cx = (int)((m.X + Half) / Step), cz = (int)((m.Z + Half) / Step);
            for (int iz = Math.Max(0, cz - r); iz <= Math.Min(Grid - 1, cz + r); iz++)
                for (int ix = Math.Max(0, cx - r); ix <= Math.Min(Grid - 1, cx + r); ix++)
                {
                    float x = -Half + ix * Step, z = -Half + iz * Step;
                    int best = k0;
                    float bestSq = float.MaxValue;
                    for (int k = k0; k <= k1; k++)
                    {
                        float qx = x - p.X[k], qz = z - p.Z[k], sq = qx * qx + qz * qz;
                        if (sq < bestSq) { bestSq = sq; best = k; }
                    }
                    if (bestSq > 81f) continue;
                    float across = MathF.Sqrt(bestSq);
                    int inside = Math.Min(best - a, b - best);             // samples in from the nearer end (negative: on the way up to it)
                    float ends = Smooth(0f, 4f, inside), nearing = Smooth(-lead, 0f, inside);
                    float half = 2.3f + 1.9f * Smooth(0.3f, 0.7f, Fbm(best / 7f + 3.1f, 0.5f, 2, s + 61));
                    half += (Fbm(x / 1.7f, z / 1.7f, 2, s + 63) - 0.5f) * 1.3f;
                    float deep = 0.5f + 0.5f * Smooth(0.3f, 0.7f, Fbm(best / 11f + 1.7f, 9.5f, 2, s + 62));
                    float bed = m.Depth * deep * (1f - Smooth(half - 1.5f, half, across)) * ends;
                    int i = iz * Grid + ix;
                    if (Pad[i] > 0 || Paved[i] > 0) continue;
                    if (ends > 0f)
                    {
                        float plane = m.Y + slope * ((x - m.X) * ux + (z - m.Z) * uz);
                        H[i] = Lerp(H[i], plane, (1f - Smooth(half, half + 3f, across)) * ends) - bed;
                    }
                    float damp = (1f - Smooth(half - 0.3f, half + 2.4f, across)) * nearing * (0.55f + 0.45f * Fbm(x / 2.6f, z / 2.6f, 2, s + 64));
                    int wet = (int)(255f * MathF.Max(MathF.Min(1f, bed / 0.12f), 0.8f * damp));
                    if (wet > Wet[i]) Wet[i] = (byte)wet;
                }
        }

        /// <summary>Between the mud, the tracks are damp in patches: soft going, darker ground, nothing to sink in.</summary>
        private void Damp(Path p, int index)
        {
            int s = Seed * 131 + index * 53, r = (int)(5f / Step) + 1;
            for (int k = 4; k < p.X.Length - 4; k++)
            {
                float above = p.Y[k] - WaterLevel;
                float wet = Smooth(0.50f, 0.66f, Fbm(k / 26f, index * 3.7f, 3, s + 70)) * (0.35f + 0.65f * Smooth(45f, 6f, above));
                if (wet < 0.05f) continue;
                int cx = (int)((p.X[k] + Half) / Step), cz = (int)((p.Z[k] + Half) / Step);
                for (int iz = Math.Max(0, cz - r); iz <= Math.Min(Grid - 1, cz + r); iz++)
                    for (int ix = Math.Max(0, cx - r); ix <= Math.Min(Grid - 1, cx + r); ix++)
                    {
                        int i = iz * Grid + ix;
                        if (Pad[i] > 0 || Paved[i] > 0) continue;
                        float x = -Half + ix * Step, z = -Half + iz * Step, dx = x - p.X[k], dz = z - p.Z[k], d = MathF.Sqrt(dx * dx + dz * dz);
                        int v = (int)(190f * wet * (1f - Smooth(1.6f, 4.6f, d)) * Smooth(0.3f, 0.6f, Fbm(x / 2.3f, z / 2.3f, 2, s + 71)));
                        if (v > Wet[i]) Wet[i] = (byte)v;
                    }
            }
        }

        // ------------------------------------------------------------------ forest

        private void GrowForest()
        {
            Forest = new byte[Grid * Grid];
            int s = Seed * 131;
            Parallel.For(0, Grid, iz =>
            {
                float z = -Half + iz * Step;
                for (int ix = 0; ix < Grid; ix++)
                {
                    int i = iz * Grid + ix;
                    float x = -Half + ix * Step, e = H[i] - WaterLevel;
                    if (e < 0.5f || _roadDist[i] < 9f || Pad[i] > 0 || Wet[i] > 0) continue;
                    float slope = SlopeAt(ix, iz);
                    // Woods and clearings, thinning out on steep and on high ground and at the water's edge.
                    float cover = Smooth(0.36f, 0.52f, Fbm(x / (620f * MathF.Sqrt(Macro)) + 3f, z / (620f * MathF.Sqrt(Macro)) + 17f, 4, s + 20));
                    cover *= 1f - Smooth(0.55f, 0.85f, slope);
                    cover *= 1f - 0.8f * Smooth(190f, 280f, e);
                    cover *= Smooth(0.5f, 2.2f, e);
                    Forest[i] = (byte)(255f * cover);
                }
            });
        }

        /// <summary>What the ground is made of at a node, as weights over the <see cref="Layers"/> terrain layers (they sum to 1).</summary>
        public void Ground(int ix, int iz, float[] w)
        {
            int i = iz * Grid + ix;
            float x = -Half + ix * Step, z = -Half + iz * Step, e = H[i] - WaterLevel, slope = SlopeAt(ix, iz);
            float forest = Forest[i] / 255f;
            float dark = Smooth(0.42f, 0.62f, Fbm(x / 70f, z / 70f, 3, Seed * 131 + 30));
            for (int k = 0; k < Layers; k++) w[k] = 0f;
            w[LayerForest] = forest * (1f - 0.7f * dark);
            w[LayerNeedles] = forest * 0.7f * dark;
            w[LayerGrass] = 1f - forest;
            void Over(int layer, float amount)
            {
                if (amount <= 0f) return;
                amount = amount > 1f ? 1f : amount;
                for (int k = 0; k < Layers; k++) w[k] *= 1f - amount;
                w[layer] += amount;
            }
            Over(LayerRock, MathF.Max(Smooth(0.58f, 0.88f, slope), Smooth(260f, 330f, e)));
            Over(LayerWet, Smooth(1.3f, 0.25f, e) * Smooth(-1.2f, -0.3f, e));       // the water's edge
            Over(LayerGravel, Smooth(-0.3f, -1.2f, e));                              // the bed under it
            Over(LayerGravel, Pad[i] / 255f);
            Over(LayerDirt, Dirt[i] / 255f);
            Over(LayerWet, Wet[i] / 255f);
            Over(LayerAsphalt, Paved[i] / 255f);
        }

        // ------------------------------------------------------------------ trees

        private void PlantTrees()
        {
            const float cell = 8.5f;
            int cells = (int)(Size / cell), s = Seed * 131;
            for (int cz = 2; cz < cells - 2; cz++)
                for (int cx = 2; cx < cells - 2; cx++)
                {
                    float r1 = Hash01(cx, cz, s + 41), r2 = Hash01(cx, cz, s + 42), r3 = Hash01(cx, cz, s + 43), r4 = Hash01(cx, cz, s + 44), r5 = Hash01(cx, cz, s + 45);
                    float x = -Half + (cx + r1) * cell, z = -Half + (cz + r2) * cell;
                    int ix = (int)((x + Half) / Step), iz = (int)((z + Half) / Step), i = iz * Grid + ix;
                    float cover = Forest[i] / 255f;
                    if (cover <= 0.02f) continue;
                    float e = H[i] - WaterLevel;
                    bool solid = _near[CoarseNode(x, z)];
                    if (r3 < cover * 0.9f)
                    {
                        // Birch by the water and on the edges of the clearings, pine on dry and high ground, fir everywhere else.
                        float slope = SlopeAt(ix, iz);
                        float dry = Smooth(40f, 150f, e) * 0.6f + Smooth(0.2f, 0.5f, slope) * 0.5f + 0.5f * Fbm(x / 400f, z / 400f, 2, s + 50) - 0.2f;
                        float edge = (1f - Smooth(0.35f, 0.75f, cover)) * 0.6f + Smooth(7f, 2f, e) * 0.7f;
                        byte kind = r4 < edge ? (byte)TreeBirch : r4 < edge + dry * (1f - edge) ? (byte)TreePine : (byte)TreeFir;
                        Trees.Add(new Tree { X = x, Z = z, Kind = kind, Scale = 0.72f + 0.6f * r5, Turn = r1 * 360f, Solid = solid });
                    }
                    else if (r3 > 0.97f - 0.22f * (1f - cover))
                        Trees.Add(new Tree { X = x, Z = z, Kind = TreeBush, Scale = 0.7f + 0.9f * r5, Turn = r2 * 360f, Solid = false });
                }
        }

        // ------------------------------------------------------------------ the map as a picture

        /// <summary>A map of the world, <paramref name="size"/> pixels square, RGB, north (+z) at the top.</summary>
        public byte[] Picture(int size)
        {
            var px = new byte[size * size * 3];
            var w = new float[Layers];
            float[,] colours =
            {
                { 0.16f, 0.27f, 0.13f }, { 0.11f, 0.20f, 0.11f }, { 0.42f, 0.50f, 0.25f }, { 0.50f, 0.38f, 0.25f },
                { 0.30f, 0.24f, 0.17f }, { 0.50f, 0.49f, 0.47f }, { 0.60f, 0.57f, 0.50f }, { 0.20f, 0.20f, 0.21f },
            };
            for (int py = 0; py < size; py++)
                for (int pxl = 0; pxl < size; pxl++)
                {
                    int ix = (int)((pxl + 0.5f) / size * (Grid - 1)), iz = (int)((size - 1 - py + 0.5f) / size * (Grid - 1));
                    int i = iz * Grid + ix;
                    float e = H[i] - WaterLevel, r, g, b;
                    if (e < -0.15f && Paved[i] == 0 && Dirt[i] == 0)
                    {
                        float deep = Smooth(0f, -5f, e);
                        r = Lerp(0.27f, 0.10f, deep); g = Lerp(0.44f, 0.22f, deep); b = Lerp(0.55f, 0.36f, deep);
                    }
                    else
                    {
                        Ground(ix, iz, w);
                        r = g = b = 0f;
                        for (int k = 0; k < Layers; k++) { r += w[k] * colours[k, 0]; g += w[k] * colours[k, 1]; b += w[k] * colours[k, 2]; }
                        // Light from the north-west, so the relief reads.
                        int x0 = Math.Max(0, ix - 2), x1 = Math.Min(Grid - 1, ix + 2), z0 = Math.Max(0, iz - 2), z1 = Math.Min(Grid - 1, iz + 2);
                        float shade = 1f + Math.Clamp(((H[iz * Grid + x0] - H[iz * Grid + x1]) + (H[z1 * Grid + ix] - H[z0 * Grid + ix])) / (4f * Step) * 1.6f, -0.45f, 0.45f);
                        shade *= 0.85f + 0.3f * Smooth(0f, 250f, e);
                        r *= shade; g *= shade; b *= shade;
                    }
                    int o = (py * size + pxl) * 3;
                    px[o] = (byte)(255f * Math.Clamp(r, 0f, 1f)); px[o + 1] = (byte)(255f * Math.Clamp(g, 0f, 1f)); px[o + 2] = (byte)(255f * Math.Clamp(b, 0f, 1f));
                }
            void Dot(float x, float z, int radius, byte r, byte g, byte b)
            {
                int cx = (int)((x + Half) / Size * size), cy = size - 1 - (int)((z + Half) / Size * size);
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int qx = cx + dx, qy = cy + dy;
                        if (qx < 0 || qy < 0 || qx >= size || qy >= size) continue;
                        int o = (qy * size + qx) * 3;
                        px[o] = r; px[o + 1] = g; px[o + 2] = b;
                    }
            }
            // Roads are thinner than a pixel at this scale: draw them in.
            foreach (Path p in Paths)
                for (int k = 0; k < p.X.Length; k += 2)
                    Dot(p.X[k], p.Z[k], p.Paved && size >= 1024 ? 1 : 0, p.Paved ? (byte)235 : (byte)150, p.Paved ? (byte)230 : (byte)105, p.Paved ? (byte)215 : (byte)60);
            foreach (Mud m in Muds) Dot(m.X, m.Z, Math.Max(1, size / 512), 70, 45, 25);
            foreach (Site s in Sites) { Dot(s.X, s.Z, Math.Max(2, size / 200), 255, 255, 255); Dot(s.X, s.Z, Math.Max(1, size / 400), 215, 60, 30); }
            return px;
        }
    }
}
