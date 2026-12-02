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
        private VisualElement _root, _host;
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
            if (_player != null)
            {
                _player.FreeCursor = false;
                Released?.SetValue(_player, false);
            }
        }

        private void Rebuild()
        {
            _host = MenuUi.Frame(_root, true, MenuUi.T("menu.paused"), Online ? MenuUi.T("menu.online") : null);
        }

        private void Show(MenuScreen screen)
        {
            _screen = screen;
            _host.Clear();
            _host.Add(screen.Root);
        }

        private void ShowPause()
        {
            var s = new MenuScreen(MainMenu.ReadableName(SceneManager.GetActiveScene().name), null) { Back = Close };
            s.Add(MenuUi.T("menu.resume"), Close);
            // In a truck that has a job to answer to, the truck can be fetched back, at a price.
            VehicleRecovery recovery = _player != null && _player.Driving && _player.Current != null ? _player.Current.GetComponent<VehicleRecovery>() : null;
            if (recovery != null && !VehicleRecovery.Busy) s.Add($"{MenuUi.T("menu.recover")}   -{recovery.Cost}", () => { Close(); recovery.Recover(_job); });
            NetSession session = NetSession.Instance;
            if (session != null && session.Hosting && session.CrewHold) s.Add(MenuUi.T("menu.start_without"), () => { session.StartWithoutOthers(); Close(); });
            s.Add(MenuUi.T("menu.settings"), () => ShowSettings(0));
            if (HasMainMenu) s.Add(MenuUi.T("menu.main_menu"), ToMainMenu);
            s.Add(MenuUi.T("menu.quit"), Quit);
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
            s = MenuUi.Settings(ShowPause, () => { int at = s.Selected; Rebuild(); ShowSettings(at); }, () => ShowControls(0));
            s.Select(selected);
            Show(s);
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
