using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The pieces every screen is built from, so the whole interface is one system (design/quick-specs/ui-overhaul-2026-12-07.md):
    /// the fonts by role, text, plates, key caps that follow the last device used, rows of key hints, the use prompt.
    /// Colours are <see cref="UiTheme"/>'s. All sizes are panel pixels at 1920×1080.
    /// </summary>
    public static class UiKit
    {
        /// <summary>The type faces and their roles (spec sheet S1).</summary>
        public enum Face
        {
            /// <summary>Barlow Condensed 500: subtitles, settings rows, HUD words.</summary>
            Cond,
            /// <summary>Barlow Condensed 600: menu items, objective, values.</summary>
            CondSemi,
            /// <summary>Barlow Condensed 700: titles, prompt verbs, the logo.</summary>
            CondBold,
            /// <summary>Barlow 400: sentences in menus and help.</summary>
            Body,
            /// <summary>Barlow 500.</summary>
            BodyMedium,
            /// <summary>IBM Plex Mono 400: numbers that change, caps labels.</summary>
            Mono,
            /// <summary>IBM Plex Mono 500: key caps, stressed numbers.</summary>
            MonoMedium,
            /// <summary>Special Elite: paper in the world.</summary>
            Typewriter,
            /// <summary>VT323: the phone (not drawn by UI Toolkit yet).</summary>
            Lcd,
        }

        private static readonly string[] Files =
        {
            "BarlowCondensed-Medium", "BarlowCondensed-SemiBold", "BarlowCondensed-Bold", "Barlow-Regular", "Barlow-Medium",
            "IBMPlexMono-Regular", "IBMPlexMono-Medium", "SpecialElite-Regular", "VT323-Regular",
        };
        private static readonly Font[] Loaded = new Font[Files.Length];
        private static readonly bool[] Tried = new bool[Files.Length];

        /// <summary>The font of a role, from Resources/UiFonts. Null (the panel's default) if the file is missing.</summary>
        public static Font FontOf(Face face)
        {
            int i = (int)face;
            if (!Tried[i]) { Tried[i] = true; Loaded[i] = Resources.Load<Font>("UiFonts/" + Files[i]); }
            return Loaded[i];
        }

        /// <summary>Give <paramref name="e"/> (and what it holds) a face.</summary>
        public static T Use<T>(T e, Face face) where T : VisualElement
        {
            Font f = FontOf(face);
            if (f != null) e.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(f));
            e.style.unityFontStyleAndWeight = FontStyle.Normal;          // the weight is in the face, never synthesised
            return e;
        }

        /// <summary>A line of text in a face: no margins, no padding, ignores the pointer. <paramref name="tracking"/> is in em.</summary>
        public static Label Text(string text, float px, Color colour, Face face, float tracking = 0f)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            Use(l, face);
            l.style.fontSize = UiTheme.Size(px);
            l.style.color = colour;
            l.style.letterSpacing = tracking * px;
            l.style.marginLeft = 0f; l.style.marginRight = 0f; l.style.marginTop = 0f; l.style.marginBottom = 0f;
            l.style.paddingLeft = 0f; l.style.paddingRight = 0f; l.style.paddingTop = 0f; l.style.paddingBottom = 0f;
            return l;
        }

        /// <summary>A caps label (spec: mono, 14 px at least, +8 % tracking). Never a sentence.</summary>
        public static Label Caps(string text, Color colour, float px = 14f) => Text(text, Mathf.Max(14f, px), colour, Face.Mono, 0.08f);

        /// <summary>A dark plate: what every HUD text sits on over the world.</summary>
        public static VisualElement Plate(float padX = 16f, float padY = 10f)
        {
            var p = new VisualElement { pickingMode = PickingMode.Ignore };
            p.style.backgroundColor = UiTheme.Plate;
            Pad(p, padX, padY);
            return p;
        }

        public static void Pad(VisualElement e, float x, float y)
        {
            e.style.paddingLeft = x; e.style.paddingRight = x; e.style.paddingTop = y; e.style.paddingBottom = y;
        }

        public static void Border(VisualElement e, float width, Color colour, float radius = 0f)
        {
            e.style.borderLeftWidth = width; e.style.borderRightWidth = width; e.style.borderTopWidth = width; e.style.borderBottomWidth = width;
            e.style.borderLeftColor = colour; e.style.borderRightColor = colour; e.style.borderTopColor = colour; e.style.borderBottomColor = colour;
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius; e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        public static VisualElement Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = 0f; e.style.top = 0f; e.style.right = 0f; e.style.bottom = 0f;
            return e;
        }

        public static VisualElement Box(float width = -1f, float height = -1f, Color? colour = null)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            if (width >= 0f) e.style.width = width;
            if (height >= 0f) e.style.height = height;
            if (colour.HasValue) e.style.backgroundColor = colour.Value;
            return e;
        }

        public static VisualElement Row(float gap = 0f)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = Align.Center;
            return r;
        }

        /// <summary>
        /// A key cap: the key's name in mono inside a rounded 2 px outline. <paramref name="size"/> is its height
        /// (30 in menus, 44 for the use prompt).
        /// </summary>
        public static Label KeyCap(string key, Color colour, float size = 30f)
        {
            Label cap = Text(key, size >= 40f ? 18f : 15f, colour, Face.MonoMedium);
            cap.style.minWidth = size; cap.style.height = size;
            cap.style.paddingLeft = 8f; cap.style.paddingRight = 8f;
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;
            Border(cap, 2f, colour, 5f);
            return cap;
        }

        /// <summary>One hint: its key caps, then the word ("↑ ↓ MOVE").</summary>
        public static VisualElement Hint(string word, Color colour, params string[] keys)
        {
            VisualElement row = Row();
            row.style.marginRight = 22f;
            foreach (string k in keys)
            {
                Label cap = KeyCap(k, colour);
                cap.style.marginRight = 8f;
                row.Add(cap);
            }
            row.Add(Text(word, 22f, colour, Face.Cond));
            return row;
        }

        /// <summary>
        /// The use prompt (H5): a 44 px key cap (with a ring that fills while a hold is held), the verb in 28 px bold,
        /// then what it is done to in 24 px. Centred on screen, its top 630 px down, on a plate.
        /// </summary>
        public sealed class Prompt
        {
            public readonly VisualElement Root;
            private readonly Label _cap, _verb, _what;
            private string _key = "", _verbText = "", _whatText = "";

            public Prompt()
            {
                Root = new VisualElement { pickingMode = PickingMode.Ignore };
                Root.style.position = Position.Absolute;
                Root.style.left = 0f; Root.style.right = 0f; Root.style.top = 630f;
                Root.style.alignItems = Align.Center;
                VisualElement plate = Plate(0f, 0f);
                plate.style.flexDirection = FlexDirection.Row;
                plate.style.alignItems = Align.Center;
                plate.style.height = 56f;
                plate.style.paddingLeft = 6f; plate.style.paddingRight = 18f;
                _cap = KeyCap("", UiTheme.Paper, 44f);
                _cap.style.marginRight = 14f;
                plate.Add(_cap);
                _verb = Text("", 28f, UiTheme.Paper, Face.CondBold, 0.03f);
                plate.Add(_verb);
                _what = Text("", 24f, UiTheme.Soft, Face.Cond);
                _what.style.marginLeft = 12f;
                plate.Add(_what);
                Root.Add(plate);
            }

            /// <summary>Show <paramref name="verb"/> (and what it is done to, or null) on <paramref name="key"/>. Rebuilds nothing when unchanged.</summary>
            public void Set(string key, string verb, string what = null)
            {
                what ??= "";
                if (key != _key) { _key = key; _cap.text = key; }
                if (verb != _verbText) { _verbText = verb; _verb.text = verb; }
                if (what != _whatText) { _whatText = what; _what.text = what; _what.style.display = what.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None; }
            }
        }

        // ------------------------------------------------------------------ glyphs follow the last device used

        private static int _polled = -1;
        /// <summary>The last input came from a gamepad: hints show its buttons.</summary>
        public static bool PadUsed { get; private set; }

        /// <summary>Notice which device was used last (cheap; once a frame however often it is called).</summary>
        public static void Poll()
        {
            if (_polled == Time.frameCount) return;
            _polled = Time.frameCount;
            Gamepad gp = Gamepad.current;
            if (gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.buttonWest.wasPressedThisFrame
                || gp.buttonNorth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame || gp.leftShoulder.wasPressedThisFrame
                || gp.rightShoulder.wasPressedThisFrame || gp.dpad.ReadValue().sqrMagnitude > 0.25f
                || gp.leftStick.ReadValue().sqrMagnitude > 0.3f || gp.rightStick.ReadValue().sqrMagnitude > 0.3f))
            { PadUsed = true; return; }
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if ((kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 9f)))
                PadUsed = false;
        }

        /// <summary>The keyboard's name for a key, or the gamepad's if one was used last.</summary>
        public static string Key(string keyboard, string pad) { Poll(); return PadUsed ? pad : keyboard; }

        /// <summary>Linear ease towards <paramref name="target"/> taking <paramref name="inSeconds"/> to rise and <paramref name="outSeconds"/> to fall.</summary>
        public static float Fade(float now, bool target, float dt, float inSeconds = 0.15f, float outSeconds = 0.25f) =>
            Mathf.MoveTowards(now, target ? 1f : 0f, dt / Mathf.Max(0.001f, target ? inSeconds : outSeconds));

        /// <summary>Shown or not, and how much: opacity, and a slide of <paramref name="slide"/> px from where it sits (none with reduced motion).</summary>
        public static void Show(VisualElement e, float k, Vector2 slide)
        {
            e.style.display = k > 0.001f ? DisplayStyle.Flex : DisplayStyle.None;
            e.style.opacity = k;
            float s = UiTheme.ReducedMotion ? 0f : 1f - Mathf.SmoothStep(0f, 1f, k);
            e.style.translate = new Translate(slide.x * s, slide.y * s);
        }

        /// <summary>Clip to <paramref name="max"/> characters with an ellipsis.</summary>
        public static string Clip(string s, int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0, Math.Max(0, max - 1)) + "…";
    }
}
