using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Drives the sun (and a faint moon) through the day. <c>[</c> and <c>]</c> scrub the clock, <c>\</c> starts or stops
    /// it, <c>'</c> jumps to the next preset (dawn, noon, dusk, night). The sky, fog and ambient light follow because the
    /// scene's physically based sky reads the sun's direction.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TimeOfDay : MonoBehaviour
    {
        public Light Sun;
        [Range(0f, 24f)] public float Hours = 14.5f;
        [Tooltip("Real minutes for one full day while the clock runs.")]
        public float DayLengthMinutes = 20f;
        public bool Running;
        [Tooltip("Hours per second while [ or ] is held.")]
        public float ScrubSpeed = 3f;
        public float SunLux = 110000f;
        public float MoonLux = 0.35f;
        [Tooltip("Compass bearing the sun travels along.")]
        public float SunYaw = -50f;

        private static readonly float[] Presets = { 6.3f, 12f, 17.8f, 23f };
        private float _showUntil;

        private void Reset() { Sun = GetComponent<Light>(); }

        private void OnEnable() { Apply(); }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                float dt = Time.unscaledDeltaTime;
                if (kb.rightBracketKey.isPressed) { Hours += ScrubSpeed * dt; _showUntil = Time.unscaledTime + 2f; }
                if (kb.leftBracketKey.isPressed) { Hours -= ScrubSpeed * dt; _showUntil = Time.unscaledTime + 2f; }
                if (kb.backslashKey.wasPressedThisFrame) { Running = !Running; _showUntil = Time.unscaledTime + 2f; }
                if (kb.quoteKey.wasPressedThisFrame)
                {
                    float next = Presets[0];
                    foreach (float p in Presets) if (p > Hours + 0.05f) { next = p; break; }
                    Hours = next;
                    _showUntil = Time.unscaledTime + 2f;
                }
            }
            if (Running) Hours += 24f / (Mathf.Max(0.1f, DayLengthMinutes) * 60f) * Time.deltaTime;
            Hours = Mathf.Repeat(Hours, 24f);
            Apply();
        }

        public void Apply()
        {
            if (Sun == null) return;

            // Altitude: 0 at 06:00 and 18:00, +80° at noon, −80° at midnight.
            float alt = 80f * Mathf.Sin((Hours - 6f) / 24f * 2f * Mathf.PI);
            bool day = alt > 0f;
            Sun.transform.rotation = Quaternion.Euler(day ? alt : -alt, SunYaw, 0f);

            float lux, kelvin;
            if (day)
            {
                float f = Mathf.Clamp01(Mathf.Sin(alt * Mathf.Deg2Rad) * 4f);
                lux = SunLux * f * f;
                kelvin = Mathf.Lerp(2200f, 6200f, Mathf.Clamp01(alt / 30f));
                if (lux < MoonLux) lux = MoonLux;
            }
            else
            {
                lux = MoonLux * Mathf.Clamp01(-alt / 20f + 0.15f);
                kelvin = 9500f;
            }
            Sun.useColorTemperature = true;
            Sun.colorTemperature = kelvin;
            Sun.lightUnit = LightUnit.Lux;
            Sun.intensity = lux;
        }

        private void OnGUI()
        {
            if (Time.unscaledTime > _showUntil) return;
            int h = Mathf.FloorToInt(Hours), m = Mathf.FloorToInt((Hours - h) * 60f);
            var style = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.UpperCenter };
            GUI.Label(new Rect(0, 14, Screen.width, 32), $"{h:00}:{m:00}{(Running ? "  ▶" : "")}", style);
        }
    }
}
