using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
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
        private Label _loadText;

        private void OnEnable()
        {
            Time.timeScale = 1f;            // arriving from a paused game
            if (Keyboard.current != null) { Keyboard.current.onTextInput -= Typed; Keyboard.current.onTextInput += Typed; }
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
            var s = new MenuScreen(null, null);
            string last = GameSettings.LastMap;
            int lastIndex = _maps.FindIndex(m => m.Scene == last);
            if (lastIndex >= 0)
            {
                Map map = _maps[lastIndex];
                s.Add(MenuUi.T("menu.continue"), () => Play(map), map.Name);
            }
            // The demo is one map: a new game goes straight into it. A developer build can still pick any map.
            int demoAt = _maps.FindIndex(m => m.Scene == "Map_Demo");
            bool hasDemo = demoAt >= 0;
            Map demo = hasDemo ? _maps[demoAt] : default;
            if (hasDemo) s.Add(MenuUi.T("menu.new_game"), () => { DeliveryGame.ClearSave("Demo"); Breaker.Net.SessionPlan.Solo(); Play(demo); });
            if (hasDemo) s.Add(MenuUi.T("menu.together"), ShowTogether);
            if (BreakerBuild.Dev || !hasDemo) s.Add(MenuUi.T("menu.maps"), ShowMaps);
            s.Add(MenuUi.T("menu.settings"), () => ShowSettings(0, 0));
            s.Add(MenuUi.T("menu.quit"), Quit);
            s.Select(0);
            Show(s);
        }

        private void ShowTogether()
        {
            var s = new MenuScreen(MenuUi.T("menu.together"), null) { Back = ShowMain };
            s.Add(MenuUi.T("menu.host"), ShowHost);
            s.Add(MenuUi.T("menu.join"), ShowJoin);
            s.Add(MenuUi.T("menu.back"), ShowMain);
            s.Select(0);
            Show(s);
        }

        private int _crew = 2;

        private void ShowHost()
        {
            Map demo = _maps[Mathf.Max(0, _maps.FindIndex(m => m.Scene == "Map_Demo"))];
            var s = new MenuScreen(MenuUi.T("menu.host"), MenuUi.T("menu.host.how")) { Back = ShowTogether };
            s.AddValue(MenuUi.T("menu.crew"), () => _crew.ToString(), d => _crew = Mathf.Clamp(_crew + d, 2, 4));
            s.Add(MenuUi.T("menu.start"), () => { Breaker.Net.SessionPlan.Host(_crew); Play(demo); });
            s.Add(MenuUi.T("menu.back"), ShowTogether);
            s.Select(1);
            Show(s);
        }

        private string _address;
        private MenuScreen _typing;

        private void ShowJoin()
        {
            Map demo = _maps[Mathf.Max(0, _maps.FindIndex(m => m.Scene == "Map_Demo"))];
            if (_address == null) _address = Breaker.Net.SessionPlan.LastAddress;
            var s = new MenuScreen(MenuUi.T("menu.join"), MenuUi.T("menu.join.how")) { Back = () => { _typing = null; ShowTogether(); } };
            MenuRow row = s.Add(MenuUi.T("menu.address"), null);
            row.Read = () => (_address.Length > 0 ? _address : "…") + (Time.unscaledTime % 1f < 0.5f ? "_" : " ");
            s.Add(MenuUi.T("menu.connect"), () => { if (_address.Trim().Length == 0) return; _typing = null; Breaker.Net.SessionPlan.Join(_address); Play(demo); });
            s.Add(MenuUi.T("menu.back"), () => { _typing = null; ShowTogether(); });
            s.Select(1);
            _typing = s;
            Show(s);
        }

        /// <summary>A key typed while the join screen is up goes into the address (digits, dots, colons, letters for a host name).</summary>
        private void Typed(char c)
        {
            if (_typing == null || _loading) return;
            if (c == '\b') { if (_address.Length > 0) _address = _address.Substring(0, _address.Length - 1); }
            else if ((char.IsLetterOrDigit(c) || c == '.' || c == ':' || c == '-') && _address.Length < 64) _address += c;
            _typing.Refresh();
        }

        private void OnDisable() { if (Keyboard.current != null) Keyboard.current.onTextInput -= Typed; }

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
            Show(MenuUi.ControlsPage(page, () => ShowSettings(2, 1), ShowControls));
        }

        private void ShowSettings(int tab, int selected)
        {
            MenuScreen s = null;
            // Text size and contrast change the menu itself: draw all of it again and come back to the same row.
            s = MenuUi.Settings(tab, ShowMain, () => { int at = s.Selected; Rebuild(); ShowSettings(s.Tab, at); }, t => ShowSettings(t, 0), () => ShowControls(0));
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
            LoadingScreen(map.Name);
            yield return null;              // let the loading screen be drawn before the load takes the frame

            AsyncOperation op = SceneManager.LoadSceneAsync(map.Path, LoadSceneMode.Single);
            if (op == null)
            {
                _loading = false;
                Rebuild();
                var failed = new MenuScreen(MenuUi.T("menu.load_failed"), map.Name) { Back = ShowMaps };
                failed.Add(MenuUi.T("menu.back"), ShowMaps);
                failed.Select(0);
                Show(failed);
                yield break;
            }
            GameSettings.LastMap = map.Scene;
            while (!op.isDone)
            {
                float share = Mathf.Clamp01(op.progress / 0.9f);
                _loadFill.style.width = Length.Percent(share * 100f);
                _loadText.text = $"{MenuUi.T("menu.loading")}  ·  {Mathf.RoundToInt(share * 100f)} %";
                yield return null;
            }
        }

        /// <summary>The loading screen (F2): the map's name 64 px, a 4 px bar across the safe width at the bottom, how far it is.</summary>
        private void LoadingScreen(string name)
        {
            VisualElement root = _doc.rootVisualElement;
            root.Clear();
            _screen = null;
            var ground = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            ground.style.backgroundColor = UiTheme.Menu;
            root.Add(ground);
            Label title = UiKit.Text(name, 64f, UiTheme.Paper, UiKit.Face.CondBold, 0.02f);
            title.style.position = Position.Absolute;
            title.style.left = 96f; title.style.bottom = 200f;
            root.Add(title);
            VisualElement track = UiKit.Box(-1f, 4f, UiTheme.Line);
            track.style.position = Position.Absolute;
            track.style.left = 96f; track.style.right = 96f; track.style.bottom = 58f;
            _loadFill = UiKit.Box(-1f, 4f, UiTheme.Amber);
            _loadFill.style.width = Length.Percent(0f);
            track.Add(_loadFill);
            root.Add(track);
            _loadText = UiKit.Caps(MenuUi.T("menu.loading") + "  ·  0 %", UiTheme.Muted, 15f);
            _loadText.style.position = Position.Absolute;
            _loadText.style.right = 96f; _loadText.style.bottom = 74f;
            root.Add(_loadText);
        }

        /// <summary>For the screenshot run (<see cref="UiShots"/>): show a screen by name ("main", "settings" with a tab, "play").</summary>
        internal void Shot(string what, int tab = 0)
        {
            if (what == "settings") ShowSettings(tab, 0);
            else if (what == "play") { int at = _maps.FindIndex(m => m.Scene == "Map_Demo"); if (at >= 0) Play(_maps[at]); }
            else ShowMain();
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
            if (_typing != null) _typing.Refresh();          // the cursor in the address blinks
            // The menu is worked with the pointer as much as the keys: it is never hidden or held here.
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            if (!_loading) _nav.Step(_screen);
        }
    }
}
