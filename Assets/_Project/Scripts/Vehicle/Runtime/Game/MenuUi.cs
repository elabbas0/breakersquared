using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What the main menu and the pause menu are both made of, so they are one interface and match the HUD: flat
    /// black panels with an accent bar, white capitals, square corners (<see cref="UiTheme"/>).
    /// <para>A menu is a <see cref="MenuScreen"/>: a heading and a column of rows. A row either does something or
    /// holds a value that is stepped left and right. One row is always selected. <see cref="MenuNav"/> moves the
    /// selection from the keyboard and the gamepad; the mouse selects by pointing and acts by clicking. The rows are
    /// not UI Toolkit buttons on purpose: the keys are read here, in one place, so a key press is never taken twice.</para>
    /// </summary>
    public static class MenuUi
    {
        // Menu words. UiStrings is asked first, so a translation table that has these keys wins.
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            ["menu.title"] = "BREAKER²", ["menu.subtitle"] = "HEAVY HAULAGE, OFF THE ROAD",
            ["menu.continue"] = "CONTINUE", ["menu.play"] = "PLAY", ["menu.settings"] = "SETTINGS", ["menu.quit"] = "QUIT", ["menu.back"] = "BACK",
            ["menu.maps"] = "CHOOSE A MAP", ["menu.no_maps"] = "NO MAPS ARE BUILT IN. BUILD ONE FROM BREAKER > MAPS.",
            ["menu.loading"] = "LOADING", ["menu.load_failed"] = "THAT MAP COULD NOT BE LOADED",
            ["menu.not_started"] = "NOT STARTED", ["menu.runs"] = "RUNS", ["menu.paid"] = "PAID", ["menu.test_ground"] = "TEST GROUND",
            ["menu.paused"] = "PAUSED", ["menu.start_without"] = "START WITHOUT THE OTHERS",
            ["menu.new_game"] = "NEW GAME", ["menu.together"] = "PLAY TOGETHER", ["menu.host"] = "HOST", ["menu.join"] = "JOIN", ["menu.crew"] = "CREW", ["menu.start"] = "START",
            ["menu.address"] = "ADDRESS", ["menu.connect"] = "CONNECT", ["menu.join.how"] = "TYPE THE ADDRESS THE HOST SEES UNDER THEIR COMPASS.",
            ["menu.host.how"] = "THE GAME STARTS AT ONCE. YOUR CREW JOINS YOU THERE.", ["set.controls"] = "CONTROLS", ["set.consequences"] = "CONSEQUENCES", ["set.anomalies"] = "STRANGE THINGS", ["set.needs"] = "HUNGER, THIRST, COLD", ["set.controls.how"] = "CHOOSE A CONTROL, THEN PRESS ITS NEW KEY. ESC LEAVES IT AS IT IS.",
            ["set.controls.next"] = "NEXT PAGE", ["set.controls.reset"] = "ALL BACK TO DEFAULT", ["menu.recover"] = "RECOVER VEHICLE", ["menu.resume"] = "RESUME", ["menu.main_menu"] = "MAIN MENU", ["menu.online"] = "THE GAME GOES ON: YOU ARE PLAYING WITH SOMEONE",
            ["menu.hint"] = "UP / DOWN  SELECT      LEFT / RIGHT  CHANGE      ENTER  CHOOSE      ESC  BACK",
            ["set.volume"] = "MASTER VOLUME", ["set.quality"] = "GRAPHICS", ["set.fullscreen"] = "FULL SCREEN", ["set.vsync"] = "VSYNC",
            ["set.mouse"] = "MOUSE SENSITIVITY", ["set.fov"] = "FIELD OF VIEW", ["set.text"] = "TEXT SIZE", ["set.contrast"] = "HIGH CONTRAST",
            ["set.motion"] = "REDUCED MOTION", ["set.on"] = "ON", ["set.off"] = "OFF",
            ["map.Hauler_Test"] = "PROVING GROUND", ["map.M1_TireTest"] = "TYRE TEST",
        };

        public static string T(string key)
        {
            string s = UiStrings.Get(key);
            if (s != key) return s;
            return English.TryGetValue(key, out s) ? s : key;
        }

        /// <summary>True if <paramref name="key"/> has a word of its own (and is not just echoed back).</summary>
        public static bool Has(string key) => UiStrings.Get(key) != key || English.ContainsKey(key);

        public static readonly Color Dark = new Color(0.02f, 0.02f, 0.03f);

        public static Label Text(string text, float size, Color color, bool bold)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = UiTheme.Size(size);
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.marginLeft = 0f; l.style.marginRight = 0f; l.style.marginTop = 0f; l.style.marginBottom = 0f;
            l.style.paddingLeft = 0f; l.style.paddingRight = 0f; l.style.paddingTop = 0f; l.style.paddingBottom = 0f;
            return l;
        }

        public static VisualElement Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = 0f; e.style.top = 0f; e.style.right = 0f; e.style.bottom = 0f;
            return e;
        }

        /// <summary>
        /// Lay a menu out on <paramref name="root"/>: the game's name top left, the current screen under it, the keys
        /// along the bottom. Returns the element the current screen goes in. <paramref name="dim"/> darkens the whole
        /// picture behind (a game going on); otherwise only a band down the left, so a scene behind stays in view.
        /// </summary>
        public static VisualElement Frame(VisualElement root, bool dim, string title, string subtitle)
        {
            root.Clear();
            root.style.flexGrow = 1f;
            root.pickingMode = PickingMode.Ignore;

            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = 0f; shade.style.top = 0f; shade.style.bottom = 0f;
            if (dim) { shade.style.right = 0f; shade.style.backgroundColor = new Color(0.02f, 0.025f, 0.03f, UiTheme.HighContrast ? 0.85f : 0.6f); }
            else { shade.style.width = Length.Percent(44f); shade.style.backgroundColor = UiTheme.PanelSoft; }
            root.Add(shade);

            var column = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            column.style.flexDirection = FlexDirection.Column;
            column.style.justifyContent = Justify.Center;
            column.style.alignItems = Align.FlexStart;
            column.style.paddingLeft = 96f;
            root.Add(column);

            Label name = Text(title, 64f, UiTheme.Ink, true);
            name.style.letterSpacing = 10f;
            column.Add(name);
            if (!string.IsNullOrEmpty(subtitle))
            {
                Label sub = Text(subtitle, 13f, UiTheme.Accent, true);
                sub.style.letterSpacing = 4f;
                sub.style.marginTop = 2f;
                column.Add(sub);
            }
            var host = new VisualElement { pickingMode = PickingMode.Ignore };
            host.style.marginTop = 30f;
            column.Add(host);

            Label hint = Text(T("menu.hint"), 12f, UiTheme.Dim, true);
            hint.style.position = Position.Absolute;
            hint.style.left = 96f; hint.style.bottom = 26f;
            hint.style.letterSpacing = 1.5f;
            root.Add(hint);
            Label version = Text(BreakerBuild.Version.ToUpperInvariant(), 11f, UiTheme.Dim, true);
            version.style.position = Position.Absolute;
            version.style.right = 40f; version.style.bottom = 26f;
            version.style.letterSpacing = 2f;
            root.Add(version);
            return host;
        }

        private static string OnOff(bool on) => T(on ? "set.on" : "set.off");

        /// <summary>
        /// The settings screen. Every change is put into effect and saved at once. <paramref name="lookChanged"/> is
        /// called when text size or contrast changes, because the menu itself then has to be drawn again.
        /// </summary>
        public static MenuScreen Settings(Action back, Action lookChanged, Action controls = null)
        {
            var s = new MenuScreen(T("menu.settings"), null) { Back = back };
            void Done() { GameSettings.Apply(); GameSettings.Save(); }

            s.AddValue(T("set.volume"), () => Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + " %",
                d => { GameSettings.MasterVolume = Mathf.Clamp01(Mathf.Round(GameSettings.MasterVolume * 20f + d) / 20f); Done(); });

            string[] levels = QualitySettings.names;
            if (levels.Length > 1)
                s.AddValue(T("set.quality"), () => levels[Mathf.Clamp(GameSettings.Quality, 0, levels.Length - 1)].ToUpperInvariant(),
                    d => { GameSettings.Quality = (GameSettings.Quality + d + levels.Length) % levels.Length; Done(); });

            s.AddValue(T("set.fullscreen"), () => OnOff(GameSettings.Fullscreen), d => { GameSettings.Fullscreen = !GameSettings.Fullscreen; Done(); });
            s.AddValue(T("set.vsync"), () => OnOff(GameSettings.VSync), d => { GameSettings.VSync = !GameSettings.VSync; Done(); });

            // Shown as 1 to 20: the number underneath means nothing to anyone.
            s.AddValue(T("set.mouse"), () => Mathf.RoundToInt(GameSettings.MouseSensitivity / 0.02f).ToString(),
                d => { GameSettings.MouseSensitivity = Mathf.Clamp(Mathf.Round(GameSettings.MouseSensitivity / 0.02f + d) * 0.02f, 0.02f, 0.4f); Done(); });

            s.AddValue(T("set.fov"), () => Mathf.RoundToInt(GameSettings.FieldOfView) + "°",
                d => { GameSettings.FieldOfView = Mathf.Clamp(Mathf.Round(GameSettings.FieldOfView / 5f + d) * 5f, 50f, 100f); Done(); });

            s.AddValue(T("set.text"), () => Mathf.RoundToInt(UiTheme.TextScale * 100f) + " %",
                d => { UiTheme.TextScale = Mathf.Round(UiTheme.TextScale * 10f + d) / 10f; PlayerPrefs.Save(); lookChanged?.Invoke(); });
            s.AddValue(T("set.contrast"), () => OnOff(UiTheme.HighContrast),
                d => { UiTheme.HighContrast = !UiTheme.HighContrast; PlayerPrefs.Save(); lookChanged?.Invoke(); });
            s.AddValue(T("set.motion"), () => OnOff(UiTheme.ReducedMotion),
                d => { UiTheme.ReducedMotion = !UiTheme.ReducedMotion; PlayerPrefs.Save(); });

            // Hunger, thirst and cold: off, gentle, as meant, or harder.
            string[] needs = { "OFF", "RELAXED", "NORMAL", "HARDY" };
            s.AddValue(T("set.needs"), () => needs[Mathf.Clamp(PlayerPrefs.GetInt("settings.needs", 2), 0, 3)],
                d => { PlayerPrefs.SetInt("settings.needs", (PlayerPrefs.GetInt("settings.needs", 2) + d + 4) % 4); PlayerPrefs.Save(); });
            string[] mercy = { "FORGIVING", "NORMAL", "HARSH" };
            s.AddValue(T("set.consequences"), () => mercy[Mathf.Clamp(PlayerPrefs.GetInt("settings.consequences", 1), 0, 2)],
                d => { PlayerPrefs.SetInt("settings.consequences", (PlayerPrefs.GetInt("settings.consequences", 1) + d + 3) % 3); PlayerPrefs.Save(); });
            string[] odd = { "OFF", "SUBTLE", "NORMAL", "UNSETTLING" };
            s.AddValue(T("set.anomalies"), () => odd[Mathf.Clamp(PlayerPrefs.GetInt("settings.anomalies", 2), 0, 3)],
                d => { PlayerPrefs.SetInt("settings.anomalies", (PlayerPrefs.GetInt("settings.anomalies", 2) + d + 4) % 4); PlayerPrefs.Save(); });
            if (controls != null) s.Add(T("set.controls"), controls);
            s.Add(T("menu.back"), back);
            s.Select(0);
            return s;
        }

        /// <summary>
        /// One page of Settings > Controls: every control of a group with the key it is on. Choosing a row waits
        /// for the new key (Escape leaves it). <paramref name="page"/> shows another page; the last row but one
        /// puts every control back as shipped.
        /// </summary>
        public static MenuScreen ControlsPage(int page, Action back, Action<int> showPage)
        {
            string[] groups = Controls.Groups;
            page = ((page % groups.Length) + groups.Length) % groups.Length;
            MenuScreen s = null;
            s = new MenuScreen(T("set.controls") + "  ·  " + groups[page], T("set.controls.how")) { Back = back };
            foreach (Controls.Control c in Controls.In(groups[page]))
            {
                Controls.Control control = c;
                MenuRow row = s.Add(control.Label, () => { Controls.Rebind(control, () => s.Refresh()); s.Refresh(); });
                row.Read = () => control.Key;
            }
            s.Add(T("set.controls.next"), () => showPage(page + 1), $"{page + 1} / {groups.Length}");
            s.Add(T("set.controls.reset"), () => { Controls.Reset(); s.Refresh(); });
            s.Add(T("menu.back"), back);
            s.Refresh();
            s.Select(0);
            return s;
        }
    }

    /// <summary>One row of a menu.</summary>
    public sealed class MenuRow
    {
        public VisualElement Row;
        public Label Name, Value;
        /// <summary>What choosing the row does (rows that only do something).</summary>
        public Action Activate;
        /// <summary>Step the row's value down (−1) or up (+1) (rows that hold a value).</summary>
        public Action<int> Adjust;
        /// <summary>The text on the right of the row, read again after every change.</summary>
        public Func<string> Read;
    }

    /// <summary>A heading and a column of rows, one of them selected.</summary>
    public sealed class MenuScreen
    {
        /// <summary>The whole screen: put it in the element <see cref="MenuUi.Frame"/> returned.</summary>
        public readonly VisualElement Root;
        /// <summary>The panel the rows are in, for anything else a screen wants to show (a progress bar).</summary>
        public readonly VisualElement Body;
        public readonly List<MenuRow> Items = new List<MenuRow>();
        public int Selected { get; private set; } = -1;
        /// <summary>What Escape does on this screen. None = nothing.</summary>
        public Action Back;

        public MenuScreen(string heading, string note)
        {
            Root = new VisualElement { pickingMode = PickingMode.Ignore };
            Root.style.flexDirection = FlexDirection.Row;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.width = 5f;
            bar.style.backgroundColor = UiTheme.Accent;
            Root.Add(bar);

            Body = new VisualElement { pickingMode = PickingMode.Position };       // takes the pointer, so a click on the panel goes no further
            Body.style.backgroundColor = UiTheme.Panel;
            Body.style.paddingLeft = 22f; Body.style.paddingRight = 22f; Body.style.paddingTop = 16f; Body.style.paddingBottom = 18f;
            Body.style.width = 520f * Mathf.Max(1f, UiTheme.TextScale);
            Label h = MenuUi.Text(heading, 20f, UiTheme.Ink, true);
            h.style.letterSpacing = 3f;
            Body.Add(h);
            if (!string.IsNullOrEmpty(note))
            {
                Label n = MenuUi.Text(note, 12f, UiTheme.Accent, true);
                n.style.letterSpacing = 1.5f;
                n.style.whiteSpace = WhiteSpace.Normal;
                n.style.marginTop = 4f;
                Body.Add(n);
            }
            var gap = new VisualElement { pickingMode = PickingMode.Ignore };
            gap.style.height = 8f;
            Body.Add(gap);
            Root.Add(Body);
        }

        /// <summary>A row that does something when chosen. <paramref name="right"/> is fixed text on its right (a map's progress), or null.</summary>
        public MenuRow Add(string label, Action activate, string right = null)
        {
            MenuRow item = Row(label);
            item.Activate = activate;
            if (right != null) item.Read = () => right;
            Draw(Items.Count - 1);
            return item;
        }

        /// <summary>A row that holds a value: left and right step it.</summary>
        public MenuRow AddValue(string label, Func<string> read, Action<int> adjust)
        {
            MenuRow item = Row(label);
            item.Read = read;
            item.Adjust = adjust;
            Draw(Items.Count - 1);
            return item;
        }

        private MenuRow Row(string label)
        {
            var item = new MenuRow();
            int index = Items.Count;
            var row = new VisualElement { pickingMode = PickingMode.Position };
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 4f;
            row.style.paddingLeft = 12f; row.style.paddingRight = 12f; row.style.paddingTop = 9f; row.style.paddingBottom = 9f;
            item.Name = MenuUi.Text(label, 15f, UiTheme.Ink, true);
            item.Name.style.letterSpacing = 2f;
            row.Add(item.Name);
            item.Value = MenuUi.Text("", 13f, UiTheme.Ink, true);
            item.Value.style.letterSpacing = 1.5f;
            row.Add(item.Value);
            item.Row = row;

            // Pointing at a row selects it; clicking it chooses it, or steps its value (left of the value = down, right = up).
            row.RegisterCallback<PointerEnterEvent>(e => Select(index));
            row.RegisterCallback<ClickEvent>(e =>
            {
                Select(index);
                if (item.Adjust != null) Step(e.position.x < item.Value.worldBound.center.x ? -1 : 1);
                else item.Activate?.Invoke();
            });
            Items.Add(item);
            Body.Add(row);
            return item;
        }

        /// <summary>Draw every row again (something the rows show has changed under them).</summary>
        public void Refresh()
        {
            for (int i = 0; i < Items.Count; i++) Draw(i);
        }

        public void Select(int index)
        {
            if (Items.Count == 0) { Selected = -1; return; }
            index = Mathf.Clamp(index, 0, Items.Count - 1);
            if (index == Selected) return;
            int was = Selected;
            Selected = index;
            if (was >= 0 && was < Items.Count) Draw(was);
            Draw(index);
        }

        public void Move(int by)
        {
            if (Items.Count == 0) return;
            Select(((Selected < 0 ? 0 : Selected + by) % Items.Count + Items.Count) % Items.Count);
        }

        /// <summary>Choose the selected row: do what it does, or step its value up.</summary>
        public void Choose()
        {
            if (Selected < 0 || Selected >= Items.Count) return;
            MenuRow item = Items[Selected];
            if (item.Adjust != null) Step(1);
            else item.Activate?.Invoke();
        }

        /// <summary>Step the selected row's value, if it has one.</summary>
        public void Step(int by)
        {
            if (Selected < 0 || Selected >= Items.Count) return;
            MenuRow item = Items[Selected];
            if (item.Adjust == null) return;
            item.Adjust(by);
            Draw(Selected);
        }

        // The selected row is the HUD's button: white, with black lettering. The rest are plain lines on the panel.
        private void Draw(int index)
        {
            MenuRow item = Items[index];
            bool on = index == Selected;
            item.Row.style.backgroundColor = on ? UiTheme.Ink : new Color(1f, 1f, 1f, 0.04f);
            item.Name.style.color = on ? MenuUi.Dark : UiTheme.Ink;
            item.Value.style.color = on ? MenuUi.Dark : UiTheme.Dim;
            string value = item.Read != null ? item.Read() : "";
            item.Value.text = on && item.Adjust != null ? "<   " + value + "   >" : value;
        }
    }

    /// <summary>
    /// The keyboard and the gamepad on a menu: up and down move the selection, left and right step a value, Enter,
    /// Space or the bottom face button choose, Escape or the right face button go back. A held direction repeats.
    /// Uses unscaled time, so it works while the game is stopped.
    /// </summary>
    public sealed class MenuNav
    {
        private int _heldX, _heldY;
        private float _repeatAt;

        public void Step(MenuScreen screen)
        {
            if (screen == null || Controls.Rebinding != null) return;       // the next key belongs to the control being set
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;

            int x = 0, y = 0;
            if (kb != null)
            {
                if (kb.upArrowKey.isPressed || kb.wKey.isPressed) y = -1;
                else if (kb.downArrowKey.isPressed || kb.sKey.isPressed) y = 1;
                if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) x = -1;
                else if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) x = 1;
            }
            if (gp != null && x == 0 && y == 0)
            {
                Vector2 stick = gp.leftStick.ReadValue();
                if (gp.dpad.up.isPressed || stick.y > 0.55f) y = -1;
                else if (gp.dpad.down.isPressed || stick.y < -0.55f) y = 1;
                if (gp.dpad.left.isPressed || stick.x < -0.55f) x = -1;
                else if (gp.dpad.right.isPressed || stick.x > 0.55f) x = 1;
            }
            if (y != 0) x = 0;      // one thing at a time: a stick pushed up and a little sideways is up

            float now = Time.unscaledTime;
            bool fresh = x != _heldX || y != _heldY;
            if ((x != 0 || y != 0) && (fresh || now >= _repeatAt))
            {
                _repeatAt = now + (fresh ? 0.38f : y != 0 ? 0.13f : 0.07f);
                if (y != 0) screen.Move(y);
                else screen.Step(x);
            }
            _heldX = x; _heldY = y;

            bool choose = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                       || (gp != null && gp.buttonSouth.wasPressedThisFrame);
            bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame);
            if (choose) screen.Choose();
            else if (back) screen.Back?.Invoke();
        }

        /// <summary>Forget what is held, so a key still down from the last screen does not act on the next.</summary>
        public void Reset(int x = 0, int y = 0)
        {
            _heldX = x; _heldY = y;
            _repeatAt = Time.unscaledTime + 0.38f;
        }
    }
}
