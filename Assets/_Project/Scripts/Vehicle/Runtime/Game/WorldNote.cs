using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A note left in the world: a sheet pinned to a board, a tag wired to a pump, a page nailed to a post. This is
    /// how the game says how things work: somebody who was here before wrote it down. Look at one from close by
    /// and press E to read it; E again, or walking off, puts it away.
    /// <para>The words are in <see cref="Title"/> and <see cref="Body"/>. A note can also tell of a yard
    /// (<see cref="Reveals"/>): reading it is as good as finding the place.</para>
    /// </summary>
    public sealed class WorldNote : MonoBehaviour
    {
        public string Title = "";
        [TextArea(3, 14)] public string Body = "";
        [Tooltip("How near the eye must be to read it (m).")]
        public float Range = 3.4f;
        [Tooltip("A site this note tells the way to (its index in the job), or −1.")]
        public int Reveals = -1;

        internal static readonly List<WorldNote> All = new List<WorldNote>();

        private void OnEnable()
        {
            All.Add(this);
            NoteReader.Ensure();
        }

        private void OnDisable() => All.Remove(this);
    }

    /// <summary>
    /// Shows the note being looked at: a key cap when one is in reach, and on E the sheet itself, paper and ink,
    /// over the middle of the screen. One of these makes itself the first time a <see cref="WorldNote"/> wakes.
    /// </summary>
    public sealed class NoteReader : MonoBehaviour
    {
        private static NoteReader _instance;
        private static readonly Color Paper = new Color(0.87f, 0.83f, 0.72f, 0.98f), InkOnPaper = new Color(0.10f, 0.09f, 0.08f), Faded = new Color(0.10f, 0.09f, 0.08f, 0.55f);

        /// <summary>A note is open on screen.</summary>
        public static bool Reading => _instance != null && _instance._open != null;

        private BreakerHud _hud;
        private DeliveryGame _game;
        private VisualElement _layer, _prompt, _sheet;
        private Label _title, _body;
        private WorldNote _open;
        private Camera _camera;

        internal static void Ensure()
        {
            if (_instance != null || !Application.isPlaying) return;
            _instance = new GameObject("NoteReader").AddComponent<NoteReader>();
        }

        private void Build()
        {
            _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });

            _prompt = new VisualElement { pickingMode = PickingMode.Ignore };
            _prompt.style.position = Position.Absolute;
            _prompt.style.left = 0f; _prompt.style.right = 0f; _prompt.style.bottom = 120f;
            _prompt.style.alignItems = Align.Center;
            _prompt.Add(JobHud.KeyWord(Controls.Read.Key, "READ"));
            _layer.Add(_prompt);

            var holder = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            holder.style.alignItems = Align.Center;
            holder.style.justifyContent = Justify.Center;
            _sheet = new VisualElement { pickingMode = PickingMode.Ignore };
            _sheet.style.width = 430f;
            _sheet.style.backgroundColor = Paper;
            _sheet.style.paddingLeft = 30f; _sheet.style.paddingRight = 30f; _sheet.style.paddingTop = 26f; _sheet.style.paddingBottom = 30f;
            _sheet.style.rotate = new Rotate(new Angle(-1.3f, AngleUnit.Degree));
            // A pin through the top of it.
            var pin = new VisualElement { pickingMode = PickingMode.Ignore };
            pin.style.width = 10f; pin.style.height = 10f;
            pin.style.alignSelf = Align.Center;
            pin.style.marginBottom = 12f;
            pin.style.backgroundColor = new Color(0.55f, 0.12f, 0.08f);
            pin.style.borderTopLeftRadius = 5f; pin.style.borderTopRightRadius = 5f; pin.style.borderBottomLeftRadius = 5f; pin.style.borderBottomRightRadius = 5f;
            _sheet.Add(pin);
            _title = MenuUi.Text("", 17f, InkOnPaper, true);
            _title.style.letterSpacing = 3f;
            _title.style.whiteSpace = WhiteSpace.Normal;
            _sheet.Add(_title);
            var rule = new VisualElement { pickingMode = PickingMode.Ignore };
            rule.style.height = 2f;
            rule.style.marginTop = 8f; rule.style.marginBottom = 12f;
            rule.style.backgroundColor = Faded;
            _sheet.Add(rule);
            _body = MenuUi.Text("", 15f, InkOnPaper, false);
            _body.style.whiteSpace = WhiteSpace.Normal;
            _body.style.letterSpacing = 0.5f;
            _sheet.Add(_body);
            holder.Add(_sheet);
            _layer.Add(holder);
        }

        /// <summary>The note the eye is on: in reach, and nearest the middle of the view.</summary>
        private WorldNote Aimed(Vector3 eye, Vector3 look)
        {
            WorldNote best = null;
            float bestDot = 0.72f;
            foreach (WorldNote n in WorldNote.All)
            {
                Vector3 to = n.transform.position - eye;
                float d = to.magnitude;
                if (d > n.Range || d < 0.05f) continue;
                float dot = Vector3.Dot(to / d, look);
                if (dot > bestDot) { bestDot = dot; best = n; }
            }
            return best;
        }

        private void Update()
        {
            if (_layer == null) Build();
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_layer.parent != root) root.Add(_layer);
            if (_camera == null) _camera = Camera.main;

            NetSession net = NetSession.Instance;
            bool hidden = _camera == null || !_hud.enabled || (net != null && net.MenuOpen);
            _layer.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (hidden) { _open = null; return; }

            Vector3 eye = _camera.transform.position;
            WorldNote aimed = Aimed(eye, _camera.transform.forward);
            if (_open != null && (!_open.isActiveAndEnabled || (_open.transform.position - eye).magnitude > _open.Range * 1.7f)) _open = null;

            Keyboard kb = Keyboard.current;
            if (kb != null && Controls.Read.Pressed)
            {
                if (_open != null) _open = null;
                else if (aimed != null)
                {
                    _open = aimed;
                    _title.text = aimed.Title;
                    _body.text = aimed.Body;
                    if (aimed.Reveals >= 0)
                    {
                        if (_game == null) _game = FindFirstObjectByType<DeliveryGame>();
                        if (_game != null) _game.Reveal(aimed.Reveals);
                    }
                }
            }
            _sheet.style.display = _open != null ? DisplayStyle.Flex : DisplayStyle.None;
            _prompt.style.display = _open == null && aimed != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnDestroy()
        {
            if (_layer != null) _layer.RemoveFromHierarchy();
            if (_instance == this) _instance = null;
        }
    }
}
