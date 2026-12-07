using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The end of the demo, after day one's results card: the picture fades to black, the game's time and sound stop.
    /// Then (design/quick-specs/ui-overhaul-2026-12-07.md, F8 end board) on the left END OF DEMO, THANKS FOR DRIVING.
    /// in 112 px, the credits' opening words and the day's figures; on the right the credits roll up a 744 px column.
    /// Holding Space (the pad's A) rolls them <see cref="FastFactor"/>× faster; Escape (B) goes to their end; at the end
    /// a key goes back to the main menu. Spec of the sequence: design/quick-specs/ending-and-breakage-2026-12-06.md.
    /// <para>The credits are <c>Resources/Credits/credits.txt</c>: a <c>## </c> line is a title, a <c># </c> line a
    /// role, <c>[fmod]</c> the FMOD logo, an empty line a gap, anything else a name. Everything before the second
    /// <c>## </c> is the opening: its plain lines are said on the left, under the thanks.</para>
    /// </summary>
    public sealed class DemoEnding : MonoBehaviour
    {
        [Tooltip("Seconds the picture takes to fade to black before the credits.")]
        public float FadeSeconds = 2f;
        [Tooltip("How fast the credits roll up (reference pixels per second).")]
        public float ScrollSpeed = 42f;
        [Tooltip("How many times faster they roll while Space (A) is held.")]
        public float FastFactor = 4f;
        [Tooltip("Seconds into the roll before a key may skip to its end.")]
        public float SkipAfter = 1.5f;

        /// <summary>True while the ending is on screen: the pause menu stays shut.</summary>
        public static bool Running { get; private set; }

        /// <summary>1 normally; fades to 0 as the ending fades out, for the sound that plays outside Unity's mixer (the FMOD engines).</summary>
        public static float Hush { get; private set; } = 1f;

        private VisualElement _shade, _page, _window, _roll, _hints;
        private float _started, _rolling = -1f, _top;
        private bool _done, _left, _paused, _hintsPad;
        private float _timeBefore = 1f;

        /// <summary>Start the ending (once; a second call while it runs does nothing).</summary>
        public static void Play()
        {
            if (Running) return;
            BreakerHud hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = hud != null ? hud.GetComponent<UIDocument>() : null;
            if (doc == null || doc.rootVisualElement == null) { ToMenu(); return; }
            var ending = new GameObject("DemoEnding").AddComponent<DemoEnding>();
            ending.Build(doc.rootVisualElement);
        }

        private static string[] CreditLines()
        {
            TextAsset file = Resources.Load<TextAsset>("Credits/credits");
            string text = file != null ? file.text : "## THANKS FOR PLAYING";
            return text.Replace("\r", "").Split('\n');
        }

        private void Build(VisualElement parent)
        {
            Running = true;
            _started = Time.unscaledTime;
            _shade = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _shade.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _shade.style.overflow = Overflow.Hidden;
            parent.Add(_shade);

            _page = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _page.style.opacity = 0f;
            _shade.Add(_page);

            string[] lines = CreditLines();
            int opening = 0, titles = 0;
            var said = new List<string>();
            for (; opening < lines.Length; opening++)
            {
                string l = lines[opening].TrimEnd();
                if (l.StartsWith("## ") && ++titles == 2) break;
                if (l.Length > 0 && !l.StartsWith("#") && l != "[fmod]") said.Add(l);
            }
            if (titles < 2) { opening = 0; said.Clear(); }        // no opening block: the whole file rolls

            // ---- left: the thanks, the opening words, the day in figures
            var left = UiKit.Box(860f);
            left.style.position = Position.Absolute;
            left.style.left = 96f; left.style.top = 200f;
            left.Add(UiKit.Caps(MenuUi.T("end.label"), UiTheme.Amber, 16f));
            Label thanks = UiKit.Text(MenuUi.T("end.thanks"), 112f, UiTheme.Paper, UiKit.Face.CondBold, 0.01f);
            thanks.style.whiteSpace = WhiteSpace.Normal;
            thanks.style.marginTop = 8f;
            left.Add(thanks);
            if (said.Count > 0)
            {
                Label line = UiKit.Text(string.Join(" ", said), 26f, UiTheme.Soft, UiKit.Face.Body);
                line.style.whiteSpace = WhiteSpace.Normal;
                line.style.marginTop = 12f;
                left.Add(line);
            }
            left.Add(Figures());
            _page.Add(left);

            // ---- right: the credits roll in their column
            _window = new VisualElement { pickingMode = PickingMode.Ignore };
            _window.style.position = Position.Absolute;
            _window.style.left = 1080f; _window.style.width = 744f; _window.style.top = 54f; _window.style.bottom = 130f;
            _window.style.overflow = Overflow.Hidden;
            _page.Add(_window);
            _roll = new VisualElement { pickingMode = PickingMode.Ignore };
            _roll.style.position = Position.Absolute;
            _roll.style.left = 0f; _roll.style.right = 0f;
            for (int i = opening; i < lines.Length; i++) _roll.Add(Line(lines[i].TrimEnd()));
            _window.Add(_roll);

            _hints = UiKit.Row();
            _hints.style.position = Position.Absolute;
            _hints.style.left = 96f; _hints.style.bottom = 54f;
            _page.Add(_hints);
            Hints();
        }

        /// <summary>The day in figures: money, runs, drivers lost.</summary>
        private static VisualElement Figures()
        {
            var grid = UiKit.Row();
            grid.style.marginTop = 48f;
            grid.style.flexWrap = Wrap.Wrap;
            DeliveryGame job = FindFirstObjectByType<DeliveryGame>();
            void Figure(string caption, string value)
            {
                var cell = UiKit.Box(260f);
                cell.style.marginBottom = 20f;
                cell.style.paddingTop = 10f;
                cell.style.borderTopWidth = 1f; cell.style.borderTopColor = UiTheme.Line;
                cell.Add(UiKit.Caps(caption, UiTheme.Muted));
                cell.Add(UiKit.Text(value, 44f, UiTheme.Paper, UiKit.Face.MonoMedium));
                grid.Add(cell);
            }
            if (job != null)
            {
                Figure(MenuUi.T("status.money"), job.Money.ToString("N0"));
                Figure(MenuUi.T("end.runs"), job.Runs.ToString());
            }
            Figure(MenuUi.T("end.lost"), (PlayerCondition.Instance != null ? PlayerCondition.Instance.Deaths : 0).ToString());
            return grid;
        }

        private static VisualElement Line(string line)
        {
            if (line.Length == 0) return UiKit.Box(-1f, 26f);
            if (line == "[fmod]")
            {
                Texture2D logo = Resources.Load<Texture2D>("Credits/fmod_logo");
                if (logo == null) return UiKit.Text("FMOD", 32f, UiTheme.Paper, UiKit.Face.CondSemi);
                var img = new VisualElement { pickingMode = PickingMode.Ignore };
                float w = 260f;
                img.style.width = w;
                img.style.height = w * logo.height / Mathf.Max(1f, logo.width);
                img.style.backgroundImage = new StyleBackground(logo);
                img.style.marginTop = 6f; img.style.marginBottom = 10f;
                return img;
            }
            Label l;
            if (line.StartsWith("## "))
            {
                l = UiKit.Text(line.Substring(3), 56f, UiTheme.Paper, UiKit.Face.CondBold, 0.02f);
                l.style.marginTop = 10f; l.style.marginBottom = 18f;
            }
            else if (line.StartsWith("# "))
            {
                l = UiKit.Text(line.Substring(2), 22f, UiTheme.Muted, UiKit.Face.Cond, 0.08f);
                l.style.marginBottom = 4f;
            }
            else
            {
                l = UiKit.Text(line, 32f, UiTheme.Paper, UiKit.Face.CondSemi);
                l.style.marginTop = 2f;
            }
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        private void Hints()
        {
            UiKit.Poll();
            _hintsPad = UiKit.PadUsed;
            _hints.Clear();
            Color c = UiTheme.Soft;
            if (!_done)
            {
                _hints.Add(UiKit.Hint(MenuUi.T("end.faster"), c, _hintsPad ? "A" : "SPACE"));
                _hints.Add(UiKit.Hint(MenuUi.T("end.skip"), c, _hintsPad ? "B" : "ESC"));
            }
            else _hints.Add(UiKit.Hint(MenuUi.T("menu.main_menu"), c, _hintsPad ? "A" : "ANY KEY"));
        }

        private static bool AnyKey()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame)
                || (gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.startButton.wasPressedThisFrame));
        }

        private static bool Skip()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            return (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && (gp.buttonEast.wasPressedThisFrame || gp.startButton.wasPressedThisFrame));
        }

        private static bool Held()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            return (kb != null && kb.spaceKey.isPressed) || (gp != null && gp.buttonSouth.isPressed);
        }

        private void Update()
        {
            if (_left) return;
            _shade.BringToFront();
            float t = Time.unscaledTime - _started;

            // The fade: the picture goes to black, then time and sound stop.
            if (_rolling < 0f)
            {
                float k = FadeSeconds > 0f ? Mathf.Clamp01(t / FadeSeconds) : 1f;
                _shade.style.backgroundColor = new Color(0.03f, 0.03f, 0.024f, k);
                AudioListener.volume = GameSettings.MasterVolume * (1f - k);
                Hush = 1f - k;
                if (k < 1f) return;
                _timeBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                _paused = true;
                AudioListener.volume = GameSettings.MasterVolume;
                _rolling = Time.unscaledTime;
                _top = float.NaN;
            }
            float since = Time.unscaledTime - _rolling;
            _page.style.opacity = UiTheme.ReducedMotion ? 1f : Mathf.Clamp01(since / 0.6f);
            UiKit.Poll();
            if (UiKit.PadUsed != _hintsPad) Hints();

            float height = _window.layout.height, rollHeight = _roll.layout.height;
            if (float.IsNaN(height) || float.IsNaN(rollHeight) || height <= 0f || rollHeight <= 0f) return;   // not laid out yet
            if (float.IsNaN(_top)) _top = height;

            float end = Mathf.Min(0f, height - rollHeight);          // the last line at the bottom of the column, or the whole roll at its top
            if (!_done)
            {
                _top -= ScrollSpeed * (Held() ? FastFactor : 1f) * Time.unscaledDeltaTime;
                bool skip = since > SkipAfter && Skip();
                if (_top <= end || skip)
                {
                    _top = end;
                    _done = true;
                    Hints();
                    _roll.style.top = _top;
                    return;                                   // the key that skipped is not also the key that leaves
                }
            }
            _roll.style.top = _top;
            if (_done && AnyKey()) Leave();
        }

        private void Leave()
        {
            _left = true;
            ToMenu();
        }

        private static void ToMenu()
        {
            Running = false;
            Hush = 1f;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = GameSettings.MasterVolume;
            SceneManager.LoadScene(0, LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            if (!_left)
            {
                Running = false;
                Hush = 1f;
                if (_paused) { Time.timeScale = _timeBefore; AudioListener.pause = false; }
                AudioListener.volume = GameSettings.MasterVolume;
            }
            _shade?.RemoveFromHierarchy();
        }
    }
}
