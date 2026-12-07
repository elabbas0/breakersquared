using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The job on screen, as part of the one interface (<see cref="BreakerHud"/>'s document), laid out to the UI
    /// system's zones (design/quick-specs/ui-overhaul-2026-12-07.md). There is no map on screen:
    /// <list type="bullet">
    /// <item><b>Compass</b> (H1, zone A): a 560×36 strip of the horizon, 180° wide, with the winds, a tick every 15°, a
    /// square for every yard that has been found (<see cref="DeliveryGame.Known"/>), a triangle where there is fuel, and
    /// the place being gone to as an amber diamond that never leaves the strip.</item>
    /// <item><b>Objective</b> (H2, under it): the story's line, or where the load is for, with the way in amber; a new one
    /// flashes amber twice.</item>
    /// <item><b>Job panel</b> (H4, zone B, top right): in a truck, what is on it and where it goes; for
    /// <see cref="CollapseAfter"/> s after anything changes, also the fuel, the handling, the winch keys and the money,
    /// then one line.</item>
    /// <item><b>Loads on offer</b> (top left): when an empty truck stands in a yard, chosen with 4 5 6 or by pointing
    /// (hold ALT) and clicking.</item>
    /// </list>
    /// It says what is, not what to do: how things work is written on the notes in the world (<see cref="WorldNote"/>).
    /// News, speech and saving are <see cref="Toasts"/>, <see cref="SubtitleView"/> and <see cref="SaveIndicator"/>.
    /// <para>It only reads <see cref="DeliveryGame"/> and asks it to take a load. It lives on the HUD's document
    /// and puts itself back if the HUD rebuilds.</para>
    /// </summary>
    public sealed class JobHud : MonoBehaviour
    {
        public DeliveryGame Game;
        [Tooltip("Seconds the job panel stays open after something on it changes, before it folds to one line.")]
        public float CollapseAfter = 6f;

        /// <summary>Below this panel width (reference px) the top right is too narrow for the job panel beside the compass.</summary>
        public const float NarrowWidth = 1620f;
        private const float TapeWidth = 560f, TapeHeight = 36f, TapeArc = 180f;     // pixels, and the degrees of horizon they show

        /// <summary>A compass marker: ◆ the place being gone to, ■ a yard, ▲ fuel. Shape first, colour second.</summary>
        private sealed class Marker : VisualElement
        {
            public int Shape;           // 0 diamond, 1 square, 2 triangle
            public Color Ink = Color.white;
            public Marker()
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                generateVisualContent += ctx =>
                {
                    Painter2D p = ctx.painter2D;
                    float w = contentRect.width, h = contentRect.height;
                    p.fillColor = new Color(0f, 0f, 0f, 0.55f);
                    Draw(p, w, h, 1.5f);
                    p.fillColor = Ink;
                    Draw(p, w, h, 0f);
                };
            }
            private void Draw(Painter2D p, float w, float h, float grow)
            {
                p.BeginPath();
                if (Shape == 0) { p.MoveTo(new Vector2(w * 0.5f, -grow)); p.LineTo(new Vector2(w + grow, h * 0.5f)); p.LineTo(new Vector2(w * 0.5f, h + grow)); p.LineTo(new Vector2(-grow, h * 0.5f)); }
                else if (Shape == 1) { p.MoveTo(new Vector2(-grow, -grow)); p.LineTo(new Vector2(w + grow, -grow)); p.LineTo(new Vector2(w + grow, h + grow)); p.LineTo(new Vector2(-grow, h + grow)); }
                else { p.MoveTo(new Vector2(w * 0.5f, -grow * 1.6f)); p.LineTo(new Vector2(w + grow * 1.6f, h + grow)); p.LineTo(new Vector2(-grow * 1.6f, h + grow)); }
                p.ClosePath();
                p.Fill();
            }
        }

        private BreakerHud _hud;
        private VisualElement _layer, _compass, _tape, _objective, _panel, _details, _offersBox, _offerRows, _progress, _progressFill, _fuelRow, _fuelFill, _keys;
        private Label _objMain, _objWay, _objNote, _title, _right, _sub, _fuelText, _money, _offersTitle, _tag;
        private Camera _camera;
        private readonly List<VisualElement> _marks = new List<VisualElement>();
        private readonly List<float> _markAt = new List<float>();
        private readonly List<Marker> _pips = new List<Marker>();
        private string _keysShown = "", _offersShown = "", _objShown = "", _signature = "";
        private float _slow, _flash = 99f, _expandUntil, _kCompass, _kObjective, _kPanel;

        // ------------------------------------------------------------------ building

        private static VisualElement Bar(out VisualElement fill, Color colour)
        {
            VisualElement track = UiKit.Box(-1f, 8f, UiTheme.Line);
            track.style.flexGrow = 1f;
            fill = UiKit.Box(-1f, 8f, colour);
            track.Add(fill);
            return track;
        }

        /// <summary>A key cap and what it does (the HUD's own form).</summary>
        internal static VisualElement KeyWord(string key, string word)
        {
            VisualElement row = UiKit.Row();
            row.style.marginRight = 16f;
            Label cap = UiKit.KeyCap(key, UiTheme.Paper);
            cap.style.marginRight = 8f;
            row.Add(cap);
            row.Add(UiKit.Text(word, 22f, UiTheme.Paper, UiKit.Face.CondSemi, 0.03f));
            return row;
        }

        private static VisualElement Abs(VisualElement e, float top, float width, float height, Color colour)
        {
            e.pickingMode = PickingMode.Ignore;
            e.style.position = Position.Absolute;
            e.style.top = top;
            e.style.width = width; e.style.height = height;
            e.style.backgroundColor = colour;
            return e;
        }

        /// <summary>The compass (H1): a strip of the horizon. Every 15° a tick, every 45° a wind.</summary>
        private VisualElement Compass()
        {
            var box = UiKit.Box();
            box.style.position = Position.Absolute;
            box.style.left = 0f; box.style.right = 0f; box.style.top = 54f;
            box.style.alignItems = Align.Center;

            _tape = UiKit.Box(TapeWidth, TapeHeight, UiTheme.Plate);
            _tape.style.overflow = Overflow.Hidden;
            string[] winds = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int k = 0; k < 24; k++)
            {
                _marks.Add(Abs(new VisualElement(), TapeHeight - 9f, 2f, 9f, UiTheme.Muted));
                _markAt.Add(k * 15f);
                _tape.Add(_marks[_marks.Count - 1]);
                if (k % 3 != 0) continue;
                int w = k / 3;
                bool cardinal = w % 2 == 0;
                Label l = UiKit.Text(winds[w], cardinal ? 22f : 16f, cardinal ? UiTheme.Paper : UiTheme.Muted, cardinal ? UiKit.Face.CondBold : UiKit.Face.Cond);
                l.style.position = Position.Absolute;
                l.style.top = cardinal ? 2f : 6f;
                l.style.width = 40f;
                l.style.unityTextAlign = TextAnchor.UpperCenter;
                _marks.Add(l);
                _markAt.Add(k * 15f);
                _tape.Add(l);
            }
            box.Add(_tape);
            // The lubber line: what is under it is dead ahead.
            var line = Abs(new VisualElement(), 0f, 2f, TapeHeight, UiTheme.Amber);
            line.style.left = Length.Percent(50f);
            line.style.marginLeft = -1f;
            line.style.opacity = 0.6f;
            box.Add(line);
            return box;
        }

        /// <summary>The objective line (H2): centred, its top 98 px down, 26 px capitals on a plate, the way in amber.</summary>
        private VisualElement Objective()
        {
            var box = UiKit.Box();
            box.style.position = Position.Absolute;
            box.style.left = 0f; box.style.right = 0f; box.style.top = 98f;
            box.style.alignItems = Align.Center;
            VisualElement plate = UiKit.Plate(14f, 4f);
            plate.style.alignItems = Align.Center;
            VisualElement row = UiKit.Row();
            _objMain = UiKit.Text("", 26f, UiTheme.Paper, UiKit.Face.CondSemi, 0.04f);
            _objWay = UiKit.Text("", 26f, UiTheme.Amber, UiKit.Face.CondSemi, 0.04f);
            _objWay.style.marginLeft = 10f;
            row.Add(_objMain);
            row.Add(_objWay);
            plate.Add(row);
            _objNote = UiKit.Text("", 16f, UiTheme.Soft, UiKit.Face.Mono);
            _objNote.style.marginTop = 2f; _objNote.style.marginBottom = 2f;
            plate.Add(_objNote);
            box.Add(plate);
            return box;
        }

        private void Build()
        {
            _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _compass = Compass();
            _layer.Add(_compass);
            _objective = Objective();
            _layer.Add(_objective);

            // Zone B, top right: the job panel.
            _panel = UiKit.Plate(18f, 7f);
            _panel.style.position = Position.Absolute;
            _panel.style.right = 96f; _panel.style.top = 54f;
            _panel.style.width = 360f;
            _panel.style.borderTopWidth = 3f; _panel.style.borderTopColor = UiTheme.Amber;
            VisualElement head = UiKit.Row();
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.minHeight = 26f;
            _title = UiKit.Text("", 22f, UiTheme.Paper, UiKit.Face.CondSemi);
            _title.style.flexShrink = 1f;
            _title.style.overflow = Overflow.Hidden;
            _title.style.textOverflow = TextOverflow.Ellipsis;
            _title.style.whiteSpace = WhiteSpace.NoWrap;
            head.Add(_title);
            _right = UiKit.Text("", 17f, UiTheme.Paper, UiKit.Face.Mono);
            _right.style.marginLeft = 12f;
            _right.style.flexShrink = 0f;
            head.Add(_right);
            _panel.Add(head);

            _details = UiKit.Box();
            _details.style.paddingTop = 6f; _details.style.paddingBottom = 7f;
            _sub = UiKit.Text("", 20f, UiTheme.Amber, UiKit.Face.Cond);
            _details.Add(_sub);
            _progress = UiKit.Row();
            _progress.style.marginTop = 8f;
            _progress.Add(Bar(out _progressFill, UiTheme.Amber));
            _details.Add(_progress);
            _fuelRow = UiKit.Row();
            _fuelRow.style.marginTop = 10f;
            Label fuelCap = UiKit.Caps("FUEL", UiTheme.Muted);
            fuelCap.style.width = 58f;
            _fuelRow.Add(fuelCap);
            _fuelRow.Add(Bar(out _fuelFill, UiTheme.Paper));
            _fuelText = UiKit.Text("", 16f, UiTheme.Paper, UiKit.Face.Mono);
            _fuelText.style.width = 74f;
            _fuelText.style.unityTextAlign = TextAnchor.MiddleRight;
            _fuelRow.Add(_fuelText);
            _details.Add(_fuelRow);
            _keys = UiKit.Row();
            _keys.style.marginTop = 10f;
            _details.Add(_keys);
            VisualElement moneyRow = UiKit.Row();
            moneyRow.style.marginTop = 10f;
            moneyRow.style.justifyContent = Justify.SpaceBetween;
            moneyRow.Add(UiKit.Caps("MONEY", UiTheme.Muted));
            _money = UiKit.Text("", 18f, UiTheme.Paper, UiKit.Face.MonoMedium);
            moneyRow.Add(_money);
            _details.Add(moneyRow);
            _panel.Add(_details);
            _layer.Add(_panel);

            // Top left: the loads this yard has for this truck.
            _offersBox = UiKit.Plate(18f, 14f);
            _offersBox.style.position = Position.Absolute;
            _offersBox.style.left = 96f; _offersBox.style.top = 200f;
            _offersBox.style.width = 600f;
            _offersBox.style.borderTopWidth = 3f; _offersBox.style.borderTopColor = UiTheme.Amber;
            _offersTitle = UiKit.Caps("", UiTheme.Muted);
            _offersBox.Add(_offersTitle);
            _offerRows = UiKit.Box();
            _offersBox.Add(_offerRows);
            _layer.Add(_offersBox);

            // Over the vehicle whose keys you hold, for a while after you take them or press the fob.
            _tag = UiKit.Caps("", UiTheme.OnAmber);
            _tag.style.position = Position.Absolute;
            _tag.style.backgroundColor = UiTheme.Amber;
            _tag.style.paddingLeft = 10f; _tag.style.paddingRight = 10f; _tag.style.paddingTop = 4f; _tag.style.paddingBottom = 4f;
            _tag.style.display = DisplayStyle.None;
            _layer.Add(_tag);
        }

        private void Offers()
        {
            IReadOnlyList<DeliveryGame.Offer> offers = Game.Offers;
            bool show = offers.Count > 0;
            _offersBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) { _offersShown = ""; return; }
            string key = $"{Game.TruckName}|{Game.SiteHere}|{Game.Runs}|{offers.Count}|{UiKit.PadUsed}";
            if (key == _offersShown) return;
            _offersShown = key;
            _offersTitle.text = $"LOADS AT {Game.SiteName(Game.SiteHere)}  ·  {Game.TruckName.ToUpperInvariant()}";
            _offerRows.Clear();
            for (int i = 0; i < offers.Count; i++)
            {
                DeliveryGame.Offer o = offers[i];
                int index = i;
                var row = new VisualElement { pickingMode = PickingMode.Position };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 8f;
                row.style.paddingLeft = 10f; row.style.paddingRight = 10f; row.style.paddingTop = 8f; row.style.paddingBottom = 8f;
                UiKit.Border(row, 2f, UiTheme.Line);
                row.RegisterCallback<PointerEnterEvent>(_ => UiKit.Border(row, 2f, UiTheme.Amber));
                row.RegisterCallback<PointerLeaveEvent>(_ => UiKit.Border(row, 2f, UiTheme.Line));
                row.RegisterCallback<ClickEvent>(_ => Game.Choose(index));

                Label cap = UiKit.KeyCap((i == 0 ? Controls.Load1 : i == 1 ? Controls.Load2 : Controls.Load3).Key, UiTheme.Paper);
                cap.style.marginRight = 12f;
                row.Add(cap);
                var words = UiKit.Box();
                words.style.flexGrow = 1f;
                words.style.flexShrink = 1f;          // a long destination wraps under the name; it never runs into the pay
                words.style.minWidth = 0f;
                words.Add(UiKit.Text(o.Cargo.Name, 24f, UiTheme.Paper, UiKit.Face.CondSemi));
                if (o.Story) words.Add(UiKit.Caps("FOR MARTA", UiTheme.BlueLight));
                Label detail = UiKit.Text($"{o.Cargo.Kg / 1000f:0.0} T  ·  {Game.SiteName(o.To)}  ·  {Game.WayTo(o.To)}", 16f, Game.Known(o.To) ? UiTheme.Soft : UiTheme.AmberLight, UiKit.Face.Mono);
                detail.style.marginTop = 2f;
                detail.style.whiteSpace = WhiteSpace.Normal;
                words.Add(detail);
                row.Add(words);
                Label pay = UiKit.Text($"+{o.Pay:N0}", 22f, UiTheme.Amber, UiKit.Face.MonoMedium);
                pay.style.marginLeft = 10f;
                pay.style.flexShrink = 0f;
                row.Add(pay);
                _offerRows.Add(row);
            }
        }

        private void Words()
        {
            VehicleCargo cargo = Game.Cargo;
            bool loaded = cargo != null && cargo.Type != null;
            int to = Game.To;
            if (!loaded)
            {
                _title.text = $"{Game.TruckName.ToUpperInvariant()}  ·  EMPTY";
                _right.text = $"{Game.Money:N0}";
            }
            else
            {
                _title.text = to >= 0 ? $"{cargo.What} → {Game.SiteName(to)}" : cargo.What;
                _right.text = $"{cargo.Load / 1000f:0.0} T";
            }
            _sub.text = Game.Handling > 0f ? (Game.Unloading ? "UNLOADING" : "LOADING")
                      : loaded && to >= 0 ? $"+{Game.Pay:N0} ON DELIVERY" : loaded ? "" : "NOTHING ON THE BED";
            _sub.style.color = loaded || Game.Handling > 0f ? UiTheme.Amber : UiTheme.Muted;
            _sub.style.display = _sub.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _money.text = $"{Game.Money:N0}";

            VehicleFuel fuel = Game.Fuel;
            bool hasFuel = fuel != null;
            bool low = hasFuel && fuel.Share < 0.12f;
            _fuelRow.style.display = hasFuel ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasFuel)
            {
                _fuelText.text = fuel.Litres <= 0f ? "EMPTY" : Game.Refuelling ? $"{fuel.Litres:0} L ↑" : $"{fuel.Litres:0} L";
                _fuelText.style.color = low ? UiTheme.Alert : UiTheme.Paper;
                _fuelFill.style.backgroundColor = low ? UiTheme.Alert : Game.Refuelling ? UiTheme.Amber : UiTheme.Paper;
                _fuelFill.style.width = Length.Percent(fuel.Share * 100f);
            }

            // The winch keys show only once the hook is on something: how to get it there is on the note by the winch.
            VehicleWinch winch = Game.Winch;
            string keys = winch != null && winch.Hooked ? "hooked" : "";
            if (keys != _keysShown)
            {
                _keysShown = keys;
                _keys.Clear();
                if (keys == "hooked") { _keys.Add(KeyWord(Controls.WinchIn.Key, "IN")); _keys.Add(KeyWord(Controls.WinchOut.Key, "OUT")); _keys.Add(KeyWord(Controls.WinchHook.Key, "OFF")); }
            }
            _keys.style.display = keys == "" ? DisplayStyle.None : DisplayStyle.Flex;

            // Open the panel again when anything on it changes.
            string sig = $"{Game.TruckName}|{cargo?.What}|{to}|{Game.Handling > 0f}|{Game.Refuelling}|{low}|{keys}";
            if (sig != _signature) { _signature = sig; _expandUntil = Time.unscaledTime + CollapseAfter; }
        }

        /// <summary>What the objective line says: the crew being waited for, the story's step, or where the load goes.</summary>
        private void ObjectiveText(NetSession net, out string main, out string way, out string note)
        {
            main = ""; way = ""; note = "";
            StoryDirector story = StoryDirector.Instance;
            if (net != null && net.CrewHold)
            {
                main = $"WAITING FOR THE CREW  {net.Present}/{net.ExpectedCrew}";
                if (net.Hosting && net.Present < 2 && net.JoinAddress.Length > 0) note = $"JOIN AT  {net.JoinAddress}";
                return;
            }
            if (story != null && story.Objective.Length > 0 && (Time.time < story.ObjectiveUntil || story.Goal >= 0))
            {
                main = story.Objective.ToUpperInvariant();
                if (story.Goal >= 0)
                {
                    Vector3 here = Game.Here(), there = Game.SiteAt(story.Goal);
                    float dx = there.x - here.x, dz = there.z - here.z;
                    if (dx * dx + dz * dz > 40f * 40f) way = "· " + DeliveryGame.Way(here, there);
                }
                return;
            }
            int to = Game.To;
            if (to >= 0)
            {
                main = $"DELIVER TO {Game.SiteName(to)}";
                way = "· " + Game.WayTo(to);
            }
        }

        /// <summary>Slide the strip to the heading, and set a mark on it for every yard that has been found.</summary>
        private void Turn()
        {
            float heading = Game.Heading() + AnomalyDirector.CompassSpin, perDegree = TapeWidth / TapeArc, mid = TapeWidth * 0.5f;
            for (int k = 0; k < _marks.Count; k++)
            {
                float off = Mathf.DeltaAngle(heading, _markAt[k]);
                VisualElement e = _marks[k];
                bool seen = Mathf.Abs(off) < TapeArc * 0.5f - (e is Label ? 22f : 1f) / perDegree;     // a wind whole or not at all: never cut by the end of the strip
                e.style.display = seen ? DisplayStyle.Flex : DisplayStyle.None;
                if (seen) e.style.left = mid + off * perDegree - (e is Label ? 20f : 1f);
            }
            int sites = Game.SiteCount, to = Game.To, goal = StoryDirector.Instance != null ? StoryDirector.Instance.Goal : -1;
            while (_pips.Count < sites)
            {
                var pip = new Marker();
                _pips.Add(pip);
                _tape.Add(pip);
            }
            Vector3 here = Game.Here();
            float edge = TapeArc * 0.5f - 12f / perDegree;         // the place being gone to waits 12 px in from the end
            for (int i = 0; i < _pips.Count; i++)
            {
                Marker pip = _pips[i];
                Vector3 at = Game.SiteAt(i);
                float dx = at.x - here.x, dz = at.z - here.z;
                bool show = i < sites && Game.Known(i) && dx * dx + dz * dz > 20f * 20f;
                float off = show ? Mathf.DeltaAngle(heading, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg) : 0f;
                bool target = i == to || i == goal;
                if (target) off = Mathf.Clamp(off, -edge, edge);
                show &= Mathf.Abs(off) < TapeArc * 0.5f;
                pip.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                bool fuel = Game.SiteHasFuel(i);
                float size = target ? 18f : 13f;
                int shape = target ? 0 : fuel ? 2 : 1;
                Color ink = target ? UiTheme.Amber : fuel ? UiTheme.AmberLight : UiTheme.Paper;
                if (pip.Shape != shape || pip.Ink != ink) { pip.Shape = shape; pip.Ink = ink; pip.MarkDirtyRepaint(); }
                pip.style.width = size; pip.style.height = size;
                pip.style.top = target ? 9f : 12f;
                pip.style.left = mid + off * perDegree - size * 0.5f;
                if (target) pip.BringToFront();
            }
        }

        private void Update()
        {
            if (Game == null) { Game = GetComponent<DeliveryGame>(); if (Game == null) return; }
            if (_layer == null) Build();
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_layer.parent != root) root.Add(_layer);              // the HUD clears its document when it is switched back on

            NetSession net = NetSession.Instance;
            bool hidden = !Game.enabled || (net != null && net.MenuOpen) || !_hud.enabled || DayResults.Open;
            _layer.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (hidden) return;
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            bool phone = Phone.Instance != null && Phone.Instance.Out;
            bool inTruck = Game.Truck != null;

            // The words change slowly; only the strip and the marks move every frame.
            _slow -= dt;
            if (_slow <= 0f) { _slow = 0.2f; if (inTruck) Words(); }
            Offers();
            Turn();
            bool working = Game.Handling > 0f;
            _progress.style.display = working ? DisplayStyle.Flex : DisplayStyle.None;
            if (working) _progressFill.style.width = Length.Percent(Game.Handling * 100f);

            _kCompass = UiKit.Fade(_kCompass, !phone, dt);
            UiKit.Show(_compass, _kCompass, new Vector2(0f, -8f));
            // A narrow window (4:3): the panel would run into the compass and the objective, so it goes under them.
            float width = root.resolvedStyle.width;
            _panel.style.top = !float.IsNaN(width) && width < NarrowWidth ? 150f : 54f;
            _kPanel = UiKit.Fade(_kPanel, inTruck && !phone, dt);
            UiKit.Show(_panel, _kPanel, new Vector2(8f, 0f));
            _details.style.display = now < _expandUntil || working ? DisplayStyle.Flex : DisplayStyle.None;
            if (phone) _offersBox.style.display = DisplayStyle.None;

            ObjectiveText(net, out string main, out string way, out string note);
            if (main != _objShown)
            {
                if (main.Length > 0) _flash = 0f;            // a new objective: two amber flashes
                _objShown = main;
                _objMain.text = UiKit.Clip(main, 48);
            }
            if (_objWay.text != way) _objWay.text = way;
            if (_objNote.text != note) { _objNote.text = note; _objNote.style.display = note.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None; }
            _objWay.style.display = way.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _flash += dt;
            bool lit = (_flash < 0.3f) || (_flash >= 0.6f && _flash < 0.9f);
            _objMain.style.color = lit ? UiTheme.Amber : UiTheme.Paper;
            _kObjective = UiKit.Fade(_kObjective, main.Length > 0, dt);
            UiKit.Show(_objective, _kObjective, new Vector2(0f, -8f));

            if (_camera == null) _camera = Camera.main;
            NetVehicle mine = CrewKeys.Mine;
            bool tagged = mine != null && _camera != null && Time.time < CrewKeys.TagUntil && Game.Truck != mine.Vehicle && !phone;
            if (tagged)
            {
                Vector3 over = mine.transform.position + Vector3.up * 3.7f;
                tagged = Vector3.Dot(over - _camera.transform.position, _camera.transform.forward) > 1f;
                if (tagged)
                {
                    Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, over, _camera);
                    string words = (CrewKeys.Scout ? "YOUR SCOUT  ·  " : "YOUR TRUCK  ·  ") + mine.DisplayName.ToUpperInvariant();
                    if (_tag.text != words) _tag.text = words;
                    float tw = _tag.resolvedStyle.width;
                    _tag.style.left = at.x - (float.IsNaN(tw) ? 90f : tw * 0.5f);
                    _tag.style.top = at.y;
                }
            }
            _tag.style.display = tagged ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnDisable()
        {
            if (_layer != null) _layer.RemoveFromHierarchy();
        }
    }
}
