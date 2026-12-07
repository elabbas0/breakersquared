using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The save indicator (F8, design/quick-specs/ui-overhaul-2026-12-07.md): when <see cref="GameSave"/> writes the
    /// progress, a turning tyre mark and SAVING bottom right for at least <see cref="MinShow"/> s, then a green tick and
    /// SAVED for <see cref="TickShow"/> s. Stays up over everything but the ending. Lives on the HUD's object.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SaveIndicator : MonoBehaviour
    {
        public float MinShow = 1.2f, TickShow = 0.8f;

        private UIDocument _doc;
        private VisualElement _box, _icon;
        private Label _word;
        private float _since = -1f, _spin, _k;

        private void OnEnable() { _doc = GetComponent<UIDocument>(); GameSave.Saved += Saved; }
        private void OnDisable() => GameSave.Saved -= Saved;
        private void Saved() { if (_since < 0f || _since > MinShow) _since = 0f; }

        private void Build()
        {
            _box = UiKit.Row();
            _box.style.position = Position.Absolute;
            _box.style.right = 96f; _box.style.bottom = 54f;
            _box.style.height = 32f;
            _icon = UiKit.Box(22f, 22f);
            _icon.generateVisualContent += Paint;
            _icon.style.marginRight = 8f;
            _box.Add(_icon);
            _word = UiKit.Caps("SAVING", UiTheme.Paper);
            _word.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.7f), offset = new Vector2(0f, 1f), blurRadius = 2f };
            _box.Add(_word);
        }

        private bool Ticked => _since >= MinShow;

        private void Paint(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            Vector2 c = new Vector2(11f, 11f);
            if (Ticked)
            {
                p.strokeColor = UiTheme.Green; p.lineWidth = 3f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                p.BeginPath(); p.MoveTo(new Vector2(4f, 11.5f)); p.LineTo(new Vector2(9f, 16.5f)); p.LineTo(new Vector2(18f, 5.5f)); p.Stroke();
                return;
            }
            // A tyre: a treaded ring turning once a second, and the hub.
            p.strokeColor = UiTheme.Paper; p.lineWidth = 3f;
            for (int k = 0; k < 8; k++)
            {
                float a = _spin + k * 45f;
                p.BeginPath(); p.Arc(c, 8f, Angle.Degrees(a), Angle.Degrees(a + 26f)); p.Stroke();
            }
            p.fillColor = UiTheme.Paper;
            p.BeginPath(); p.Arc(c, 3f, Angle.Degrees(0f), Angle.Degrees(360f)); p.Fill();
        }

        private void Update()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            if (_box == null) Build();
            if (_box.parent != root) root.Add(_box);
            _box.BringToFront();
            float dt = Time.unscaledDeltaTime;
            bool on = _since >= 0f && _since < MinShow + TickShow && !DemoEnding.Running;
            if (_since >= 0f) _since += dt;
            if (_since > MinShow + TickShow + 1f) _since = -1f;
            _k = UiKit.Fade(_k, on, dt);
            UiKit.Show(_box, _k, Vector2.zero);
            if (_k <= 0f) return;
            _word.text = Ticked ? "SAVED" : "SAVING";
            _word.style.color = Ticked ? UiTheme.Green : UiTheme.Paper;
            if (!UiTheme.ReducedMotion) _spin = (_spin + dt * 360f) % 360f;
            _icon.MarkDirtyRepaint();
        }

        private void OnDestroy() => _box?.RemoveFromHierarchy();
    }
}
