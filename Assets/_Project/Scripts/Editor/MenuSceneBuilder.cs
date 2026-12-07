using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Builds the main menu scene (menu: Breaker ▸ Menu ▸ Build Main Menu Scene): an evening sky, a stretch of ground,
    /// the hauler standing on it as a backdrop if its prefab has been built, and the <see cref="MainMenu"/> itself.
    /// The scene goes first in the build, so the game starts in it; the maps keep their order after it.
    /// </summary>
    public static class MenuSceneBuilder
    {
        private const string Root = "Assets/_Project";
        public const string ScenePath = Root + "/Scenes/MainMenu.unity";
        // Its own folder: the sky builder deletes and remakes the profile it is pointed at, and the maps' skies must not lose theirs.
        private const string GenDir = Root + "/Generated/Menu";
        private const string HaulerPrefab = Root + "/Prefabs/Vehicles/Hauler.prefab";
        private const string GamePanel = Root + "/UI/BreakerPanel.asset";

        [MenuItem("Breaker/Menu/Build Main Menu Scene", priority = 40)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene();
        }

        [MenuItem("Breaker/Menu/Open Main Menu Scene", priority = 41)]
        public static void Open()
        {
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog("breaker² — menu", "There is no menu scene yet. Build it with Breaker ▸ Menu ▸ Build Main Menu Scene.", "OK");
                return;
            }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        /// <summary>Builds the scene without asking anything. Returns false if it could not be saved.</summary>
        public static bool BuildScene()
        {
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(GenDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Light sun = null;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) sun = l;
            foreach (var old in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None)) Object.DestroyImmediate(old.gameObject);
            HaulerLighting.Build(sun, GenDir);

            // Late in the day, the sun low behind the camera's left shoulder: long shadows, warm light on the truck's face.
            TimeOfDay clock = Object.FindFirstObjectByType<TimeOfDay>();
            if (clock != null)
            {
                clock.Hours = 17.45f;
                clock.SunYaw = 130f;
                clock.Running = false;
                clock.Apply();
            }

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(80f, 1f, 80f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = GroundMaterial();
            ground.isStatic = true;

            Vector3 subject = new Vector3(0f, 1.5f, -2.5f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HaulerPrefab);
            if (prefab != null)
            {
                var truck = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                truck.name = "Backdrop_Hauler";
                truck.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // A thing to look at, not a truck to drive: nothing on it runs, nothing moves it, it makes no sound.
                foreach (MonoBehaviour b in truck.GetComponentsInChildren<MonoBehaviour>(true)) if (b != null) b.enabled = false;
                foreach (Rigidbody rb in truck.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            }
            else Debug.Log("[breaker²] Menu: no Hauler prefab yet (Breaker ▸ Hauler ▸ Build Test Scene makes it); the menu has no truck behind it.");

            Camera cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 3000f;
            cam.fieldOfView = 40f;
            // Three-quarter view from the front left, low. The menu is on the left of the picture, so the truck is
            // held to the right of it: the camera aims past the truck on its far side.
            cam.transform.position = new Vector3(-5.5f, 1.8f, 8f);
            Vector3 aim = subject - cam.transform.position;
            Vector3 right = Vector3.Cross(Vector3.up, aim.normalized);
            cam.transform.rotation = Quaternion.LookRotation(subject - right * 3f - cam.transform.position, Vector3.up);

            var menu = new GameObject("Menu");
            var doc = menu.AddComponent<UIDocument>();
            doc.panelSettings = Panel();
            menu.AddComponent<MainMenu>();

            if (!EditorSceneManager.SaveScene(scene, ScenePath)) return false;
            PutFirstInBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[breaker²] Built {ScenePath}. It is first in the build: the game starts in the menu, and every other scene in the build is on its map list.");
            return true;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>The proving ground's hard-pack if it has been made, else a plain one of the same colour.</summary>
        private static Material GroundMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Generated/Hauler/Materials/M_HardPack.mat");
            if (m != null) return m;
            string path = GenDir + "/M_MenuGround.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader shader = Shader.Find("HDRP/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader) { name = "M_MenuGround" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.36f, 0.31f, 0.25f));
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.36f, 0.31f, 0.25f));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>
        /// The panel the game's HUD is drawn on, so the menu has the same scale and theme. If no scene has been built
        /// yet there is none: an equal one is made for the menu.
        /// </summary>
        private static PanelSettings Panel()
        {
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(GamePanel);
            if (ps != null) return ps;

            EnsureFolder(Root + "/Generated/Hauler");
            string tss = Root + "/Generated/Hauler/MenuRuntimeTheme.tss";
            if (!File.Exists(tss))
            {
                File.WriteAllText(tss, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(tss);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(tss);
            if (theme == null) Debug.LogWarning("[breaker²] " + tss + " did not import as a theme: menu text may not draw.");
            string path = Root + "/Generated/Hauler/MenuPanel.asset";
            ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, path);
            }
            ps.themeStyleSheet = theme;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 1f;          // match height (design/quick-specs/ui-overhaul-2026-12-07.md): the HUD keeps its size, a wider window gets more room at the sides
            ps.sortingOrder = 10;
            EditorUtility.SetDirty(ps);
            return ps;
        }

        private static void PutFirstInBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
