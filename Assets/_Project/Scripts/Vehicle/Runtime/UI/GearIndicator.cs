using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The only driving HUD: a small panel that fades in when the gearbox or range changes, shows the gear
    /// lever (a live camera on it) with the selected gear, and fades out again. Speed, revs and everything else
    /// are on the dashboard. Also shows a one-line hint when the player can get in or out.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class GearIndicator : MonoBehaviour
    {
        public VehicleController Vehicle;
        public PlayerRig Player;
        [Tooltip("Camera looking at the gear lever. Rendered only while the panel is visible.")]
        public Camera LeverCamera;

        [Header("Timing (s)")]
        public float FadeIn = 0.12f;
        public float Hold = 1.3f;
        public float FadeOut = 0.55f;
        [Header("Layout (fractions of screen height)")]
        public float PanelHeight = 0.19f;
        public float Margin = 0.035f;

        private RenderTexture _feed;
        private Texture2D _panel, _white;
        private GUIStyle _gearStyle, _rangeStyle, _hintStyle;
        private int _lastGear = int.MinValue;
        private TransferMode _lastRange;
        private bool _lastShifting;
        private float _timer = 99f;
        private float _alpha;

        private void Start()
        {
            _feed = new RenderTexture(384, 288, 16) { name = "GearLeverFeed", antiAliasing = 2 };
            if (LeverCamera != null)
            {
                LeverCamera.targetTexture = _feed;
                LeverCamera.enabled = false;
            }
            _panel = RoundedRect(64, 14, new Color(0.035f, 0.037f, 0.04f, 0.82f));
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            if (Vehicle != null && Vehicle.Sim != null)
            {
                _lastGear = Vehicle.Sim.Transmission.Gear;
                _lastRange = Vehicle.Transfer;
            }
        }

        private void OnDestroy()
        {
            if (LeverCamera != null) LeverCamera.targetTexture = null;
            if (_feed != null) _feed.Release();
        }

        private static Texture2D RoundedRect(int size, int radius, Color c)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float a = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, c.a * a));
                }
            t.Apply();
            return t;
        }

        private void Update()
        {
            if (Vehicle == null || Vehicle.Sim == null) return;
            TransmissionSim tr = Vehicle.Sim.Transmission;
            if (tr.Gear != _lastGear || Vehicle.Transfer != _lastRange || (tr.Shifting && !_lastShifting))
            {
                // Only announce changes the player made from the seat (or watched from the orbit camera).
                if (_lastGear != int.MinValue && (Player == null || Player.Seated)) _timer = 0f;
                _lastGear = tr.Gear;
                _lastRange = Vehicle.Transfer;
            }
            _lastShifting = tr.Shifting;
            if (tr.Shifting && _timer > FadeIn) _timer = FadeIn;      // stay up for as long as the shift takes

            _timer += Time.deltaTime;
            float target = _timer < FadeIn + Hold ? 1f : 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.deltaTime / (target > _alpha ? FadeIn : FadeOut));
            if (LeverCamera != null)
            {
                bool want = _alpha > 0.01f;
                if (LeverCamera.enabled != want) LeverCamera.enabled = want;
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            float h = Screen.height;
            if (_gearStyle == null)
            {
                _gearStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _rangeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                _hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }

            if (_alpha > 0.01f && Vehicle != null && Vehicle.Sim != null)
            {
                float ph = h * PanelHeight;
                float feedW = ph * 4f / 3f;
                float labelW = ph * 0.62f;
                float pad = ph * 0.07f;
                var panel = new Rect(Screen.width - (feedW + labelW + pad * 3f) - h * Margin, h - ph - pad * 2f - h * Margin, feedW + labelW + pad * 3f, ph + pad * 2f);
                // A little slide with the fade, so it reads as arriving rather than blinking on.
                panel.y += (1f - _alpha) * ph * 0.12f;

                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, _alpha);
                GUI.DrawTexture(panel, _panel, ScaleMode.StretchToFill, true, 0f, GUI.color, Vector4.zero, new Vector4(ph * 0.09f, ph * 0.09f, ph * 0.09f, ph * 0.09f));
                var feed = new Rect(panel.x + pad, panel.y + pad, feedW, ph);
                if (LeverCamera != null && _feed != null && _feed.IsCreated())
                    GUI.DrawTexture(feed, _feed, ScaleMode.ScaleAndCrop, false, 0f, GUI.color, 0f, ph * 0.06f);
                else
                    GUI.DrawTexture(feed, _white, ScaleMode.StretchToFill, true, 0f, new Color(0.1f, 0.1f, 0.11f, _alpha), 0f, ph * 0.06f);

                TransmissionSim tr = Vehicle.Sim.Transmission;
                var label = new Rect(feed.xMax + pad, panel.y + pad, labelW, ph * 0.72f);
                _gearStyle.fontSize = Mathf.RoundToInt(ph * 0.56f);
                _gearStyle.normal.textColor = tr.Shifting ? new Color(1f, 0.72f, 0.25f, _alpha) : new Color(0.96f, 0.96f, 0.93f, _alpha);
                GUI.Label(label, tr.Shifting ? "·" : tr.GearLabel, _gearStyle);
                _rangeStyle.fontSize = Mathf.RoundToInt(ph * 0.115f);
                _rangeStyle.normal.textColor = new Color(0.72f, 0.74f, 0.76f, _alpha);
                string range = Vehicle.Transfer == TransferMode.FourLow ? "LOW RANGE" : "HIGH RANGE";
                if (Vehicle.DiffLock) range += "  ·  LOCK";
                GUI.Label(new Rect(label.x, label.yMax, labelW, ph * 0.24f), range, _rangeStyle);
                GUI.color = prev;
            }

            if (Player != null && Vehicle != null && (Player.CanEnter || (Player.Seated && Mathf.Abs(Vehicle.ForwardSpeed) < 0.3f && Vehicle.Sim != null && Vehicle.Sim.Transmission.Gear == 0)))
            {
                _hintStyle.fontSize = Mathf.RoundToInt(h * 0.018f);
                _hintStyle.normal.textColor = new Color(1f, 1f, 1f, 0.55f);
                GUI.Label(new Rect(0f, h * 0.9f, Screen.width, h * 0.04f), Player.Seated ? "F  get out" : "F  get in", _hintStyle);
            }
        }
    }
}
