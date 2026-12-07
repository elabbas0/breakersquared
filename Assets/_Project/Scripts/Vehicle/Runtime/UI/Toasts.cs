using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Short news (H7, design/quick-specs/ui-overhaul-2026-12-07.md): what <see cref="News"/> posts, as plates 360×64
    /// stacked down from y 300 at the right edge of the safe area, three at most. A queue of eight waits behind them,
    /// money first, then jobs, then finds; the same news again adds a count instead of a second toast. While the phone is
    /// up, or a card or the ending is on screen, nothing new comes up. Lives on the HUD's object (<see cref="BreakerHud"/>).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class Toasts : MonoBehaviour
    {
        [Tooltip("Seconds a toast stays when its news does not say (money: MoneyHold).")]
        public float Hold = 3.5f, MoneyHold = 4f;
        [Tooltip("Seconds to come in and to go.")]
        public Vector2 Fades = new Vector2(0.2f, 0.3f);
        public int MaxShown = 3, MaxQueued = 8;

        private sealed class Item
        {
            public News.Kind Kind;
            public string Label, Title;
            public int Count = 1;
            public float Hold, Age, K;
            public bool Leaving;
            public VisualElement Root;
            public Label Title_, Count_;
        }

        private readonly List<Item> _queue = new List<Item>(), _shown = new List<Item>();
        private UIDocument _doc;
        private BreakerHud _hud;
        private VisualElement _column;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            _hud = GetComponent<BreakerHud>();
            News.Posted += Add;
        }

        private void OnDisable() => News.Posted -= Add;

        private void Add(News.Kind kind, string label, string title, float seconds)
        {
            float hold = Mathf.Max(seconds, kind == News.Kind.Money ? MoneyHold : Hold);
            foreach (Item s in _shown)
                if (!s.Leaving && s.Kind == kind && s.Label == label && s.Title == title) { s.Count++; s.Age = 0f; s.Hold = hold; Draw(s); return; }
            foreach (Item q in _queue)
                if (q.Kind == kind && q.Label == label && q.Title == title) { q.Count++; return; }
            _queue.Add(new Item { Kind = kind, Label = label, Title = title, Hold = hold });
            // Most important first; among equals, oldest first.
            _queue.Sort((a, b) => a.Kind.CompareTo(b.Kind));
            if (_queue.Count > MaxQueued) _queue.RemoveAt(_queue.Count - 1);      // the least important, newest, goes
        }

        private static Color KindColour(News.Kind k, string label) =>
            k == News.Kind.Money ? (label == "CHARGED" ? UiTheme.RedLight : UiTheme.Green) : k == News.Kind.Found ? UiTheme.BlueLight : UiTheme.AmberLight;

        private VisualElement Build(Item it)
        {
            var plate = UiKit.Plate(14f, 0f);
            plate.style.width = 360f; plate.style.height = 64f;
            plate.style.flexDirection = FlexDirection.Row;
            plate.style.alignItems = Align.Center;
            plate.style.marginBottom = 8f;
            Color c = KindColour(it.Kind, it.Label);
            // The mark: a square for money, a diamond for a job, a dot for a find (shape and word, never colour alone).
            VisualElement mark = UiKit.Box(12f, 12f, c);
            if (it.Kind == News.Kind.Job) mark.style.rotate = new Rotate(45f);
            if (it.Kind == News.Kind.Found) UiKit.Border(mark, 0f, c, 6f);
            mark.style.marginLeft = 2f; mark.style.marginRight = 14f;
            plate.Add(mark);
            var words = UiKit.Box();
            words.style.flexGrow = 1f; words.style.flexShrink = 1f; words.style.minWidth = 0f;
            words.Add(UiKit.Caps(it.Label, c));
            it.Title_ = UiKit.Text("", 24f, UiTheme.Paper, UiKit.Face.CondSemi);
            it.Title_.style.overflow = Overflow.Hidden;
            it.Title_.style.textOverflow = TextOverflow.Ellipsis;
            it.Title_.style.whiteSpace = WhiteSpace.NoWrap;
            words.Add(it.Title_);
            plate.Add(words);
            it.Count_ = UiKit.Text("", 18f, UiTheme.Muted, UiKit.Face.MonoMedium);
            it.Count_.style.marginLeft = 10f;
            plate.Add(it.Count_);
            it.Root = plate;
            Draw(it);
            return plate;
        }

        private static void Draw(Item it)
        {
            if (it.Title_ == null) return;
            it.Title_.text = it.Title;
            it.Count_.text = it.Count > 1 ? "×" + it.Count : "";
        }

        private void Update()
        {
            VisualElement root = _doc != null ? _doc.rootVisualElement : null;
            if (root == null) return;
            if (_column == null)
            {
                _column = UiKit.Box();
                _column.style.position = Position.Absolute;
                _column.style.right = 96f; _column.style.top = 300f;
                _column.style.alignItems = Align.FlexEnd;
            }
            if (_column.parent != root) root.Add(_column);

            bool blocked = (_hud != null && !_hud.enabled) || (Phone.Instance != null && Phone.Instance.Out) || DayResults.Open || DemoEnding.Running
                           || (Breaker.Net.NetSession.Instance != null && Breaker.Net.NetSession.Instance.MenuOpen);
            float width = root.resolvedStyle.width;
            _column.style.top = !float.IsNaN(width) && width < JobHud.NarrowWidth ? 420f : 300f;     // under the job panel where it has moved down
            _column.style.display = blocked ? DisplayStyle.None : DisplayStyle.Flex;
            if (blocked) return;
            float dt = Time.unscaledDeltaTime;

            while (_shown.Count < MaxShown && _queue.Count > 0)
            {
                Item it = _queue[0];
                _queue.RemoveAt(0);
                _column.Add(Build(it));
                _shown.Add(it);
            }
            for (int i = _shown.Count - 1; i >= 0; i--)
            {
                Item it = _shown[i];
                it.Age += dt;
                if (!it.Leaving && it.Age > it.Hold) it.Leaving = true;
                it.K = Mathf.MoveTowards(it.K, it.Leaving ? 0f : 1f, dt / (it.Leaving ? Fades.y : Fades.x));
                UiKit.Show(it.Root, it.K, new Vector2(24f, 0f));
                it.Root.style.display = DisplayStyle.Flex;                     // keep its place in the stack while it fades
                if (it.Leaving && it.K <= 0f) { it.Root.RemoveFromHierarchy(); _shown.RemoveAt(i); }
            }
        }

        private void OnDestroy() => _column?.RemoveFromHierarchy();
    }
}
