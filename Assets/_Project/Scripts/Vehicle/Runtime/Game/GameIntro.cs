using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// How a map begins: out of black and silence. The name of the game stands alone for a moment, then the place
    /// and the hour under it; the sound of the yard comes up first, the picture after it, and the words go as the
    /// yard appears. Nothing is explained. Any key cuts it short.
    /// <para>One of these makes itself in every scene that has a player and a job in it.</para>
    /// </summary>
    public sealed class GameIntro : MonoBehaviour
    {
        [Tooltip("Seconds of black with the title, then seconds for the picture to come up.")]
        public Vector2 Timing = new Vector2(3.6f, 3.2f);

        private BreakerHud _hud;
        private VisualElement _layer, _black;
        private Label _title, _place;
        private float _t;
        private string _where = "";
        private bool _cut;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Make();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Make();

        private static void Make()
        {
            if (FindFirstObjectByType<GameIntro>() != null) return;
            if (FindFirstObjectByType<PlayerRig>() == null || FindFirstObjectByType<DeliveryGame>() == null) return;
            new GameObject("Intro").AddComponent<GameIntro>();
        }

        private void Awake()
        {
            AudioListener.volume = 0f;
            DeliveryGame game = FindFirstObjectByType<DeliveryGame>();
            string place = game != null ? game.MapName.Replace('_', ' ').ToUpperInvariant() : "";
            if (place == "DEMO") place = "LAKE COUNTRY";
            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            string hour = "";
            if (clock != null)
            {
                int hh = Mathf.FloorToInt(clock.Hours), mm = Mathf.FloorToInt((clock.Hours - hh) * 60f);
                hour = $"{hh:00}:{mm:00}";
            }
            _where = place.Length > 0 && hour.Length > 0 ? $"{place}   ·   {hour}" : place + hour;
        }

        private void Build()
        {
            _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _black = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _black.style.backgroundColor = Color.black;
            _layer.Add(_black);
            var words = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            words.style.alignItems = Align.Center;
            words.style.justifyContent = Justify.Center;
            _title = UiKit.Text($"BREAKER<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Amber)}>²</color>", 120f, UiTheme.Paper, UiKit.Face.CondBold, 0.01f);
            _title.enableRichText = true;
            words.Add(_title);
            _place = UiKit.Caps(_where, UiTheme.Soft, 20f);
            _place.style.marginTop = 16f;
            words.Add(_place);
            _layer.Add(words);
        }

        private static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void Update()
        {
            if (_layer == null) Build();
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root != null && _layer.parent != root) root.Add(_layer);
            if (_layer.parent != null) _layer.BringToFront();

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (!_cut && _t > 0.6f && ((kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame)))
            {
                _cut = true;
                _t = Mathf.Max(_t, Timing.x);
            }
            _t += Time.unscaledDeltaTime * (_cut ? 2.2f : 1f);

            float dark = Timing.x, up = Timing.y;
            // The yard is heard before it is seen.
            AudioListener.volume = GameSettings.MasterVolume * Ease(dark * 0.35f, dark + up * 0.6f, _t);
            _black.style.opacity = 1f - Ease(dark, dark + up, _t);
            _title.style.opacity = Ease(0.3f, 1.3f, _t) * (1f - Ease(dark - 0.2f, dark + up * 0.5f, _t));
            _place.style.opacity = Ease(1.4f, 2.4f, _t) * (1f - Ease(dark + up * 0.3f, dark + up, _t));
            if (_t < dark + up + 0.1f) return;
            AudioListener.volume = GameSettings.MasterVolume;
            _layer.RemoveFromHierarchy();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_layer != null) _layer.RemoveFromHierarchy();
        }
    }
}
