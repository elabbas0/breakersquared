using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The card at the end of a day's work (design/quick-specs/ui-overhaul-2026-12-07.md): a paper ledger 900 wide in
    /// the typewriter face, the day's name, three stars each with the goal it stands for, the lines of what it took
    /// under a dashed rule, and what it earned under a double one. The lines come up <see cref="LineEvery"/> s apart
    /// (any key shows them all); once all are up and the card has stood <see cref="HoldAtLeast"/> s, any key, the
    /// pad's A or a click takes it away. It stands over the game without stopping it.
    /// </summary>
    public sealed class DayResults : MonoBehaviour
    {
        public const float LineEvery = 0.3f, HoldAtLeast = 2f;
        private static readonly Color Rust = new Color(0xC9 / 255f, 0x67 / 255f, 0x2E / 255f), Rule = new Color(0xA9 / 255f, 0x9F / 255f, 0x84 / 255f);

        private VisualElement _card;
        private readonly List<VisualElement> _reveal = new List<VisualElement>();
        private float _shownAt;
        private int _shown;
        private bool _clicked;
        private static int _open;

        /// <summary>True while a results card is on screen: the job HUD stands aside for it.</summary>
        public static bool Open => _open > 0;

        private void Awake() => _open++;

        private Action _closed;

        /// <summary>A star, painted (the faces have no star in them): filled in rust when won, an outline when not.</summary>
        private sealed class Star : VisualElement
        {
            public Star(float size, bool won)
            {
                pickingMode = PickingMode.Ignore;
                style.width = size; style.height = size;
                generateVisualContent += ctx =>
                {
                    Painter2D p = ctx.painter2D;
                    float r = size * 0.5f, inner = r * 0.42f;
                    Vector2 c = new Vector2(r, r * 1.04f);
                    p.BeginPath();
                    for (int k = 0; k < 10; k++)
                    {
                        float a = (-90f + k * 36f) * Mathf.Deg2Rad, rr = k % 2 == 0 ? r * 0.98f : inner;
                        Vector2 pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr;
                        if (k == 0) p.MoveTo(pt); else p.LineTo(pt);
                    }
                    p.ClosePath();
                    if (won) { p.fillColor = Rust; p.Fill(); }
                    else { p.strokeColor = UiTheme.NoteFaded; p.lineWidth = Mathf.Max(1.5f, size * 0.05f); p.lineJoin = LineJoin.Round; p.Stroke(); }
                };
            }
        }

        private static Label Type(string text, float px, Color colour) => UiKit.Text(text, px, colour, UiKit.Face.Typewriter);

        private static VisualElement LedgerLine(string label, string value, bool net)
        {
            VisualElement row = UiKit.Row();
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.paddingTop = net ? 12f : 8f; row.style.paddingBottom = net ? 10f : 8f;
            if (net)
            {
                row.style.marginTop = 6f;
                row.style.borderTopWidth = 4f; row.style.borderTopColor = UiTheme.NoteInk;      // the double rule: a thick one ...
                var thin = UiKit.Box(-1f, 1f, UiTheme.NotePaper);                               // ... split by a paper line
                thin.style.position = Position.Absolute; thin.style.left = 0f; thin.style.right = 0f; thin.style.top = -3f;
                row.Add(thin);
            }
            else
            {
                row.style.borderBottomWidth = 1f; row.style.borderBottomColor = Rule;      // UI Toolkit has no dashed border: a fine rule
            }
            row.Add(Type(label, net ? 30f : 24f, UiTheme.NoteInk));
            row.Add(Type(value, net ? 30f : 24f, UiTheme.NoteInk));
            return row;
        }

        /// <summary>
        /// Put the card up. <paramref name="goals"/> are the three stars' goals, in order, and whether each was met;
        /// <paramref name="ledger"/> the lines of what the day took; <paramref name="net"/> the bottom line (what it
        /// earned). <paramref name="closed"/>, if given, is called once the card has been dismissed.
        /// </summary>
        public static void Show(string title, (string goal, bool met)[] goals, (string label, string value)[] ledger, (string label, string value) net, Action closed = null)
        {
            BreakerHud hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = hud != null ? hud.GetComponent<UIDocument>() : null;
            if (doc == null || doc.rootVisualElement == null) return;
            var results = new GameObject("DayResults").AddComponent<DayResults>();

            var holder = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Position });
            holder.style.alignItems = Align.Center;
            holder.style.justifyContent = Justify.Center;
            holder.style.backgroundColor = new Color(0f, 0f, 0f, UiTheme.HighContrast ? 0.8f : 0.55f);
            holder.RegisterCallback<ClickEvent>(_ => results._clicked = true);

            var card = UiKit.Box(900f);
            card.style.backgroundColor = UiTheme.NotePaper;
            card.style.paddingLeft = 72f; card.style.paddingRight = 72f; card.style.paddingTop = 56f; card.style.paddingBottom = 48f;
            card.style.maxHeight = Length.Percent(92f);

            Label head = UiKit.Text(title, 64f, UiTheme.NoteInk, UiKit.Face.CondBold, 0.01f);
            head.style.whiteSpace = WhiteSpace.Normal;
            card.Add(head);
            VisualElement stars = UiKit.Row();
            stars.style.marginTop = 10f; stars.style.marginBottom = 14f;
            foreach ((string goal, bool met) g in goals)
            {
                var s = new Star(64f, g.met);
                s.style.marginRight = 12f;
                stars.Add(s);
            }
            card.Add(stars);
            foreach ((string goal, bool met) g in goals)
            {
                VisualElement row = UiKit.Row();
                row.style.marginTop = 6f;
                var s = new Star(22f, g.met);
                s.style.marginRight = 12f;
                row.Add(s);
                row.Add(Type(g.goal, 22f, g.met ? UiTheme.NoteInk : UiTheme.NoteFaded));
                card.Add(row);
                results._reveal.Add(row);
            }
            var gap = UiKit.Box(-1f, 22f);
            card.Add(gap);
            foreach ((string label, string value) l in ledger)
            {
                VisualElement row = LedgerLine(l.label, l.value, false);
                card.Add(row);
                results._reveal.Add(row);
            }
            VisualElement bottom = LedgerLine(net.label, net.value, true);
            card.Add(bottom);
            results._reveal.Add(bottom);

            VisualElement foot = UiKit.Row();
            foot.style.marginTop = 28f;
            foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(UiKit.Hint(MenuUi.T("menu.continue"), UiTheme.NoteInk, UiKit.Key("ANY KEY", "A")));
            card.Add(foot);
            results._reveal.Add(foot);

            holder.Add(card);
            doc.rootVisualElement.Add(holder);
            foreach (VisualElement e in results._reveal) e.style.opacity = 0f;
            results._card = holder;
            results._shownAt = Time.unscaledTime;
            results._closed = closed;
        }

        private void Update()
        {
            _card.BringToFront();
            float age = Time.unscaledTime - _shownAt;
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            bool pressed = _clicked || (kb != null && kb.anyKey.wasPressedThisFrame) || (gp != null && gp.buttonSouth.wasPressedThisFrame);
            _clicked = false;

            int due = UiTheme.ReducedMotion ? _reveal.Count : Mathf.Min(_reveal.Count, Mathf.FloorToInt(age / LineEvery) + 1);
            if (pressed && _shown < _reveal.Count && age > 0.2f) { due = _reveal.Count; pressed = false; }      // a key shows them all first
            while (_shown < due) _reveal[_shown++].style.opacity = 1f;

            if (!pressed || _shown < _reveal.Count || age < HoldAtLeast) return;
            _card.RemoveFromHierarchy();
            Destroy(gameObject);
            Action closed = _closed;
            _closed = null;
            closed?.Invoke();
        }

        private void OnDestroy()
        {
            _open = Mathf.Max(0, _open - 1);
            _card?.RemoveFromHierarchy();
        }
    }
}
