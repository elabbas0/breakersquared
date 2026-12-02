using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The front of the game: continue where you were, pick a map, change the settings, leave.
    /// <para>The maps are whatever scenes are in the build besides this one, so a newly generated map is on the list
    /// as soon as it is built. Each shows what <see cref="DeliveryGame"/> has saved for it. The interface is made in
    /// code from <see cref="MenuUi"/>; this component only needs a UIDocument with the game's PanelSettings.</para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(900)]
    public sealed class MainMenu : MonoBehaviour
    {
        /// <summary>Name of the scene this menu lives in. The pause menu looks for it at build index 0.</summary>
        public const string SceneName = "MainMenu";

        private struct Map { public string Scene, Path, Name, Progress; }

        private UIDocument _doc;
        private VisualElement _host;
        private MenuScreen _screen;
        private readonly MenuNav _nav = new MenuNav();
        private readonly List<Map> _maps = new List<Map>();
        private bool _loading;
        private VisualElement _loadFill;

        private void OnEnable()
        {
            Time.timeScale = 1f;            // arriving from a paused game
            _doc = GetComponent<UIDocument>();
            FindMaps();
            Rebuild();
            ShowMain();
        }

        private void Rebuild()
        {
            VisualElement root = _doc.rootVisualElement;
            if (root == null) return;
            _host = MenuUi.Frame(root, false, MenuUi.T("menu.title"), MenuUi.T("menu.subtitle"));
        }

        private void Show(MenuScreen screen)
        {
            _screen = screen;
            if (_host == null) return;
            _host.Clear();
            _host.Add(screen.Root);
        }

        // ------------------------------------------------------------------ what there is to play

        /// <summary>"Map_Jungle_Crossing" → "JUNGLE CROSSING"; a few scenes have a name of their own.</summary>
        public static string ReadableName(string scene)
        {
            if (MenuUi.Has("map." + scene)) return MenuUi.T("map." + scene);
            string s = scene.StartsWith("Map_", System.StringComparison.Ordinal) ? scene.Substring(4) : scene;
            return s.Replace('_', ' ').ToUpperInvariant();
        }

        private void FindMaps()
        {
            _maps.Clear();
            string mine = gameObject.scene.name;
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (string.IsNullOrEmpty(path)) continue;
                string scene = Path.GetFileNameWithoutExtension(path);
                if (scene == mine || scene == SceneName) continue;
                var map = new Map { Scene = scene, Path = path, Name = ReadableName(scene) };
                if (scene.StartsWith("Map_", System.StringComparison.Ordinal))
                {
                    // What the haulage job has saved for this map.
                    string key = scene.Substring(4);
                    int runs = PlayerPrefs.GetInt($"breaker.{key}.runs", 0), money = PlayerPrefs.GetInt($"breaker.{key}.money", 0);
                    map.Progress = runs > 0 || money > 0 ? $"{runs} {MenuUi.T("menu.runs")}   {money} {MenuUi.T("menu.paid")}" : MenuUi.T("menu.not_started");
                }
                else map.Progress = MenuUi.T("menu.test_ground");
                _maps.Add(map);
            }
            // Maps first, test grounds after them.
            _maps.Sort((a, b) => (a.Scene.StartsWith("Map_", System.StringComparison.Ordinal) ? 0 : 1).CompareTo(b.Scene.StartsWith("Map_", System.StringComparison.Ordinal) ? 0 : 1));
        }

        // ------------------------------------------------------------------ screens

        private void ShowMain()
        {
            var s = new MenuScreen(MenuUi.T("menu.play"), null);
            string last = GameSettings.LastMap;
            int lastIndex = _maps.FindIndex(m => m.Scene == last);
            if (lastIndex >= 0)
            {
                Map map = _maps[lastIndex];
                s.Add(MenuUi.T("menu.continue"), () => Play(map), map.Name);
            }
            s.Add(MenuUi.T("menu.play"), ShowMaps);
            s.Add(MenuUi.T("menu.settings"), () => ShowSettings(0));
            s.Add(MenuUi.T("menu.quit"), Quit);
            s.Select(0);
            Show(s);
        }

        private void ShowMaps()
        {
            var s = new MenuScreen(MenuUi.T("menu.maps"), _maps.Count == 0 ? MenuUi.T("menu.no_maps") : null) { Back = ShowMain };
            foreach (Map m in _maps)
            {
                Map map = m;
                s.Add(map.Name, () => Play(map), map.Progress);
            }
            s.Add(MenuUi.T("menu.back"), ShowMain);
            s.Select(0);
            Show(s);
        }

        private void ShowControls(int page)
        {
            Show(MenuUi.ControlsPage(page, () => ShowSettings(0), ShowControls));
        }

        private void ShowSettings(int selected)
        {
            MenuScreen s = null;
            // Text size and contrast change the menu itself: draw all of it again and come back to the same row.
            s = MenuUi.Settings(ShowMain, () => { int at = s.Selected; Rebuild(); ShowSettings(at); }, () => ShowControls(0));
            s.Select(selected);
            Show(s);
        }

        private void Play(Map map)
        {
            if (_loading) return;
            StartCoroutine(Load(map));
        }

        private IEnumerator Load(Map map)
        {
            _loading = true;
            var s = new MenuScreen(MenuUi.T("menu.loading"), map.Name);
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = 6f;
            track.style.marginTop = 10f;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
            _loadFill = new VisualElement { pickingMode = PickingMode.Ignore };
            _loadFill.style.height = 6f;
            _loadFill.style.width = Length.Percent(0f);
            _loadFill.style.backgroundColor = UiTheme.Accent;
            track.Add(_loadFill);
            s.Body.Add(track);
            Show(s);
            yield return null;              // let the loading screen be drawn before the load takes the frame

            AsyncOperation op = SceneManager.LoadSceneAsync(map.Path, LoadSceneMode.Single);
            if (op == null)
            {
                _loading = false;
                var failed = new MenuScreen(MenuUi.T("menu.load_failed"), map.Name) { Back = ShowMaps };
                failed.Add(MenuUi.T("menu.back"), ShowMaps);
                failed.Select(0);
                Show(failed);
                yield break;
            }
            GameSettings.LastMap = map.Scene;
            while (!op.isDone)
            {
                _loadFill.style.width = Length.Percent(Mathf.Clamp01(op.progress / 0.9f) * 100f);
                yield return null;
            }
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Update()
        {
            // The menu is worked with the pointer as much as the keys: it is never hidden or held here.
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            if (!_loading) _nav.Step(_screen);
        }
    }
}
