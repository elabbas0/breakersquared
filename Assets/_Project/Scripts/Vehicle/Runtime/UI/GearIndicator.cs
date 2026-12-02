using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The only driving HUD: a small text panel that fades in when the gearbox or range changes, shows the selected
    /// gear with the range and lock state under it, and fades out again. Speed, revs and everything else are on
    /// the dashboard. Also shows a one-line hint when the player can get in or out.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class GearIndicator : MonoBehaviour
    {
        public VehicleController Vehicle;
        public PlayerRig Player;

        [Header("Timing (s)")]
        public float FadeIn = 0.12f;
        public float Hold = 1.3f;
        public float FadeOut = 0.55f;
        [Header("Layout (fractions of screen height)")]
        public float PanelHeight = 0.105f;
        public float Margin = 0.035f;

        private Texture2D _panel;
        private GUIStyle _gearStyle, _rangeStyle, _hintStyle;
        private int _lastGear = int.MinValue;
        private TransferMode _lastRange;
        private bool _lastLock, _lastShifting;
        private int _lastModeStamp = -1;
        private float _timer = 99f;
        private float _alpha;

        private void Start()
        {
            // Where the interface has its own gear read-out (BreakerHud), this older one drawn with IMGUI stands down.
            if (FindFirstObjectByType<BreakerHud>() != null) { enabled = false; return; }
            _panel = RoundedRect(64, 14, new Color(0.035f, 0.037f, 0.04f, 0.78f));
            if (Vehicle != null && Vehicle.Sim != null)
            {
                _lastGear = Vehicle.Sim.Transmission.Gear;
                _lastRange = Vehicle.Transfer;
                _lastLock = Vehicle.DiffLock;
            }
        }

        private void OnDestroy()
        {
            if (_panel != null) Destroy(_panel);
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
            if (Player != null && Player.Vehicle != null && Player.Vehicle != Vehicle) { Vehicle = Player.Vehicle; _lastGear = int.MinValue; }   // another truck now
            if (Vehicle == null || Vehicle.Sim == null) return;
            TransmissionSim tr = Vehicle.Sim.Transmission;
            if (tr.Gear != _lastGear || Vehicle.Transfer != _lastRange || Vehicle.DiffLock != _lastLock || (tr.Shifting && !_lastShifting))
            {
                // Only announce changes the player made from the seat (or watched from the orbit camera).
                if (_lastGear != int.MinValue && (Player == null || Player.Driving)) _timer = 0f;
                _lastGear = tr.Gear;
                _lastRange = Vehicle.Transfer;
                _lastLock = Vehicle.DiffLock;
            }
            _lastShifting = tr.Shifting;
            HaulerDriverInput driver = Player != null ? Player.Driver : null;
            if (driver != null && driver.ModeStamp != _lastModeStamp)
            {
                if (_lastModeStamp >= 0) _timer = 0f;                  // mode or selector changed: say so
                _lastModeStamp = driver.ModeStamp;
            }
            if (tr.Shifting && _timer > FadeIn) _timer = FadeIn;      // stay up for as long as the shift takes

            _timer += Time.deltaTime;
            float target = _timer < FadeIn + Hold ? 1f : 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.deltaTime / (target > _alpha ? FadeIn : FadeOut));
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

            if (_alpha > 0.01f && Vehicle != null && Vehicle.Sim != null && (Player == null || Player.Driving))
            {
                float ph = h * PanelHeight;
                float pw = ph * 2.3f;
                var panel = new Rect(Screen.width - pw - h * Margin, h - ph - h * Margin, pw, ph);
                // A little slide with the fade, so it reads as arriving rather than blinking on.
                panel.y += (1f - _alpha) * ph * 0.15f;

                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, _alpha);
                float corner = ph * 0.16f;
                GUI.DrawTexture(panel, _panel, ScaleMode.StretchToFill, true, 0f, GUI.color, Vector4.zero, new Vector4(corner, corner, corner, corner));

                TransmissionSim tr = Vehicle.Sim.Transmission;
                _gearStyle.fontSize = Mathf.RoundToInt(ph * 0.58f);
                _gearStyle.normal.textColor = tr.Shifting ? new Color(1f, 0.72f, 0.25f, _alpha) : new Color(0.96f, 0.96f, 0.93f, _alpha);
                HaulerDriverInput driver = Player != null ? Player.Driver : null;
                bool auto = driver != null && driver.Mode == DrivingMode.Automatic;
                // Automatic shows the selector, with the gear it has picked beside the D.
                string gear = !auto ? tr.GearLabel : driver.Selector < 0 ? "R" : driver.Selector == 0 ? "N" : tr.Gear > 0 ? "D" + tr.Gear : "D";
                if (auto && gear.Length > 1) _gearStyle.fontSize = Mathf.RoundToInt(ph * 0.46f);
                GUI.Label(new Rect(panel.x, panel.y + ph * 0.02f, pw, ph * 0.70f), tr.Shifting && !auto ? "·" : gear, _gearStyle);
                _rangeStyle.fontSize = Mathf.RoundToInt(ph * 0.14f);
                _rangeStyle.normal.textColor = new Color(0.72f, 0.74f, 0.76f, _alpha);
                string range = Vehicle.Transfer == TransferMode.FourLow ? "LOW RANGE" : "HIGH RANGE";
                if (Vehicle.DiffLock) range += "  ·  LOCK";
                if (driver != null) range = (driver.Mode == DrivingMode.Automatic ? "AUTO" : driver.Mode == DrivingMode.Assisted ? "ASSISTED" : "MANUAL") + "  ·  " + range;
                GUI.Label(new Rect(panel.x, panel.y + ph * 0.70f, pw, ph * 0.24f), range, _rangeStyle);
                GUI.color = prev;
            }

            if (Player != null && !string.IsNullOrEmpty(Player.Prompt))
            {
                _hintStyle.fontSize = Mathf.RoundToInt(h * 0.018f);
                _hintStyle.normal.textColor = new Color(1f, 1f, 1f, 0.55f);
                GUI.Label(new Rect(0f, h * 0.9f, Screen.width, h * 0.04f), Player.Prompt, _hintStyle);
            }
        }
    }
}
