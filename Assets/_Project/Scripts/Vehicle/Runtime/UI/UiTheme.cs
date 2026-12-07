using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The look, in one place: the breaker² UI system's colour tokens and accessibility switches
    /// (design/quick-specs/ui-overhaul-2026-12-07.md). Dark plates behind every text that lies over the world, warm paper
    /// text, one amber accent for what matters now, red only for the critical (always with a word or a shape too).
    /// The fonts and the building blocks are in <see cref="UiKit"/>. The switches are kept in PlayerPrefs.
    /// </summary>
    public static class UiTheme
    {
        private static Color Hex(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        // ---- tokens (spec sheet S3)
        /// <summary>Primary text.</summary>
        public static readonly Color Paper = Hex(0xECE6D3);
        /// <summary>Second text: a line under a title, the less important half of a row.</summary>
        public static readonly Color Soft = Hex(0xCFC8B3);
        /// <summary>Labels and hints.</summary>
        public static readonly Color Muted = Hex(0xA49E8C);
        /// <summary>The objective, the focus, what needs attention. Text on it: <see cref="OnAmber"/>.</summary>
        public static readonly Color Amber = Hex(0xF2A33A);
        public static readonly Color AmberLight = Hex(0xF7C779);
        public static readonly Color OnAmber = Hex(0x1A1206);
        /// <summary>Critical, damage, fail. Never alone: with a word or a shape.</summary>
        public static readonly Color Red = Hex(0xF0533F);
        public static readonly Color RedLight = Hex(0xF7A99D);
        /// <summary>Information, discovery, Marta.</summary>
        public static readonly Color Blue = Hex(0x6CB4EE);
        public static readonly Color BlueLight = Hex(0xA9D4F5);
        /// <summary>Paid, saved, on.</summary>
        public static readonly Color Green = Hex(0x8BCB6B);
        /// <summary>Dividers and empty bars.</summary>
        public static readonly Color Line = Hex(0x33332A);
        /// <summary>A menu's solid ground, and a card on it.</summary>
        public static readonly Color Menu = Hex(0x15150F);
        public static readonly Color Card = Hex(0x1E1E17);
        /// <summary>Paper in the world (notes, the day's ledger) and the ink on it.</summary>
        public static readonly Color NotePaper = Hex(0xE9E2CC);
        public static readonly Color NoteInk = Hex(0x2A2620);
        public static readonly Color NoteFaded = Hex(0x6E6550);

        /// <summary>The plate behind HUD text over the world: #11110D at 66 % (opaque with high contrast).</summary>
        public static Color Plate => Hex(0x11110D, HighContrast ? 0.95f : 0.66f);

        // ---- the names the older code uses, kept so every part of the interface takes the new look
        public static Color Ink => Paper;
        public static Color Dim => Muted;
        public static Color Warn => Amber;
        public static Color Alert => Red;
        public static Color Accent => HighContrast ? Hex(0xFFC879) : Amber;
        public static Color Panel => Plate;
        public static Color PanelSoft => Hex(0x11110D, HighContrast ? 0.9f : 0.45f);

        private static float _scale = -1f, _subBack = -1f;
        private static int _motion = -1, _contrast = -1, _subSize = -1, _gear = -1;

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

        /// <summary>Opaque plates and a brighter accent. States are always also written as words, never colour alone.</summary>
        public static bool HighContrast
        {
            get { if (_contrast < 0) _contrast = PlayerPrefs.GetInt("ui.high_contrast", 0); return _contrast == 1; }
            set { _contrast = value ? 1 : 0; PlayerPrefs.SetInt("ui.high_contrast", _contrast); }
        }

        /// <summary>Subtitle size: 0 S (26 px), 1 M (32), 2 L (40), 3 XL (48).</summary>
        public static int SubtitleSize
        {
            get { if (_subSize < 0) _subSize = Mathf.Clamp(PlayerPrefs.GetInt("ui.subtitle_size", 1), 0, 3); return _subSize; }
            set { _subSize = Mathf.Clamp(value, 0, 3); PlayerPrefs.SetInt("ui.subtitle_size", _subSize); }
        }
        public static readonly float[] SubtitlePx = { 26f, 32f, 40f, 48f };
        public static readonly string[] SubtitleNames = { "S", "M", "L", "XL" };

        /// <summary>How solid the plate behind subtitles is, 0 to 1.</summary>
        public static float SubtitleBackground
        {
            get { if (_subBack < 0f) _subBack = Mathf.Clamp01(PlayerPrefs.GetFloat("ui.subtitle_back", 0.66f)); return _subBack; }
            set { _subBack = Mathf.Clamp01(value); PlayerPrefs.SetFloat("ui.subtitle_back", _subBack); }
        }

        /// <summary>The gear and drive mode on screen while driving (the dashboard shows them anyway). Off by default.</summary>
        public static bool ScreenGear
        {
            get { if (_gear < 0) _gear = PlayerPrefs.GetInt("ui.screen_gear", 0); return _gear == 1; }
            set { _gear = value ? 1 : 0; PlayerPrefs.SetInt("ui.screen_gear", _gear); }
        }

        public static float Size(float px) => px * TextScale;
    }
}
