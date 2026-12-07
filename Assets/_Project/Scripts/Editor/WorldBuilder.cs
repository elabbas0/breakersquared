using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Breaker.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// A whole world made from a seed: 10 km × 10 km (menu: Breaker ▸ Maps ▸ World …), or the 3 km × 3 km demo
    /// (Breaker ▸ Maps ▸ Demo 3 km), which is the same country drawn small and finished in more detail: bridges
    /// where the road crosses water, signposts at the junctions, notes on the notice boards. See design/levels/.
    /// <para><see cref="WorldPlan"/> works out the land, the water, the roads, the sites, the mud and every tree;
    /// this turns that into Unity: sixteen terrain tiles of 2.5 km with the ground painted in eight photographed
    /// layers, a sheet of water at the level every lake and river stands at, the forest as terrain trees (three
    /// levels of detail, solid only where a truck can reach them), grass, ferns, rocks and stumps along the roads,
    /// a yard at each site, a <see cref="MudField"/> on every wet stretch of track (built only when someone comes
    /// near), a picture of the map for the job panel, and the haulage job between the sites.</para>
    /// Needs the Poly Haven assets (tools/assets/fetch_polyhaven.pl). Everything made goes under Generated/.
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private static bool WorldMode;
        private static WorldPlan Plan;

        [MenuItem("Breaker/Maps/Demo 3 km", priority = 0)]
        public static void BuildDemoWorld() => BuildWorld("Demo", 44, true, true);

        [MenuItem("Breaker/Maps/World: Taiga 10 km", priority = 1)]
        public static void BuildTaigaWorld() => BuildWorld("World_Taiga", 1977, true);

        [MenuItem("Breaker/Maps/World: Lake Country 10 km", priority = 1)]
        public static void BuildLakeWorld() => BuildWorld("World_Lakes", 608, true);

        /// <summary>Generate a world (10 km, or with <paramref name="demo"/> the 3 km one) and save it as a scene. Returns false if it could not be built.</summary>
        public static bool BuildWorld(string name, int seed, bool ask, bool demo = false)
        {
            T = Forilla;
            if (!File.Exists(ModelPath))
            {
                if (ask) EditorUtility.DisplayDialog("breaker² — world", "The truck model is missing:\n\n" + ModelPath, "OK");
                return false;
            }
            if (!NatureAssetsPresent)
            {
                if (ask) EditorUtility.DisplayDialog("breaker² — world",
                    "The ground and vegetation photographs are missing.\n\nFrom the repository root run:\n\n    perl tools/assets/fetch_polyhaven.pl\n\n(about 80 MB of CC0 assets from Poly Haven), let Unity import them, then try again.", "OK");
                return false;
            }
            // A map that is already built may have been dressed by hand since: building again throws that work away.
            if (ask && File.Exists(MapScenePath(name)) && !EditorUtility.DisplayDialog("breaker² — world",
                    "The map " + name + " is already built.\n\nBuilding it again replaces the scene and everything generated for it. Anything placed or changed by hand in that scene is lost.", "Rebuild it", "Keep it")) return false;
            if (ask && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            MapName = name;
            PhoneAssets.Ensure();
            MapSeed = seed;
            Country = MapBiome.Taiga;
            EnsureFolder(Root + "/Generated");
            EnsureFolder(MapDir);
            EnsureFolder(MapDir + "/" + MapName);
            WorldMode = true;
            HaulerLighting.World = true;
            try
            {
                if (demo) WorldPlan.ConfigureDemo(); else WorldPlan.ConfigureWorld();
                _keptMeshes = 0;
                _hutPlaces = null;
                Plan = WorldPlan.Generate(seed, (what, done) => EditorUtility.DisplayProgressBar("breaker²", "World: " + what, 0.25f * done));
                return BuildScene(MapScenePath(MapName), true);
            }
            finally
            {
                WorldMode = false;
                HaulerLighting.World = false;
                Plan = null;
                EditorUtility.ClearProgressBar();
            }
        }

        private const float RealTreeRange = 150f;

        private static float WorldY(float planHeight) => planHeight - WorldPlan.WaterLevel;      // water stands at y = 0

        /// <summary>Where truck <paramref name="k"/> stands in the depot yard (−1 = the player, on foot beside them).</summary>
        private static Vector3 WorldSpawn(int k)
        {
            WorldPlan.Site depot = Plan.Sites[0];
            float y = WorldY(depot.Y);
            return k < 0 ? new Vector3(depot.X + 3.5f, y + 0.2f, depot.Z + 6f) : new Vector3(depot.X + 7f - 7f * k, y + 0.1f, depot.Z);
        }

        /// <summary>After the player is set up: the spawn points go to the depot, and the camera sees across the map.</summary>
        private static void WorldPlacePlayer()
        {
            GameObject spawns = GameObject.Find("SpawnPoints");
            WorldPlan.Site depot = Plan.Sites[0];
            if (spawns != null) spawns.transform.position += new Vector3(depot.X, WorldY(depot.Y), depot.Z);
            // With a hut at the depot, the day starts inside it: every spawn point is a place by its table.
            if (spawns != null && _hutPlaces != null)
            {
                int k = 0;
                foreach (Transform point in spawns.transform)
                {
                    point.SetPositionAndRotation(_hutPlaces[k % _hutPlaces.Length], _hutFacing[k % _hutPlaces.Length]);
                    k++;
                }
                GameObject player = GameObject.Find("Player");
                if (player != null) player.transform.SetPositionAndRotation(_hutPlaces[0], _hutFacing[0]);
            }
            if (Camera.main != null)
            {
                Camera.main.farClipPlane = Mathf.Min(9000f, WorldPlan.Size * 1.5f);
                Camera.main.gameObject.AddComponent<AirMotes>();          // the air has things in it
            }
            // Early morning: a low, warm sun and long shadows through the trees.
            var clock = Object.FindFirstObjectByType<TimeOfDay>();
            if (clock != null) { clock.Hours = 7.2f; clock.Apply(); }
            // The place has a sound, kept well under the truck.
            var ambient = Object.FindFirstObjectByType<AmbientAudio>();
            if (ambient != null) { ambient.Silenced = false; ambient.BedLevel = 0.035f; ambient.WindLevel = 0.045f; EditorUtility.SetDirty(ambient); }
        }

        /// <summary>
        /// How many grass blades at plan node (<paramref name="gx"/>, <paramref name="gz"/>), from its ground layers
        /// <paramref name="w"/>: thick in the open, a little under the trees, none on rock, road or mud, and rank along
        /// the edges of the tracks, where nothing drives and nothing shades it.
        /// </summary>
        internal static int GrassAt(float[] w, int gx, int gz, int seed)
        {
            float open = w[WorldPlan.LayerGrass], wood = w[WorldPlan.LayerForest] + w[WorldPlan.LayerNeedles];
            uint h = (uint)(gx * 374761393 + gz * 668265263 + seed);
            h = (h ^ (h >> 13)) * 1274126177u;
            float roll = ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            int blades = open > 0.55f ? (roll < 0.7f ? 2 : 1) : wood > 0.6f && roll < 0.22f ? 1 : 0;
            float fringe = w[WorldPlan.LayerDirt];
            if (fringe > 0.03f && fringe < 0.55f) blades = 3;
            return blades;
        }

        private static void BuildWorldGround(Surfaces s)
        {
            string dir = $"{MapDir}/{MapName}";
            EditorUtility.DisplayProgressBar("breaker²", "World: materials and trees", 0.30f);
            Nature nature = BuildNature();

            // What each ground layer is to a tyre (in WorldPlan's layer order).
            SurfaceConfig forest = Surface("Surface_ForestFloor", 0.62f, 2.6f, 0.15f, new Color(0.2f, 0.4f, 0.15f));
            SurfaceConfig grass = Surface("Surface_Grass", 0.58f, 2.2f, 0.10f, new Color(0.4f, 0.6f, 0.2f));
            SurfaceConfig track = Surface("Surface_DirtTrack", 0.70f, 2.0f, 0.30f, new Color(0.5f, 0.4f, 0.25f));
            SurfaceConfig wet = Surface("Surface_WetClay", 0.48f, 3.5f, 0.55f, new Color(0.5f, 0.3f, 0.2f));
            SurfaceConfig rock = Surface("Surface_Boulder", 0.85f, 1.1f, 0f, new Color(0.5f, 0.5f, 0.55f));
            SurfaceConfig gravel = Surface("Surface_Gravel", 0.72f, 1.8f, 0f, new Color(0.6f, 0.58f, 0.5f));
            SurfaceConfig asphalt = Surface("Surface_Asphalt", 1.0f, 1.0f, 0f, new Color(0.25f, 0.25f, 0.27f));
            SurfaceConfig deepMud = Surface("Surface_DeepMud", 0.40f, 7.0f, 1.0f, new Color(0.3f, 0.2f, 0.1f));
            forest.Wild = grass.Wild = wet.Wild = rock.Wild = gravel.Wild = true;     // natural ground (gravel is also the lake beds): far from the roads and yards it is hard going (RoadNetwork.WildFrom)
            SurfaceConfig[] byLayer = { forest, forest, grass, track, wet, rock, gravel, asphalt };

            Transform world = new GameObject(MapName).transform;
            int res = 1024, tiles = (WorldPlan.Grid - 1) / res;              // 1024 cells a tile: 4 × 4 tiles for 10 km, 2 × 2 for the demo
            float tile = WorldPlan.Size / tiles;

            // Everything that stands on the ground, sorted into the tile it stands on.
            var planted = new List<TreeInstance>[tiles, tiles];
            for (int tz = 0; tz < tiles; tz++) for (int tx = 0; tx < tiles; tx++) planted[tx, tz] = new List<TreeInstance>(60000);
            var kinds = new List<TreePrototype>();
            foreach (GameObject tree in nature.Trees) kinds.Add(new TreePrototype { prefab = tree });
            int rockFirst = kinds.Count;
            foreach (GameObject p in nature.Rocks) kinds.Add(new TreePrototype { prefab = p });
            int litterFirst = kinds.Count;
            foreach (GameObject p in nature.Litter) kinds.Add(new TreePrototype { prefab = p });
            int fern = -1, shrub = -1;
            if (nature.Fern != null) { fern = kinds.Count; kinds.Add(new TreePrototype { prefab = nature.Fern }); }
            if (nature.Shrub != null) { shrub = kinds.Count; kinds.Add(new TreePrototype { prefab = nature.Shrub }); }

            void Plant(float x, float z, int kind, float scale, float turn)
            {
                int tx = Mathf.Clamp((int)((x + WorldPlan.Half) / tile), 0, tiles - 1), tz = Mathf.Clamp((int)((z + WorldPlan.Half) / tile), 0, tiles - 1);
                planted[tx, tz].Add(new TreeInstance
                {
                    position = new Vector3((x + WorldPlan.Half - tx * tile) / tile, 0f, (z + WorldPlan.Half - tz * tile) / tile),
                    prototypeIndex = kind, widthScale = scale, heightScale = scale, rotation = turn * Mathf.Deg2Rad,
                    color = Color.white, lightmapColor = Color.white,
                });
            }
            foreach (WorldPlan.Tree t in Plan.Trees)
                Plant(t.X, t.Z, t.Kind == WorldPlan.TreeBush ? 6 : t.Kind * 2 + (t.Solid ? 1 : 0), t.Scale, t.Turn);

            // Along the roads, where it will be seen from a cab: rocks, stumps, fallen branches, ferns and shrubs.
            var rng = new System.Random(MapSeed + 5);
            float R() => (float)rng.NextDouble();
            foreach (WorldPlan.Path p in Plan.Paths)
                for (int k = 3; k < p.X.Length - 3; k += 2)
                {
                    float dx = p.X[k + 1] - p.X[k - 1], dz = p.Z[k + 1] - p.Z[k - 1], len = Mathf.Sqrt(dx * dx + dz * dz);
                    if (len < 0.01f) continue;
                    for (int n = 0; n < 4; n++)
                    {
                        float side = (R() < 0.5f ? -1f : 1f) * ((p.Paved ? 8f : 4.4f) + 22f * R() * R() * R());        // crowding the edge of the road
                        float x = p.X[k] - dz / len * side + (R() - 0.5f) * 6f, z = p.Z[k] + dx / len * side + (R() - 0.5f) * 6f;
                        int ix = Mathf.Clamp((int)((x + WorldPlan.Half) / WorldPlan.Step), 1, WorldPlan.Grid - 2), iz = Mathf.Clamp((int)((z + WorldPlan.Half) / WorldPlan.Step), 1, WorldPlan.Grid - 2);
                        int i = iz * WorldPlan.Grid + ix;
                        if (Plan.H[i] - WorldPlan.WaterLevel < 0.4f || Plan.Paved[i] > 0 || Plan.Dirt[i] > 0 || Plan.Pad[i] > 0 || Plan.Wet[i] > 0) continue;
                        bool wooded = Plan.Forest[i] > 110;
                        float roll = R();
                        if (roll < 0.10f && nature.Rocks.Length > 0) Plant(x, z, rockFirst + rng.Next(nature.Rocks.Length), 0.6f + 1.4f * R() * R(), R() * 360f);
                        else if (roll < 0.17f && wooded && nature.Litter.Length > 0) Plant(x, z, litterFirst + rng.Next(nature.Litter.Length), 0.8f + 0.5f * R(), R() * 360f);
                        else if (roll < 0.50f && wooded && fern >= 0) Plant(x, z, fern, 0.7f + 0.8f * R(), R() * 360f);
                        else if (roll < 0.70f && shrub >= 0) Plant(x, z, shrub, 0.7f + 0.9f * R(), R() * 360f);
                        // Young trees come up wherever the road has let the light in.
                        else if (roll < 0.86f) Plant(x, z, (R() < 0.6f ? WorldPlan.TreeFir : R() < 0.5f ? WorldPlan.TreeBirch : WorldPlan.TreePine) * 2, 0.16f + 0.22f * R(), R() * 360f);
                        else if (roll < 0.93f) Plant(x, z, 6, 0.6f + 0.8f * R(), R() * 360f);
                    }
                }

            var terrains = new Terrain[tiles, tiles];
            var heights = new float[res + 1, res + 1];
            var paint = new float[res, res, WorldPlan.Layers];
            var blades = new int[res, res];
            int total = 0;
            for (int tz = 0; tz < tiles; tz++)
                for (int tx = 0; tx < tiles; tx++)
                {
                    EditorUtility.DisplayProgressBar("breaker²", $"World: terrain {tz * tiles + tx + 1} of {tiles * tiles}", 0.32f + 0.3f * (tz * tiles + tx) / (tiles * tiles));
                    int x0 = tx * res, z0 = tz * res;
                    var data = new TerrainData { heightmapResolution = res + 1 };
                    data.size = new Vector3(tile, WorldPlan.MaxHeight, tile);
                    data.alphamapResolution = res;
                    data.baseMapResolution = 1024;
                    data.SetDetailResolution(res, 32);
                    AssetDatabase.CreateAsset(data, $"{dir}/Terrain_{tx}_{tz}.asset");

                    for (int z = 0; z <= res; z++)
                        for (int x = 0; x <= res; x++)
                            heights[z, x] = Plan.H[(z0 + z) * WorldPlan.Grid + x0 + x] / WorldPlan.MaxHeight;
                    data.SetHeights(0, 0, heights);

                    data.terrainLayers = nature.Layers;
                    WorldPlan plan = Plan;
                    int seed = MapSeed;
                    Parallel.For(0, res, z =>
                    {
                        var w = new float[WorldPlan.Layers];
                        for (int x = 0; x < res; x++)
                        {
                            plan.Ground(x0 + x, z0 + z, w);
                            for (int k = 0; k < WorldPlan.Layers; k++) paint[z, x, k] = w[k];
                            blades[z, x] = GrassAt(w, x0 + x, z0 + z, seed);
                        }
                    });
                    data.SetAlphamaps(0, 0, paint);

                    if (nature.Grass != null)
                    {
                        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
                        data.detailPrototypes = new[]
                        {
                            new DetailPrototype
                            {
                                prototype = nature.Grass, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                                minWidth = 0.8f, maxWidth = 1.6f, minHeight = 0.7f, maxHeight = 1.5f, noiseSpread = 0.3f,
                                healthyColor = Color.white, dryColor = new Color(0.85f, 0.8f, 0.62f), density = 1f,
                            },
                        };
                        data.SetDetailLayer(0, 0, 0, blades);
                    }

                    data.treePrototypes = kinds.ToArray();
                    data.SetTreeInstances(planted[tx, tz].ToArray(), true);
                    total += planted[tx, tz].Count;

                    GameObject go = Terrain.CreateTerrainGameObject(data);
                    go.name = $"Terrain_{tx}_{tz}";
                    go.transform.SetParent(world, false);
                    go.transform.position = new Vector3(-WorldPlan.Half + tx * tile, -WorldPlan.WaterLevel, -WorldPlan.Half + tz * tile);
                    Terrain terrain = go.GetComponent<Terrain>();
                    if (nature.Terrain != null) terrain.materialTemplate = nature.Terrain;
                    terrain.heightmapPixelError = 7f;
                    terrain.basemapDistance = 220f;
                    terrain.treeDistance = RealTreeRange;        // real trees only close to; ForestImpostors draws the forest beyond
                    terrain.treeBillboardDistance = 2500f;          // these trees have their own levels of detail; never the built-in billboards
                    terrain.treeCrossFadeLength = 20f;
                    terrain.detailObjectDistance = 70f;
                    terrain.detailObjectDensity = 1f;
                    terrain.drawInstanced = true;
                    terrain.allowAutoConnect = true;
                    go.GetComponent<TerrainCollider>().sharedMaterial = s.Hard;
                    go.AddComponent<TerrainSurfaces>().Surfaces = byLayer;
                    go.isStatic = true;
                    terrains[tx, tz] = terrain;
                    EditorUtility.SetDirty(data);
                }
            for (int tz = 0; tz < tiles; tz++)
                for (int tx = 0; tx < tiles; tx++)
                    terrains[tx, tz].SetNeighbors(tx > 0 ? terrains[tx - 1, tz] : null, tz < tiles - 1 ? terrains[tx, tz + 1] : null, tx < tiles - 1 ? terrains[tx + 1, tz] : null, tz > 0 ? terrains[tx, tz - 1] : null);

            // The forest beyond the real trees, and the tiles kept cheap when the camera is not on them.
            var forestFar = world.gameObject.AddComponent<ForestImpostors>();
            forestFar.Cards = new Mesh[kinds.Count];
            forestFar.Materials = new Material[kinds.Count];
            for (int k = 0; k < nature.Cards.Length && k < kinds.Count; k++) { forestFar.Cards[k] = nature.Cards[k]; forestFar.Materials[k] = nature.CardMaterials[k]; }
            forestFar.Near = RealTreeRange;
            var streamer = world.gameObject.AddComponent<WorldStreamer>();
            streamer.Tiles = new Terrain[tiles * tiles];
            for (int tz = 0; tz < tiles; tz++) for (int tx = 0; tx < tiles; tx++) streamer.Tiles[tz * tiles + tx] = terrains[tx, tz];

            // Water: one sheet, at the level every lake and river stands at.
            EditorUtility.DisplayProgressBar("breaker²", "World: water, sites, mud", 0.63f);
            var water = new GameObject("Water");
            water.transform.SetParent(world, false);
            float reach = WorldPlan.Half + 2000f;
            var sheet = new Mesh { name = "WaterSheet" };
            sheet.vertices = new[] { new Vector3(-reach, 0f, -reach), new Vector3(reach, 0f, -reach), new Vector3(-reach, 0f, reach), new Vector3(reach, 0f, reach) };
            sheet.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            sheet.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            sheet.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            AssetDatabase.CreateAsset(sheet, $"{dir}/WaterSheet.asset");
            water.AddComponent<MeshFilter>().sharedMesh = sheet;
            var waterRenderer = water.AddComponent<MeshRenderer>();
            waterRenderer.sharedMaterial = nature.Water;
            waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            int bridges = BuildBridges(world, s);
            BuildSigns(world, out Vector3[] signAt, out int[] signSite);

            // The sites: a yard with its buildings, and a notice board by the gate.
            Transform sites = new GameObject("Sites").transform;
            sites.SetParent(world, false);
            var at = new Vector3[Plan.Sites.Count];
            var names = new string[Plan.Sites.Count];
            var pumps = new bool[Plan.Sites.Count];
            for (int i = 0; i < Plan.Sites.Count; i++)
            {
                WorldPlan.Site site = Plan.Sites[i];
                at[i] = new Vector3(site.X, WorldY(site.Y), site.Z);
                names[i] = site.Name;
                pumps[i] = i == 0 || site.Name == "VILLAGE" || site.Name == "FARM";
                BuildSite(sites, s, site, at[i], pumps[i], i);
            }

            // The mud, on every wet stretch of track. Each field surveys the bed under it when someone first comes near.
            Transform muds = new GameObject("Mud").transform;
            muds.SetParent(world, false);
            int mask = ~(1 << VehicleLayer) & ~(1 << 2);
            Material mudMat = nature.Mud != null ? nature.Mud : s.MudTop;
            for (int i = 0; i < Plan.Muds.Count; i++)
            {
                WorldPlan.Mud m = Plan.Muds[i];
                MudField field = Field(muds, "Mud_" + i, new Vector3(m.X, WorldY(m.Y) - 0.03f, m.Z), new Vector2(m.Width, m.Length), 0.15f, mudMat, mask);
                field.transform.localRotation = Quaternion.Euler(m.Pitch, m.Yaw, 0f);
                field.Lazy = true;
                field.Surface = deepMud;
                field.HealTime = 480f;
                field.MaxBerm = 0.26f;
                field.ClodHeight = 0.13f;
                field.WaterMaterial = nature.MudWater;
                field.WaterDepth = 0.13f;
            }

            // The map as a picture. Nobody in the game ever sees it (there is no map): it is for whoever is working on the level.
            const int pictureSize = 1024;
            byte[] rgb = Plan.Picture(pictureSize);
            var picture = new Texture2D(pictureSize, pictureSize, TextureFormat.RGB24, false);
            var pixels = new Color32[pictureSize * pictureSize];
            for (int y = 0; y < pictureSize; y++)
                for (int x = 0; x < pictureSize; x++)
                {
                    int o = ((pictureSize - 1 - y) * pictureSize + x) * 3;        // the plan draws from the top down, a texture is stored from the bottom up
                    pixels[y * pictureSize + x] = new Color32(rgb[o], rgb[o + 1], rgb[o + 2], 255);
                }
            picture.SetPixels32(pixels);
            string picturePath = $"{dir}/Map.png";
            File.WriteAllBytes(picturePath, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);
            AssetDatabase.ImportAsset(picturePath);
            if (AssetImporter.GetAtPath(picturePath) is TextureImporter ti) { ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.npotScale = TextureImporterNPOTScale.None; ti.SaveAndReimport(); }

            var job = new GameObject("Haulage").AddComponent<DeliveryGame>();
            job.transform.SetParent(world, false);
            job.MapName = MapName;
            // The washout is a place the job knows (loads can be brought to it) but not a yard.
            var story = new bool[at.Length];
            if (_washoutAt.HasValue)
            {
                var at2 = new List<Vector3>(at) { _washoutAt.Value };
                var names2 = new List<string>(names) { "WASHOUT" };
                var pumps2 = new List<bool>(pumps) { false };
                var story2 = new List<bool>(story) { true };
                at = at2.ToArray(); names = names2.ToArray(); pumps = pumps2.ToArray(); story = story2.ToArray();
            }
            job.SitePositions = at;
            job.SiteNames = names;
            job.SiteFuel = pumps;
            job.SiteStory = story;
            job.SiteRadius = 30f;
            job.SignPositions = signAt;
            job.SignSites = signSite;

            float paved = 0f, dirt = 0f;
            foreach (WorldPlan.Path p in Plan.Paths) { if (p.Paved) paved += p.X.Length * 2f; else dirt += p.X.Length * 2f; }
            AssetDatabase.SaveAssets();
            Debug.Log($"[breaker²] {MapName} (seed {MapSeed}): {Plan.Sites.Count} sites, {paved / 1000f:0.0} km of metalled road, {dirt / 1000f:0.0} km of track, {bridges} bridges, {Plan.Muds.Count} mud stretches, {signAt.Length} signposts, {total} trees and plants.");
        }

        /// <summary>A yard: the buildings of its trade (<c>SiteArchitect</c>), turned so that the track comes in at the gate, and a notice board beside the way in.</summary>
        private static void BuildSite(Transform parent, Surfaces s, WorldPlan.Site site, Vector3 at, bool pump, int index)
        {
            Transform t = new GameObject(site.Name).transform;
            t.SetParent(parent, false);
            t.position = at;
            // Which way the track leaves the yard.
            Vector3 gate = Vector3.back;
            foreach (WorldPlan.Path p in Plan.Paths)
            {
                if (p.Site != index || p.X.Length < 24) continue;
                var out16 = new Vector3(p.X[16] - site.X, 0f, p.Z[16] - site.Z);
                if (out16.sqrMagnitude > 1f) gate = out16.normalized;
                break;
            }
            float gateYaw = Mathf.Atan2(gate.x, gate.z) * Mathf.Rad2Deg;
            BuildSiteBuildings(t, s, site.Name, pump, gateYaw, MapSeed + index * 101, KeepMesh);

            // The notice board: to the left of the way in, facing it (a spot every kind of yard keeps empty).
            (string, string)[] sheets = SheetsFor(site.Name, pump);
            if (sheets.Length == 0) return;
            Quaternion plan = Quaternion.Euler(0f, gateYaw + 180f, 0f);
            Vector3 board = at + plan * new Vector3(-8.5f, 0f, -7f);
            board.y = WorldY(Plan.HeightAt(board.x, board.z));
            NoticeBoard(t, "Board_" + index, board, plan * Vector3.right, sheets);
            // The depot has the truckers' hut: tea, the stove, and the key board. It stands on the right of the yard, door to the yard.
            if (index == 0)
            {
                Vector3 hut = at + plan * new Vector3(24f, 0f, 7f);
                hut.y = WorldY(Plan.HeightAt(hut.x, hut.z));
                BuildHut(t, hut, plan * Quaternion.Euler(0f, 90f, 0f), s);
            }
        }
    }
}
