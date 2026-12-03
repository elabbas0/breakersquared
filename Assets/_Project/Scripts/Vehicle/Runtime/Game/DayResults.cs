using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The card at the end of a day's work: its name, a few lines of what it took, and one to three stars. It
    /// stands over the game without stopping it, and goes when any key is pressed (after a moment, so that the key
    /// being held when it came up does not dismiss it).
    /// </summary>
    public sealed class DayResults : MonoBehaviour
    {
        private VisualElement _card;
        private float _shownAt;
        private static int _open;

        /// <summary>True while a results card is on screen: the job HUD stands aside for it.</summary>
        public static bool Open => _open > 0;

        private void Awake() => _open++;

        public static void Show(string title, string[] lines, int stars)
        {
            BreakerHud hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = hud != null ? hud.GetComponent<UIDocument>() : null;
            if (doc == null || doc.rootVisualElement == null) return;
            var holder = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            holder.style.alignItems = Align.Center;
            holder.style.justifyContent = Justify.Center;
            holder.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.style.backgroundColor = UiTheme.Panel;
            card.style.borderLeftWidth = 5f;
            card.style.borderLeftColor = UiTheme.Accent;
            card.style.paddingLeft = 34f; card.style.paddingRight = 40f; card.style.paddingTop = 26f; card.style.paddingBottom = 28f;
            Label head = MenuUi.Text(title, 22f, UiTheme.Ink, true);
            head.style.letterSpacing = 3f;
            card.Add(head);
            Label rating = MenuUi.Text(new string('★', Mathf.Clamp(stars, 1, 3)) + new string('☆', 3 - Mathf.Clamp(stars, 1, 3)), 30f, UiTheme.Warn, true);
            rating.style.letterSpacing = 8f;
            rating.style.marginTop = 10f; rating.style.marginBottom = 12f;
            card.Add(rating);
            foreach (string line in lines)
            {
                Label l = MenuUi.Text(line, 14f, UiTheme.Ink, true);
                l.style.letterSpacing = 2f;
                l.style.marginTop = 6f;
                card.Add(l);
            }
            Label go = MenuUi.Text("ANY KEY", 11f, UiTheme.Dim, true);
            go.style.letterSpacing = 3f;
            go.style.marginTop = 20f;
            card.Add(go);
            holder.Add(card);
            doc.rootVisualElement.Add(holder);
            var results = new GameObject("DayResults").AddComponent<DayResults>();
            results._card = holder;
            results._shownAt = Time.unscaledTime;
        }

        private void Update()
        {
            _card.BringToFront();
            Keyboard kb = Keyboard.current;
            if (Time.unscaledTime < _shownAt + 2f || kb == null || !kb.anyKey.wasPressedThisFrame) return;
            _card.RemoveFromHierarchy();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            _open = Mathf.Max(0, _open - 1);
            _card?.RemoveFromHierarchy();
        }
    }
}
