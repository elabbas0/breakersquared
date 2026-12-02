#if !BREAKER_DEMO   // the first test scene uses the developer overlay, which a demo build does not have
using System.Collections.Generic;
using System.IO;
using Breaker.DebugTools;
using Breaker.Vehicle;
using Breaker.Vehicle.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Builds the Milestone 1 tire test scene, the scout car prefab and all default configs from code, so nothing
    /// binary has to be hand-made. Configs are created only if missing (your tuning is kept); the scene and prefab
    /// are rebuilt every time.
    /// Menu: Breaker ▸ M1 ▸ Build Tire Test Scene.
    /// </summary>
    public static class M1TestSceneBuilder
    {
        private const string Root = "Assets/_Project";
        private const string ConfigDir = Root + "/Configs/Scout";
        private const string SurfaceDir = Root + "/Configs/Surfaces";
        private const string GenDir = Root + "/Generated/M1";
        private const string PrefabDir = Root + "/Prefabs/Vehicles";
        private const string SceneDir = Root + "/Scenes";
        public const string ScenePath = SceneDir + "/M1_TireTest.unity";
        private const string PrefabPath = PrefabDir + "/ScoutCar.prefab";
        private const int VehicleLayer = 8;

        private static readonly Vector3 SpawnPosition = new Vector3(0f, 0.6f, -50f);

        private sealed class Surfaces
        {
            public SurfaceDatabase Database;
            public PhysicsMaterial Concrete, Dirt, Rock, Wood, Grass;
        }

        private sealed class Mats
        {
            public Material Body, Cab, Tire, Rim, Concrete, Curb, Rock, Ramp, Wood, Marker;
        }

        [MenuItem("Breaker/M1/Build Tire Test Scene", priority = 1)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                EditorUtility.DisplayProgressBar("breaker²", "Folders & settings", 0.05f);
                EnsureFolders();
                CheckProjectSettings();

                EditorUtility.DisplayProgressBar("breaker²", "Surfaces", 0.15f);
                Surfaces surfaces = CreateSurfaces();
                EditorUtility.DisplayProgressBar("breaker²", "Vehicle configs", 0.25f);
                VehicleConfig vehicle = CreateScoutConfigs();
                EditorUtility.DisplayProgressBar("breaker²", "Materials", 0.35f);
                Mats mats = CreateMaterials();
                EditorUtility.DisplayProgressBar("breaker²", "Scout car prefab", 0.45f);
                GameObject prefab = BuildScoutPrefab(vehicle, surfaces.Database, mats);

                EditorUtility.DisplayProgressBar("breaker²", "Scene", 0.55f);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                SetupLight();
                EditorUtility.DisplayProgressBar("breaker²", "Terrain", 0.65f);
                BuildTerrain(surfaces);
                EditorUtility.DisplayProgressBar("breaker²", "Test pad", 0.8f);
                BuildTestPad(surfaces, mats);

                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                car.transform.SetPositionAndRotation(SpawnPosition, Quaternion.identity);
                SetupCamera(car.GetComponent<VehicleController>(), car.GetComponent<VehicleDebugOverlay>());

                EditorUtility.DisplayProgressBar("breaker²", "Saving", 0.95f);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AddSceneToBuild(ScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log($"[breaker²] Built {ScenePath}. Press Play. F1 overlay, F2 detail, F3 orbit cam. See docs/M1_TESTING.md.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem("Breaker/M1/Open Tire Test Scene", priority = 2)]
        public static void Open()
        {
            if (!File.Exists(ScenePath))
            {
                if (EditorUtility.DisplayDialog("breaker²", "The M1 scene has not been built yet. Build it now?", "Build", "Cancel")) Build();
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Breaker/M1/Reset Scout Configs To Code Defaults", priority = 20)]
        public static void ResetConfigs()
        {
            if (!EditorUtility.DisplayDialog("breaker²", "Overwrite all scout configs (tire, suspension, engine, transmission, vehicle) with the defaults from code?", "Overwrite", "Cancel")) return;
            foreach (string f in new[] { "Tire_ScoutAT", "Suspension_ScoutFront", "Suspension_ScoutRear", "Engine_ScoutPetrol", "Transmission_Scout", "Vehicle_Scout" })
                AssetDatabase.DeleteAsset($"{ConfigDir}/{f}.asset");
            CreateScoutConfigs();
            AssetDatabase.SaveAssets();
            Debug.Log("[breaker²] Scout configs reset. Rebuild the scene or re-enter Play Mode.");
        }

        // ------------------------------------------------------------------ setup

        private static void EnsureFolders()
        {
            foreach (string path in new[] { ConfigDir, SurfaceDir, GenDir + "/Meshes", GenDir + "/Materials", GenDir + "/Textures", GenDir + "/Terrain", PrefabDir, SceneDir })
                EnsureFolder(path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void CheckProjectSettings()
        {
            if (LayerMask.LayerToName(VehicleLayer) != "Vehicle")
                Debug.LogWarning($"[breaker²] Layer {VehicleLayer} should be named 'Vehicle' (Project Settings ▸ Tags and Layers). Tire casts ignore this layer.");
            if (!Mathf.Approximately(Time.fixedDeltaTime, 0.01f))
                Debug.LogWarning($"[breaker²] Project fixed timestep is {Time.fixedDeltaTime}; breaker² forces 0.01 s at runtime.");
        }

        private static T LoadOrCreate<T>(string path, System.Action<T> init) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            init?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // ------------------------------------------------------------------ surfaces

        private static Surfaces CreateSurfaces()
        {
            var s = new Surfaces
            {
                Concrete = PhysMat("PM_Concrete", 0.9f),
                Dirt = PhysMat("PM_Dirt", 0.7f),
                Rock = PhysMat("PM_Rock", 0.8f),
                Wood = PhysMat("PM_Wood", 0.6f),
                Grass = PhysMat("PM_Grass", 0.55f),
            };

            SurfaceConfig concrete = Surface("Surface_Concrete", 1.00f, 1.0f, new Color(0.7f, 0.7f, 0.7f));
            SurfaceConfig dirt = Surface("Surface_DryDirt", 0.72f, 1.8f, new Color(0.55f, 0.4f, 0.25f));
            SurfaceConfig rock = Surface("Surface_Rock", 0.85f, 1.1f, new Color(0.45f, 0.45f, 0.5f));
            SurfaceConfig wood = Surface("Surface_Wood", 0.65f, 1.2f, new Color(0.5f, 0.32f, 0.15f));
            SurfaceConfig grass = Surface("Surface_Grass", 0.60f, 2.4f, new Color(0.3f, 0.6f, 0.25f));

            s.Database = LoadOrCreate<SurfaceDatabase>(SurfaceDir + "/SurfaceDatabase.asset", db => { });
            s.Database.Default = concrete;
            s.Database.Entries = new[]
            {
                new SurfaceDatabase.Entry { Material = s.Concrete, Surface = concrete },
                new SurfaceDatabase.Entry { Material = s.Dirt, Surface = dirt },
                new SurfaceDatabase.Entry { Material = s.Rock, Surface = rock },
                new SurfaceDatabase.Entry { Material = s.Wood, Surface = wood },
                new SurfaceDatabase.Entry { Material = s.Grass, Surface = grass },
            };
            EditorUtility.SetDirty(s.Database);
            return s;
        }

        private static PhysicsMaterial PhysMat(string name, float friction)
        {
            string path = $"{SurfaceDir}/{name}.asset";
            var m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (m != null) return m;
            // Only body/ground collisions use PhysX friction: tires use the SurfaceConfig mapped to this material.
            m = new PhysicsMaterial(name)
            {
                dynamicFriction = friction,
                staticFriction = friction,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static SurfaceConfig Surface(string name, float grip, float rolling, Color color) =>
            LoadOrCreate<SurfaceConfig>($"{SurfaceDir}/{name}.asset", s =>
            {
                s.Params = new SurfaceParams(grip, rolling);
                s.DebugColor = color;
            });

        // ------------------------------------------------------------------ vehicle

        private static VehicleConfig CreateScoutConfigs()
        {
            TireConfig tire = LoadOrCreate<TireConfig>(ConfigDir + "/Tire_ScoutAT.asset", t => t.Params = TireParams.ScoutAllTerrain);
            SuspensionConfig front = LoadOrCreate<SuspensionConfig>(ConfigDir + "/Suspension_ScoutFront.asset", s => s.Params = SuspensionParams.ScoutFront);
            SuspensionConfig rear = LoadOrCreate<SuspensionConfig>(ConfigDir + "/Suspension_ScoutRear.asset", s => s.Params = SuspensionParams.ScoutRear);
            EngineConfig engine = LoadOrCreate<EngineConfig>(ConfigDir + "/Engine_ScoutPetrol.asset", e => e.Params = EngineParams.ScoutPetrol);
            TransmissionConfig trans = LoadOrCreate<TransmissionConfig>(ConfigDir + "/Transmission_Scout.asset", t => t.Params = TransmissionParams.Scout);

            return LoadOrCreate<VehicleConfig>(ConfigDir + "/Vehicle_Scout.asset", v =>
            {
                v.TotalMass = 1550f;
                v.CenterOfMass = new Vector3(0f, 0.35f, 0.1f);
                v.InertiaBoxSize = new Vector3(1.8f, 1.3f, 4.3f);
                v.Engine = engine;
                v.Transmission = trans;
                v.Drivetrain = DrivetrainParams.ScoutPartTime;
                v.ClutchAssist = true;
                v.Axles = new[]
                {
                    new AxleSetup
                    {
                        Name = "Front", PositionZ = 1.35f, HalfTrack = 0.78f, StrutTopHeight = 0.14f,
                        Tire = tire, Suspension = front, SteerFactor = 1f,
                        DriveShare = 0.5f, PrimaryDrive = false, Differential = DiffType.Open,
                        BrakeTorque = 2000f, HandbrakeTorque = 0f,
                    },
                    new AxleSetup
                    {
                        Name = "Rear", PositionZ = -1.25f, HalfTrack = 0.78f, StrutTopHeight = 0.16f,
                        Tire = tire, Suspension = rear, SteerFactor = 0f,
                        DriveShare = 0.5f, PrimaryDrive = true, Differential = DiffType.Locker,
                        BrakeTorque = 1300f, HandbrakeTorque = 1200f,
                    },
                };
            });
        }

        private static Mats CreateMaterials() => new Mats
        {
            Body = Mat("M_ScoutBody", new Color(0.24f, 0.33f, 0.22f), 0.45f),
            Cab = Mat("M_ScoutCab", new Color(0.78f, 0.74f, 0.62f), 0.4f),
            Tire = Mat("M_Tire", new Color(0.06f, 0.06f, 0.06f), 0.15f),
            Rim = Mat("M_Rim", new Color(0.75f, 0.75f, 0.72f), 0.6f),
            Concrete = Mat("M_Concrete", new Color(0.55f, 0.55f, 0.53f), 0.2f),
            Curb = Mat("M_Curb", new Color(0.9f, 0.78f, 0.15f), 0.3f),
            Rock = Mat("M_Rock", new Color(0.42f, 0.4f, 0.38f), 0.15f),
            Ramp = Mat("M_Ramp", new Color(0.85f, 0.42f, 0.12f), 0.3f),
            Wood = Mat("M_Wood", new Color(0.42f, 0.28f, 0.15f), 0.2f),
            Marker = Mat("M_Marker", new Color(0.9f, 0.15f, 0.12f), 0.3f),
        };

        private static Material Mat(string name, Color color, float smoothness)
        {
            string path = $"{GenDir}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader shader = Shader.Find("HDRP/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static GameObject BuildScoutPrefab(VehicleConfig cfg, SurfaceDatabase db, Mats mats)
        {
            var root = new GameObject("ScoutCar");
            var body = root.AddComponent<Rigidbody>();
            body.mass = cfg.TotalMass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // Body shell: narrow chassis between the wheels, wide upper body above them, cab.
            Block(root.transform, "Chassis", new Vector3(0f, 0.35f, 0f), new Vector3(1.25f, 0.4f, 4.3f), mats.Body, true);
            Block(root.transform, "UpperBody", new Vector3(0f, 0.75f, 0.05f), new Vector3(1.86f, 0.4f, 4.4f), mats.Body, true);
            Block(root.transform, "Cab", new Vector3(0f, 1.25f, -0.4f), new Vector3(1.75f, 0.6f, 2.2f), mats.Cab, true);
            Block(root.transform, "Bumper_F", new Vector3(0f, 0.32f, 2.2f), new Vector3(1.7f, 0.18f, 0.15f), mats.Rim, true);
            Block(root.transform, "Bumper_R", new Vector3(0f, 0.32f, -2.2f), new Vector3(1.7f, 0.18f, 0.15f), mats.Rim, true);

            var seat = new GameObject("Seat_Driver").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(-0.4f, 1.32f, -0.15f);

            // Wheel visuals in config order (axle 0 L, axle 0 R, …).
            var visuals = new List<Transform>();
            for (int a = 0; a < cfg.Axles.Length; a++)
            {
                AxleSetup ax = cfg.Axles[a];
                TireParams tp = ax.Tire != null ? ax.Tire.Params : TireParams.ScoutAllTerrain;
                SuspensionParams sp = ax.Suspension != null ? ax.Suspension.Params : SuspensionParams.ScoutFront;
                for (int side = 0; side < 2; side++)
                {
                    bool left = side == 0;
                    string label = (ax.Name ?? $"Axle{a}") + (left ? "_L" : "_R");
                    var wheel = new GameObject("Wheel_" + label).transform;
                    wheel.SetParent(root.transform, false);
                    wheel.localPosition = new Vector3(left ? -ax.HalfTrack : ax.HalfTrack, ax.StrutTopHeight - sp.Travel * 0.6f, ax.PositionZ);
                    Cylinder(wheel, "Tire", Vector3.zero, tp.Radius * 2f, tp.Width, mats.Tire);
                    Cylinder(wheel, "Rim", new Vector3(left ? -0.005f : 0.005f, 0f, 0f), tp.RimRadius * 2f, tp.Width * 1.04f, mats.Rim);
                    // Spokes make spin visible.
                    var s1 = Block(wheel, "Spoke_A", new Vector3(left ? -tp.Width * 0.53f : tp.Width * 0.53f, 0f, 0f), new Vector3(0.02f, tp.RimRadius * 1.9f, 0.06f), mats.Marker, false);
                    var s2 = Block(wheel, "Spoke_B", s1.transform.localPosition, new Vector3(0.02f, 0.06f, tp.RimRadius * 1.9f), mats.Marker, false);
                    visuals.Add(wheel);
                }
            }

            var controller = root.AddComponent<VehicleController>();
            controller.EditorAssign(cfg, db, visuals.ToArray(), seat, ~(1 << VehicleLayer) & ~(1 << 2));
            root.AddComponent<VehicleInputSource>();
            var overlay = root.AddComponent<VehicleDebugOverlay>();
            overlay.Vehicle = controller;

            SetLayerRecursive(root, VehicleLayer);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ world

        private static void SetupLight()
        {
            var light = Object.FindFirstObjectByType<Light>();
            if (light != null && light.type == LightType.Directional)
                light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        }

        private static void SetupCamera(VehicleController car, VehicleDebugOverlay overlay)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 3000f;
            cam.fieldOfView = 72f;
            var fp = cam.gameObject.AddComponent<FirstPersonCamera>();
            fp.Target = car;
            var orbit = cam.gameObject.AddComponent<DevOrbitCamera>();
            orbit.Target = car;
            orbit.FirstPerson = fp;
            if (car.Seat != null) cam.transform.SetPositionAndRotation(car.Seat.position, car.Seat.rotation);
            overlay.ViewCamera = cam;
        }

        private static void BuildTerrain(Surfaces surfaces)
        {
            const int res = 513;
            const float size = 600f, height = 60f, baseY = -10f;
            const float padLevel = -0.05f; // just under the concrete slab top (y = 0)

            var data = new TerrainData { heightmapResolution = res, size = new Vector3(size, height, size) };
            var h = new float[res, res];
            for (int zi = 0; zi < res; zi++)
            for (int xi = 0; xi < res; xi++)
            {
                float wx = xi / (float)(res - 1) * size - size * 0.5f;
                float wz = zi / (float)(res - 1) * size - size * 0.5f;
                float y = padLevel;

                // Flat pad |x| < 90, |z| < 110, hills blend in over 50 m outside.
                float dx = Mathf.Max(0f, Mathf.Abs(wx) - 90f);
                float dz = Mathf.Max(0f, Mathf.Abs(wz) - 110f);
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Sqrt(dx * dx + dz * dz) / 50f);
                float hills = Mathf.PerlinNoise(wx * 0.008f + 11.3f, wz * 0.008f + 4.7f) * 22f
                            + Mathf.PerlinNoise(wx * 0.03f + 2.1f, wz * 0.03f + 9.9f) * 4f;
                y += hills * blend;

                // Articulation moguls (cross-axle test) north of the slab, on dirt.
                if (wx > -25f && wx < 25f && wz > 72f && wz < 102f)
                {
                    float edge = Mathf.Min(Mathf.Min(wx + 25f, 25f - wx), Mathf.Min(wz - 72f, 102f - wz));
                    float fade = Mathf.Clamp01(edge / 4f);
                    y += 0.5f * Mathf.Sin(wx * Mathf.PI * 2f / 7f) * Mathf.Sin(wz * Mathf.PI * 2f / 7f) * fade + 0.5f * fade;
                }

                // Two parallel ruts (30 cm deep, 40 cm wide, 1.56 m track) east of the slab.
                if (wx > 68f && wx < 74f && wz > -60f && wz < 60f)
                {
                    float c = 71f;
                    float d1 = Mathf.Abs(wx - (c - 0.78f)), d2 = Mathf.Abs(wx - (c + 0.78f));
                    float rut = Mathf.Max(0f, 1f - Mathf.Min(d1, d2) / 0.3f);
                    float fade = Mathf.Clamp01(Mathf.Min(wz + 60f, 60f - wz) / 6f);
                    y -= 0.3f * Mathf.SmoothStep(0f, 1f, rut) * fade;
                }

                h[zi, xi] = Mathf.Clamp01((y - baseY) / height);
            }
            data.SetHeights(0, 0, h);

            TerrainLayer dirt = TerrainLayerAsset("TL_Dirt", new Color(0.45f, 0.35f, 0.24f), 12);
            TerrainLayer grass = TerrainLayerAsset("TL_Grass", new Color(0.32f, 0.42f, 0.2f), 34);
            data.terrainLayers = new[] { dirt, grass };
            data.alphamapResolution = 256;
            int ar = data.alphamapResolution;
            var alpha = new float[ar, ar, 2];
            for (int zi = 0; zi < ar; zi++)
            for (int xi = 0; xi < ar; xi++)
            {
                float hn = data.GetInterpolatedHeight(xi / (float)(ar - 1), zi / (float)(ar - 1)) + baseY;
                float g = Mathf.Clamp01((hn - 0.5f) / 3f);
                alpha[zi, xi, 0] = 1f - g;
                alpha[zi, xi, 1] = g;
            }
            data.SetAlphamaps(0, 0, alpha);

            string dataPath = GenDir + "/Terrain/M1_TerrainData.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(data, dataPath);

            GameObject terrain = Terrain.CreateTerrainGameObject(data);
            terrain.name = "Terrain";
            terrain.transform.position = new Vector3(-size * 0.5f, baseY, -size * 0.5f);
            terrain.GetComponent<TerrainCollider>().sharedMaterial = surfaces.Dirt;
        }

        private static TerrainLayer TerrainLayerAsset(string name, Color baseColor, int seed)
        {
            string layerPath = $"{GenDir}/Terrain/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer != null) return layer;

            string texPath = $"{GenDir}/Textures/{name}.png";
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGB24, true);
            var rng = new System.Random(seed);
            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Tileable-ish noise: sum of periodic octaves.
                float u = x / (float)n, v = y / (float)n;
                float noise = 0f, amp = 0.5f;
                for (int o = 0; o < 4; o++)
                {
                    float f = 4 << o;
                    noise += amp * Mathf.PerlinNoise(ox + Mathf.Sin(u * Mathf.PI * 2f) * f * 0.3f + u * 0f + o * 7.1f,
                                                    oy + Mathf.Sin(v * Mathf.PI * 2f) * f * 0.3f + Mathf.Cos(u * Mathf.PI * 2f) * f * 0.3f);
                    amp *= 0.5f;
                }
                float k = 0.75f + noise * 0.5f + ((float)rng.NextDouble() - 0.5f) * 0.08f;
                px[y * n + x] = baseColor * k;
            }
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);

            layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath),
                tileSize = new Vector2(6f, 6f),
                smoothness = 0.1f,
            };
            AssetDatabase.CreateAsset(layer, layerPath);
            return layer;
        }

        private static void BuildTestPad(Surfaces s, Mats m)
        {
            Transform pad = new GameObject("TestPad").transform;

            // Concrete slab 120 × 120 m, top at y = 0.
            Collidable(Block(pad, "Slab", new Vector3(0f, -0.15f, 0f), new Vector3(120f, 0.3f, 120f), m.Concrete, true), s.Concrete);

            // Spawn lane markers (every 10 m).
            for (int i = -5; i <= 5; i++)
                Block(pad, "Marker_" + (i * 10), new Vector3(0f, 0.005f, i * 10f), new Vector3(4f, 0.01f, 0.15f), m.Marker, false);

            // ---- Lane A (x = -36): curb steps 10/20/30/40 cm ----
            Transform curbs = Group(pad, "Lane_A_Curbs");
            float[] heights = { 0.10f, 0.20f, 0.30f, 0.40f };
            for (int i = 0; i < heights.Length; i++)
            {
                float hgt = heights[i];
                Collidable(Block(curbs, $"Curb_{hgt * 100f:0}cm", new Vector3(-36f, hgt * 0.5f, -35f + i * 15f), new Vector3(6f, hgt, 0.35f), m.Curb, true), s.Concrete);
            }
            // Long parallel curb to drive along with one side up.
            Collidable(Block(curbs, "Curb_Parallel_15cm", new Vector3(-50f, 0.075f, -10f), new Vector3(0.35f, 0.15f, 60f), m.Curb, true), s.Concrete);

            // ---- Lane B (x = -18): speed bumps, washboard, logs ----
            Transform bumps = Group(pad, "Lane_B_Bumps");
            for (int i = 0; i < 3; i++)
                Collidable(LyingCylinder(bumps, $"SpeedBump_{i}", new Vector3(-18f, 0.1f - 0.4f, -38f + i * 7f), 0.4f, 6f, m.Curb), s.Concrete);
            for (int i = 0; i < 24; i++)
                Collidable(LyingCylinder(bumps, $"Washboard_{i}", new Vector3(-18f, 0f, -14f + i * 0.5f), 0.04f, 6f, m.Concrete), s.Concrete);
            Collidable(LyingCylinder(bumps, "Log_Static", new Vector3(-18f, 0.15f, 8f), 0.15f, 6f, m.Wood), s.Wood);
            GameObject dynLog = LyingCylinder(bumps, "Log_Dynamic_80kg", new Vector3(-18f, 0.2f, 20f), 0.18f, 3.5f, m.Wood);
            Collidable(dynLog, s.Wood);
            var logBody = dynLog.AddComponent<Rigidbody>();
            logBody.mass = 80f;

            // ---- Lane C (x = 0): open straight from the spawn (acceleration/braking) ----

            // ---- Lane D (x = 18): 15° ramp up/plateau/down, 25° kicker ----
            Transform ramps = Group(pad, "Lane_D_Ramps");
            float rampH = Mathf.Tan(15f * Mathf.Deg2Rad) * 8f;
            WedgeObj(ramps, "Ramp15_Up", new Vector3(18f, 0f, -38f), 0f, 4f, 8f, rampH, m.Ramp, s.Concrete);
            Collidable(Block(ramps, "Ramp15_Plateau", new Vector3(18f, rampH * 0.5f, -27f), new Vector3(4f, rampH, 6f), m.Ramp, true), s.Concrete);
            WedgeObj(ramps, "Ramp15_Down", new Vector3(18f, 0f, -24f), 180f, 4f, 8f, rampH, m.Ramp, s.Concrete);
            float kickH = 0.9f;
            WedgeObj(ramps, "Kicker25", new Vector3(18f, 0f, 2f), 0f, 4f, kickH / Mathf.Tan(25f * Mathf.Deg2Rad), kickH, m.Ramp, s.Concrete);

            // ---- Lane E (x = 36): rock garden ----
            Transform rocks = Group(pad, "Lane_E_Rocks");
            var meshes = new Mesh[6];
            for (int i = 0; i < meshes.Length; i++)
            {
                string mp = $"{GenDir}/Meshes/Rock_{i}.asset";
                meshes[i] = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if (meshes[i] == null)
                {
                    meshes[i] = MeshFactory.Rock(100 + i);
                    AssetDatabase.CreateAsset(meshes[i], mp);
                }
            }
            var rng = new System.Random(1337);
            for (int i = 0; i < 45; i++)
            {
                float sz = Mathf.Lerp(0.15f, 0.8f, Mathf.Pow((float)rng.NextDouble(), 1.6f));
                var pos = new Vector3(36f + ((float)rng.NextDouble() - 0.5f) * 5f, sz * 0.15f, -38f + (float)rng.NextDouble() * 38f);
                RockObj(rocks, $"Rock_{i}", meshes[rng.Next(meshes.Length)], pos, sz, (float)rng.NextDouble() * 360f, m.Rock, s.Rock);
            }
            RockObj(rocks, "Boulder", meshes[0], new Vector3(36f, 0.35f, 10f), 1.6f, 40f, m.Rock, s.Rock);

            // ---- North edge: climb slopes 15 / 25 / 35° (up, plateau, down) ----
            Transform slopes = Group(pad, "Slopes");
            float[] angles = { 15f, 25f, 35f };
            for (int i = 0; i < angles.Length; i++)
            {
                float x = -30f + i * 30f;
                float hh = Mathf.Tan(angles[i] * Mathf.Deg2Rad) * 10f;
                WedgeObj(slopes, $"Slope{angles[i]:0}_Up", new Vector3(x, 0f, 42f), 0f, 6f, 10f, hh, m.Concrete, s.Concrete);
                Collidable(Block(slopes, $"Slope{angles[i]:0}_Top", new Vector3(x, hh * 0.5f, 54f), new Vector3(6f, hh, 4f), m.Concrete, true), s.Concrete);
                WedgeObj(slopes, $"Slope{angles[i]:0}_Down", new Vector3(x, 0f, 56f), 180f, 6f, 10f, hh, m.Concrete, s.Concrete);
            }
        }

        // ------------------------------------------------------------------ primitives

        private static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static GameObject Block(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static void Cylinder(Transform parent, string name, Vector3 localPos, float diameter, float width, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            go.transform.localScale = new Vector3(diameter, width * 0.5f, diameter);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        /// <summary>Cylinder lying across X with an exact convex mesh collider (no capsule end caps).</summary>
        private static GameObject LyingCylinder(Transform parent, string name, Vector3 pos, float radius, float length, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
            return go;
        }

        private static void WedgeObj(Transform parent, string name, Vector3 pos, float yaw, float width, float length, float height, Material mat, PhysicsMaterial pm)
        {
            string mp = $"{GenDir}/Meshes/Wedge_{width:0.##}_{length:0.##}_{height:0.##}.asset".Replace(',', '.');
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (mesh == null)
            {
                mesh = MeshFactory.Wedge(width, length, height);
                AssetDatabase.CreateAsset(mesh, mp);
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // Yaw 180 flips a wedge so it descends along +Z; shift so the wedge occupies [pos.z, pos.z + length].
            go.transform.localPosition = yaw == 0f ? pos : pos + new Vector3(0f, 0f, length);
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;
            mc.sharedMaterial = pm;
        }

        private static void RockObj(Transform parent, string name, Mesh mesh, Vector3 pos, float size, float yaw, Material mat, PhysicsMaterial pm)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;
            mc.sharedMaterial = pm;
        }

        private static GameObject Collidable(GameObject go, PhysicsMaterial pm)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) col.sharedMaterial = pm;
            return go;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes) if (s.path == path) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
#endif
