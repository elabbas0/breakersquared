using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>What kind of country a generated map is.</summary>
    public enum MapBiome { Jungle, Taiga, Swamp }

    /// <summary>
    /// Map generator (menu: Breaker ▸ Maps). A map is a name, a seed and a kind of country; the same three always
    /// give the same map. Every map is a haul between two yards: a depot clearing in the south, a soft track north
    /// through the trees with mud holes in it, a metalled road crossing on a low embankment, then a bog to the far
    /// yard. The seed sets how long each stretch is, how many holes the track has and how deep, how wide and deep the
    /// bog is, the shape of the hills and where everything grows; the country sets the colours, the trees, how hilly
    /// it is and how wet.
    /// <para>The ground is one height function (<see cref="Floor"/>) meshed at a metre and split by what it is made
    /// of, so each piece carries its own physics material. Every soft stretch is a <see cref="MudField"/> lying in a
    /// bed cut into that ground. Trees, undergrowth, fallen timber and rocks are made here from nothing: there are
    /// no art assets in this, so it is the lie of a map, not its finished look.</para>
    /// Everything is generated: the scene, and the meshes under Generated/Maps.
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private const string MapDir = Root + "/Generated/Maps";

        // The map being built.
        private static string MapName = "Jungle_Crossing";
        private static int MapSeed = 4311;
        private static MapBiome Country = MapBiome.Jungle;

        // Its lie, worked out from the seed (metres; the route runs along +Z).
        private const float JX0 = -140f, JX1 = 140f, JZ0 = -60f;
        private const float RoadHalf = 4.5f, RoadHeight = 0.35f, SouthFrom = 2f;
        private static float JZ1, RoadZ, SouthTo, BogFrom, BogTo, BogHalf, BogBase, BogVary, HillHeight, NoiseX, NoiseZ, TreeCover;
        private static Vector3[] Holes = new Vector3[0];           // x = where along the track, y = half length, z = depth

        public static string MapScenePath(string name) => $"{Root}/Scenes/Map_{name}.unity";

        [MenuItem("Breaker/Maps/Jungle Crossing", priority = 2)]
        public static void BuildJungleMap() => BuildMap("Jungle_Crossing", 4311, MapBiome.Jungle, true);

        [MenuItem("Breaker/Maps/Taiga Haul", priority = 3)]
        public static void BuildTaigaMap() => BuildMap("Taiga_Haul", 1977, MapBiome.Taiga, true);

        [MenuItem("Breaker/Maps/Black Swamp", priority = 4)]
        public static void BuildSwampMap() => BuildMap("Black_Swamp", 608, MapBiome.Swamp, true);

        [MenuItem("Breaker/Maps/Generate From Seed…", priority = 20)]
        public static void OpenMapWindow() => EditorWindow.GetWindow<MapSeedWindow>(true, "breaker² — generate a map");

        /// <summary>Generate a map and save it as a scene. Returns false if it could not be built.</summary>
        public static bool BuildMap(string name, int seed, MapBiome biome, bool ask)
        {
            T = Forilla;
            if (!File.Exists(ModelPath))
            {
                if (ask) EditorUtility.DisplayDialog("breaker² — maps", "The truck model is missing:\n\n" + ModelPath, "OK");
                return false;
            }
            if (ask && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            MapName = string.IsNullOrWhiteSpace(name) ? $"{biome}_{seed}" : name.Trim().Replace(' ', '_');
            MapSeed = seed;
            Country = biome;
            Survey();
            EnsureFolder(Root + "/Generated");
            EnsureFolder(MapDir);
            EnsureFolder(MapDir + "/" + MapName);
            return BuildScene(MapScenePath(MapName), true);
        }

        /// <summary>Lay the map out from its seed.</summary>
        private static void Survey()
        {
            var rng = new System.Random(MapSeed * 7919 + (int)Country);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
            float track = R(70f, 125f);
            SouthTo = SouthFrom + track;
            RoadZ = SouthTo + 9f;
            BogFrom = RoadZ + 11f;
            BogTo = BogFrom + (Country == MapBiome.Swamp ? R(110f, 160f) : R(70f, 125f));
            JZ1 = BogTo + 52f;
            BogHalf = Country == MapBiome.Swamp ? R(9f, 11f) : R(6.5f, 8.5f);
            BogBase = R(0.26f, 0.34f) + (Country == MapBiome.Swamp ? 0.05f : 0f);
            BogVary = R(0.26f, 0.38f);
            HillHeight = Country == MapBiome.Taiga ? R(11f, 16f) : Country == MapBiome.Swamp ? R(2f, 4f) : R(7f, 11f);
            TreeCover = Country == MapBiome.Swamp ? 0.55f : Country == MapBiome.Taiga ? 0.85f : 1f;
            NoiseX = R(0f, 900f);
            NoiseZ = R(0f, 900f);
            int holes = 1 + rng.Next(3);
            Holes = new Vector3[holes];
            for (int i = 0; i < holes; i++)
            {
                float at = SouthFrom + track * (i + 0.5f) / holes + R(-0.12f, 0.12f) * track / holes;
                Holes[i] = new Vector3(Mathf.Clamp(at, SouthFrom + 14f, SouthTo - 14f), R(5f, 9f), R(0.28f, 0.46f));
            }
        }

        /// <summary>Where truck <paramref name="k"/> stands in the depot (−1 = the player, on foot beside them).</summary>
        private static Vector3 JungleSpawn(int k) => WorldMode ? WorldSpawn(k) : k < 0 ? new Vector3(3.5f, 0.15f, -9f) : new Vector3(7f - 7f * k, 0.08f, -15f);

        private static void AppendSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var sc in scenes) if (sc.path == path) return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ------------------------------------------------------------------ the lie of the land

        private static float Smooth(float a, float b, float v) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, v));
        private static float Noise(float x, float z, float scale, float ox, float oz) => Mathf.PerlinNoise(x * scale + NoiseX + ox, z * scale + NoiseZ + oz);

        /// <summary>How deep the soft ground is cut at a point: the track's soil bed, and the mud holes and bog below that.</summary>
        private static void Beds(float x, float z, out float soil, out float mud)
        {
            float ax = Mathf.Abs(x);
            float south = Smooth(SouthFrom, SouthFrom + 3f, z) * (1f - Smooth(SouthTo - 4f, SouthTo, z));
            float north = Smooth(BogFrom, BogFrom + 5f, z) * (1f - Smooth(BogTo - 7f, BogTo, z));
            soil = 0.14f * (1f - Smooth(2.8f, 4.2f, ax)) * south;
            float holes = 0f;
            for (int i = 0; i < Holes.Length; i++)
                holes = Mathf.Max(holes, Holes[i].z * (1f - Smooth(0.55f, 1f, Mathf.Abs(z - Holes[i].x) / Holes[i].y)));
            mud = holes * (1f - Smooth(2.3f, 3.8f, ax)) * south;
            float bog = BogBase + BogVary * Noise(x, z, 0.075f, 5f, 9f);
            mud += bog * (1f - Smooth(BogHalf - 2f, BogHalf + 1f, ax)) * north;
        }

        /// <summary>Height of the firm ground (m).</summary>
        private static float Floor(float x, float z)
        {
            float ax = Mathf.Abs(x);
            // How far from anything that has to stay level: the route, the road, the two yards.
            float toRoad = Mathf.Max(0f, Mathf.Abs(z - RoadZ) - 9f);
            float toDepot = Mathf.Max(Mathf.Max(ax - 22f, 0f), Mathf.Max(-32f - z, z - 4f));
            float toYard = Mathf.Max(Mathf.Max(ax - 20f, 0f), Mathf.Max(BogTo - z, z - (BogTo + 32f)));
            float d = Mathf.Min(Mathf.Min(ax, toRoad), Mathf.Min(Mathf.Max(0f, toDepot) + 9f, Mathf.Max(0f, toYard) + 9f));
            float away = Smooth(11f, 46f, d);
            float hills = (Noise(x, z, 0.012f, 10f, 20f) - 0.35f) * HillHeight + (Noise(x, z, 0.05f, 3f, 7f) - 0.5f) * 1.7f;
            float h = hills * away;
            // The forest floor is never smooth; the route and the road are.
            h += (Noise(x, z, 0.13f, 40f, 2f) - 0.5f) * 0.2f * Smooth(4.6f, 9f, Mathf.Min(d, ax));
            // The road: a low embankment right across the map.
            h += RoadHeight * (1f - Smooth(RoadHalf, RoadHalf + 4f, Mathf.Abs(z - RoadZ)));
            Beds(x, z, out float soil, out float mud);
            return h - soil - mud;
        }

        private enum Ground { Forest, Road, Soil, Mud }

        private static Ground GroundAt(float x, float z)
        {
            if (Mathf.Abs(z - RoadZ) <= RoadHalf + 0.1f) return Ground.Road;
            Beds(x, z, out float soil, out float mud);
            if (mud > 0.16f) return Ground.Mud;
            return soil + mud > 0.05f ? Ground.Soil : Ground.Forest;
        }

        // ------------------------------------------------------------------ building

        private static void BuildJungle(Surfaces s)
        {
            if (WorldMode) { BuildWorldGround(s); return; }
            EnsureFolder(Root + "/Generated");
            EnsureFolder(MapDir);
            EnsureFolder(MapDir + "/" + MapName);
            string meshPath = $"{MapDir}/{MapName}/Meshes.asset";
            AssetDatabase.DeleteAsset(meshPath);
            var holder = new Mesh { name = "Meshes" };                  // the asset's main object; every other mesh hangs off it
            holder.vertices = new[] { Vector3.zero, Vector3.right, Vector3.forward };
            holder.triangles = new[] { 0, 2, 1 };
            AssetDatabase.CreateAsset(holder, meshPath);
            void Keep(Mesh m) => AssetDatabase.AddObjectToAsset(m, meshPath);

            // The colours of the country.
            string b = Country.ToString();
            Color floorCol = Country == MapBiome.Taiga ? new Color(0.150f, 0.135f, 0.085f) : Country == MapBiome.Swamp ? new Color(0.085f, 0.095f, 0.060f) : new Color(0.115f, 0.135f, 0.062f);
            Color trackCol = Country == MapBiome.Swamp ? new Color(0.105f, 0.090f, 0.070f) : Country == MapBiome.Taiga ? new Color(0.185f, 0.150f, 0.112f) : new Color(0.165f, 0.135f, 0.100f);
            Color barkCol = Country == MapBiome.Taiga ? new Color(0.170f, 0.120f, 0.085f) : Country == MapBiome.Swamp ? new Color(0.105f, 0.095f, 0.085f) : new Color(0.150f, 0.115f, 0.080f);
            Color[] leafCols = Country == MapBiome.Taiga ? new[] { new Color(0.030f, 0.085f, 0.045f), new Color(0.040f, 0.105f, 0.050f), new Color(0.025f, 0.070f, 0.040f) }
                             : Country == MapBiome.Swamp ? new[] { new Color(0.075f, 0.105f, 0.045f), new Color(0.095f, 0.110f, 0.050f), new Color(0.060f, 0.080f, 0.045f) }
                             : new[] { new Color(0.050f, 0.150f, 0.040f), new Color(0.075f, 0.185f, 0.050f), new Color(0.040f, 0.110f, 0.045f) };
            Material forest = Mat($"M_{b}_Floor", floorCol, 0.08f);
            Material asphalt = Mat("M_Asphalt", new Color(0.060f, 0.060f, 0.064f), 0.28f);
            Material line = Mat("M_RoadLine", new Color(0.78f, 0.78f, 0.72f), 0.2f);
            Material trackMud = MudMaterial($"M_{b}_TrackMud", trackCol, 0.18f, 1.1f, 0.6f);
            Material bogMud = Country == MapBiome.Swamp ? MudMaterial("M_Swamp_BogMud", new Color(0.085f, 0.072f, 0.058f), 0.7f, 1.0f, 0.6f) : s.MudTop;
            Material bark = Mat($"M_{b}_Bark", barkCol, 0.08f);
            var leaves = new Material[3];
            for (int i = 0; i < 3; i++) leaves[i] = Mat($"M_{b}_Leaves_{i}", leafCols[i], 0.2f);
            foreach (Material m in new[] { bark, leaves[0], leaves[1], leaves[2] }) { m.enableInstancing = true; EditorUtility.SetDirty(m); }

            Transform world = new GameObject(MapName).transform;
            EditorUtility.DisplayProgressBar("breaker²", MapName + ": ground", 0.70f);
            BuildMapGround(world, s, forest, asphalt, Keep);

            // Centre line on the road.
            Transform road = new GameObject("RoadMarkings").transform;
            road.SetParent(world, false);
            for (float x = JX0 + 4f; x < JX1 - 4f; x += 8f)
                Slab(road, "Line", x, x + 3.2f, RoadZ - 0.07f, RoadZ + 0.07f, RoadHeight + 0.008f, 0.008f, line, s.Hard, false);

            // The soft ground. Each field finds the bed under it when the game starts.
            int mask = ~(1 << VehicleLayer) & ~(1 << 2);
            MudField south = Field(world, "Track_Soil", new Vector3(0f, -0.03f, 0.5f * (SouthFrom + SouthTo)), new Vector2(8.6f, SouthTo - SouthFrom + 2f), 0.125f, trackMud, mask);
            south.HealTime = 0f;                    // wheel marks in the track stay
            south.RutResistance = 0.5f;
            Material mudWater = Mat("M_MudWater", new Color(0.050f, 0.043f, 0.035f), 0.93f);
            south.WaterMaterial = mudWater;
            south.WaterDepth = 0.13f;
            MudField bog = Field(world, "Bog", new Vector3(0f, -0.03f, 0.5f * (BogFrom + BogTo)), new Vector2(2f * (BogHalf + 1.3f), BogTo - BogFrom + 2f), 0.15f, bogMud, mask);
            bog.HealTime = Country == MapBiome.Swamp ? 240f : 420f;
            bog.MaxBerm = 0.26f;
            bog.WaterMaterial = mudWater;
            bog.WaterDepth = Country == MapBiome.Swamp ? 0.09f : 0.12f;
            bog.ClodHeight = 0.13f;

            // The job: loads go between the depot and the far yard.
            var job = new GameObject("Haulage").AddComponent<DeliveryGame>();
            job.transform.SetParent(world, false);
            job.MapName = MapName;
            job.Depot = new Vector3(0f, 0f, -15f);
            job.DepotRadius = 15f;
            job.Yard = new Vector3(0f, 0f, BogTo + 17f);
            job.YardRadius = 13f;
            Material depotMark = Mat("M_YardMarker_Depot", new Color(0.90f, 0.62f, 0.08f), 0.3f), yardMark = Mat("M_YardMarker_Yard", new Color(0.12f, 0.45f, 0.85f), 0.3f);
            YardMarkers(world, "Depot", job.Depot, job.DepotRadius, depotMark);
            YardMarkers(world, "FarYard", job.Yard, job.YardRadius, yardMark);

            EditorUtility.DisplayProgressBar("breaker²", MapName + ": growth", 0.80f);
            BuildMapGrowth(world, s, bark, leaves, Keep);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Posts round a yard so it can be found, and seen to be a place to stop.</summary>
        private static void YardMarkers(Transform world, string name, Vector3 centre, float radius, Material mat)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(world, false);
            for (int k = 0; k < 10; k++)
            {
                float a = k / 10f * Mathf.PI * 2f + 0.3f;
                float x = centre.x + Mathf.Sin(a) * radius, z = centre.z + Mathf.Cos(a) * radius;
                if (Mathf.Abs(x) < 5f) continue;                       // not across the way in and out
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Post";
                Object.DestroyImmediate(post.GetComponent<Collider>());
                post.transform.SetParent(t, false);
                post.transform.position = new Vector3(x, Floor(x, z) + 1.1f, z);
                post.transform.localScale = new Vector3(0.14f, 1.1f, 0.14f);
                post.GetComponent<MeshRenderer>().sharedMaterial = mat;
                post.isStatic = true;
            }
        }

        private static MudField Field(Transform parent, string name, Vector3 at, Vector2 size, float cell, Material mat, int floorMask)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var f = go.AddComponent<MudField>();
            f.Size = size;
            f.Cell = cell;
            f.FloorMask = floorMask;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return f;
        }

        /// <summary>The ground, in 40 m tiles, each split by what it is made of.</summary>
        private static void BuildMapGround(Transform world, Surfaces s, Material forest, Material asphalt, System.Action<Mesh> keep)
        {
            Transform ground = new GameObject("Ground").transform;
            ground.SetParent(world, false);
            const float tile = 40f;
            var verts = new List<Vector3>(4096);
            var normals = new List<Vector3>(4096);
            var uvs = new List<Vector2>(4096);
            var tris = new List<int>(16384);
            var index = new Dictionary<long, int>(4096);
            Material[] mats = { forest, asphalt, s.MudFloor, s.MudFloor };
            PhysicsMaterial[] phys = { s.Hard, s.Hard, s.Clay, s.Mud };

            for (float tz = JZ0; tz < JZ1; tz += tile)
                for (float tx = JX0; tx < JX1; tx += tile)
                    for (int kind = 0; kind < 4; kind++)
                    {
                        verts.Clear(); normals.Clear(); uvs.Clear(); tris.Clear(); index.Clear();
                        int Vert(int gx, int gz)
                        {
                            long key = ((long)gx << 32) ^ (uint)gz;
                            if (index.TryGetValue(key, out int have)) return have;
                            float x = gx, z = gz;
                            float y = Floor(x, z);
                            var n = new Vector3(Floor(x - 0.5f, z) - Floor(x + 0.5f, z), 1f, Floor(x, z - 0.5f) - Floor(x, z + 0.5f)).normalized;
                            verts.Add(new Vector3(x, y, z)); normals.Add(n); uvs.Add(new Vector2(x * 0.25f, z * 0.25f));
                            index.Add(key, verts.Count - 1);
                            return verts.Count - 1;
                        }
                        for (int gz = Mathf.RoundToInt(tz); gz < Mathf.RoundToInt(Mathf.Min(JZ1, tz + tile)); gz++)
                            for (int gx = Mathf.RoundToInt(tx); gx < Mathf.RoundToInt(Mathf.Min(JX1, tx + tile)); gx++)
                            {
                                if ((int)GroundAt(gx + 0.5f, gz + 0.5f) != kind) continue;
                                int a = Vert(gx, gz), b = Vert(gx + 1, gz), c = Vert(gx, gz + 1), d = Vert(gx + 1, gz + 1);
                                tris.Add(a); tris.Add(c); tris.Add(b);
                                tris.Add(b); tris.Add(c); tris.Add(d);
                            }
                        if (tris.Count == 0) continue;
                        var mesh = new Mesh { name = $"Ground_{(Ground)kind}_{tx:0}_{tz:0}" };
                        mesh.SetVertices(verts);
                        mesh.SetNormals(normals);
                        mesh.SetUVs(0, uvs);
                        mesh.SetTriangles(tris, 0);
                        mesh.RecalculateBounds();
                        keep(mesh);
                        var go = new GameObject(mesh.name);
                        go.transform.SetParent(ground, false);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = mats[kind];
                        var col = go.AddComponent<MeshCollider>();
                        col.sharedMesh = mesh;
                        col.sharedMaterial = phys[kind];
                        go.isStatic = true;
                    }
        }

        // ------------------------------------------------------------------ growth

        /// <summary>A lumpy ball of foliage: a low-poly sphere pushed in and out. <paramref name="point"/> draws it up into a cone (a conifer's tier).</summary>
        private static void Blob(System.Random rng, Vector3 centre, Vector3 radii, List<Vector3> v, List<Vector3> n, List<int> t, float point = 0f)
        {
            const int rings = 4, segs = 7;
            int first = v.Count;
            float phase = (float)rng.NextDouble() * 6.28f;
            v.Add(centre + Vector3.up * radii.y * (1f + 1.6f * point)); n.Add(Vector3.up);
            for (int j = 1; j < rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI;
                for (int k = 0; k < segs; k++)
                {
                    float th = (k + 0.5f * (j & 1)) / segs * Mathf.PI * 2f + phase;
                    var dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float r = 0.78f + 0.44f * (float)rng.NextDouble();
                    // A cone: narrow above the middle, widest at the skirt.
                    float taper = Mathf.Lerp(1f, Mathf.Lerp(0.35f, 1.25f, j / (float)rings), point);
                    v.Add(centre + new Vector3(dir.x * radii.x * r * taper, dir.y * radii.y, dir.z * radii.z * r * taper)); n.Add(dir);
                }
            }
            v.Add(centre - Vector3.up * radii.y * 0.8f); n.Add(Vector3.down);
            int last = v.Count - 1;
            for (int k = 0; k < segs; k++) { t.Add(first); t.Add(first + 1 + (k + 1) % segs); t.Add(first + 1 + k); }
            for (int j = 0; j < rings - 2; j++)
                for (int k = 0; k < segs; k++)
                {
                    int a = first + 1 + j * segs + k, b = first + 1 + j * segs + (k + 1) % segs, c = a + segs, d = b + segs;
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(b); t.Add(d); t.Add(c);
                }
            int ring = first + 1 + (rings - 2) * segs;
            for (int k = 0; k < segs; k++) { t.Add(last); t.Add(ring + k); t.Add(ring + (k + 1) % segs); }
        }

        /// <summary>
        /// A tree of the given height: a leaning, tapering trunk (submesh 0) under its foliage (submesh 1). Broadleaf:
        /// bare a long way up, then a crown of clumps. Conifer: tiers of cones nearly to the ground. Dead: a trunk and
        /// little else.
        /// </summary>
        private static Mesh TreeMesh(int seed, float height, float crown, int clumps, MapBiome kind)
        {
            var rng = new System.Random(seed);
            var v = new List<Vector3>(256);
            var n = new List<Vector3>(256);
            var trunk = new List<int>(256);
            var leaf = new List<int>(512);
            const int sides = 6, levels = 5;
            bool conifer = kind == MapBiome.Taiga;
            float baseR = (conifer ? 0.03f : 0.045f) * height + 0.08f;
            var lean = new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * ((conifer ? 0.03f : kind == MapBiome.Swamp ? 0.2f : 0.12f) * height);
            float bare = conifer ? height * 0.95f : height * (0.55f + 0.2f * (float)rng.NextDouble());
            for (int j = 0; j <= levels; j++)
            {
                float u = j / (float)levels;
                float r = Mathf.Lerp(baseR * (j == 0 ? 1.7f : 1f), baseR * (conifer ? 0.12f : 0.45f), u);       // flared at the foot
                Vector3 c = lean * (u * u) + Vector3.up * (bare * u - (j == 0 ? 0.4f : 0f));                   // the foot goes into the ground
                for (int k = 0; k < sides; k++)
                {
                    float th = k / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(th), 0f, Mathf.Sin(th));
                    v.Add(c + dir * r); n.Add(dir);
                }
            }
            for (int j = 0; j < levels; j++)
                for (int k = 0; k < sides; k++)
                {
                    int a = j * sides + k, b = j * sides + (k + 1) % sides, c = a + sides, d = b + sides;
                    trunk.Add(a); trunk.Add(c); trunk.Add(b);
                    trunk.Add(b); trunk.Add(c); trunk.Add(d);
                }
            if (conifer)
            {
                // Tiers from a quarter of the way up to the tip, each smaller than the one below.
                int tiers = clumps + 2;
                for (int i = 0; i < tiers; i++)
                {
                    float u = i / (float)(tiers - 1);
                    float y = Mathf.Lerp(height * 0.22f, height * 0.9f, u);
                    float r = crown * Mathf.Lerp(1f, 0.28f, u) * (0.9f + 0.2f * (float)rng.NextDouble());
                    Blob(rng, lean * (y / bare) * (y / bare) + Vector3.up * y, new Vector3(r, height * 0.11f, r), v, n, leaf, 1f);
                }
            }
            else
            {
                Vector3 top = lean + Vector3.up * bare;
                for (int i = 0; i < clumps; i++)
                {
                    float a = (float)rng.NextDouble() * 6.28f, off = i == 0 ? 0f : crown * (0.35f + 0.45f * (float)rng.NextDouble());
                    var at = top + new Vector3(Mathf.Cos(a) * off, (height - bare) * (0.25f + 0.5f * (float)rng.NextDouble()), Mathf.Sin(a) * off);
                    float r = crown * (i == 0 ? 0.75f : 0.45f + 0.3f * (float)rng.NextDouble());
                    Blob(rng, at, new Vector3(r, r * 0.62f, r), v, n, leaf);
                }
            }
            var m = new Mesh { name = $"Tree_{kind}_{seed}" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.subMeshCount = 2;
            m.SetTriangles(trunk, 0);
            m.SetTriangles(leaf, 1);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BushMesh(int seed)
        {
            var rng = new System.Random(seed);
            var v = new List<Vector3>(128);
            var n = new List<Vector3>(128);
            var t = new List<int>(256);
            for (int i = 0; i < 3; i++)
            {
                float a = (float)rng.NextDouble() * 6.28f, off = i == 0 ? 0f : 0.5f;
                float r = i == 0 ? 0.8f : 0.5f + 0.25f * (float)rng.NextDouble();
                Blob(rng, new Vector3(Mathf.Cos(a) * off, r * 0.45f, Mathf.Sin(a) * off), new Vector3(r, r * 0.7f, r), v, n, t);
            }
            var m = new Mesh { name = $"Bush_{seed}" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>True where nothing may grow: the route, the road and its verges, the yards.</summary>
        private static bool KeptClear(float x, float z, float margin)
        {
            float ax = Mathf.Abs(x);
            if (z > SouthFrom - 6f && z < BogTo + 4f && ax < (z > BogFrom - 4f ? BogHalf + 3f : 5.6f) + margin) return true;
            if (Mathf.Abs(z - RoadZ) < RoadHalf + 5f + margin) return true;
            if (ax < 20f + margin && z > -30f - margin && z < 6f) return true;
            return ax < 17f + margin && z > BogTo - 2f && z < BogTo + 30f + margin;
        }

        private static void BuildMapGrowth(Transform world, Surfaces s, Material bark, Material[] leaves, System.Action<Mesh> keep)
        {
            var rng = new System.Random(MapSeed);
            float R() => (float)rng.NextDouble();
            bool swamp = Country == MapBiome.Swamp, taiga = Country == MapBiome.Taiga;

            // A handful of shapes, used many times at different sizes and turns.
            var tall = new Mesh[5];
            for (int i = 0; i < tall.Length; i++)
            {
                tall[i] = TreeMesh(MapSeed + 100 + i, (taiga ? 18f : swamp ? 11f : 16f) + 2.5f * i, taiga ? 2.6f + 0.25f * i : swamp ? 3f + 0.4f * i : 4.2f + 0.6f * i, swamp ? 2 : 4, Country);
                keep(tall[i]);
            }
            var low = new Mesh[4];
            for (int i = 0; i < low.Length; i++) { low[i] = TreeMesh(MapSeed + 200 + i, (taiga ? 7f : 6f) + 1.2f * i, taiga ? 1.4f + 0.15f * i : 2.2f + 0.3f * i, 3, Country); keep(low[i]); }
            var bushes = new Mesh[4];
            for (int i = 0; i < bushes.Length; i++) { bushes[i] = BushMesh(MapSeed + 300 + i); keep(bushes[i]); }

            Transform trees = new GameObject("Trees").transform;
            trees.SetParent(world, false);
            Transform under = new GameObject("Undergrowth").transform;
            under.SetParent(world, false);

            const float cell = 6.5f;
            int count = 0;
            for (float z = JZ0 + 3f; z < JZ1 - 3f; z += cell)
                for (float x = JX0 + 3f; x < JX1 - 3f; x += cell)
                {
                    float px = x + (R() - 0.5f) * cell, pz = z + (R() - 0.5f) * cell;
                    bool big = R() < 0.55f;
                    float keepRoll = R(), sizeRoll = R(), turn = R(), tallRoll = R();
                    if (KeptClear(px, pz, big ? 1.2f : 0.4f)) continue;
                    float near = Mathf.Min(Mathf.Abs(px), Mathf.Abs(pz - RoadZ));
                    // Thinner far from where anyone drives, and in open country; trees stand in clumps, not a grid.
                    float cover = Mathf.Lerp(0.95f, 0.5f, Mathf.InverseLerp(30f, 110f, near)) * TreeCover * Mathf.Lerp(0.45f, 1.15f, Noise(px, pz, 0.03f, 71f, 13f));
                    if (keepRoll > cover) continue;
                    Mesh mesh = big ? tall[rng.Next(tall.Length)] : low[rng.Next(low.Length)];
                    var go = new GameObject(big ? "Tree" : "Sapling");
                    go.transform.SetParent(trees, false);
                    float scale = 0.8f + 0.5f * sizeRoll;
                    go.transform.SetPositionAndRotation(new Vector3(px, Floor(px, pz), pz), Quaternion.Euler(0f, turn * 360f, 0f));
                    go.transform.localScale = new Vector3(scale, scale * (0.9f + 0.25f * tallRoll), scale);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, leaves[rng.Next(leaves.Length)] };
                    if (near < 26f)
                    {
                        // Only trees a truck could reach are solid (and they are what a winch hooks to).
                        var cap = go.AddComponent<CapsuleCollider>();
                        float h = mesh.bounds.size.y * 0.55f;
                        cap.direction = 1;
                        cap.height = h;
                        cap.radius = big ? 0.5f : 0.2f;
                        cap.center = new Vector3(0f, h * 0.5f, 0f);
                        cap.sharedMaterial = s.Rock;
                    }
                    go.isStatic = true;
                    count++;
                }

            // Undergrowth crowds the edges of everything that has been cut through the forest.
            int scrub = 0, wanted = taiga ? 600 : swamp ? 900 : 1300;
            for (int i = 0; i < wanted * 2 && scrub < wanted; i++)
            {
                float pz = Mathf.Lerp(JZ0 + 4f, JZ1 - 4f, R());
                bool alongRoad = R() < 0.25f;
                float px = alongRoad ? Mathf.Lerp(JX0 + 4f, JX1 - 4f, R()) : (R() < 0.5f ? -1f : 1f) * (5.8f + 26f * R() * R());
                if (alongRoad) pz = RoadZ + (R() < 0.5f ? -1f : 1f) * (RoadHalf + 5.5f + 14f * R() * R());
                float sc = 0.7f + 1.5f * R(), squat = 0.6f + 0.6f * R(), turn = R();
                if (KeptClear(px, pz, 0.2f)) continue;
                var go = new GameObject("Bush");
                go.transform.SetParent(under, false);
                go.transform.SetPositionAndRotation(new Vector3(px, Floor(px, pz) - 0.05f, pz), Quaternion.Euler(0f, turn * 360f, 0f));
                go.transform.localScale = new Vector3(sc, sc * squat, sc);
                go.AddComponent<MeshFilter>().sharedMesh = bushes[rng.Next(bushes.Length)];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = leaves[rng.Next(leaves.Length)];
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;      // a thousand small shadows buy nothing
                go.isStatic = true;
                scrub++;
            }

            // Fallen timber on the forest floor near the route: trunks lying where they fell.
            Transform fallen = new GameObject("FallenTimber").transform;
            fallen.SetParent(world, false);
            for (int i = 0; i < 70; i++)
            {
                float pz = Mathf.Lerp(JZ0 + 8f, JZ1 - 8f, R());
                float px = (R() < 0.5f ? -1f : 1f) * (8f + 34f * R());
                float len = 3f + 6f * R(), thick = 0.25f + 0.4f * R(), yaw = R() * 360f;
                if (KeptClear(px, pz, 3.5f)) continue;
                GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                log.name = "FallenTrunk";
                log.transform.SetParent(fallen, false);
                log.transform.SetPositionAndRotation(new Vector3(px, Floor(px, pz) + thick * 0.35f, pz), Quaternion.Euler(90f, yaw, 0f));
                log.transform.localScale = new Vector3(thick, len * 0.5f, thick);
                log.GetComponent<MeshRenderer>().sharedMaterial = bark;
                log.GetComponent<Collider>().sharedMaterial = s.Rock;
                log.isStatic = true;
            }

            // Rocks beside the track and in the bog's banks: something to catch a wheel on.
            Transform rocks = new GameObject("Rocks").transform;
            rocks.SetParent(world, false);
            Mesh[] rockMeshes = { MeshFactory.Rock(MapSeed + 11), MeshFactory.Rock(MapSeed + 23), MeshFactory.Rock(MapSeed + 37) };
            foreach (Mesh m in rockMeshes) keep(m);
            for (int i = 0; i < (taiga ? 80 : 46); i++)
            {
                float pz = Mathf.Lerp(SouthFrom + 4f, BogTo, R());
                bool inBog = pz > BogFrom;
                float px = (R() < 0.5f ? -1f : 1f) * ((inBog ? BogHalf + 1.6f : 4.4f) + 2.2f * R());
                float size = 0.3f + 0.6f * R();
                var rot = Quaternion.Euler(R() * 360f, R() * 360f, R() * 360f);
                float flat = 0.6f + 0.4f * R(), deep = 0.8f + 0.5f * R();
                if (Mathf.Abs(pz - RoadZ) < RoadHalf + 6f) continue;
                var go = new GameObject("Rock");
                go.transform.SetParent(rocks, false);
                go.transform.SetPositionAndRotation(new Vector3(px, Floor(px, pz) + size * 0.2f, pz), rot);
                go.transform.localScale = new Vector3(size, size * flat, size * deep);
                Mesh mesh = rockMeshes[rng.Next(rockMeshes.Length)];
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = s.Rock2;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
                mc.sharedMaterial = s.Rock;
                go.isStatic = true;
            }
            Debug.Log($"[breaker²] {MapName} (seed {MapSeed}, {Country}): track {SouthTo - SouthFrom:0} m with {Holes.Length} mud hole(s), bog {BogTo - BogFrom:0} m, {count} trees, {scrub} bushes.");
        }
    }

    /// <summary>Breaker ▸ Maps ▸ Generate From Seed…: a name, a seed and a kind of country make a map.</summary>
    public sealed class MapSeedWindow : EditorWindow
    {
        private string _name = "";
        private int _seed = 12345;
        private MapBiome _biome = MapBiome.Jungle;

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("The same seed and country always give the same map. Leave the name empty to call it <country>_<seed>.", MessageType.None);
            _biome = (MapBiome)EditorGUILayout.EnumPopup("Country", _biome);
            EditorGUILayout.BeginHorizontal();
            _seed = EditorGUILayout.IntField("Seed", _seed);
            if (GUILayout.Button("Random", GUILayout.Width(70f))) _seed = Random.Range(1, 999999);
            EditorGUILayout.EndHorizontal();
            _name = EditorGUILayout.TextField("Name", _name);
            EditorGUILayout.Space();
            if (GUILayout.Button("Generate", GUILayout.Height(28f)))
                HaulerTestSceneBuilder.BuildMap(_name, _seed, _biome, true);
        }
    }
}
