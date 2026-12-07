using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using Breaker.Vehicle.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Builds the hauler prototype: imports the truck model, assembles the Hauler prefab (sim, rig, electrics, cab,
    /// mud), lays out a small proving ground with a mud pit, and drops a camera-only player beside the door.
    /// Menu: Breaker ▸ Hauler ▸ Build Test Scene. Config assets are kept if they already exist.
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private const string Root = "Assets/_Project";
        public static string ModelPath => T.ModelPath;
        private const string ConfigDir = Root + "/Configs/Hauler";
        private const string SurfaceDir = Root + "/Configs/Surfaces";
        private const string GenDir = Root + "/Generated/Hauler";
        private const string AudioDir = Root + "/Audio/Vehicles/Hauler";
        private const string SmokeTexturePath = Root + "/Art/Effects/smoke_wisp.png";
        private static string PrefabPath => T.PrefabPath;
        public const string ScenePath = Root + "/Scenes/Hauler_Test.unity";
        private const int VehicleLayer = 8;

        // Model facts (tools/blender/kamaz_43114): axle spacing and the laden hub height the model is built at.
        private const float HubHeight = 0.590f;

        /// <summary>What differs between the trucks the builder can make.</summary>
        private sealed class Truck
        {
            public int Id;
            public string Name, ModelPath, TextureDir, PrefabPath, ConfigName;
            public float Wheelbase12;                       // distance between the first two axle bones (m), to check the import scale
            public string Axle1, Axle2, AxleLast, WheelL, WheelR;   // bones the model is aligned from
            public string[] WheelNames;
            public Vector3 DriverEye, PassengerEye;        // vehicle space (x right, y up, z forward)
            public (string name, Vector3 centre, Vector3 size)[] Colliders;
            public Vector3 ExhaustOutlet, ExhaustDirection, EnginePosition;
            public float ColumnTiltDeg, SpeedoMaxKmh, TachoMaxRpm = 3000f;
            public float HubHeight = 0.590f;                 // laden hub height the model is built at
            public float WheelScale = 1f;                    // tyres fitted, against the tyres the model is drawn with
            public Vector2 UpshiftRpm = new Vector2(1500f, 2200f), DownshiftRpm = new Vector2(850f, 1050f);
            public Vector3 NeedleAxis;
            public VehicleParts.Spec[] Parts = new VehicleParts.Spec[0];     // what opens (bone, name, hinge axis in vehicle space, angle, seat)
            public VehicleInteractions.Placement[] Points = new VehicleInteractions.Placement[0];     // interior points that are not where the hauler has them
        }

        private static readonly Truck Forilla = new Truck
        {
            Id = 0, Name = "FORILLA", ModelPath = Root + "/Art/Vehicles/Kamaz43114/kamaz_43114_game.fbx", TextureDir = Root + "/Art/Vehicles/Kamaz43114/Textures",
            PrefabPath = Root + "/Prefabs/Vehicles/Hauler.prefab", ConfigName = "Vehicle_Hauler", Wheelbase12 = 3.340f,
            Axle1 = "axle_1", Axle2 = "axle_2", AxleLast = "axle_3", WheelL = "wheel_FL", WheelR = "wheel_FR",
            WheelNames = new[] { "FL", "FR", "ML", "MR", "RL", "RR" },
            DriverEye = new Vector3(-0.66f, 2.40f, 0.17f), PassengerEye = new Vector3(0.66f, 2.40f, 0.17f),
            Colliders = new[]
            {
                ("Col_Frame", new Vector3(0f, 1.04f, -2.30f), new Vector3(0.95f, 0.34f, 7.7f)), ("Col_Cab", new Vector3(0f, 2.06f, 0.30f), new Vector3(2.28f, 1.72f, 1.86f)),
                ("Col_Bed", new Vector3(0f, 1.66f, -3.79f), new Vector3(2.42f, 0.46f, 4.84f)), ("Col_Bumper", new Vector3(0f, 1.0f, 1.57f), new Vector3(2.26f, 0.24f, 0.10f)),
            },
            ExhaustOutlet = new Vector3(1.02f, 0.70f, 0.76f), ExhaustDirection = new Vector3(0.9f, -0.35f, -0.2f), EnginePosition = new Vector3(0f, 1.25f, 0.1f),
            ColumnTiltDeg = 24f, SpeedoMaxKmh = 120f, NeedleAxis = Vector3.forward,
            Parts = new[]
            {
                new VehicleParts.Spec { Bone = "door_L", LabelKey = "ext.driver_door", Axis = Vector3.up, OpenAngle = 72f, Seat = 0 },
                new VehicleParts.Spec { Bone = "door_R", LabelKey = "ext.passenger_door", Axis = Vector3.up, OpenAngle = -72f, Seat = 1 },
                new VehicleParts.Spec { Bone = "tailgate", LabelKey = "ext.tailgate", Axis = Vector3.right, OpenAngle = -95f, Seat = -1 },
                new VehicleParts.Spec { Bone = "roof_hatch", LabelKey = "ext.roof_hatch", Axis = Vector3.right, OpenAngle = -60f, Seat = -1 },
                new VehicleParts.Spec { Bone = "glovebox_lid", LabelKey = "ext.glovebox", Axis = Vector3.right, OpenAngle = -80f, Seat = -1 },
                new VehicleParts.Spec { Bone = "engine_lid", LabelKey = "ext.engine_cover", Axis = Vector3.right, OpenAngle = -75f, Seat = -1 },
            },
        };

        // tools/blender/tatra_813: eight wheels on swinging half-axles, the first two axles steer.
        private static readonly Truck Grog = new Truck
        {
            Id = 1, Name = "GROG", ModelPath = Root + "/Art/Vehicles/Grog/grog_game.fbx", TextureDir = Root + "/Art/Vehicles/Grog/Textures",
            PrefabPath = Root + "/Prefabs/Vehicles/Grog.prefab", ConfigName = "Vehicle_Grog", Wheelbase12 = 1.650f,
            Axle1 = "halfaxle_1L", Axle2 = "halfaxle_2L", AxleLast = "halfaxle_4L", WheelL = "wheel_1L", WheelR = "wheel_1R",
            WheelNames = new[] { "1L", "1R", "2L", "2R", "3L", "3R", "4L", "4R" },
            DriverEye = new Vector3(-0.76f, 2.30f, 0.22f), PassengerEye = new Vector3(0.76f, 2.30f, 0.22f),
            Colliders = new[]
            {
                ("Col_Frame", new Vector3(0f, 0.98f, -2.45f), new Vector3(0.95f, 0.50f, 7.9f)), ("Col_Cab", new Vector3(0f, 1.87f, 0.15f), new Vector3(2.16f, 1.42f, 2.86f)),
                ("Col_Bed", new Vector3(0f, 1.95f, -4.15f), new Vector3(2.40f, 1.26f, 5.0f)), ("Col_Bumper", new Vector3(0f, 1.10f, 1.52f), new Vector3(2.5f, 0.32f, 0.16f)),
            },
            ExhaustOutlet = new Vector3(0.40f, 0.72f, -2.08f), ExhaustDirection = new Vector3(0.5f, -0.8f, -0.3f), EnginePosition = new Vector3(0f, 1.5f, 0.5f),
            ColumnTiltDeg = 34f, SpeedoMaxKmh = 90f, NeedleAxis = new Vector3(0f, -0.406f, 0.914f),
            // Front doors hinged on their front edge, like the hauler's: seen from above the left one turns clockwise
            // (positive about up) to swing its rear edge out to the left, the right one the other way.
            Parts = new[]
            {
                new VehicleParts.Spec { Bone = "door_L", LabelKey = "ext.driver_door", Axis = Vector3.up, OpenAngle = 70f, Seat = 0 },
                new VehicleParts.Spec { Bone = "door_R", LabelKey = "ext.passenger_door", Axis = Vector3.up, OpenAngle = -70f, Seat = 1 },
                new VehicleParts.Spec { Bone = "tailgate", LabelKey = "ext.tailgate", Axis = Vector3.right, OpenAngle = -95f, Seat = -1 },
                new VehicleParts.Spec { Bone = "engine_lid", LabelKey = "ext.engine_cover", Axis = Vector3.right, OpenAngle = -75f, Seat = -1 },
            },
            // Where this cab has its controls (build_tatra_813.py; x right, y up, z forward from the bone). The console is
            // ahead of and below the big flat wheel, the switches in a row along its bottom edge; the levers stand on the
            // engine cover at the driver's right.
            Points = new[]
            {
                new VehicleInteractions.Placement { Point = "int.ignition", Bone = "steering_wheel", Offset = new Vector3(0.06f, -0.268f, 0.242f) },    // switch_ignition
                new VehicleInteractions.Placement { Point = "int.lights", Bone = "steering_wheel", Offset = new Vector3(0.20f, -0.257f, 0.230f) },      // switch_lights (pull knob)
                new VehicleInteractions.Placement { Point = "int.hazard", Bone = "steering_wheel", Offset = new Vector3(-0.19f, -0.257f, 0.230f) },     // switch_hazard
                new VehicleInteractions.Placement { Point = "int.ctis", Bone = "steering_wheel", Offset = new Vector3(0.305f, -0.145f, 0.296f) },       // ctis_valve
                new VehicleInteractions.Placement { Point = "int.dome", Bone = "steering_wheel", Offset = new Vector3(0.14f, 0.478f, 0.02f) },          // lens_dome, on the roof over the driver
                new VehicleInteractions.Placement { Point = "int.turn", Bone = "stalk_turn", Offset = new Vector3(-0.18f, 0.01f, -0.05f) },             // the stalk's knob
                new VehicleInteractions.Placement { Point = "int.wipers", Bone = "stalk_wiper", Offset = new Vector3(0.18f, 0.01f, -0.05f) },
                new VehicleInteractions.Placement { Point = "int.park", Bone = "handbrake", Offset = new Vector3(0f, 0.056f, -0.052f) },                // the valve lever's red knob
                new VehicleInteractions.Placement { Point = "int.gear", Bone = "gear_lever", Offset = new Vector3(0.03f, 0.36f, -0.18f) },              // the ivory ball
                new VehicleInteractions.Placement { Point = "int.mode", Bone = "gear_lever", Offset = new Vector3(0.015f, 0.17f, -0.085f) },            // half-way up the stick
                new VehicleInteractions.Placement { Point = "int.transfer", Bone = "transfer_lever", Offset = new Vector3(0.01f, 0.22f, -0.10f) },      // its knob
            },
        };

        // tools/blender/banz_scout: a compact four-door 4x4 wagon on two rigid axles.
        private static readonly Truck Banz = new Truck
        {
            Id = 2, Name = "BANZ", ModelPath = Root + "/Art/Vehicles/Banz/banz_game.fbx", TextureDir = Root + "/Art/Vehicles/Banz/Textures",
            PrefabPath = Root + "/Prefabs/Vehicles/Banz.prefab", ConfigName = "Vehicle_Banz", Wheelbase12 = 2.625f,
            Axle1 = "axle_1", Axle2 = "axle_2", AxleLast = "axle_2", WheelL = "wheel_FL", WheelR = "wheel_FR",
            WheelNames = new[] { "FL", "FR", "RL", "RR" },
            DriverEye = new Vector3(-0.37f, 1.48f, -1.43f), PassengerEye = new Vector3(0.37f, 1.48f, -1.43f),
            Colliders = new[]
            {
                ("Col_Frame", new Vector3(0f, 0.50f, -1.50f), new Vector3(0.90f, 0.20f, 4.30f)), ("Col_Body", new Vector3(0f, 0.86f, -1.47f), new Vector3(1.62f, 0.66f, 4.28f)),
                ("Col_Cabin", new Vector3(0f, 1.44f, -2.02f), new Vector3(1.50f, 0.52f, 3.18f)), ("Col_Bumper", new Vector3(0f, 0.63f, 0.69f), new Vector3(1.60f, 0.30f, 0.10f)),
                ("Col_RearBumper", new Vector3(0f, 0.57f, -3.70f), new Vector3(1.64f, 0.22f, 0.08f)),
            },
            ExhaustOutlet = new Vector3(0.55f, 0.40f, -3.70f), ExhaustDirection = new Vector3(0.3f, -0.1f, -0.95f), EnginePosition = new Vector3(0f, 0.78f, 0f),
            ColumnTiltDeg = 64f, SpeedoMaxKmh = 180f, TachoMaxRpm = 6000f, NeedleAxis = new Vector3(0f, -0.367f, 0.930f), HubHeight = 0.360f, WheelScale = BanzTyreRadius / BanzModelTyreRadius,
            UpshiftRpm = new Vector2(1900f, 3500f), DownshiftRpm = new Vector2(1100f, 1500f),
            Parts = new[]
            {
                new VehicleParts.Spec { Bone = "door_L", LabelKey = "ext.driver_door", Axis = Vector3.up, OpenAngle = 68f, Seat = 0 },
                new VehicleParts.Spec { Bone = "door_R", LabelKey = "ext.passenger_door", Axis = Vector3.up, OpenAngle = -68f, Seat = 1 },
                new VehicleParts.Spec { Bone = "hood", LabelKey = "ext.hood", Axis = Vector3.right, OpenAngle = -55f, Seat = -1 },
                new VehicleParts.Spec { Bone = "rear_door_L", LabelKey = "ext.rear_door_l", Axis = Vector3.up, OpenAngle = 70f, Seat = -1 },
                new VehicleParts.Spec { Bone = "rear_door_R", LabelKey = "ext.rear_door_r", Axis = Vector3.up, OpenAngle = -70f, Seat = -1 },
                new VehicleParts.Spec { Bone = "tailgate", LabelKey = "ext.tailgate", Axis = Vector3.right, OpenAngle = -95f, Seat = -1 },
            },
        };

        private static Truck T = Forilla;       // the truck being built

        [MenuItem("Breaker/Hauler/Build Test Scene", priority = 1)]
        public static void Build()
        {
            if (!File.Exists(ModelPath))
            {
                EditorUtility.DisplayDialog("breaker² — hauler",
                    "The truck model is missing.\n\nCopy kamaz_43114_game.fbx (from the model zip, or tools/blender/kamaz_43114/out after running export_unity.py) to:\n\n" + ModelPath +
                    "\n\nthen run this menu item again.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene();
        }

        /// <summary>Builds everything without asking anything (used by the menu item and by CI). Returns false on failure.</summary>
        public static bool BuildScene() => BuildScene(ScenePath, false);

        /// <summary>Builds the trucks and a scene round them: the proving ground, or (<paramref name="jungle"/>) the jungle demo map.</summary>
        public static bool BuildScene(string scenePath, bool jungle)
        {
            T = Forilla;
            if (!File.Exists(ModelPath))
            {
                Debug.LogError("[breaker²] Truck model missing: " + ModelPath);
                return false;
            }
            try
            {
                EditorUtility.DisplayProgressBar("breaker²", "Folders", 0.05f);
                foreach (string d in new[] { ConfigDir, SurfaceDir, GenDir + "/Materials", GenDir + "/Materials/Grog", GenDir + "/Materials/Banz", Root + "/Prefabs/Vehicles", Root + "/Scenes" }) EnsureFolder(d);

                Surfaces surf = CreateSurfaces();
                var prefabs = new List<(Truck truck, GameObject prefab)>();
                foreach (Truck truck in new[] { Forilla, Grog, Banz })
                {
                    T = truck;
                    if (!File.Exists(T.ModelPath)) { Debug.LogWarning($"[breaker²] {T.Name}: model missing ({T.ModelPath}); built without it."); continue; }
                    EditorUtility.DisplayProgressBar("breaker²", T.Name + ": import, config, prefab", 0.2f + 0.2f * prefabs.Count);
                    ConfigureModelImport();
                    VehicleConfig cfg = T == Grog ? CreateGrogConfig() : T == Banz ? CreateBanzConfig() : CreateConfigs();
                    GameObject prefab = BuildPrefab(cfg, surf.Database);
                    if (prefab != null) prefabs.Add((truck, prefab));
                }
                T = Forilla;
                if (prefabs.Count == 0) return false;

                EditorUtility.DisplayProgressBar("breaker²", "Scene", 0.65f);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                Light sun = Object.FindFirstObjectByType<Light>();
                foreach (var oldVolume in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None)) Object.DestroyImmediate(oldVolume.gameObject);
                HaulerLighting.Build(sun != null && sun.type == LightType.Directional ? sun : null, jungle ? MapDir + "/" + MapName : GenDir);      // each scene its own sky profile: the builder replaces the file
                if (jungle) BuildJungle(surf); else BuildGround(surf);

                var trucks = new List<Breaker.Net.NetVehicle>();
                for (int k = 0; k < prefabs.Count; k++)                         // parked side by side, six metres apart
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[k].prefab);
                    go.transform.SetPositionAndRotation(jungle ? JungleSpawn(k) : new Vector3(-6f * k, 0.05f, 0f), Quaternion.identity);
                    trucks.Add(go.GetComponent<Breaker.Net.NetVehicle>());
                }
                SetupPlayer(trucks);
                if (jungle) { GameObject pl = GameObject.Find("Player"); if (pl != null) pl.transform.position = JungleSpawn(-1); }
                if (jungle && WorldMode) WorldPlacePlayer();

                EditorUtility.DisplayProgressBar("breaker²", "Saving", 0.95f);
                EditorSceneManager.SaveScene(scene, scenePath);
                if (jungle) AppendSceneToBuild(scenePath); else AddSceneToBuild(scenePath);
                AssetDatabase.SaveAssets();
                Debug.Log($"[breaker²] Built {scenePath} with {prefabs.Count} truck(s). Press Play, walk to a door and press F. Two players: docs/MULTIPLAYER.md.");
                return true;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>Rebuilds one vehicle's prefab (import settings, configs, prefab) from its model, by name (HAULER/FORILLA, GROG, BANZ);
        /// the scenes that place it pick the change up. Returns an error, or null.</summary>
        public static string RebuildVehicle(string name)
        {
            Truck pick = null;
            foreach (Truck truck in new[] { Forilla, Grog, Banz })
                if (string.Equals(truck.Name, name, System.StringComparison.OrdinalIgnoreCase)) pick = truck;
            if (pick == null) return "no vehicle called " + name;
            if (!File.Exists(pick.ModelPath)) return "model missing: " + pick.ModelPath;
            try
            {
                Surfaces surf = CreateSurfaces();
                T = pick;
                ConfigureModelImport();
                VehicleConfig cfg = T == Grog ? CreateGrogConfig() : T == Banz ? CreateBanzConfig() : CreateConfigs();
                GameObject prefab = BuildPrefab(cfg, surf.Database);
                AssetDatabase.SaveAssets();
                return prefab != null ? null : "the prefab could not be built (see the Console)";
            }
            finally { T = Forilla; }
        }

        [MenuItem("Breaker/Hauler/Reset Hauler Configs To Code Defaults", priority = 20)]
        public static void ResetConfigs()
        {
            foreach (string f in new[] { "Tire_Hauler", "Suspension_HaulerFront", "Suspension_HaulerBogie", "Engine_Hauler", "Transmission_Hauler", "Vehicle_Hauler" })
                AssetDatabase.DeleteAsset($"{ConfigDir}/{f}.asset");
            CreateConfigs();
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ assets

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Like <see cref="LoadOrCreate{T}"/>, but the values in code always win: for a vehicle whose set-up is still being worked out here.</summary>
        private static T LoadAndSet<T>(string path, System.Action<T> init) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null) return LoadOrCreate(path, init);
            init(existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>
        /// A high-lift jack strapped along the roof, left side: the steel bar with its holes, the foot, the lifting
        /// mechanism and its handle, on two brackets. Made of primitives; it is for looking at.
        /// </summary>
        private static void AddRoofJack(Transform root, Transform carrier)
        {
            Material steel = Mat("M_JackSteel", new Color(0.20f, 0.20f, 0.21f), 0.45f);
            Material red = Mat("M_JackRed", new Color(0.55f, 0.05f, 0.04f), 0.4f);
            Material black = Mat("M_JackBlack", new Color(0.03f, 0.03f, 0.032f), 0.3f);
            var jack = new GameObject("RoofJack").transform;
            jack.SetParent(root, false);
            jack.localPosition = new Vector3(-0.52f, 2.115f, -2.35f);      // on the raised roof, behind the cab, bar lying fore and aft
            void Part(string name, PrimitiveType type, Vector3 at, Vector3 euler, Vector3 scale, Material mat)
            {
                GameObject go = GameObject.CreatePrimitive(type);
                go.name = name;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(jack, false);
                go.transform.localPosition = at;
                go.transform.localEulerAngles = euler;
                go.transform.localScale = scale;
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            Part("Bracket_Front", PrimitiveType.Cube, new Vector3(0f, 0.00f, 0.45f), Vector3.zero, new Vector3(0.16f, 0.05f, 0.05f), black);
            Part("Bracket_Rear", PrimitiveType.Cube, new Vector3(0f, 0.00f, -0.45f), Vector3.zero, new Vector3(0.16f, 0.05f, 0.05f), black);
            Part("Bar", PrimitiveType.Cube, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(0.028f, 0.055f, 1.22f), steel);
            Part("Foot", PrimitiveType.Cube, new Vector3(0f, 0.05f, -0.625f), Vector3.zero, new Vector3(0.11f, 0.17f, 0.03f), red);
            Part("TopClamp", PrimitiveType.Cube, new Vector3(0f, 0.05f, 0.60f), Vector3.zero, new Vector3(0.06f, 0.09f, 0.05f), red);
            Part("Mechanism", PrimitiveType.Cube, new Vector3(0f, 0.055f, -0.33f), Vector3.zero, new Vector3(0.07f, 0.11f, 0.17f), red);
            Part("Nose", PrimitiveType.Cube, new Vector3(0.055f, 0.03f, -0.36f), Vector3.zero, new Vector3(0.09f, 0.035f, 0.07f), red);
            Part("Handle", PrimitiveType.Cylinder, new Vector3(0.045f, 0.075f, 0.06f), new Vector3(90f, 0f, 0f), new Vector3(0.03f, 0.42f, 0.03f), steel);
            Part("HandleGrip", PrimitiveType.Cylinder, new Vector3(0.045f, 0.075f, 0.42f), new Vector3(90f, 0f, 0f), new Vector3(0.036f, 0.07f, 0.036f), black);
            jack.SetParent(carrier, true);                                  // rides with the body it is strapped to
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

        private static void ConfigureModelImport()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) return;
            bool dirty = false;
            if (importer.importCameras) { importer.importCameras = false; dirty = true; }
            if (importer.importLights) { importer.importLights = false; dirty = true; }
            if (importer.importAnimation) { importer.importAnimation = false; dirty = true; }
            // Generic, not None: with no rig type Unity throws the skin weights away and imports the tyres, springs and
            // mud flaps as rigid meshes, so their bones move and the mesh does not.
            if (importer.animationType != ModelImporterAnimationType.Generic) { importer.animationType = ModelImporterAnimationType.Generic; dirty = true; }
            if (importer.avatarSetup != ModelImporterAvatarSetup.NoAvatar) { importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar; dirty = true; }
            if (importer.skinWeights != ModelImporterSkinWeights.Standard) { importer.skinWeights = ModelImporterSkinWeights.Standard; dirty = true; }
            if (!importer.isReadable) { importer.isReadable = true; dirty = true; }      // VehicleMudDeposits samples the triangles for landing points
            if (importer.importBlendShapes) { importer.importBlendShapes = false; dirty = true; }
            if (importer.meshCompression != ModelImporterMeshCompression.Off) { importer.meshCompression = ModelImporterMeshCompression.Off; dirty = true; }
            if (!importer.optimizeBones) { /* keep every bone: the rig finds them by name */ }
            if (importer.optimizeGameObjects) { importer.optimizeGameObjects = false; dirty = true; }
            if (importer.maxBonesPerVertex != 4) { importer.maxBonesPerVertex = 4; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        private struct Surfaces
        {
            public SurfaceDatabase Database;
            public PhysicsMaterial Hard, Mud, Clay, Rock;
            public Material Ground, Concrete, MudFloor, MudTop, Clay2, Rock2, Log, Marker;
        }

        private static PhysicsMaterial PhysMat(string name, float friction)
        {
            string path = $"{SurfaceDir}/{name}.asset";
            var m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (m != null) return m;
            m = new PhysicsMaterial(name) { dynamicFriction = friction, staticFriction = friction, bounciness = 0f };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static SurfaceConfig Surface(string name, float grip, float rolling, float mud, Color color) =>
            LoadOrCreate<SurfaceConfig>($"{SurfaceDir}/{name}.asset", s =>
            {
                s.Params = new SurfaceParams(grip, rolling);
                s.Mud = mud;
                s.DebugColor = color;
            });

        // ------------------------------------------------------------------ mud you can read as mud

        private static float TileNoise(float u, float v, int period, int seed)
        {
            // Value noise that repeats every `period` cells, so the texture tiles.
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float H(int ix, int iy)
            {
                int n = (((ix % period) + period) % period) * 374761393 + (((iy % period) + period) % period) * 668265263 + seed * 144665;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0xFFFF) / 65535f;
            }
            return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx), fy);
        }

        /// <summary>
        /// The three maps every mud material shares, made once: colour (mottled, darker where it is wet), normal
        /// (clods and hollows) and mask (alpha = smoothness: standing water in the hollows shines, the clods do not).
        /// </summary>
        private static void MudTextures(out Texture2D colour, out Texture2D normal, out Texture2D mask)
        {
            string dir = GenDir + "/Textures";
            EnsureFolder(dir);
            string cPath = dir + "/Mud_Colour_v2.png", nPath = dir + "/Mud_Normal_v2.png", mPath = dir + "/Mud_Mask_v2.png";
            if (!File.Exists(cPath) || !File.Exists(nPath) || !File.Exists(mPath))
            {
                const int n = 512;
                var h = new float[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = x / (float)n, v = y / (float)n;
                        float big = TileNoise(u, v, 4, 1), mid = TileNoise(u, v, 11, 2), small = TileNoise(u, v, 29, 3), grit = TileNoise(u, v, 83, 4);
                        // Clods: ridged where the mid noise crosses its middle, sitting on slow swells.
                        float ridge = 1f - Mathf.Abs(mid * 2f - 1f);
                        h[y * n + x] = Mathf.Clamp01(0.42f * big + 0.30f * ridge * ridge + 0.20f * small + 0.08f * grit);
                    }
                var cPx = new Color32[n * n];
                var nPx = new Color32[n * n];
                var mPx = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float c = h[y * n + x];
                        float dx = h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n], dy = h[((y + 1) % n) * n + x] - h[((y + n - 1) % n) * n + x];
                        Vector3 nrm = new Vector3(-dx * 5f, -dy * 5f, 1f).normalized;
                        float wet = 1f - Mathf.SmoothStep(0.20f, 0.36f, c);                    // only the deepest hollows hold water
                        float tone = Mathf.Lerp(0.62f, 1.12f, c) * Mathf.Lerp(1f, 0.78f, wet);  // wet mud is darker
                        byte g = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(tone * 0.78f));
                        cPx[y * n + x] = new Color32(g, g, g, 255);
                        nPx[y * n + x] = new Color32((byte)Mathf.RoundToInt((nrm.x * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((nrm.y * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((nrm.z * 0.5f + 0.5f) * 255f), 255);
                        float smooth = Mathf.Lerp(0.12f, 1f, wet);
                        float ao = Mathf.Lerp(0.55f, 1f, Mathf.SmoothStep(0.2f, 0.7f, c));
                        mPx[y * n + x] = new Color32(0, (byte)Mathf.RoundToInt(ao * 255f), 0, (byte)Mathf.RoundToInt(smooth * 255f));
                    }
                void Save(string path, Color32[] px)
                {
                    var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                    t.SetPixels32(px);
                    File.WriteAllBytes(path, t.EncodeToPNG());
                    Object.DestroyImmediate(t);
                }
                Save(cPath, cPx); Save(nPath, nPx); Save(mPath, mPx);
                AssetDatabase.ImportAsset(cPath); AssetDatabase.ImportAsset(nPath); AssetDatabase.ImportAsset(mPath);
                if (AssetImporter.GetAtPath(nPath) is TextureImporter ni) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
                if (AssetImporter.GetAtPath(mPath) is TextureImporter mi) { mi.sRGBTexture = false; mi.SaveAndReimport(); }
            }
            colour = AssetDatabase.LoadAssetAtPath<Texture2D>(cPath);
            normal = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
            mask = AssetDatabase.LoadAssetAtPath<Texture2D>(mPath);
        }

        /// <summary>
        /// A mud material: the shared maps under a colour. <paramref name="wet"/> scales how much of it shines (1 = a
        /// bog with water standing in it, 0.4 = a damp track, 0 = dried on); <paramref name="relief"/> is how deep the
        /// clods read; <paramref name="tile"/> how many times the maps repeat across one UV unit.
        /// </summary>
        private static Material MudMaterial(string name, Color tint, float wet, float relief, float tile)
        {
            if (NatureAssetsPresent)
            {
                // A photograph of mud beats anything drawn by arithmetic. Its own colour is kept; the tint only leans it.
                float top = Mathf.Max(0.001f, Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b)));
                Material photo = PhotoMud(name, new Color(tint.r / top * 0.78f, tint.g / top * 0.78f, tint.b / top * 0.78f), wet, tile * 0.75f);
                if (photo != null) return photo;
            }
            string path = $"{GenDir}/Materials/{name}.mat";
            Shader shader = Shader.Find("HDRP/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                if (shader == null) return Mat(name, tint, 0.5f * wet);
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            MudTextures(out Texture2D colour, out Texture2D normal, out Texture2D mask);
            // The colour map is a grey mottle of about 0.6: lift the tint so the mud comes out the colour asked for.
            m.SetColor("_BaseColor", new Color(tint.r * 1.6f, tint.g * 1.6f, tint.b * 1.6f, 1f));
            m.SetTexture("_BaseColorMap", colour);
            m.SetTexture("_NormalMap", normal);
            m.SetFloat("_NormalScale", relief);
            m.SetTexture("_MaskMap", mask);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 1f);
            // Mud is matte. Even a bog only glints where water stands; it never mirrors the sky.
            m.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(0.04f, 0.12f, wet));
            m.SetFloat("_SmoothnessRemapMax", Mathf.Lerp(0.10f, 0.62f, wet));
            m.SetFloat("_AORemapMin", 0.5f);
            m.SetFloat("_AORemapMax", 1f);
            foreach (string map in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) m.SetTextureScale(map, new Vector2(tile, tile));
            m.enableInstancing = true;
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
            return m;
        }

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

        private static Surfaces CreateSurfaces()
        {
            var s = new Surfaces
            {
                Hard = PhysMat("PM_HardPack", 0.8f),
                Mud = PhysMat("PM_DeepMud", 0.4f),
                Clay = PhysMat("PM_WetClay", 0.5f),
                Rock = PhysMat("PM_Rock", 0.8f),
                Ground = Mat("M_HardPack", new Color(0.36f, 0.31f, 0.25f), 0.12f),
                Concrete = Mat("M_YardConcrete", new Color(0.52f, 0.52f, 0.5f), 0.2f),
                MudFloor = Mat("M_MudFloor", new Color(0.10f, 0.075f, 0.05f), 0.3f),
                MudTop = MudMaterial("M_MudSurface", new Color(0.135f, 0.108f, 0.080f), 0.45f, 1.0f, 0.6f),
                Clay2 = Mat("M_WetClay", new Color(0.30f, 0.21f, 0.14f), 0.55f),
                Rock2 = Mat("M_Boulder", new Color(0.40f, 0.39f, 0.37f), 0.15f),
                Log = Mat("M_Log", new Color(0.33f, 0.22f, 0.12f), 0.15f),
                Marker = Mat("M_CourseMarker", new Color(0.85f, 0.35f, 0.08f), 0.3f),
            };
            SurfaceConfig hard = Surface("Surface_HardPack", 0.80f, 1.6f, 0f, new Color(0.55f, 0.45f, 0.3f));
            SurfaceConfig mud = Surface("Surface_DeepMud", 0.40f, 7.0f, 1.0f, new Color(0.3f, 0.2f, 0.1f));
            SurfaceConfig clay = Surface("Surface_WetClay", 0.48f, 3.5f, 0.55f, new Color(0.5f, 0.3f, 0.2f));
            SurfaceConfig rock = Surface("Surface_Boulder", 0.85f, 1.1f, 0f, new Color(0.5f, 0.5f, 0.55f));
            s.Database = LoadOrCreate<SurfaceDatabase>(SurfaceDir + "/SurfaceDatabase_Hauler.asset", db => { });
            s.Database.Default = hard;
            s.Database.Entries = new[]
            {
                new SurfaceDatabase.Entry { Material = s.Hard, Surface = hard },
                new SurfaceDatabase.Entry { Material = s.Mud, Surface = mud },
                new SurfaceDatabase.Entry { Material = s.Clay, Surface = clay },
                new SurfaceDatabase.Entry { Material = s.Rock, Surface = rock },
            };
            EditorUtility.SetDirty(s.Database);
            return s;
        }

        private static VehicleConfig CreateConfigs()
        {
            TireConfig tire = LoadOrCreate<TireConfig>(ConfigDir + "/Tire_Hauler.asset", t =>
            {
                t.Params = TireParams.HaulerOffroad;
                t.RadialSamples = 19;
                t.LateralColumns = 3;
                t.SampleArcDegrees = 90f;
                t.SampleSphereRadius = 0.08f;
            });
            SuspensionConfig front = LoadOrCreate<SuspensionConfig>(ConfigDir + "/Suspension_HaulerFront.asset", s => s.Params = HaulerPresets.SuspensionFront);
            SuspensionConfig bogie = LoadOrCreate<SuspensionConfig>(ConfigDir + "/Suspension_HaulerBogie.asset", s => s.Params = HaulerPresets.SuspensionBogie);
            EngineConfig engine = LoadOrCreate<EngineConfig>(ConfigDir + "/Engine_Hauler.asset", e => e.Params = HaulerPresets.Engine);
            TransmissionConfig trans = LoadOrCreate<TransmissionConfig>(ConfigDir + "/Transmission_Hauler.asset", t => t.Params = HaulerPresets.Transmission);

            return LoadOrCreate<VehicleConfig>(ConfigDir + "/Vehicle_Hauler.asset", v =>
            {
                // Origin = on the ground under the front axle, as in the model.
                v.TotalMass = 10700f;                                   // kerb 8.74 t + about 2 t on the bed
                v.CenterOfMass = new Vector3(0f, 1.20f, -2.30f);
                v.InertiaBoxSize = new Vector3(2.4f, 2.0f, 7.6f);
                v.Engine = engine;
                v.Transmission = trans;
                v.Drivetrain = HaulerPresets.Drivetrain;
                v.ClutchAssist = true;
                v.MaxSteerAngle = 28f;                                  // where the tyre meets the spring (check_rig.py)
                v.SteerSpeed = 55f;
                v.HighSpeedSteerFactor = 0.45f;
                v.HighSpeedReference = 20f;
                v.DragCoefficient = 0.9f;
                v.FrontalArea = 6.6f;
                v.SideDragCoefficient = 1.1f;
                v.SideArea = 16f;
                v.ForceApplicationHeight = 0.3f;
                float fTop = HubHeight + HaulerPresets.SuspensionFront.Travel - 0.081f;     // hub at full bump: rest height + remaining travel
                float bTop = HubHeight + HaulerPresets.SuspensionBogie.Travel - 0.070f;
                v.Axles = new[]
                {
                    new AxleSetup { Name = "Front", PositionZ = 0f, HalfTrack = 1.005f, StrutTopHeight = fTop, Tire = tire, Suspension = front, SteerFactor = 1f,
                                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 7000f, HandbrakeTorque = 0f },
                    new AxleSetup { Name = "Middle", PositionZ = -3.340f, HalfTrack = 1.005f, StrutTopHeight = bTop, Tire = tire, Suspension = bogie, SteerFactor = 0f,
                                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 6400f, HandbrakeTorque = 14000f },
                    new AxleSetup { Name = "Rear", PositionZ = -4.660f, HalfTrack = 1.005f, StrutTopHeight = bTop, Tire = tire, Suspension = bogie, SteerFactor = 0f,
                                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 6400f, HandbrakeTorque = 14000f },
                };
            });
        }

        /// <summary>GROG (Tatra 813 8×8): the hauler's engine, gearbox and tyres on four driven axles, the first two steering.</summary>
        private static VehicleConfig CreateGrogConfig()
        {
            VehicleConfig hauler = CreateConfigs();                 // shares the tyre, engine and gearbox assets
            AxleSetup like = hauler.Axles[0];
            return LoadOrCreate<VehicleConfig>(ConfigDir + "/Vehicle_Grog.asset", v =>
            {
                v.TotalMass = 18000f;                                   // 14 t kerb + 4 t on the bed
                v.CenterOfMass = new Vector3(0f, 1.25f, -2.55f);
                v.InertiaBoxSize = new Vector3(2.5f, 2.2f, 8.6f);
                v.Engine = hauler.Engine;
                v.Transmission = hauler.Transmission;
                v.Drivetrain = hauler.Drivetrain;
                v.ClutchAssist = true;
                v.MaxSteerAngle = 25f;                                  // check_tatra.py: 120 mm of bump travel still clear at this lock
                v.SteerSpeed = 45f;
                v.HighSpeedSteerFactor = 0.45f;
                v.HighSpeedReference = 18f;
                v.DragCoefficient = 0.95f;
                v.FrontalArea = 7.2f;
                v.SideDragCoefficient = 1.1f;
                v.SideArea = 19f;
                v.ForceApplicationHeight = 0.3f;
                float top = HubHeight + HaulerPresets.SuspensionFront.Travel - 0.090f;      // hub at full bump (about 90 mm of static compression)
                AxleSetup Axle(string name, float z, float halfTrack, float steer, float handbrake) => new AxleSetup
                {
                    Name = name, PositionZ = z, HalfTrack = halfTrack, StrutTopHeight = top, Tire = like.Tire, Suspension = like.Suspension, SteerFactor = steer,
                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 7800f, HandbrakeTorque = handbrake,
                };
                v.Axles = new[]
                {
                    Axle("First", 0f, 1.025f, 1f, 0f), Axle("Second", -1.650f, 1.025f, 0.57f, 0f),
                    Axle("Third", -3.850f, 1.000f, 0f, 14000f), Axle("Fourth", -5.300f, 1.000f, 0f, 14000f),
                };
            });
        }

        /// <summary>BANZ: a compact four-door wagon, about 2 t laden, on two rigid axles; the diesel six and five-speed box of the earlier BANZ.</summary>
        // BANZ as fitted out for the mud: tyres a size up (the model wears 31x10.5 R15), and the body lifted a little to clear them.
        private const float BanzModelTyreRadius = 0.372f, BanzTyreRadius = 0.395f, BanzLift = 0.03f;

        private static VehicleConfig CreateBanzConfig()
        {
            VehicleConfig hauler = CreateConfigs();
            TireConfig tire = LoadAndSet<TireConfig>(ConfigDir + "/Tire_Banz.asset", t =>
            {
                TireParams p = TireParams.HaulerOffroad;             // 33x10.5 R15 mud tyres (the model is drawn on 31x10.5 R15: the rig scales the wheels to match)
                p.Radius = BanzTyreRadius; p.Width = 0.27f; p.RimRadius = 0.205f; p.ShoulderDrop = 0.010f; p.Mass = 44f;
                p.RadialStiffness = 215000f; p.RadialDamping = 750f; p.RimStiffness = 2200000f; p.NominalLoad = 7500f;
                p.LowSpeedDamping = 26000f; p.PneumaticTrail = 0.03f; p.NominalPressure = 2.4f;
                t.Params = p;
                t.RadialSamples = 19;
                t.LateralColumns = 3;
                t.SampleArcDegrees = 90f;
                t.SampleSphereRadius = 0.05f;
            });
            SuspensionParams sp = HaulerPresets.SuspensionFront;
            // Long-travel set-up: softer springs that let each wheel follow the ground, dampers to match, and anti-roll
            // bars slack enough for the axles to cross-articulate.
            sp.Travel = 0.27f; sp.UnsprungMass = 88f; sp.SpringRate = 36000f; sp.Preload = 1200f; sp.BumpDamping = 3000f; sp.ReboundDamping = 5600f;
            sp.BumpStopLength = 0.05f; sp.BumpStopStiffness = 600000f; sp.AntiRollStiffness = 12000f;
            SuspensionParams front = sp;
            sp.UnsprungMass = 104f; sp.SpringRate = 44000f; sp.BumpDamping = 3400f; sp.ReboundDamping = 6200f; sp.AntiRollStiffness = 6000f;
            SuspensionParams rear = sp;
            SuspensionConfig frontCfg = LoadAndSet<SuspensionConfig>(ConfigDir + "/Suspension_BanzFront.asset", c => c.Params = front);
            SuspensionConfig rearCfg = LoadAndSet<SuspensionConfig>(ConfigDir + "/Suspension_BanzRear.asset", c => c.Params = rear);
            EngineConfig engine = LoadOrCreate<EngineConfig>(ConfigDir + "/Engine_Banz.asset", e =>
            {
                EngineParams p = HaulerPresets.Engine;
                // 0..4000 rpm in 250 rpm steps: 285 N·m at 2200, about 95 kW at 3800
                p.TorqueCurve = new Breaker.Core.UniformCurve(4000f, 120f, 170f, 215f, 245f, 262f, 272f, 279f, 283f, 285f, 284f, 280f, 272f, 262f, 250f, 238f, 222f, 0f);
                p.FrictionCurve = new Breaker.Core.UniformCurve(4000f, 40f, 20f, 17f, 18f, 19f, 21f, 23f, 25f, 28f, 31f, 34f, 37f, 41f, 45f, 49f, 54f, 59f);
                p.Inertia = 0.42f; p.IdleRpm = 680f; p.StallRpm = 300f; p.LimiterRpm = 3950f; p.StarterTorque = 170f;
                e.Params = p;
            });
            TransmissionConfig trans = LoadAndSet<TransmissionConfig>(ConfigDir + "/Transmission_Banz.asset", t =>
            {
                TransmissionParams p = HaulerPresets.Transmission;
                p.ForwardRatios = new[] { 4.84f, 2.62f, 1.52f, 1.00f, 0.85f };
                p.ReverseRatio = 4.84f; p.FinalDrive = 4.88f;        // regeared for the bigger tyres
                 p.ClutchMaxTorque = 560f; p.ShiftTime = 0.35f; p.MinTimeBetweenShifts = 0.7f;
                p.UpshiftRpmLight = 1900f; p.UpshiftRpmFull = 3500f; p.DownshiftRpmLight = 1100f; p.DownshiftRpmFull = 1700f;
                t.Params = p;
            });
            DrivetrainParams drive = hauler.Drivetrain;
            drive.LowRangeRatio = 2.488f; drive.DrivelineDrag = 12f;
            return LoadAndSet<VehicleConfig>(ConfigDir + "/Vehicle_Banz.asset", v =>
            {
                v.TotalMass = 2050f;                 // a compact wagon, laden
                v.CenterOfMass = new Vector3(0f, 0.66f, -1.30f);
                v.InertiaBoxSize = new Vector3(1.69f, 1.70f, 4.47f);
                v.Engine = engine;
                v.Transmission = trans;
                v.Drivetrain = drive;
                v.ClutchAssist = true;
                v.MaxSteerAngle = 32f;                                  // check_lc78.py: 60 mm of bump travel still clear at this lock
                v.SteerSpeed = 90f;
                v.HighSpeedSteerFactor = 0.35f;
                v.HighSpeedReference = 25f;
                v.DragCoefficient = 0.6f;
                v.FrontalArea = 2.7f;
                v.SideDragCoefficient = 1.0f;
                v.SideArea = 6.4f;
                v.ForceApplicationHeight = 0.2f;
                float top = T.HubHeight - BanzLift + front.Travel - 0.145f;      // hub at full bump (about 145 mm of static compression), the body lifted off the axles
                v.Axles = new[]
                {
                    new AxleSetup { Name = "Front", PositionZ = 0f, HalfTrack = 0.715f, StrutTopHeight = top, Tire = tire, Suspension = frontCfg, SteerFactor = 1f,
                                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 1800f, HandbrakeTorque = 0f },
                    new AxleSetup { Name = "Rear", PositionZ = -2.625f, HalfTrack = 0.7125f, StrutTopHeight = top, Tire = tire, Suspension = rearCfg, SteerFactor = 0f,
                                    DriveShare = 1f, PrimaryDrive = true, Differential = DiffType.Locker, BrakeTorque = 1350f, HandbrakeTorque = 3600f },
                };
            });
        }

        // ------------------------------------------------------------------ prefab

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private static GameObject BuildPrefab(VehicleConfig cfg, SurfaceDatabase db)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (asset == null) { Debug.LogError("[breaker²] Could not load " + ModelPath); return null; }

            var root = new GameObject(T == Grog ? "Grog" : T == Banz ? "Banz" : "Hauler");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            HaulerGlassMaterials.Apply(model, GenDir + "/Materials");
            HaulerInteriorMaterials.Apply(model, T.TextureDir, GenDir + "/Materials" + (T == Grog ? "/Grog" : T == Banz ? "/Banz" : ""));
            CarWeathering.ApplyTo(model, root.name);          // worn paint, rust, grained dash (design/quick-specs/vehicle-weathering-2026-12-03.md)

            // The rig is posed by VehicleRig, never by an Animator.
            foreach (Animator an in model.GetComponentsInChildren<Animator>(true)) an.enabled = false;
            int softTyres = 0;
            foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;      // bones move far from the bind pose: keep the bounds honest
                if (smr.name.StartsWith("tire_")) softTyres++;
            }
            if (softTyres < T.WheelNames.Length)
                Debug.LogError($"[breaker²] {T.Name}: only {softTyres} of {T.WheelNames.Length} tyres came in skinned: they will not turn or deform. " +
                               "Select the FBX, Rig tab, Animation Type = Generic, Avatar Definition = No Avatar, Apply, then build again.");
            else
                Debug.Log($"[breaker²] Soft tyres: {softTyres} skinned tyre meshes found.");

            // Align the model to the vehicle frame from its own bones, so nothing depends on how the FBX axes came in.
            Transform a1 = FindDeep(model.transform, T.Axle1), a2 = FindDeep(model.transform, T.Axle2), a3 = FindDeep(model.transform, T.AxleLast);
            Transform fl = FindDeep(model.transform, T.WheelL), fr = FindDeep(model.transform, T.WheelR);
            if (a1 == null || a2 == null || a3 == null || fl == null || fr == null)
            {
                Debug.LogError("[breaker²] The model has no axle_1/axle_2/axle_3/wheel_FL/wheel_FR bones: wrong FBX, or bones were stripped on import.");
                Object.DestroyImmediate(root);
                return null;
            }
            Vector3 fwd = (a1.position - a3.position).normalized;
            Vector3 right = (fr.position - fl.position).normalized;
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(fwd, up)) * model.transform.rotation;
            float scale = T.Wheelbase12 / Mathf.Max(1e-4f, Vector3.Distance(a1.position, a2.position));
            if (Mathf.Abs(scale - 1f) > 0.002f) model.transform.localScale *= scale;
            Vector3 mid = 0.5f * (fl.position + fr.position);
            model.transform.position += new Vector3(0f, T.HubHeight, 0f) - mid;
            Debug.Log($"[breaker²] Model aligned: scale ×{scale:0.###}, track {Vector3.Distance(fl.position, fr.position):0.###} m, front hub height {0.5f * (fl.position.y + fr.position.y):0.###} m.");

            var body = root.AddComponent<Rigidbody>();
            body.mass = cfg.TotalMass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // Body collision: three boxes (frame, cab, platform). Wheels have no colliders; the sim casts for them.
            foreach (var (colName, centre, size) in T.Colliders) Box(root, colName, centre, size);

            var seat = new GameObject("Seat_Driver").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = T.DriverEye;                                   // driver's eye point (left-hand drive)
            var passengerSeat = new GameObject("Seat_Passenger").transform;     // a child of the driver's seat, so it rides on the cab mounts with it
            passengerSeat.SetParent(seat, false);
            passengerSeat.localPosition = T.PassengerEye - T.DriverEye;

            var controller = root.AddComponent<VehicleController>();
            controller.EditorAssign(cfg, db, new Transform[0], seat, ~(1 << VehicleLayer) & ~(1 << 2));
            var rig = root.AddComponent<VehicleRig>();
            rig.Model = model.transform;
            rig.Vehicle = controller;
            rig.WheelNames = T.WheelNames;
            rig.WheelVisualScale = T.WheelScale;
            if (T == Banz) AddRoofJack(root.transform, FindDeep(model.transform, "cab") ?? FindDeep(model.transform, "body") ?? root.transform);
            var electrics = root.AddComponent<VehicleElectrics>();
            electrics.Model = model.transform;
            electrics.Vehicle = controller;
            electrics.GlareMaterial = HaulerGlassMaterials.GlareMaterial(GenDir + "/Materials");
            var cabin = root.AddComponent<VehicleCabin>();
            cabin.Vehicle = controller;
            cabin.Rig = rig;
            cabin.Electrics = electrics;
            cabin.ColumnTiltDeg = T.ColumnTiltDeg;
            cabin.NeedleAxis = T.NeedleAxis;
            cabin.SpeedometerMaxKmh = T.SpeedoMaxKmh;
            cabin.TachometerMaxRpm = T.TachoMaxRpm;
            var mud = root.AddComponent<VehicleMud>();
            mud.Vehicle = controller;
            mud.Model = model.transform;
            mud.WheelNames = T.WheelNames;
            var deposits = root.AddComponent<VehicleMudDeposits>();
            deposits.Vehicle = controller;
            deposits.Mud = mud;
            deposits.Model = model.transform;
            deposits.WheelNames = T.WheelNames;
            deposits.WetMaterial = MudMaterial("M_MudStuck_Wet", new Color(0.135f, 0.112f, 0.088f), 0.22f, 1.3f, 1f);
            deposits.DryMaterial = MudMaterial("M_MudStuck_Dry", new Color(0.215f, 0.190f, 0.155f), 0.0f, 1.4f, 1f);
            var ctis = root.AddComponent<VehicleCtis>();
            ctis.Cabin = cabin;
            var input = root.AddComponent<HaulerDriverInput>();
            input.Ctis = ctis;
            input.UpshiftRpm = T.UpshiftRpm;
            input.DownshiftRpm = T.DownshiftRpm;
            var cabMount = root.AddComponent<VehicleCabMount>();
            cabMount.Cab = FindDeep(model.transform, "cab");
            cabMount.Seat = seat;
            if (cabMount.Cab == null) Debug.LogWarning("[breaker²] No cab bone found: the cab will not sit on its mounts.");
            input.Cabin = cabin;
            input.Electrics = electrics;

            var shake = root.AddComponent<EngineShake>();
            shake.Vehicle = controller;
            shake.Rig = rig;
            shake.Cylinders = T == Banz ? 4 : T == Grog ? 12 : 8;
            shake.IdleRpm = cfg.Engine.Params.IdleRpm;
            if (T == Banz) { shake.LopeDeg = 0.35f; shake.TorqueRollDeg = 2.8f; }

            var audio = root.AddComponent<VehicleAudio>();
            audio.Vehicle = controller;
            audio.Cabin = cabin;
            audio.Electrics = electrics;
            audio.CabMount = cabMount;
            audio.Ctis = ctis;
            audio.Driver = input;
            audio.HasFuelPrimer = T == Forilla || T == Banz;         // GROG has a hand primer on the injection pump
            AssignClips(audio);
            // The engine itself comes from the engine bank through FMOD where that is installed (see FmodEngineVoice).
            audio.FmodEngine = T == Banz ? "fiat_8144" : T == Grog ? "scania_v8" : "kamaz";
            audio.FmodRpmRange = new Vector2(0f, cfg.Engine.Params.LimiterRpm);
            var exhaust = root.AddComponent<VehicleExhaust>();
            exhaust.Vehicle = controller;
            exhaust.SmokeMaterial = SmokeMaterial();
            exhaust.ShimmerMaterial = ShimmerMaterial();
            exhaust.Outlet = T.ExhaustOutlet;
            exhaust.Direction = T.ExhaustDirection;
            audio.EnginePosition = T.EnginePosition;
            audio.ExhaustPosition = T.ExhaustOutlet;
            if (T == Banz) { audio.CabPosition = new Vector3(0f, 1.4f, -1.4f); audio.CabBoxCentre = new Vector3(0f, 1.15f, -2.0f); audio.CabBoxSize = new Vector3(1.50f, 1.05f, 3.1f); }
            if (T == Grog) { audio.CabPosition = new Vector3(-0.3f, 2.1f, 0.2f); audio.CabBoxCentre = new Vector3(0f, 1.87f, 0.15f); audio.CabBoxSize = new Vector3(2.16f, 1.42f, 2.86f); }

            var net = root.AddComponent<Breaker.Net.NetVehicle>();
            net.Id = T.Id;
            net.DisplayName = T.Name;
            net.Vehicle = controller;
            net.Driver = input;
            net.Cabin = cabin;
            net.Electrics = electrics;
            net.Ctis = ctis;
            net.DriverSeat = seat;
            net.PassengerSeat = passengerSeat;
            var parts = root.AddComponent<VehicleParts>();
            parts.Model = model.transform;
            parts.Specs = T.Parts;
            audio.Parts = parts;
            var points = root.AddComponent<VehicleInteractions>();
            points.Net = net;
            points.Parts = parts;
            points.Model = model.transform;
            points.Placements = T.Points;

            SetLayerRecursive(root, VehicleLayer);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>
        /// Fill the audio component from the sound library: engine loops <c>engine_&lt;rpm&gt;.wav</c>, single clips
        /// (field EngineStop ⇄ engine_stop.wav) and takes (array GearEngage ⇄ gear_engage_1.wav, _2, …).
        /// </summary>
        private static void AssignClips(VehicleAudio audio)
        {
            int found = 0, missing = 0;
            var loops = new List<KeyValuePair<float, AudioClip>>();
            foreach (string guid in AssetDatabase.FindAssets("engine_ t:AudioClip", new[] { AudioDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!file.StartsWith("engine_") || !float.TryParse(file.Substring(7), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rpm)) continue;
                loops.Add(new KeyValuePair<float, AudioClip>(rpm, AssetDatabase.LoadAssetAtPath<AudioClip>(path)));
            }
            // A set of loops in Local/ replaces the shipped set outright: never a mix of two engines.
            var local = loops.FindAll(l => AssetDatabase.GetAssetPath(l.Value).Contains("/Local/"));
            if (local.Count >= 2) loops = local;
            else loops.RemoveAll(l => AssetDatabase.GetAssetPath(l.Value).Contains("/Local/"));
            loops.Sort((a, b) => a.Key.CompareTo(b.Key));
            audio.EngineRpm = new float[loops.Count];
            audio.EngineLoops = new AudioClip[loops.Count];
            for (int i = 0; i < loops.Count; i++) { audio.EngineRpm[i] = loops[i].Key; audio.EngineLoops[i] = loops[i].Value; }
            found += loops.Count;

            var silent = new List<string>();
            foreach (System.Reflection.FieldInfo f in typeof(VehicleAudio).GetFields())
            {
                bool takes = f.FieldType == typeof(AudioClip[]) && f.Name != nameof(VehicleAudio.EngineLoops);
                if (f.FieldType != typeof(AudioClip) && !takes) continue;
                var sb = new System.Text.StringBuilder();
                foreach (char ch in f.Name)
                {
                    if (char.IsUpper(ch) && sb.Length > 0) sb.Append('_');
                    sb.Append(char.ToLowerInvariant(ch));
                }
                if (!takes)
                {
                    AudioClip one = Clip(sb.ToString(), ref found, ref missing);
                    if (one == null) silent.Add(sb.ToString());
                    f.SetValue(audio, one);
                    continue;
                }
                var list = new List<AudioClip>();
                foreach (string dir in new[] { AudioDir + "/Local", AudioDir })
                {
                    for (int take = 1; take <= 8; take++)
                    {
                        var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{dir}/{sb}_{take}.wav");
                        if (c == null) break;
                        list.Add(c);
                        found++;
                    }
                    if (list.Count > 0) break;
                }
                if (list.Count == 0) silent.Add(sb.ToString());
                f.SetValue(audio, list.ToArray());
            }
            if (loops.Count == 0)
                Debug.LogWarning($"[breaker²] No engine loops under {AudioDir}: the truck will be silent. Build them with tools/audio/build_hauler_library.py (or pull Git LFS).");
            Debug.Log($"[breaker²] Hauler audio: {found} clips, engine loops at {string.Join(", ", System.Array.ConvertAll(audio.EngineRpm, r => r.ToString("0")))} rpm." +
                      (silent.Count > 0 ? $" No recording yet (silent): {string.Join(", ", silent)}." : ""));
        }

        private static AudioClip Clip(string file, ref int found, ref int missing)
        {
            // A placeholder in Local/ (git-ignored, see tools/audio/import_local_sounds.py) wins over the shipped clip.
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/Local/{file}.wav");
            if (clip == null) clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/{file}.wav");
            if (clip != null) found++; else missing++;
            return clip;
        }

        /// <summary>
        /// Sprite material for the exhaust plume (Breaker/ParticleSmoke: HDRP's own shaders ignore a particle's colour
        /// and fade, so the plume cannot be drawn with them).
        /// </summary>
        private static Material SmokeMaterial()
        {
            string path = $"{GenDir}/Materials/M_ExhaustSmoke.mat";
            var importer = AssetImporter.GetAtPath(SmokeTexturePath) as TextureImporter;
            if (importer != null && (!importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp))
            {
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexturePath);
            if (tex == null) Debug.LogWarning("[breaker²] " + SmokeTexturePath + " is missing: the exhaust smoke will be square.");
            Shader shader = Shader.Find("Breaker/ParticleSmoke");
            if (shader == null) { Debug.LogWarning("[breaker²] Shader Breaker/ParticleSmoke not found: no exhaust smoke."); return null; }

            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = "M_ExhaustSmoke" };
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.shader != shader) m.shader = shader;
            m.SetTexture("_MainTex", tex);
            m.renderQueue = 3000;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Heat-shimmer material for the hot gas at the pipe (Breaker/HeatShimmer). The exhaust fills in its noise at start.</summary>
        private static Material ShimmerMaterial()
        {
            string path = $"{GenDir}/Materials/M_HeatShimmer.mat";
            Shader shader = Shader.Find("Breaker/HeatShimmer");
            if (shader == null) return null;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = "M_HeatShimmer" };
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.shader != shader) m.shader = shader;
            m.renderQueue = 2990;
            m.SetFloat("_Strength", 0.005f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void Box(GameObject root, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        // ------------------------------------------------------------------ world

        private static GameObject Slab(Transform parent, string name, float x0, float x1, float z0, float z1, float top, float thickness, Material mat, PhysicsMaterial pm, bool collide = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0.5f * (x0 + x1), top - 0.5f * thickness, 0.5f * (z0 + z1));
            go.transform.localScale = new Vector3(Mathf.Abs(x1 - x0), thickness, Mathf.Abs(z1 - z0));
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (!collide) Object.DestroyImmediate(col);
            else col.sharedMaterial = pm;
            go.isStatic = true;
            return go;
        }

        private static GameObject Convex(Transform parent, PrimitiveType type, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, PhysicsMaterial pm)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.sharedMaterial = pm;
            go.isStatic = true;
            return go;
        }

        private static void BuildGround(Surfaces s)
        {
            Transform world = new GameObject("ProvingGround").transform;

            // Hard-pack field with a rectangular hole for the mud pit (x 12..22, z -6..34).
            const float px0 = 12f, px1 = 22f, pz0 = -6f, pz1 = 34f, depth = 0.38f;
            Slab(world, "Field_West", -150f, px0, -150f, 150f, 0f, 1f, s.Ground, s.Hard);
            Slab(world, "Field_East", px1, 150f, -150f, 150f, 0f, 1f, s.Ground, s.Hard);
            Slab(world, "Field_South", px0, px1, -150f, pz0, 0f, 1f, s.Ground, s.Hard);
            Slab(world, "Field_North", px0, px1, pz1, 150f, 0f, 1f, s.Ground, s.Hard);
            Slab(world, "Yard", -7f, 7f, -9f, 9f, 0.012f, 0.012f, s.Concrete, s.Hard, false);

            // Mud pit: firm floor 0.38 m down, ramps at both ends, and a glossy mud surface the wheels sink through.
            Transform pit = new GameObject("MudPit").transform;
            pit.SetParent(world, false);
            Slab(pit, "Floor", px0, px1, pz0 + 4f, pz1 - 4f, -depth, 1f, s.MudFloor, s.Mud);
            foreach (var (z, sign) in new[] { (pz0, 1f), (pz1, -1f) })
            {
                float len = Mathf.Sqrt(4f * 4f + depth * depth);
                float ang = Mathf.Atan2(depth, 4f) * Mathf.Rad2Deg;
                GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = sign > 0f ? "Ramp_In" : "Ramp_Out";
                ramp.transform.SetParent(pit, false);
                ramp.transform.localScale = new Vector3(px1 - px0, 1f, len);
                ramp.transform.localRotation = Quaternion.Euler(sign * ang, 0f, 0f);
                Vector3 topMid = new Vector3(0.5f * (px0 + px1), -0.5f * depth, z + sign * 2f);
                ramp.transform.localPosition = topMid - ramp.transform.localRotation * Vector3.up * 0.5f;
                ramp.GetComponent<MeshRenderer>().sharedMaterial = s.MudFloor;
                ramp.GetComponent<Collider>().sharedMaterial = s.Mud;
                ramp.isStatic = true;
            }
            // The mud itself: a soft body the tyres cut ruts into (MudField finds the floor and ramps under it at start).
            var mudGo = new GameObject("MudField");
            mudGo.transform.SetParent(pit, false);
            mudGo.transform.localPosition = new Vector3(0.5f * (px0 + px1), -0.05f, 0.5f * (pz0 + pz1));
            var field = mudGo.AddComponent<MudField>();
            field.Size = new Vector2(px1 - px0, pz1 - pz0 - 1.2f);
            field.FloorMask = ~(1 << VehicleLayer) & ~(1 << 2);
            field.WaterMaterial = Mat("M_MudWater", new Color(0.050f, 0.043f, 0.035f), 0.93f);
            mudGo.GetComponent<MeshRenderer>().sharedMaterial = s.MudTop;

            // Wet clay strip: slippery and it cakes the tyres, but no sinking.
            Slab(world, "WetClay", 26f, 34f, -6f, 34f, 0.015f, 0.3f, s.Clay2, s.Clay);

            // Articulation logs: alternate sides so each axle twists against the next.
            Transform logs = new GameObject("ArticulationLogs").transform;
            logs.SetParent(world, false);
            for (int i = 0; i < 10; i++)
            {
                float z = 14f + i * 2.4f;
                float x = -12f + ((i & 1) == 0 ? -1.0f : 1.0f);
                Convex(logs, PrimitiveType.Cylinder, "Log_" + i, new Vector3(x, 0.05f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.46f, 1.1f, 0.46f), s.Log, s.Hard);
            }

            // Boulder field.
            Transform rocks = new GameObject("Boulders").transform;
            rocks.SetParent(world, false);
            var rng = new System.Random(4310);
            for (int i = 0; i < 46; i++)
            {
                float x = -30f + (float)rng.NextDouble() * 9f;
                float z = 10f + (float)rng.NextDouble() * 30f;
                float r = 0.35f + (float)rng.NextDouble() * 0.55f;
                var sc = new Vector3(r * (0.8f + (float)rng.NextDouble() * 0.6f), r * (0.45f + (float)rng.NextDouble() * 0.35f), r * (0.8f + (float)rng.NextDouble() * 0.6f));
                Convex(rocks, PrimitiveType.Sphere, "Boulder_" + i, new Vector3(x, sc.y * 0.12f, z),
                       Quaternion.Euler((float)rng.NextDouble() * 20f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 20f), sc, s.Rock2, s.Rock);
            }

            // A 20 % climb with a flat top, and a 25 % side slope to cross.
            Transform hills = new GameObject("Slopes").transform;
            hills.SetParent(world, false);
            Hill(hills, "Climb", new Vector3(0f, 0f, 55f), 12f, 18f, 0.20f, s);
            GameObject side = GameObject.CreatePrimitive(PrimitiveType.Cube);
            side.name = "SideSlope";
            side.transform.SetParent(hills, false);
            side.transform.localScale = new Vector3(14f, 1f, 40f);
            side.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan(0.25f) * Mathf.Rad2Deg);
            side.transform.localPosition = new Vector3(-48f, 1.2f, 20f);
            side.GetComponent<MeshRenderer>().sharedMaterial = s.Ground;
            side.GetComponent<Collider>().sharedMaterial = s.Hard;
            side.isStatic = true;

            // Kerb-height steps: 10, 20 and 30 cm.
            for (int i = 0; i < 3; i++)
                Slab(world, "Step_" + (i + 1) * 10, 40f, 46f, -30f + i * 9f, -27f + i * 9f, 0.1f * (i + 1), 0.1f * (i + 1) + 0.5f, s.Concrete, s.Hard);

            foreach (var (label, pos) in new[] { ("MUD", new Vector3(11f, 0f, -8f)), ("CLAY", new Vector3(25f, 0f, -8f)), ("LOGS", new Vector3(-9f, 0f, 12f)), ("ROCKS", new Vector3(-19f, 0f, 9f)) })
            {
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                post.name = "Marker_" + label;
                post.transform.SetParent(world, false);
                post.transform.localScale = new Vector3(0.12f, 1.6f, 0.12f);
                post.transform.localPosition = pos + Vector3.up * 0.8f;
                post.GetComponent<MeshRenderer>().sharedMaterial = s.Marker;
                post.isStatic = true;
            }
        }

        private static void Hill(Transform parent, string name, Vector3 at, float width, float run, float grade, Surfaces s)
        {
            float rise = run * grade;
            float len = Mathf.Sqrt(run * run + rise * rise);
            float ang = Mathf.Atan(grade) * Mathf.Rad2Deg;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = name + (dir < 0 ? "_Up" : "_Down");
                ramp.transform.SetParent(parent, false);
                ramp.transform.localScale = new Vector3(width, 1f, len);
                ramp.transform.localRotation = Quaternion.Euler(dir < 0 ? -ang : ang, 0f, 0f);
                Vector3 topMid = at + new Vector3(0f, 0.5f * rise, dir * (0.5f * run + 4f));
                ramp.transform.localPosition = topMid - ramp.transform.localRotation * Vector3.up * 0.5f;
                ramp.GetComponent<MeshRenderer>().sharedMaterial = s.Ground;
                ramp.GetComponent<Collider>().sharedMaterial = s.Hard;
                ramp.isStatic = true;
            }
            Slab(parent, name + "_Top", at.x - width * 0.5f, at.x + width * 0.5f, at.z - 4f, at.z + 4f, rise, rise + 0.5f, s.Ground, s.Hard);
        }

        /// <summary>Panel settings for the HUD: the default runtime theme, scaled from 1920 x 1080.</summary>
        private static UnityEngine.UIElements.PanelSettings UiPanel()
        {
            string dir = Root + "/UI";
            EnsureFolder(dir);
            string tss = dir + "/BreakerRuntimeTheme.tss";
            if (!File.Exists(tss))
            {
                File.WriteAllText(tss, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(tss);
            }
            var theme = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(tss);
            if (theme == null) Debug.LogWarning("[breaker²] " + tss + " did not import as a theme: HUD text may not draw. Create one with Assets > Create > UI Toolkit > Default Runtime Theme and assign it to BreakerPanel.");
            string path = dir + "/BreakerPanel.asset";
            var ps = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(path);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
                AssetDatabase.CreateAsset(ps, path);
            }
            ps.themeStyleSheet = theme;
            ps.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 1f;          // match height (design/quick-specs/ui-overhaul-2026-12-07.md): the HUD keeps its size, a wider window gets more room at the sides
            ps.sortingOrder = 10;
            EditorUtility.SetDirty(ps);
            return ps;
        }

        private static void SetupPlayer(List<Breaker.Net.NetVehicle> trucks)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.nearClipPlane = 0.06f;
            cam.farClipPlane = 3000f;
            cam.fieldOfView = 70f;

            var player = new GameObject("Player");
            player.transform.position = new Vector3(4f, 0.1f, 3f);
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            var rig = player.AddComponent<PlayerRig>();
            rig.View = cam;
            rig.Trucks = trucks.ToArray();

            // The whole interface: one UI Toolkit document (callouts, driving cluster, tyre panel, clock, two-player panel).
            var ui = new GameObject("HUD");
            var doc = ui.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = UiPanel();
            var hud = ui.AddComponent<BreakerHud>();
            hud.Player = rig;
            hud.View = cam;
            hud.Clock = Object.FindFirstObjectByType<TimeOfDay>();

            // Spawn points on the hard standing around the trucks: each player starts on a different one, at random.
            var spawnRoot = new GameObject("SpawnPoints").transform;
            var spawns = new List<Transform>();
            Vector3 centre = new Vector3(-3f * Mathf.Max(0, trucks.Count - 1), 0.1f, -2.5f);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 2f / 8f;
                var sp = new GameObject("Spawn_" + k).transform;
                sp.SetParent(spawnRoot, false);
                sp.position = centre + new Vector3(Mathf.Sin(a) * 11f, 0f, Mathf.Cos(a) * 13f);
                sp.rotation = Quaternion.LookRotation(new Vector3(centre.x - sp.position.x, 0f, centre.z - sp.position.z), Vector3.up);
                spawns.Add(sp);
            }

            int f0 = 0, m0 = 0;
            var ambient = new GameObject("Ambient").AddComponent<AmbientAudio>();
            ambient.Bed = Clip("ambient_forest", ref f0, ref m0);
            ambient.Wind = Clip("ambient_wind", ref f0, ref m0);
            ambient.Player = rig;
            ambient.transform.SetParent(cam.transform, false);
            if (m0 > 0) Debug.Log("[breaker²] No ambient_forest / ambient_wind clips: the scene has no background sound (tools/audio/import_local_sounds.py).");

            var session = new GameObject("NetSession").AddComponent<Breaker.Net.NetSession>();
            session.Player = rig;
            session.Vehicles = trucks.ToArray();
            session.SpawnPoints = spawns.ToArray();
            cam.transform.SetPositionAndRotation(player.transform.position + Vector3.up * 1.68f, player.transform.rotation);
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var sc in scenes) if (sc.path == path) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
