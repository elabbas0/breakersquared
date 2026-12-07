using System.IO;
using System.Reflection;
using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Escape, in a game: resume, settings, back to the main menu, quit.
    /// <para>Nothing has to be placed in a scene for this. It puts itself into any scene that has a player
    /// (<see cref="PlayerRig"/>) and is not the main menu, and draws on the HUD's own panel, above it.</para>
    /// <para>While it is open the pointer is free and, alone, the game stands still. With a second player connected
    /// the game goes on behind the menu: one player cannot stop the world for the other.</para>
    /// </summary>
    [DefaultExecutionOrder(1000)]       // after the HUD, which writes PlayerRig.FreeCursor every frame
    public sealed class PauseMenu : MonoBehaviour
    {
        public bool Open { get; private set; }

        private UIDocument _doc;
        private VisualElement _root, _host, _status;
        private MenuScreen _screen;
        private readonly MenuNav _nav = new MenuNav();
        private PlayerRig _player;
        private BreakerHud _hud;
        private DeliveryGame _job;
        private bool _stoppedTime, _hudWasOn, _jobWasOn;
        private float _timeBefore = 1f;

        // PlayerRig lets the pointer go on Escape and holds it off until a click. Coming out of this menu the view
        // should be the player's again at once, so that latch is cleared here.
        private static readonly FieldInfo Released = typeof(PlayerRig).GetField("_released", BindingFlags.Instance | BindingFlags.NonPublic);

        // ------------------------------------------------------------------ putting itself in place

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Install();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Install();

        private static void Install()
        {
            if (FindFirstObjectByType<PauseMenu>() != null || FindFirstObjectByType<MainMenu>() != null) return;
            PlayerRig player = FindFirstObjectByType<PlayerRig>();
            if (player == null) return;
            // Drawn on the panel the scene's interface already uses: same scale, same theme, one panel.
            PanelSettings panel = null;
            foreach (UIDocument d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (d.panelSettings != null) { panel = d.panelSettings; break; }
            if (panel == null)
            {
                BreakerLog.Dev("[breaker²] No UI panel in this scene: no pause menu.");
                return;
            }
            var go = new GameObject("PauseMenu");
            go.SetActive(false);                       // so the document comes up with its panel already set
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 100f;
            go.AddComponent<PauseMenu>()._player = player;
            go.SetActive(true);
        }

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            _root = _doc != null ? _doc.rootVisualElement : null;
            if (_root == null) return;
            _root.Clear();
            _root.pickingMode = PickingMode.Ignore;
            _root.style.flexGrow = 1f;
            _root.style.display = DisplayStyle.None;
        }

        private void OnDisable() { if (Open) Close(); }
        private void OnDestroy() { if (Open) Close(); }

        // ------------------------------------------------------------------ open and shut

        private static bool Online => NetSession.Instance != null && NetSession.Instance.Online;

        /// <summary>True if the first scene of the build is the main menu, so there is one to go back to.</summary>
        private static bool HasMainMenu => SceneManager.sceneCountInBuildSettings > 0
            && Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(0)) == MainMenu.SceneName;

        private void OpenMenu()
        {
            if (Open || _root == null) return;
            Open = true;
            if (_player == null) _player = FindFirstObjectByType<PlayerRig>();

            // The HUD reads the mouse itself, and would work a door or a switch under the pointer when a menu row is
            // clicked. It is put to sleep while the menu is up (what it has drawn stays on screen).
            _hud = FindFirstObjectByType<BreakerHud>();
            _hudWasOn = _hud != null && _hud.enabled;
            if (_hudWasOn) _hud.enabled = false;
            HudShown(false);                           // the pause menu hides the HUD (design/quick-specs/ui-overhaul-2026-12-07.md)

            _stoppedTime = !Online;
            _job = null;
            _jobWasOn = false;
            if (_stoppedTime)
            {
                _timeBefore = Time.timeScale;
                Time.timeScale = 0f;
                // The job reads keys of its own (the winch) and draws a panel of its own: both rest with the game.
                _job = FindFirstObjectByType<DeliveryGame>();
                _jobWasOn = _job != null && _job.enabled;
                if (_jobWasOn) _job.enabled = false;
            }
            _root.style.display = DisplayStyle.Flex;
            Rebuild();
            ShowPause();
            _nav.Reset();
        }

        private void Close()
        {
            if (!Open) return;
            Open = false;
            if (_root != null) _root.style.display = DisplayStyle.None;
            if (_stoppedTime) Time.timeScale = _timeBefore > 0f ? _timeBefore : 1f;
            _stoppedTime = false;
            if (_jobWasOn && _job != null) _job.enabled = true;
            if (_hudWasOn && _hud != null) _hud.enabled = true;
            HudShown(true);
            if (_player != null)
            {
                _player.FreeCursor = false;
                Released?.SetValue(_player, false);
            }
        }

        /// <summary>Show or hide everything the HUD has drawn (its document).</summary>
        private void HudShown(bool on)
        {
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            if (doc != null && doc.rootVisualElement != null) doc.rootVisualElement.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Rebuild()
        {
            _host = MenuUi.Frame(_root, true, MenuUi.T("menu.paused"), null);
            if (Online) _root.Add(Banner());
            _status = Status();
            _root.Add(_status);
        }

        private void Show(MenuScreen screen, bool status = false)
        {
            _screen = screen;
            _host.Clear();
            _host.Add(screen.Root);
            if (_status != null) _status.style.display = status ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Online, an amber banner across the top: the game is not stopped.</summary>
        private static VisualElement Banner()
        {
            var box = UiKit.Box();
            box.pickingMode = PickingMode.Ignore;
            box.style.position = Position.Absolute;
            box.style.left = 0f; box.style.right = 0f; box.style.top = 54f;
            box.style.alignItems = Align.Center;
            Label l = UiKit.Text(MenuUi.T("menu.online"), 24f, UiTheme.Amber, UiKit.Face.CondSemi, 0.06f);
            l.style.paddingLeft = 20f; l.style.paddingRight = 20f; l.style.paddingTop = 6f; l.style.paddingBottom = 6f;
            UiKit.Border(l, 2f, UiTheme.Amber);
            l.style.backgroundColor = new Color(0.08f, 0.06f, 0.02f, 0.9f);
            box.Add(l);
            return box;
        }

        private static string Hour(float h)
        {
            int m = Mathf.FloorToInt(((h % 24f) + 24f) % 24f * 60f);
            return $"{m / 60:00}:{m % 60:00}";
        }

        /// <summary>The status panel, right: the time, the money, what is on the truck, the vehicle, when it was last saved.</summary>
        private VisualElement Status()
        {
            var panel = UiKit.Box(544f);
            panel.pickingMode = PickingMode.Ignore;
            panel.style.position = Position.Absolute;
            panel.style.right = 96f; panel.style.top = 200f;
            panel.style.backgroundColor = new Color(21f / 255f, 21f / 255f, 15f / 255f, 0.92f);
            panel.style.borderTopWidth = 3f; panel.style.borderTopColor = UiTheme.Amber;
            UiKit.Pad(panel, 28f, 14f);
            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            DeliveryGame job = _job != null ? _job : FindFirstObjectByType<DeliveryGame>();
            void Line(string key, string value)
            {
                VisualElement row = UiKit.Row();
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.minHeight = 52f;
                row.style.borderBottomWidth = 1f; row.style.borderBottomColor = UiTheme.Line;
                row.Add(UiKit.Caps(MenuUi.T(key), UiTheme.Muted));
                Label v = UiKit.Text(value, 20f, UiTheme.Paper, UiKit.Face.MonoMedium);
                v.style.marginLeft = 16f;
                v.style.flexShrink = 1f;
                v.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(v);
                panel.Add(row);
            }
            if (clock != null) Line("status.time", Hour(clock.Hours));
            if (job != null)
            {
                Line("status.money", job.Money.ToString("N0"));
                VehicleCargo cargo = job.Cargo;
                Line("status.load", cargo != null && cargo.Type != null ? UiKit.Clip(cargo.What, 28) : MenuUi.T("status.nothing"));
                Line("status.vehicle", job.Truck != null ? job.TruckName.ToUpperInvariant() : MenuUi.T("status.on_foot"));
            }
            Line("status.saved", GameSave.LastGameHours >= 0f ? Hour(GameSave.LastGameHours) : MenuUi.T("status.never"));
            return panel;
        }

        private void ShowPause()
        {
            var s = new MenuScreen(null, null) { Back = Close };
            s.Add(MenuUi.T("menu.resume"), Close);
            // In a truck that has a job to answer to, the truck can be fetched back, at a price.
            VehicleRecovery recovery = _player != null && _player.Driving && _player.Current != null ? _player.Current.GetComponent<VehicleRecovery>() : null;
            if (recovery != null && !VehicleRecovery.Busy) s.Add($"{MenuUi.T("menu.recover")}   -{recovery.Cost}", () => { Close(); recovery.Recover(_job); });
            NetSession session = NetSession.Instance;
            if (session != null && session.Hosting && session.CrewHold) s.Add(MenuUi.T("menu.start_without"), () => { session.StartWithoutOthers(); Close(); });
            s.Add(MenuUi.T("menu.settings"), () => ShowSettings(0, 0));
            if (HasMainMenu) s.Add(MenuUi.T("menu.main_menu"), ShowLeave);
            s.Add(MenuUi.T("menu.quit"), Quit);
            s.Select(0);
            Show(s, true);
        }

        /// <summary>The main menu asks first: what is not saved is lost.</summary>
        private void ShowLeave()
        {
            var s = new MenuScreen(MenuUi.T("menu.leave"), MenuUi.T("menu.leave.how")) { Back = ShowPause };
            s.Add(MenuUi.T("menu.stay"), ShowPause);
            s.Add(MenuUi.T("menu.main_menu"), ToMainMenu);
            s.Select(0);
            Show(s, true);
        }

        private void ShowControls(int page)
        {
            Show(MenuUi.ControlsPage(page, () => ShowSettings(2, 1), ShowControls));
        }

        private void ShowSettings(int tab, int selected)
        {
            MenuScreen s = null;
            s = MenuUi.Settings(tab, ShowPause, () => { int at = s.Selected; Rebuild(); ShowSettings(s.Tab, at); }, t => ShowSettings(t, 0), () => ShowControls(0));
            s.Select(selected);
            Show(s);
        }

        /// <summary>For the screenshot run (<see cref="UiShots"/>): open, ask about the main menu, shut.</summary>
        internal void Shot(string what)
        {
            if (what == "open") OpenMenu();
            else if (what == "leave") ShowLeave();
            else Close();
        }

        private void ToMainMenu()
        {
            Close();
            Time.timeScale = 1f;
            SceneManager.LoadScene(0, LoadSceneMode.Single);
        }

        private void Quit()
        {
            Close();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            bool toggle = gp != null && gp.startButton.wasPressedThisFrame;
            if (!Open)
            {
                if (DemoEnding.Running) return;          // the credits are rolling: no pause menu over them
                if (toggle || (kb != null && kb.escapeKey.wasPressedThisFrame)) OpenMenu();
                return;                 // the key that opened it is not also read as "back"
            }
            if (toggle) { Close(); return; }
            if (_player != null) _player.FreeCursor = true;
            _nav.Step(_screen);
            // Shut by Escape this frame: PlayerRig saw the same key and let the pointer go again; take it back.
            if (!Open && _player != null) Released?.SetValue(_player, false);
        }

        private void LateUpdate()
        {
            if (!Open) return;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }
    }
}
