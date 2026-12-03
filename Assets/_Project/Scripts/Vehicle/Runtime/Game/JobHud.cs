using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The job on screen, as part of the one interface (<see cref="BreakerHud"/>'s document, <see cref="UiTheme"/>'s
    /// look). There is no map: under the clock runs a compass, a strip of the horizon with the winds on it and a
    /// mark for every yard that has been found (<see cref="DeliveryGame.Known"/>), and under that the name of the
    /// yard the load is for and how far off it is. In a truck, top left, a small panel says what is on the bed, the
    /// fuel, and the winch keys; when an empty truck is stopped in a yard, the loads that yard has for that truck
    /// are listed under it, to be chosen with 4 5 6 or by pointing (hold ALT) and clicking. News comes up under the
    /// compass. It says what is, not what to do: how things work is written on the notes in the world
    /// (<see cref="WorldNote"/>).
    /// <para>It only reads <see cref="DeliveryGame"/> and asks it to take a load. It lives on the HUD's document
    /// and puts itself back if the HUD rebuilds.</para>
    /// </summary>
    public sealed class JobHud : MonoBehaviour
    {
        public DeliveryGame Game;

        private const float TapeWidth = 440f, TapeArc = 150f;        // pixels, and the degrees of horizon they show

        private BreakerHud _hud;
        private VisualElement _layer, _panel, _offersBox, _offerRows, _progress, _progressFill, _fuelFill, _keys, _toastBox, _tape;
        private Label _stats, _main, _sub, _fuelText, _offersTitle, _toast, _bearing, _crew, _spoken, _tag;
        private Camera _camera;
        private readonly List<VisualElement> _marks = new List<VisualElement>();
        private readonly List<float> _markAt = new List<float>();
        private readonly List<VisualElement> _pips = new List<VisualElement>();
        private string _keysShown = "", _offersShown = "";
        private float _slow;

        // ------------------------------------------------------------------ building

        private static VisualElement Barred(out VisualElement body, float pad, float width)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.width = 5f;
            bar.style.backgroundColor = UiTheme.Accent;
            row.Add(bar);
            body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.backgroundColor = UiTheme.Panel;
            body.style.paddingLeft = pad; body.style.paddingRight = pad; body.style.paddingTop = pad * 0.7f; body.style.paddingBottom = pad * 0.7f;
            if (width > 0f) body.style.width = width;
            row.Add(body);
            return row;
        }

        private static VisualElement Track(out VisualElement fill, Color colour)
        {
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = 5f;
            track.style.marginTop = 4f;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.18f);
            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.height = 5f;
            fill.style.backgroundColor = colour;
            track.Add(fill);
            return track;
        }

        /// <summary>A key cap and what it does: white square, black letter, then the word (the HUD's own form).</summary>
        internal static VisualElement KeyWord(string key, string word)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginRight = 12f;
            Label cap = MenuUi.Text(key, 11f, MenuUi.Dark, true);
            cap.style.backgroundColor = UiTheme.Ink;
            cap.style.paddingLeft = 6f; cap.style.paddingRight = 6f; cap.style.paddingTop = 2f; cap.style.paddingBottom = 2f;
            cap.style.marginRight = 6f;
            row.Add(cap);
            Label w = MenuUi.Text(word, 12f, UiTheme.Ink, true);
            w.style.letterSpacing = 1.5f;
            row.Add(w);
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

        /// <summary>The compass: a strip of the horizon. Every 15° a tick, every 45° a wind; north is red.</summary>
        private VisualElement Compass()
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.position = Position.Absolute;
            box.style.left = 0f; box.style.right = 0f; box.style.top = 56f;
            box.style.alignItems = Align.Center;

            _tape = new VisualElement { pickingMode = PickingMode.Ignore };
            _tape.style.width = TapeWidth; _tape.style.height = 34f;
            _tape.style.overflow = Overflow.Hidden;
            _tape.style.backgroundColor = UiTheme.PanelSoft;
            string[] winds = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int k = 0; k < 24; k++)
            {
                bool wind = k % 3 == 0;
                _marks.Add(Abs(new VisualElement(), 0f, wind ? 2f : 1f, wind ? 9f : 5f, wind ? UiTheme.Ink : UiTheme.Dim));
                _markAt.Add(k * 15f);
                _tape.Add(_marks[_marks.Count - 1]);
                if (!wind) continue;
                int w = k / 3;
                Label l = MenuUi.Text(winds[w], w % 2 == 0 ? 14f : 11f, w == 0 ? UiTheme.Alert : w % 2 == 0 ? UiTheme.Ink : UiTheme.Dim, true);
                l.style.position = Position.Absolute;
                l.style.top = 11f;
                l.style.width = 40f;
                l.style.unityTextAlign = TextAnchor.UpperCenter;
                l.style.letterSpacing = 1f;
                _marks.Add(l);
                _markAt.Add(k * 15f);
                _tape.Add(l);
            }
            box.Add(_tape);
            // The lubber line: what is under it is dead ahead.
            var line = Abs(new VisualElement(), 0f, 2f, 34f, UiTheme.Accent);
            line.style.left = Length.Percent(50f);
            line.style.marginLeft = -1f;
            box.Add(line);

            _bearing = MenuUi.Text("", 12f, UiTheme.Accent, true);
            _bearing.style.letterSpacing = 2f;
            _bearing.style.marginTop = 5f;
            _bearing.style.backgroundColor = UiTheme.PanelSoft;
            _bearing.style.paddingLeft = 10f; _bearing.style.paddingRight = 10f; _bearing.style.paddingTop = 3f; _bearing.style.paddingBottom = 3f;
            box.Add(_bearing);
            // Waiting for the crew: quiet and small, under the compass.
            _crew = MenuUi.Text("", 12f, UiTheme.Ink, true);
            _crew.style.letterSpacing = 2f;
            _crew.style.marginTop = 6f;
            _crew.style.unityTextAlign = TextAnchor.UpperCenter;
            _crew.style.whiteSpace = WhiteSpace.Normal;
            _crew.style.backgroundColor = UiTheme.PanelSoft;
            _crew.style.paddingLeft = 12f; _crew.style.paddingRight = 12f; _crew.style.paddingTop = 4f; _crew.style.paddingBottom = 4f;
            box.Add(_crew);
            return box;
        }

        private void Build()
        {
            _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            _layer.Add(Compass());

            // Top left, in a truck: what is on it, and under that the loads on offer.
            var column = new VisualElement { pickingMode = PickingMode.Ignore };
            column.style.position = Position.Absolute;
            column.style.left = 44f; column.style.top = 44f;
            _panel = Barred(out VisualElement body, 14f, 300f);
            column.Add(_panel);
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.style.flexDirection = FlexDirection.Row;
            head.style.justifyContent = Justify.SpaceBetween;
            _main = MenuUi.Text("", 15f, UiTheme.Ink, true);
            _main.style.letterSpacing = 1.5f;
            head.Add(_main);
            _stats = MenuUi.Text("", 11f, UiTheme.Dim, true);
            _stats.style.letterSpacing = 1.5f;
            _stats.style.marginTop = 3f;
            head.Add(_stats);
            body.Add(head);
            _sub = MenuUi.Text("", 12f, UiTheme.Accent, true);
            _sub.style.letterSpacing = 1.5f;
            _sub.style.marginTop = 2f;
            body.Add(_sub);
            _progress = Track(out _progressFill, UiTheme.Accent);
            _progress.style.marginTop = 8f;
            body.Add(_progress);
            _fuelText = MenuUi.Text("", 11f, UiTheme.Ink, true);
            _fuelText.style.letterSpacing = 1.5f;
            _fuelText.style.marginTop = 8f;
            body.Add(_fuelText);
            body.Add(Track(out _fuelFill, UiTheme.Ink));
            _keys = new VisualElement { pickingMode = PickingMode.Ignore };
            _keys.style.flexDirection = FlexDirection.Row;
            _keys.style.marginTop = 10f;
            body.Add(_keys);

            _offersBox = Barred(out VisualElement offers, 14f, 300f);
            _offersBox.style.marginTop = 10f;
            _offersTitle = MenuUi.Text("", 11f, UiTheme.Dim, true);
            _offersTitle.style.letterSpacing = 2f;
            offers.Add(_offersTitle);
            _offerRows = new VisualElement { pickingMode = PickingMode.Ignore };
            offers.Add(_offerRows);
            column.Add(_offersBox);
            _layer.Add(column);

            // Under the compass: the news.
            _toastBox = new VisualElement { pickingMode = PickingMode.Ignore };
            _toastBox.style.position = Position.Absolute;
            _toastBox.style.left = 0f; _toastBox.style.right = 0f; _toastBox.style.top = 128f;
            _toastBox.style.alignItems = Align.Center;
            _toast = MenuUi.Text("", 14f, UiTheme.Ink, true);
            _toast.style.letterSpacing = 2f;
            _toast.style.backgroundColor = UiTheme.Panel;
            _toast.style.paddingLeft = 16f; _toast.style.paddingRight = 16f; _toast.style.paddingTop = 7f; _toast.style.paddingBottom = 7f;
            _toastBox.Add(_toast);
            _layer.Add(_toastBox);

            // Over the vehicle whose keys you hold, for a while after you take them or press the fob.
            _tag = MenuUi.Text("", 12f, MenuUi.Dark, true);
            _tag.style.position = Position.Absolute;
            _tag.style.letterSpacing = 2f;
            _tag.style.backgroundColor = UiTheme.Warn;
            _tag.style.paddingLeft = 8f; _tag.style.paddingRight = 8f; _tag.style.paddingTop = 3f; _tag.style.paddingBottom = 3f;
            _tag.style.display = DisplayStyle.None;
            _layer.Add(_tag);

            // What is said out loud, written across the bottom.
            _spoken = MenuUi.Text("", 17f, UiTheme.Ink, false);
            _spoken.style.position = Position.Absolute;
            _spoken.style.left = 0f; _spoken.style.right = 0f; _spoken.style.bottom = 150f;
            _spoken.style.unityTextAlign = TextAnchor.LowerCenter;
            _spoken.style.whiteSpace = WhiteSpace.Normal;
            _spoken.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.9f), offset = new Vector2(0f, 1.5f), blurRadius = 3f };
            _layer.Add(_spoken);
        }

        private void Offers()
        {
            IReadOnlyList<DeliveryGame.Offer> offers = Game.Offers;
            bool show = offers.Count > 0;
            _offersBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) { _offersShown = ""; return; }
            string key = $"{Game.TruckName}|{Game.SiteHere}|{Game.Runs}|{offers.Count}";
            if (key == _offersShown) return;
            _offersShown = key;
            _offersTitle.text = $"{Game.SiteName(Game.SiteHere)}  ·  {Game.TruckName}";
            _offerRows.Clear();
            for (int i = 0; i < offers.Count; i++)
            {
                DeliveryGame.Offer o = offers[i];
                int index = i;
                var row = new VisualElement { pickingMode = PickingMode.Position };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 6f;
                row.style.paddingLeft = 8f; row.style.paddingRight = 8f; row.style.paddingTop = 6f; row.style.paddingBottom = 6f;
                row.style.backgroundColor = UiTheme.PanelSoft;
                row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.28f));
                row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = UiTheme.PanelSoft);
                row.RegisterCallback<ClickEvent>(_ => Game.Choose(index));

                Label cap = MenuUi.Text((i == 0 ? Controls.Load1 : i == 1 ? Controls.Load2 : Controls.Load3).Key, 12f, MenuUi.Dark, true);
                cap.style.backgroundColor = UiTheme.Ink;
                cap.style.paddingLeft = 7f; cap.style.paddingRight = 7f; cap.style.paddingTop = 3f; cap.style.paddingBottom = 3f;
                cap.style.marginRight = 10f;
                row.Add(cap);
                var words = new VisualElement { pickingMode = PickingMode.Ignore };
                words.style.flexGrow = 1f;
                words.style.flexShrink = 1f;          // a long destination wraps under the name; it never runs into the pay
                words.style.minWidth = 0f;
                Label name = MenuUi.Text(o.Cargo.Name, 14f, UiTheme.Ink, true);
                name.style.letterSpacing = 1.5f;
                words.Add(name);
                if (o.Story)
                {
                    row.style.borderLeftWidth = 3f;
                    row.style.borderLeftColor = UiTheme.Accent;
                    Label marta = MenuUi.Text("FOR MARTA", 10f, UiTheme.Accent, true);
                    marta.style.letterSpacing = 2f;
                    words.Add(marta);
                }
                Label detail = MenuUi.Text($"{o.Cargo.Kg / 1000f:0.0} T   {Game.SiteName(o.To)}   {Game.WayTo(o.To).Replace(' ', ' ')}", 11f, Game.Known(o.To) ? UiTheme.Dim : UiTheme.Warn, true);
                detail.style.letterSpacing = 1f;
                detail.style.marginTop = 1f;
                detail.style.whiteSpace = WhiteSpace.Normal;
                words.Add(detail);
                row.Add(words);
                Label pay = MenuUi.Text($"+{o.Pay:N0}", 14f, UiTheme.Accent, true);
                pay.style.letterSpacing = 1f;
                pay.style.marginLeft = 8f;
                pay.style.flexShrink = 0f;
                row.Add(pay);
                _offerRows.Add(row);
            }
        }

        private void Words()
        {
            bool inTruck = Game.Truck != null;
            _panel.style.display = inTruck ? DisplayStyle.Flex : DisplayStyle.None;
            int to = Game.To;
            // The story's own line already gives the way when the load is Marta's; the bearing would say it twice.
            bool storySays = StoryDirector.Instance != null && StoryDirector.Instance.Goal == to;
            _bearing.style.display = to >= 0 && !storySays ? DisplayStyle.Flex : DisplayStyle.None;
            if (to >= 0)
            {
                _bearing.text = Game.Known(to) ? $"{Game.SiteName(to)}  {DeliveryGame.Way(Game.Here(), Game.SiteAt(to))}" : $"{Game.SiteName(to)}  ?";
                _bearing.style.color = Game.Known(to) ? UiTheme.Accent : UiTheme.Warn;
            }
            if (!inTruck) return;

            _stats.text = $"{Game.Money:N0}";
            VehicleCargo cargo = Game.Cargo;
            if (cargo == null || cargo.Type == null)
            {
                _main.text = Game.TruckName;
                _sub.text = "EMPTY";
                _sub.style.color = UiTheme.Dim;
            }
            else
            {
                _main.text = $"{cargo.What}  {cargo.Load / 1000f:0.0} T";
                _sub.text = Game.Handling > 0f ? (Game.Unloading ? "UNLOADING" : "LOADING") : to < 0 ? "" : $"{Game.SiteName(to)}   +{Game.Pay:N0}";
                _sub.style.color = UiTheme.Accent;
            }

            VehicleFuel fuel = Game.Fuel;
            bool hasFuel = fuel != null;
            _fuelText.style.display = hasFuel ? DisplayStyle.Flex : DisplayStyle.None;
            _fuelFill.parent.style.display = hasFuel ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasFuel)
            {
                bool low = fuel.Share < 0.12f;
                _fuelText.text = fuel.Litres <= 0f ? "NO FUEL" : $"FUEL  {fuel.Litres:0} L{(Game.Refuelling ? "   FILLING" : "")}";
                _fuelText.style.color = low ? UiTheme.Alert : UiTheme.Ink;
                _fuelFill.style.backgroundColor = low ? UiTheme.Alert : Game.Refuelling ? UiTheme.Accent : UiTheme.Ink;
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
        }

        /// <summary>Slide the strip to the heading, and set a mark on it for every yard that has been found.</summary>
        private void Turn()
        {
            float heading = Game.Heading() + AnomalyDirector.CompassSpin, perDegree = TapeWidth / TapeArc, mid = TapeWidth * 0.5f;
            for (int k = 0; k < _marks.Count; k++)
            {
                float off = Mathf.DeltaAngle(heading, _markAt[k]);
                bool seen = Mathf.Abs(off) < TapeArc * 0.5f + 6f;
                VisualElement e = _marks[k];
                e.style.display = seen ? DisplayStyle.Flex : DisplayStyle.None;
                if (seen) e.style.left = mid + off * perDegree - (e is Label ? 20f : 1f);
            }
            int sites = Game.SiteCount, to = Game.To, goal = StoryDirector.Instance != null ? StoryDirector.Instance.Goal : -1;
            while (_pips.Count < sites)
            {
                VisualElement pip = Abs(new VisualElement(), 26f, 7f, 7f, UiTheme.Ink);
                _pips.Add(pip);
                _tape.Add(pip);
            }
            Vector3 here = Game.Here();
            for (int i = 0; i < _pips.Count; i++)
            {
                VisualElement pip = _pips[i];
                Vector3 at = Game.SiteAt(i);
                float dx = at.x - here.x, dz = at.z - here.z;
                bool show = i < sites && Game.Known(i) && dx * dx + dz * dz > 20f * 20f;
                float off = show ? Mathf.DeltaAngle(heading, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg) : 0f;
                bool target = i == to, story = i == goal;
                // The yard the load is for never leaves the strip: off to one side, it waits at that end.
                if (target || story) off = Mathf.Clamp(off, -TapeArc * 0.5f + 2f, TapeArc * 0.5f - 2f);
                show &= Mathf.Abs(off) < TapeArc * 0.5f;
                pip.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                float size = story ? 11f : target ? 9f : 6f;
                pip.style.width = size; pip.style.height = size;
                pip.style.top = story ? 22f : target ? 24f : 26f;
                pip.style.rotate = new Rotate(story ? 45f : 0f);          // the story's place is a diamond, a yard a square
                pip.style.left = mid + off * perDegree - size * 0.5f;
                pip.style.backgroundColor = target || story ? UiTheme.Accent : Game.SiteHasFuel(i) ? UiTheme.Warn : UiTheme.Dim;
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

            // The words change slowly; only the bars and the marks move every frame.
            _slow -= Time.unscaledDeltaTime;
            if (_slow <= 0f) { _slow = 0.2f; Words(); }
            Offers();
            Turn();
            bool working = Game.Handling > 0f;
            _progress.style.display = working ? DisplayStyle.Flex : DisplayStyle.None;
            if (working) _progressFill.style.width = Length.Percent(Game.Handling * 100f);

            bool waiting = net != null && net.CrewHold;
            StoryDirector story = StoryDirector.Instance;
            bool bright = story != null && Time.time < story.ObjectiveUntil;
            bool told = !waiting && story != null && story.Objective.Length > 0 && (bright || story.Goal >= 0);
            _crew.style.display = waiting || told ? DisplayStyle.Flex : DisplayStyle.None;
            if (told)
            {
                // The story's line stays while the step lasts, with the way to its place; new, it stands out for a moment.
                string line = story.Objective;
                if (story.Goal >= 0)
                {
                    Vector3 here = Game.Here(), there = Game.SiteAt(story.Goal);
                    float dx = there.x - here.x, dz = there.z - here.z;
                    if (dx * dx + dz * dz > 40f * 40f) line += "  ·  " + DeliveryGame.Way(here, there);
                }
                if (_crew.text != line) _crew.text = line;
                _crew.style.color = bright ? UiTheme.Accent : UiTheme.Ink;
                _crew.style.fontSize = bright ? 14f : 12f;
            }
            else { _crew.style.color = UiTheme.Ink; _crew.style.fontSize = 12f; }
            if (waiting)
            {
                string line = $"WAITING FOR THE CREW  {net.Present}/{net.ExpectedCrew}";
                if (net.Hosting && net.Present < 2 && net.JoinAddress.Length > 0) line += $"\nJOIN AT  {net.JoinAddress}";
                if (_crew.text != line) _crew.text = line;
            }
            _spoken.style.display = Subtitle.Showing ? DisplayStyle.Flex : DisplayStyle.None;
            if (Subtitle.Showing && _spoken.text != Subtitle.Text) _spoken.text = Subtitle.Text;

            if (_camera == null) _camera = Camera.main;
            NetVehicle mine = CrewKeys.Mine;
            bool tagged = mine != null && _camera != null && Time.time < CrewKeys.TagUntil && Game.Truck != mine.Vehicle;
            if (tagged)
            {
                Vector3 over = mine.transform.position + Vector3.up * 3.7f;
                tagged = Vector3.Dot(over - _camera.transform.position, _camera.transform.forward) > 1f;
                if (tagged)
                {
                    Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, over, _camera);
                    string words = (CrewKeys.Scout ? "YOUR SCOUT  ·  " : "YOUR TRUCK  ·  ") + mine.DisplayName.ToUpperInvariant();
                    if (_tag.text != words) _tag.text = words;
                    _tag.style.left = at.x - 70f;
                    _tag.style.top = at.y;
                }
            }
            _tag.style.display = tagged ? DisplayStyle.Flex : DisplayStyle.None;

            bool news = Time.time < Game.NoteUntil && !string.IsNullOrEmpty(Game.Note);
            _toastBox.style.display = news ? DisplayStyle.Flex : DisplayStyle.None;
            if (news && _toast.text != Game.Note) _toast.text = Game.Note;
        }

        private void OnDisable()
        {
            if (_layer != null) _layer.RemoveFromHierarchy();
        }
    }
}
