using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What the main menu and the pause menu are both made of, so they are one interface and match the HUD
    /// (design/quick-specs/ui-overhaul-2026-12-07.md): the menu colour, Barlow Condensed words, mono values, amber for
    /// what is selected, key caps for the keys (<see cref="UiTheme"/>, <see cref="UiKit"/>).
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
            ["menu.address"] = "ADDRESS", ["menu.connect"] = "CONNECT", ["menu.join.how"] = "Type the address the host sees under their compass.",
            ["menu.host.how"] = "The game starts at once. Your crew joins you there.", ["set.controls"] = "CONTROLS", ["set.consequences"] = "CONSEQUENCES", ["set.anomalies"] = "STRANGE THINGS", ["set.needs"] = "HUNGER, THIRST, COLD", ["set.controls.how"] = "Choose a control, then press its new key. Esc leaves it as it is.",
            ["set.controls.next"] = "NEXT PAGE", ["set.controls.reset"] = "ALL BACK TO DEFAULT", ["menu.recover"] = "RECOVER VEHICLE", ["menu.resume"] = "RESUME", ["menu.main_menu"] = "MAIN MENU", ["menu.online"] = "THE GAME GOES ON · YOU ARE PLAYING WITH SOMEONE",
            ["menu.leave"] = "LEAVE FOR THE MAIN MENU?", ["menu.leave.how"] = "The day is kept as it was last saved.", ["menu.stay"] = "STAY",
            ["hint.select"] = "SELECT", ["hint.change"] = "CHANGE", ["hint.choose"] = "CHOOSE", ["hint.back"] = "BACK", ["hint.tab"] = "TAB",
            ["status.time"] = "TIME", ["status.money"] = "MONEY", ["status.load"] = "LOAD", ["status.vehicle"] = "VEHICLE", ["status.saved"] = "LAST SAVE",
            ["status.on_foot"] = "ON FOOT", ["status.nothing"] = "NOTHING", ["status.never"] = "NOT YET",
            ["tab.graphics"] = "GRAPHICS", ["tab.audio"] = "AUDIO", ["tab.controls"] = "CONTROLS", ["tab.access"] = "ACCESSIBILITY", ["tab.game"] = "GAME",
            ["set.volume"] = "MASTER VOLUME", ["set.quality"] = "QUALITY", ["set.scale"] = "RENDER SCALE", ["set.fullscreen"] = "FULL SCREEN", ["set.vsync"] = "VSYNC",
            ["set.mouse"] = "MOUSE SENSITIVITY", ["set.fov"] = "FIELD OF VIEW", ["set.text"] = "TEXT SIZE", ["set.contrast"] = "HIGH CONTRAST",
            ["set.motion"] = "REDUCED MOTION", ["set.on"] = "ON", ["set.off"] = "OFF", ["set.keys"] = "KEYS",
            ["set.sub_size"] = "SUBTITLE SIZE", ["set.sub_back"] = "SUBTITLE BACKGROUND", ["set.gear"] = "GEAR ON SCREEN",
            ["help.volume"] = "Everything you hear, together.",
            ["set.driver_voice"] = "YOUR VOICE", ["set.voice_man"] = "MAN", ["set.voice_woman"] = "WOMAN",
            ["help.driver_voice"] = "The voice your driver mutters in. Only you hear it.",
            ["help.quality"] = "How much the picture is worked on. Lower runs faster.",
            ["help.scale"] = "The picture is drawn at this share of the window, then stretched. Lower runs faster and looks softer.",
            ["help.fullscreen"] = "Fill the screen, or play in a window.",
            ["help.vsync"] = "Wait for the screen between pictures. No tearing; a little more delay.",
            ["help.fov"] = "How wide you see. Wider shows more of the cab and the road.",
            ["help.mouse"] = "How far the view turns for a move of the mouse.",
            ["help.keys"] = "Every control and the key it is on. Choose one, then press its new key.",
            ["help.text"] = "The size of every word on screen.",
            ["help.contrast"] = "Solid plates behind the words and brighter amber.",
            ["help.motion"] = "No sliding, shaking or swelling: things fade in and out instead.",
            ["help.sub_size"] = "How big the words people say are.",
            ["help.sub_back"] = "How solid the plate behind the subtitles is.",
            ["help.gear"] = "Show the gear and the drive mode bottom right while driving. The dashboard says it too.",
            ["help.needs"] = "How fast you get hungry, thirsty and cold. Off: never.",
            ["help.consequences"] = "What a crash, a lost load or a fall costs.",
            ["help.anomalies"] = "How much of the strange the country shows you.",
            ["help.back"] = "Every change is made and kept at once.",
            ["end.label"] = "END OF DEMO", ["end.thanks"] = "THANKS FOR DRIVING.", ["end.runs"] = "LOADS DELIVERED", ["end.lost"] = "DRIVERS LOST", ["end.faster"] = "HOLD  ·  FASTER", ["end.skip"] = "SKIP",
            ["out.title"] = "YOU PASSED OUT", ["out.cold"] = "HYPOTHERMIA", ["out.thirst"] = "THIRST", ["out.hunger"] = "HUNGER", ["out.hit"] = "HIT BY A VEHICLE", ["out.water"] = "UNDER WATER", ["out.faint"] = "EXHAUSTION",
            ["out.when"] = "It is {0}. Nobody saw it happen.", ["out.wait"] = "WAIT IT OUT", ["out.wait.how"] = "Lie where you fell until you come to. The cold or the water may finish it first.", ["out.wait.cost"] = "COSTS HOURS · MAYBE THE DRIVER",
            ["out.hut"] = "WAKE IN THE HUT", ["out.hut.how"] = "Somebody finds you and carries you in. You wake fed and warm.", ["out.hut.cost"] = "COSTS {0} HOURS · {1}", ["out.found"] = "SOMEBODY FOUND YOU.", ["out.not_conscious"] = "YOU'RE NOT CONSCIOUS",
            ["note.read"] = "READ",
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
        /// <summary>The selected value row's ground.</summary>
        public static readonly Color Selected = new Color(0x22 / 255f, 0x1F / 255f, 0x12 / 255f);

        /// <summary>A label in the game's type: bold is Barlow Condensed 600, plain is Barlow.</summary>
        public static Label Text(string text, float size, Color color, bool bold) =>
            UiKit.Text(text, size, color, bold ? UiKit.Face.CondSemi : UiKit.Face.Body);

        public static VisualElement Fill(VisualElement e) => UiKit.Fill(e);

        private static VisualElement _hints;
        private static MenuScreen _hintsFor;
        private static bool _hintsPad;

        /// <summary>
        /// Lay a menu out on <paramref name="root"/>: the game's name (168 px, the ² in amber) or a screen title (72 px)
        /// top left, the current screen under it, key caps for the keys bottom left and the build bottom right. Returns
        /// the element the current screen goes in. <paramref name="dim"/> covers the whole picture (a game going on);
        /// otherwise a band down the left, so the scene behind stays in view.
        /// </summary>
        public static VisualElement Frame(VisualElement root, bool dim, string title, string subtitle)
        {
            root.Clear();
            root.style.flexGrow = 1f;
            root.pickingMode = PickingMode.Ignore;
            bool logo = title.EndsWith("²", StringComparison.Ordinal);

            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = 0f; shade.style.top = 0f; shade.style.bottom = 0f;
            Color menu = UiTheme.Menu;
            if (dim) { shade.style.right = 0f; menu.a = UiTheme.HighContrast ? 0.96f : 0.84f; }
            else { shade.style.width = Length.Percent(50f); menu.a = UiTheme.HighContrast ? 0.96f : 0.86f; }
            shade.style.backgroundColor = menu;
            root.Add(shade);

            Label name = UiKit.Text(logo ? title.Substring(0, title.Length - 1) + $"<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Amber)}>²</color>" : title,
                logo ? 168f : 72f, UiTheme.Paper, UiKit.Face.CondBold, logo ? 0.01f : 0.02f);
            name.enableRichText = true;
            name.style.position = Position.Absolute;
            name.style.left = 96f; name.style.top = logo ? 130f : 180f;
            root.Add(name);
            if (!string.IsNullOrEmpty(subtitle))
            {
                Label sub = UiKit.Text(subtitle, 30f, UiTheme.Soft, UiKit.Face.Cond, 0.04f);
                sub.style.position = Position.Absolute;
                sub.style.left = 100f; sub.style.top = logo ? 320f : 270f;
                root.Add(sub);
            }

            var host = new VisualElement { pickingMode = PickingMode.Ignore };
            host.style.position = Position.Absolute;
            host.style.left = 96f; host.style.top = logo ? 400f : 300f; host.style.right = 96f;
            root.Add(host);

            _hints = UiKit.Row();
            _hints.pickingMode = PickingMode.Ignore;
            _hints.style.position = Position.Absolute;
            _hints.style.left = 96f; _hints.style.bottom = 54f;
            root.Add(_hints);
            _hintsFor = null;

            Label version = UiKit.Text(BreakerBuild.Version.ToUpperInvariant(), 15f, UiTheme.Muted, UiKit.Face.Mono, 0.06f);
            version.style.position = Position.Absolute;
            version.style.right = 96f; version.style.bottom = 58f;
            root.Add(version);
            return host;
        }

        /// <summary>The key caps along the bottom, for <paramref name="screen"/> and the device used last.</summary>
        internal static void Hints(MenuScreen screen)
        {
            if (_hints == null || screen == null) return;
            UiKit.Poll();
            if (screen == _hintsFor && UiKit.PadUsed == _hintsPad) return;
            _hintsFor = screen; _hintsPad = UiKit.PadUsed;
            _hints.Clear();
            bool pad = UiKit.PadUsed;
            Color c = UiTheme.Soft;
            if (screen.Items.Count > 1) _hints.Add(UiKit.Hint(T("hint.select"), c, pad ? "D-PAD" : "↑ ↓"));
            if (screen.Items.Exists(i => i.Adjust != null)) _hints.Add(UiKit.Hint(T("hint.change"), c, pad ? "◀ ▶" : "← →"));
            if (screen.TabGo != null) _hints.Add(UiKit.Hint(T("hint.tab"), c, pad ? "LB" : "Q", pad ? "RB" : "E"));
            if (screen.Items.Count > 0) _hints.Add(UiKit.Hint(T("hint.choose"), c, pad ? "A" : "ENTER"));
            if (screen.Back != null) _hints.Add(UiKit.Hint(T("hint.back"), c, pad ? "B" : "ESC"));
        }

        private static string OnOff(bool on) => T(on ? "set.on" : "set.off");

        /// <summary>The settings tabs, in order.</summary>
        public static readonly string[] Tabs = { "tab.graphics", "tab.audio", "tab.controls", "tab.access", "tab.game" };

        /// <summary>
        /// The settings screen, one tab of it. Every change is put into effect and saved at once. <paramref name="lookChanged"/>
        /// is called when text size or contrast changes, because the menu itself then has to be drawn again;
        /// <paramref name="showTab"/> shows another tab.
        /// </summary>
        public static MenuScreen Settings(int tab, Action back, Action lookChanged, Action<int> showTab, Action controls = null)
        {
            tab = ((tab % Tabs.Length) + Tabs.Length) % Tabs.Length;
            var s = new MenuScreen(T("menu.settings"), null) { Back = back };
            s.SetTabs(Tabs, tab, showTab);
            void Done() { GameSettings.Apply(); GameSettings.Save(); }

            switch (Tabs[tab])
            {
                case "tab.graphics":
                {
                    string[] levels = QualitySettings.names;
                    if (levels.Length > 1)
                        s.AddValue(T("set.quality"), () => levels[Mathf.Clamp(GameSettings.Quality, 0, levels.Length - 1)].ToUpperInvariant(),
                            d => { GameSettings.Quality = (GameSettings.Quality + d + levels.Length) % levels.Length; Done(); }).Help = T("help.quality");
                    s.AddValue(T("set.scale"), () => Mathf.RoundToInt(GameSettings.RenderScale * 100f) + " %",
                        d => { GameSettings.RenderScale = Mathf.Clamp(Mathf.Round(GameSettings.RenderScale * 10f + d) / 10f, 0.5f, 1f); Done(); }).Help = T("help.scale");
                    s.AddValue(T("set.fullscreen"), () => OnOff(GameSettings.Fullscreen), d => { GameSettings.Fullscreen = !GameSettings.Fullscreen; Done(); }).Help = T("help.fullscreen");
                    s.AddValue(T("set.vsync"), () => OnOff(GameSettings.VSync), d => { GameSettings.VSync = !GameSettings.VSync; Done(); }).Help = T("help.vsync");
                    s.AddValue(T("set.fov"), () => Mathf.RoundToInt(GameSettings.FieldOfView) + "°",
                        d => { GameSettings.FieldOfView = Mathf.Clamp(Mathf.Round(GameSettings.FieldOfView / 5f + d) * 5f, 50f, 100f); Done(); }).Help = T("help.fov");
                    break;
                }
                case "tab.audio":
                    s.AddValue(T("set.volume"), () => Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + " %",
                        d => { GameSettings.MasterVolume = Mathf.Clamp01(Mathf.Round(GameSettings.MasterVolume * 20f + d) / 20f); Done(); }).Help = T("help.volume");
                    s.AddValue(T("set.driver_voice"), () => T(GameSettings.DriverVoice == 1 ? "set.voice_woman" : "set.voice_man"),
                        d => { GameSettings.DriverVoice = 1 - GameSettings.DriverVoice; }).Help = T("help.driver_voice");
                    break;
                case "tab.controls":
                    // Shown as 1 to 20: the number underneath means nothing to anyone.
                    s.AddValue(T("set.mouse"), () => Mathf.RoundToInt(GameSettings.MouseSensitivity / 0.02f).ToString(),
                        d => { GameSettings.MouseSensitivity = Mathf.Clamp(Mathf.Round(GameSettings.MouseSensitivity / 0.02f + d) * 0.02f, 0.02f, 0.4f); Done(); }).Help = T("help.mouse");
                    if (controls != null) s.Add(T("set.keys"), controls).Help = T("help.keys");
                    break;
                case "tab.access":
                    s.AddValue(T("set.text"), () => Mathf.RoundToInt(UiTheme.TextScale * 100f) + " %",
                        d => { UiTheme.TextScale = Mathf.Round(UiTheme.TextScale * 10f + d) / 10f; PlayerPrefs.Save(); lookChanged?.Invoke(); }).Help = T("help.text");
                    s.AddValue(T("set.contrast"), () => OnOff(UiTheme.HighContrast),
                        d => { UiTheme.HighContrast = !UiTheme.HighContrast; PlayerPrefs.Save(); lookChanged?.Invoke(); }).Help = T("help.contrast");
                    s.AddValue(T("set.motion"), () => OnOff(UiTheme.ReducedMotion),
                        d => { UiTheme.ReducedMotion = !UiTheme.ReducedMotion; PlayerPrefs.Save(); }).Help = T("help.motion");
                    s.AddValue(T("set.sub_size"), () => UiTheme.SubtitleNames[UiTheme.SubtitleSize],
                        d => { UiTheme.SubtitleSize = Mathf.Clamp(UiTheme.SubtitleSize + d, 0, UiTheme.SubtitlePx.Length - 1); PlayerPrefs.Save(); }).Help = T("help.sub_size");
                    s.AddValue(T("set.sub_back"), () => Mathf.RoundToInt(UiTheme.SubtitleBackground * 100f) + " %",
                        d => { UiTheme.SubtitleBackground = Mathf.Clamp01(Mathf.Round(UiTheme.SubtitleBackground * 10f + d) / 10f); PlayerPrefs.Save(); }).Help = T("help.sub_back");
                    s.AddValue(T("set.gear"), () => OnOff(UiTheme.ScreenGear),
                        d => { UiTheme.ScreenGear = !UiTheme.ScreenGear; PlayerPrefs.Save(); }).Help = T("help.gear");
                    break;
                default:
                {
                    // Hunger, thirst and cold: off, gentle, as meant, or harder.
                    string[] needs = { "OFF", "RELAXED", "NORMAL", "HARDY" };
                    s.AddValue(T("set.needs"), () => needs[Mathf.Clamp(PlayerPrefs.GetInt("settings.needs", 2), 0, 3)],
                        d => { PlayerPrefs.SetInt("settings.needs", (PlayerPrefs.GetInt("settings.needs", 2) + d + 4) % 4); PlayerPrefs.Save(); }).Help = T("help.needs");
                    string[] mercy = { "FORGIVING", "NORMAL", "HARSH" };
                    s.AddValue(T("set.consequences"), () => mercy[Mathf.Clamp(PlayerPrefs.GetInt("settings.consequences", 1), 0, 2)],
                        d => { PlayerPrefs.SetInt("settings.consequences", (PlayerPrefs.GetInt("settings.consequences", 1) + d + 3) % 3); PlayerPrefs.Save(); }).Help = T("help.consequences");
                    string[] odd = { "OFF", "SUBTLE", "NORMAL", "UNSETTLING" };
                    s.AddValue(T("set.anomalies"), () => odd[Mathf.Clamp(PlayerPrefs.GetInt("settings.anomalies", 2), 0, 3)],
                        d => { PlayerPrefs.SetInt("settings.anomalies", (PlayerPrefs.GetInt("settings.anomalies", 2) + d + 4) % 4); PlayerPrefs.Save(); }).Help = T("help.anomalies");
                    break;
                }
            }
            s.Add(T("menu.back"), back).Help = T("help.back");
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
            s = new MenuScreen(T("set.controls") + "  ·  " + groups[page], T("set.controls.how")) { Back = back, Compact = true };
            foreach (Controls.Control c in Controls.In(groups[page]))
            {
                Controls.Control control = c;
                MenuRow row = s.Add(control.Label, () => { Controls.Rebind(control, () => s.Refresh()); s.Refresh(); });
                row.Read = () => control.Key;
            }
            s.Add(T("set.controls.next"), () => showPage(page + 1)).Read = () => $"{page + 1} / {groups.Length}";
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
        public VisualElement Row, Mark;
        public Label Name, Value, Sub;
        /// <summary>What choosing the row does (rows that only do something).</summary>
        public Action Activate;
        /// <summary>Step the row's value down (−1) or up (+1) (rows that hold a value).</summary>
        public Action<int> Adjust;
        /// <summary>The text on the right of the row, read again after every change.</summary>
        public Func<string> Read;
        /// <summary>What the row does, said in the help panel while it is selected (settings).</summary>
        public string Help;
    }

    /// <summary>A heading and a column of rows, one of them selected.</summary>
    public sealed class MenuScreen
    {
        /// <summary>The whole screen: put it in the element <see cref="MenuUi.Frame"/> returned.</summary>
        public readonly VisualElement Root;
        /// <summary>The column the rows are in, for anything else a screen wants to show.</summary>
        public readonly VisualElement Body;
        public readonly List<MenuRow> Items = new List<MenuRow>();
        public int Selected { get; private set; } = -1;
        /// <summary>What Escape does on this screen. None = nothing.</summary>
        public Action Back;
        /// <summary>Rows as settings rows (56 px, value on the right), even with no value row among them.</summary>
        public bool Compact;
        /// <summary>Show another tab (Q / E, the shoulder buttons), on a screen with tabs.</summary>
        public Action<int> TabGo;
        public int Tab;

        private readonly VisualElement _list, _aside;
        private readonly Label _asideTitle, _asideText;
        private VisualElement _tabs;
        private bool IsCompact => Compact || Items.Exists(i => i.Adjust != null);

        public MenuScreen(string heading, string note)
        {
            Root = new VisualElement { pickingMode = PickingMode.Ignore };
            Root.style.flexDirection = FlexDirection.Row;
            Root.style.alignItems = Align.FlexStart;

            Body = new VisualElement { pickingMode = PickingMode.Position };       // takes the pointer, so a click on it goes no further
            Body.style.width = 760f * Mathf.Max(1f, UiTheme.TextScale);
            if (!string.IsNullOrEmpty(heading))
            {
                Label h = UiKit.Text(heading, 40f, UiTheme.Paper, UiKit.Face.CondBold, 0.03f);
                Body.Add(h);
            }
            if (!string.IsNullOrEmpty(note))
            {
                Label n = UiKit.Text(note, 20f, UiTheme.Soft, UiKit.Face.Body);
                n.style.whiteSpace = WhiteSpace.Normal;
                n.style.marginTop = 4f;
                Body.Add(n);
            }
            _list = new VisualElement { pickingMode = PickingMode.Ignore };
            _list.style.marginTop = string.IsNullOrEmpty(heading) && string.IsNullOrEmpty(note) ? 0f : 18f;
            Body.Add(_list);
            Root.Add(Body);

            // The help panel, right of the rows, on screens whose rows say what they do.
            _aside = UiKit.Box(520f);
            _aside.style.backgroundColor = UiTheme.Card;
            _aside.style.marginLeft = 64f;
            _aside.style.marginTop = 110f;
            UiKit.Pad(_aside, 28f, 24f);
            _aside.style.borderTopWidth = 3f; _aside.style.borderTopColor = UiTheme.Amber;
            _asideTitle = UiKit.Text("", 28f, UiTheme.Paper, UiKit.Face.CondBold, 0.02f);
            _aside.Add(_asideTitle);
            _asideText = UiKit.Text("", 20f, UiTheme.Soft, UiKit.Face.Body);
            _asideText.style.whiteSpace = WhiteSpace.Normal;
            _asideText.style.marginTop = 10f;
            _aside.Add(_asideText);
            _aside.style.display = DisplayStyle.None;
            Root.Add(_aside);
        }

        /// <summary>A strip of tabs under the heading; the active one amber with a 4 px rule under it, each clickable.</summary>
        public void SetTabs(string[] keys, int active, Action<int> go)
        {
            Tab = active;
            TabGo = go;
            _tabs?.RemoveFromHierarchy();
            _tabs = UiKit.Row();
            _tabs.style.marginTop = 14f;
            _tabs.style.borderBottomWidth = 1f; _tabs.style.borderBottomColor = UiTheme.Line;
            for (int i = 0; i < keys.Length; i++)
            {
                int index = i;
                bool on = i == active;
                Label t = UiKit.Text(MenuUi.T(keys[i]), 24f, on ? UiTheme.Amber : UiTheme.Muted, UiKit.Face.CondSemi, 0.05f);
                t.pickingMode = PickingMode.Position;
                t.style.paddingBottom = 8f;
                t.style.marginRight = 32f;
                t.style.borderBottomWidth = 4f;
                t.style.borderBottomColor = on ? UiTheme.Amber : Color.clear;
                t.RegisterCallback<ClickEvent>(_ => { if (index != Tab) go?.Invoke(index); });
                _tabs.Add(t);
            }
            Body.Insert(Body.IndexOf(_list), _tabs);
        }

        /// <summary>A row that does something when chosen. <paramref name="right"/> is a line under it (a map's progress), or null.</summary>
        public MenuRow Add(string label, Action activate, string right = null)
        {
            MenuRow item = Row(label);
            item.Activate = activate;
            if (right != null) { item.Sub.text = right; item.Sub.style.display = DisplayStyle.Flex; }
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
            row.style.alignItems = Align.Center;
            item.Mark = UiKit.Box(6f, 40f, UiTheme.Amber);
            item.Mark.style.position = Position.Absolute;
            item.Mark.style.left = 0f; item.Mark.style.top = 12f;
            row.Add(item.Mark);
            var words = UiKit.Box();
            words.style.flexGrow = 1f;
            item.Name = UiKit.Text(label, 40f, UiTheme.Paper, UiKit.Face.CondSemi, 0.02f);
            words.Add(item.Name);
            item.Sub = UiKit.Text("", 16f, UiTheme.Muted, UiKit.Face.Mono, 0.04f);
            item.Sub.style.display = DisplayStyle.None;
            words.Add(item.Sub);
            row.Add(words);
            item.Value = UiKit.Text("", 22f, UiTheme.Paper, UiKit.Face.MonoMedium);
            item.Value.style.marginLeft = 16f;
            row.Add(item.Value);
            item.Row = row;

            // Pointing at a row selects it; clicking it chooses it, or steps its value (left of the value's middle = down, right = up).
            row.RegisterCallback<PointerEnterEvent>(e => Select(index));
            row.RegisterCallback<ClickEvent>(e =>
            {
                Select(index);
                if (item.Adjust != null) Step(e.position.x < item.Value.worldBound.center.x ? -1 : 1);
                else item.Activate?.Invoke();
            });
            Items.Add(item);
            _list.Add(row);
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
            Selected = index;
            Refresh();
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

        /// <summary>Show the tab <paramref name="by"/> along, on a screen with tabs.</summary>
        public void StepTab(int by) => TabGo?.Invoke(Tab + by);

        // Two kinds of row. A menu of things to do: 64 px rows, 40 px words; the selected one amber with an amber bar on
        // its left. A screen of settings: 56 px rows, the label 26 px, the value in mono on the right; the selected one
        // on a dark amber ground with an amber outline, its value between ‹ ›.
        private void Draw(int index)
        {
            MenuRow item = Items[index];
            bool on = index == Selected, compact = IsCompact;
            VisualElement row = item.Row;
            if (compact)
            {
                row.style.minHeight = 56f;
                row.style.marginBottom = 4f;
                row.style.paddingLeft = 20f; row.style.paddingRight = 20f;
                row.style.backgroundColor = on ? MenuUi.Selected : new Color(1f, 1f, 1f, 0.03f);
                UiKit.Border(row, 2f, on ? UiTheme.Amber : Color.clear);
                item.Name.style.fontSize = UiTheme.Size(26f);
                item.Mark.style.display = DisplayStyle.None;
            }
            else
            {
                row.style.minHeight = 64f;
                row.style.marginBottom = 0f;
                row.style.paddingLeft = 24f; row.style.paddingRight = 0f;
                row.style.backgroundColor = Color.clear;
                UiKit.Border(row, 0f, Color.clear);
                item.Name.style.fontSize = UiTheme.Size(40f);
                item.Mark.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            }
            item.Name.style.color = on ? UiTheme.Amber : UiTheme.Paper;
            item.Value.style.color = on ? UiTheme.Paper : UiTheme.Soft;
            string value = item.Read != null ? item.Read() : "";
            item.Value.text = on && item.Adjust != null ? "‹  " + value + "  ›" : value;
            item.Value.style.display = value.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            if (on)
            {
                bool help = !string.IsNullOrEmpty(item.Help);
                _aside.style.display = help ? DisplayStyle.Flex : DisplayStyle.None;
                if (help) { _asideTitle.text = item.Name.text; _asideText.text = item.Help; }
            }
        }
    }

    /// <summary>
    /// The keyboard and the gamepad on a menu: up and down move the selection, left and right step a value, Q and E
    /// (or the shoulder buttons) change tab, Enter, Space or the bottom face button choose, Escape or the right face
    /// button go back. A held direction repeats: first after 350 ms, then every 80 ms. Uses unscaled time, so it works
    /// while the game is stopped.
    /// </summary>
    public sealed class MenuNav
    {
        public const float RepeatDelay = 0.35f, RepeatEvery = 0.08f;
        private int _heldX, _heldY;
        private float _repeatAt;

        public void Step(MenuScreen screen)
        {
            if (screen == null) return;
            MenuUi.Hints(screen);
            if (Controls.Rebinding != null) return;       // the next key belongs to the control being set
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
                _repeatAt = now + (fresh ? RepeatDelay : RepeatEvery);
                if (y != 0) screen.Move(y);
                else screen.Step(x);
            }
            _heldX = x; _heldY = y;

            if (screen.TabGo != null)
            {
                bool prev = (kb != null && kb.qKey.wasPressedThisFrame) || (gp != null && gp.leftShoulder.wasPressedThisFrame);
                bool next = (kb != null && kb.eKey.wasPressedThisFrame) || (gp != null && gp.rightShoulder.wasPressedThisFrame);
                if (prev) { screen.StepTab(-1); return; }
                if (next) { screen.StepTab(1); return; }
            }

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
            _repeatAt = Time.unscaledTime + RepeatDelay;
        }
    }
}
