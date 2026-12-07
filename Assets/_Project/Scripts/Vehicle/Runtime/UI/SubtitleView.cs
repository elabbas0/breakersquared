using Breaker.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Subtitles (H6 and P8, design/quick-specs/ui-overhaul-2026-12-07.md): what <see cref="Subtitle"/> says, centred,
    /// at most 1100 px wide, its bottom edge 96 px above the bottom of the screen, 32 px (S/M/L/XL in the settings) on a
    /// plate as solid as the settings say. A named speaker goes first, bold, in their colour: Marta in radio blue,
    /// anyone else amber. With the phone up the line moves left of it (right edge at x 1180). Never covered.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SubtitleView : MonoBehaviour
    {
        private UIDocument _doc;
        private VisualElement _box, _plate;
        private Label _line;
        private string _shown;
        private int _size = -1;
        private float _k;

        private void OnEnable() => _doc = GetComponent<UIDocument>();

        private void Build()
        {
            _box = UiKit.Box();
            _box.style.position = Position.Absolute;
            _box.style.left = 96f; _box.style.right = 96f; _box.style.bottom = 96f;
            _box.style.alignItems = Align.Center;
            _plate = UiKit.Plate(18f, 8f);
            _plate.style.maxWidth = 1100f;
            _line = UiKit.Text("", 32f, UiTheme.Paper, UiKit.Face.Cond);
            _line.style.whiteSpace = WhiteSpace.Normal;
            _line.style.unityTextAlign = TextAnchor.MiddleCenter;
            _line.enableRichText = true;
            _line.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.6f), offset = new Vector2(0f, 1f), blurRadius = 2f };
            _plate.Add(_line);
            _box.Add(_plate);
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        private void LateUpdate()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            if (_box == null) Build();
            if (_box.parent != root) root.Add(_box);
            _box.BringToFront();

            bool on = Subtitle.Showing && !DemoEnding.Running;
            _k = UiKit.Fade(_k, on, Time.unscaledDeltaTime, 0.1f, 0.2f);
            UiKit.Show(_box, _k, Vector2.zero);
            if (_k <= 0f) return;

            if (_size != UiTheme.SubtitleSize) { _size = UiTheme.SubtitleSize; _line.style.fontSize = UiTheme.Size(UiTheme.SubtitlePx[_size]); }
            Color plate = UiTheme.Plate;
            plate.a = UiTheme.HighContrast ? 0.95f : UiTheme.SubtitleBackground;
            _plate.style.backgroundColor = plate;
            bool phone = Phone.Instance != null && Phone.Instance.Out;
            float w = root.resolvedStyle.width;
            _box.style.right = phone && !float.IsNaN(w) ? w * (1f - 1180f / 1920f) : 96f;      // clear of the handset in the right third

            if (!on) return;
            string speaker = Subtitle.Speaker, text = Subtitle.Text;
            string want = speaker.Length > 0
                ? $"<color=#{Hex(speaker.ToUpperInvariant().Contains("MARTA") ? UiTheme.Blue : UiTheme.Amber)}><b>{speaker.ToUpperInvariant()}:</b></color> {text}"
                : text;
            if (want != _shown) { _shown = want; _line.text = want; }
        }

        private void OnDestroy() => _box?.RemoveFromHierarchy();
    }
}
