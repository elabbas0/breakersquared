using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The look, in one place: flat black panels, white capitals, one bright accent, thin lines and square corners.
    /// The three accessibility switches are kept in PlayerPrefs.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color Ink = new Color(0.96f, 0.97f, 0.98f);
        public static readonly Color Dim = new Color(0.96f, 0.97f, 0.98f, 0.45f);
        public static readonly Color Warn = new Color(1f, 0.72f, 0.12f);
        public static readonly Color Alert = new Color(1f, 0.24f, 0.42f);

        public static Color Accent => HighContrast ? new Color(1f, 0.92f, 0.1f) : new Color(0.22f, 0.86f, 1f);
        public static Color Panel => new Color(0.02f, 0.025f, 0.03f, HighContrast ? 0.96f : 0.78f);
        public static Color PanelSoft => new Color(0.02f, 0.025f, 0.03f, HighContrast ? 0.9f : 0.5f);

        private static float _scale = -1f;
        private static int _motion = -1, _contrast = -1;

        /// <summary>Multiplier on every text size, 0.8 to 1.6.</summary>
        public static float TextScale
        {
            get { if (_scale < 0f) _scale = Mathf.Clamp(PlayerPrefs.GetFloat("ui.text_scale", 1f), 0.8f, 1.6f); return _scale; }
            set { _scale = Mathf.Clamp(value, 0.8f, 1.6f); PlayerPrefs.SetFloat("ui.text_scale", _scale); }
        }

        /// <summary>No sliding, spinning or scaling: things only fade.</summary>
        public static bool ReducedMotion
        {
            get { if (_motion < 0) _motion = PlayerPrefs.GetInt("ui.reduced_motion", 0); return _motion == 1; }
            set { _motion = value ? 1 : 0; PlayerPrefs.SetInt("ui.reduced_motion", _motion); }
        }

        /// <summary>Opaque panels and a yellow accent. States are always also written as words, never colour alone.</summary>
        public static bool HighContrast
        {
            get { if (_contrast < 0) _contrast = PlayerPrefs.GetInt("ui.high_contrast", 0); return _contrast == 1; }
            set { _contrast = value ? 1 : 0; PlayerPrefs.SetInt("ui.high_contrast", _contrast); }
        }

        public static float Size(float px) => px * TextScale;
    }
}
