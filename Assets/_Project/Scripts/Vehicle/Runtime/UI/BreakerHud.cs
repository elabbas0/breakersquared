using System.Collections.Generic;
using Breaker.Net;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Everything on screen, in one UI Toolkit document.
    ///
    /// <para><b>Callouts.</b> Things you can use show as small marks in the world. Point at one (the middle of the
    /// screen, or the pointer while ALT is held) and it opens: a ring on the object, a leader line, and a tag with its
    /// name, its state and what the left and right mouse buttons do, with the keyboard key for the same thing. Outside
    /// a truck these are the doors and whatever opens; inside, the controls.</para>
    /// <para><b>Driving cluster</b> bottom right: speed, gear, rev band, and a row of tags that light when something
    /// is on. <b>Tyre panel</b> when the pressure system is working, <b>clock</b> when the time is changed,
    /// <b>two-player panel</b> on F1.</para>
    ///
    /// The interface only reads the game and sends requests (<see cref="InteractionPoint"/> actions); it holds no
    /// game state. Text comes from <see cref="UiStrings"/>, sizes and colours from <see cref="UiTheme"/>.
    /// </summary>
    [DefaultExecutionOrder(200)]        // its marks are set on things in the world: placed after the trucks, the cab and the camera have moved for the frame
    [RequireComponent(typeof(UIDocument))]
    public sealed class BreakerHud : MonoBehaviour
    {
        public PlayerRig Player;
        public Camera View;
        public TimeOfDay Clock;
        [Tooltip("How close (m) an outside point has to be to show, and to be used.")]
        public Vector2 ExteriorRange = new Vector2(7f, 3.4f);
        public float InteriorRange = 1.9f;
        [Tooltip("How near the pointer (panel px) a point has to be to open: outside, inside.")]
        public Vector2 FocusRadius = new Vector2(120f, 64f);
        [Tooltip("Seconds the left button is held before 'hold' actions (the starter) begin.")]
        public float HoldDelay = 0.22f;

        private struct Mark { public InteractionPoint Point; public Vector2 Pos; public float Alpha; public bool Usable; }

        private UIDocument _doc;
        private VisualElement _root, _overlay, _tag, _tagBar, _actions, _cluster, _chips, _ctis, _ctisRows, _net, _netBody;
        private bool _hintSeated;
        private float _hintUntil;
        private Label _tagTitle, _tagState, _speed, _speedUnit, _gear, _mode, _clock, _hint, _ctisTitle, _netStatus;
        private TextField _address;
        private readonly List<Label> _chipLabels = new List<Label>();
        private readonly List<(VisualElement fill, Label text)> _ctisBars = new List<(VisualElement, Label)>();
        private readonly List<Mark> _marks = new List<Mark>(48);
        private VehicleInteractions[] _vehicles = new VehicleInteractions[0];
        private InteractionPoint _focus, _shownFocus, _pressed;
        private Vector2 _focusPos, _pointer;
        private float _focusT, _spin, _pressTime, _rpm01, _redline01, _clusterT, _rescan;
        private bool _holding, _netBuiltOnline, _netBuiltLink;
        private string _lastActionsKey = "";

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            _root = _doc.rootVisualElement;
            if (_root == null) return;
            _root.Clear();
            _root.pickingMode = PickingMode.Ignore;
            _root.style.flexGrow = 1f;

            _overlay = Fill(new VisualElement());
            _overlay.pickingMode = PickingMode.Ignore;
            _overlay.generateVisualContent += Paint;
            _root.Add(_overlay);

            BuildTag();
            BuildCluster();
            BuildCtis();
            BuildNet();

            _clock = Text("", 26f, UiTheme.Ink, true);
            Place(_clock, null, 18f, null, null);
            _clock.style.left = 0f; _clock.style.right = 0f;
            _clock.style.unityTextAlign = TextAnchor.UpperCenter;
            _clock.style.letterSpacing = 4f;
            _root.Add(_clock);

            _hint = Text("", 12f, UiTheme.Dim, true);
            Place(_hint, null, null, null, 22f);
            _hint.style.left = 0f; _hint.style.right = 0f;
            _hint.style.unityTextAlign = TextAnchor.LowerCenter;
            _hint.style.letterSpacing = 1.5f;
            _root.Add(_hint);
        }

        // ------------------------------------------------------------------------------------------- building blocks
        private static VisualElement Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = 0f; e.style.top = 0f; e.style.right = 0f; e.style.bottom = 0f;
            return e;
        }

        private static void Place(VisualElement e, float? left, float? top, float? right, float? bottom)
        {
            e.style.position = Position.Absolute;
            if (left.HasValue) e.style.left = left.Value;
            if (top.HasValue) e.style.top = top.Value;
            if (right.HasValue) e.style.right = right.Value;
            if (bottom.HasValue) e.style.bottom = bottom.Value;
        }

        private static Label Text(string text, float size, Color color, bool bold)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = UiTheme.Size(size);
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.marginLeft = 0f; l.style.marginRight = 0f; l.style.marginTop = 0f; l.style.marginBottom = 0f;
            l.style.paddingLeft = 0f; l.style.paddingRight = 0f; l.style.paddingTop = 0f; l.style.paddingBottom = 0f;
            return l;
        }

        private static VisualElement Panel(float pad)
        {
            var p = new VisualElement { pickingMode = PickingMode.Ignore };
            p.style.backgroundColor = UiTheme.Panel;
            p.style.paddingLeft = pad; p.style.paddingRight = pad; p.style.paddingTop = pad * 0.7f; p.style.paddingBottom = pad * 0.7f;
            return p;
        }

        /// <summary>A key cap and what it does: white square, black letter, then the word.</summary>
        private static VisualElement Action(string key, string word, string alsoKey)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 5f;
            Label cap = Text(key, 11f, new Color(0.02f, 0.02f, 0.03f), true);
            cap.style.backgroundColor = UiTheme.Ink;
            cap.style.paddingLeft = 6f; cap.style.paddingRight = 6f; cap.style.paddingTop = 2f; cap.style.paddingBottom = 2f;
            cap.style.marginRight = 8f;
            row.Add(cap);
            Label w = Text(word, 13f, UiTheme.Ink, true);
            w.style.letterSpacing = 1.5f;
            row.Add(w);
            if (!string.IsNullOrEmpty(alsoKey))
            {
                Label k = Text("[" + alsoKey + "]", 11f, UiTheme.Dim, false);
                k.style.marginLeft = 10f;
                row.Add(k);
            }
            return row;
        }

        private void BuildTag()
        {
            _tag = new VisualElement { pickingMode = PickingMode.Ignore };
            _tag.style.position = Position.Absolute;
            _tag.style.flexDirection = FlexDirection.Row;
            _tag.style.opacity = 0f;
            _tag.style.transformOrigin = new TransformOrigin(Length.Percent(0f), Length.Percent(100f));
            _tagBar = new VisualElement { pickingMode = PickingMode.Ignore };
            _tagBar.style.width = 5f;
            _tagBar.style.backgroundColor = UiTheme.Accent;
            _tag.Add(_tagBar);
            VisualElement body = Panel(14f);
            body.style.minWidth = 190f;
            _tagTitle = Text("", 17f, UiTheme.Ink, true);
            _tagTitle.style.letterSpacing = 2.5f;
            _tagState = Text("", 12f, UiTheme.Accent, true);
            _tagState.style.letterSpacing = 2f;
            _tagState.style.marginTop = 2f;
            _actions = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(_tagTitle);
            body.Add(_tagState);
            body.Add(_actions);
            _tag.Add(body);
            _root.Add(_tag);
        }

        private void BuildCluster()
        {
            _cluster = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(_cluster, null, null, 44f, 40f);
            _cluster.style.alignItems = Align.FlexEnd;
            _cluster.style.opacity = 0f;

            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.FlexEnd;
            _gear = Text("N", 44f, new Color(0.02f, 0.02f, 0.03f), true);
            _gear.style.backgroundColor = UiTheme.Ink;
            _gear.style.paddingLeft = 14f; _gear.style.paddingRight = 14f;
            _gear.style.marginRight = 16f;
            _gear.style.unityTextAlign = TextAnchor.MiddleCenter;
            _gear.style.minWidth = 64f;
            top.Add(_gear);
            _speed = Text("0", 84f, UiTheme.Ink, true);
            _speed.style.unityTextAlign = TextAnchor.LowerRight;
            _speed.style.minWidth = 150f;
            top.Add(_speed);
            _speedUnit = Text(UiStrings.Get("hud.kmh"), 13f, UiTheme.Dim, true);
            _speedUnit.style.marginLeft = 8f; _speedUnit.style.marginBottom = 16f;
            _speedUnit.style.letterSpacing = 2f;
            top.Add(_speedUnit);
            _cluster.Add(top);

            _mode = Text("", 12f, UiTheme.Accent, true);
            _mode.style.letterSpacing = 3f;
            _mode.style.marginTop = 26f;          // room for the rev band, painted on the overlay
            _cluster.Add(_mode);

            _chips = new VisualElement { pickingMode = PickingMode.Ignore };
            _chips.style.flexDirection = FlexDirection.Row;
            _chips.style.marginTop = 8f;
            foreach (string key in new[] { "chip.ign", "chip.park", "chip.low", "chip.diff", "chip.lights", "chip.beam", "chip.hazard", "chip.wipers", "chip.air" })
            {
                Label c = Text(UiStrings.Get(key), 11f, UiTheme.Dim, true);
                c.style.letterSpacing = 1.5f;
                c.style.paddingLeft = 7f; c.style.paddingRight = 7f; c.style.paddingTop = 3f; c.style.paddingBottom = 3f;
                c.style.marginLeft = 4f;
                c.style.backgroundColor = UiTheme.PanelSoft;
                _chipLabels.Add(c);
                _chips.Add(c);
            }
            _cluster.Add(_chips);
            _root.Add(_cluster);
        }

        private void BuildCtis()
        {
            _ctis = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(_ctis, 44f, null, null, 60f);
            _ctis.style.flexDirection = FlexDirection.Row;
            _ctis.style.opacity = 0f;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.width = 5f;
            bar.style.backgroundColor = UiTheme.Accent;
            _ctis.Add(bar);
            VisualElement body = Panel(14f);
            _ctisTitle = Text("", 14f, UiTheme.Ink, true);
            _ctisTitle.style.letterSpacing = 2f;
            body.Add(_ctisTitle);
            _ctisRows = new VisualElement { pickingMode = PickingMode.Ignore };
            _ctisRows.style.flexDirection = FlexDirection.Row;
            _ctisRows.style.flexWrap = Wrap.Wrap;
            _ctisRows.style.width = 268f;
            _ctisRows.style.marginTop = 6f;
            body.Add(_ctisRows);
            _ctis.Add(body);
            _root.Add(_ctis);
        }

        private Button Btn(string key, System.Action onClick)
        {
            var b = new Button(onClick) { text = UiStrings.Get(key) };
            b.style.fontSize = UiTheme.Size(13f);
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.letterSpacing = 1.5f;
            b.style.color = new Color(0.02f, 0.02f, 0.03f);
            b.style.backgroundColor = UiTheme.Ink;
            b.style.borderTopLeftRadius = 0f; b.style.borderTopRightRadius = 0f; b.style.borderBottomLeftRadius = 0f; b.style.borderBottomRightRadius = 0f;
            b.style.borderLeftWidth = 0f; b.style.borderRightWidth = 0f; b.style.borderTopWidth = 0f; b.style.borderBottomWidth = 0f;
            b.style.marginLeft = 0f; b.style.marginRight = 0f; b.style.marginTop = 8f; b.style.marginBottom = 0f;
            b.style.paddingTop = 7f; b.style.paddingBottom = 7f;
            return b;
        }

        private void BuildNet()
        {
            _net = new VisualElement();
            Place(_net, 44f, 44f, null, null);
            _net.style.flexDirection = FlexDirection.Row;
            _net.style.display = DisplayStyle.None;
            var bar = new VisualElement();
            bar.style.width = 5f;
            bar.style.backgroundColor = UiTheme.Accent;
            _net.Add(bar);
            VisualElement body = Panel(18f);
            body.pickingMode = PickingMode.Position;
            body.style.width = 340f;
            Label title = Text(UiStrings.Get("net.title"), 20f, UiTheme.Ink, true);
            title.style.letterSpacing = 3f;
            body.Add(title);
            _netStatus = Text("", 12f, UiTheme.Accent, true);
            _netStatus.style.letterSpacing = 1.5f;
            _netStatus.style.whiteSpace = WhiteSpace.Normal;
            _netStatus.style.marginTop = 4f;
            body.Add(_netStatus);
            _netBody = new VisualElement();
            body.Add(_netBody);
            Label close = Text(UiStrings.Get("net.close"), 11f, UiTheme.Dim, true);
            close.style.marginTop = 12f;
            body.Add(close);
            _net.Add(body);
            _root.Add(_net);
            _netBuiltLink = true; _netBuiltOnline = true;       // force the first rebuild
        }

        private void RebuildNet(NetSession s)
        {
            _netBody.Clear();
            if (!s.HasLink)
            {
                if (s.SteamBuilt)
                {
                    _netBody.Add(Btn("net.host_steam", s.HostSteam));
                    Label j = Text(UiStrings.Get("net.steam_join"), 11f, UiTheme.Dim, false);
                    j.style.whiteSpace = WhiteSpace.Normal; j.style.marginTop = 6f;
                    _netBody.Add(j);
                }
                else _netBody.Add(Text(UiStrings.Get("net.no_steam"), 11f, UiTheme.Dim, false));
                _netBody.Add(Btn("net.host_direct", s.HostDirect));
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginTop = 8f;
                _address = new TextField { value = _address != null ? _address.value : "127.0.0.1" };
                _address.style.flexGrow = 1f;
                _address.style.marginLeft = 0f; _address.style.marginRight = 8f; _address.style.marginTop = 0f; _address.style.marginBottom = 0f;
                row.Add(_address);
                Button join = Btn("net.join_direct", () => s.JoinDirect(_address.value));
                join.style.marginTop = 0f;
                join.style.paddingLeft = 14f; join.style.paddingRight = 14f;
                row.Add(join);
                _netBody.Add(row);
            }
            else
            {
                if (s.CanInvite) _netBody.Add(Btn("net.invite", s.Invite));
                _netBody.Add(Btn("net.leave", s.Leave));
            }
        }

        // ------------------------------------------------------------------------------------------------- per frame
        private void LateUpdate()
        {
            if (_root == null || _overlay == null) return;
            if (View == null) View = Camera.main;
            if (Player == null) Player = FindFirstObjectByType<PlayerRig>();
            if (Player == null || View == null || _root.panel == null) return;
            float dt = Time.unscaledDeltaTime;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            NetSession net = NetSession.Instance;

            if ((_rescan -= dt) <= 0f)
            {
                _rescan = 2f;
                _vehicles = FindObjectsByType<VehicleInteractions>(FindObjectsSortMode.None);
                foreach (VehicleInteractions v in _vehicles) v.Player = Player;
            }

            bool menu = net != null && net.MenuOpen;
            bool alt = kb != null && Controls.Point.Down;
            Player.FreeCursor = alt || menu;
            bool free = UnityEngine.Cursor.lockState != CursorLockMode.Locked;
            float w = _root.resolvedStyle.width, h = _root.resolvedStyle.height;
            if (float.IsNaN(w) || w < 10f) return;
            _pointer = free && mouse != null
                ? RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(mouse.position.ReadValue().x, Screen.height - mouse.position.ReadValue().y))
                : new Vector2(w * 0.5f, h * 0.5f);

            Gather(menu);
            Interact(mouse, menu || (Phone.Instance != null && Phone.Instance.TakesMouse), dt);   // the phone has the buttons while it is out
            UpdateTag(dt, w, h);
            UpdateCluster(dt);
            UpdateCtis();
            UpdateNet(net, menu);

            bool clock = Clock != null && Clock.Showing;
            _clock.style.display = clock ? DisplayStyle.Flex : DisplayStyle.None;
            if (clock)
            {
                int hh = Mathf.FloorToInt(Clock.Hours), mm = Mathf.FloorToInt((Clock.Hours - hh) * 60f);
                _clock.text = $"{hh:00}:{mm:00}";
            }
            // The keys are named for a few seconds when you get in or out, then the screen is left alone.
            if (Player.Seated != _hintSeated || _hintUntil == 0f) { _hintSeated = Player.Seated; _hintUntil = Time.unscaledTime + 9f; }
            _hint.text = menu || Player.Orbit || Time.unscaledTime > _hintUntil ? "" : (Player.Seated
                ? $"{Controls.Use.Key}  GET OUT      {Controls.Point.Key}  POINT      " + (BreakerBuild.Dev ? "TAB  LOOK FROM OUTSIDE" : "ESC  MENU")
                : $"{Controls.Use.Key}  GET IN      {Controls.Point.Key}  POINT      {Controls.Read.Key}  READ");
            if (!UiTheme.ReducedMotion) _spin += dt * 70f;
            _overlay.MarkDirtyRepaint();
        }

        /// <summary>Which points are in view and in reach, and which one the pointer is on.</summary>
        private void Gather(bool menu)
        {
            _marks.Clear();
            _focus = null;
            if (menu || Player.Orbit) return;
            Vector3 eye = View.transform.position;
            float best = float.MaxValue;
            bool seated = Player.Seated;
            foreach (VehicleInteractions v in _vehicles)
            {
                if (v == null || !v.isActiveAndEnabled) continue;
                if (seated && v.Net != Player.Current) continue;
                foreach (InteractionPoint p in v.Points)
                {
                    if (p.Interior != seated) continue;
                    if (seated && p.DriverOnly && !Player.Driving) continue;
                    Vector3 world = p.World;
                    float dist = Vector3.Distance(eye, world);
                    float show = seated ? InteriorRange : ExteriorRange.x, use = seated ? InteriorRange : ExteriorRange.y;
                    if (dist > show) continue;
                    Vector3 vp = View.WorldToViewportPoint(world);
                    if (vp.z <= 0.02f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) continue;
                    Vector2 pos = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, world, View);
                    bool usable = dist <= use && (p.Usable == null || p.Usable());
                    float alpha = Mathf.Clamp01((show - dist) / (show * 0.25f));
                    _marks.Add(new Mark { Point = p, Pos = pos, Alpha = alpha * (usable ? 1f : 0.4f), Usable = usable });
                    float d = (pos - _pointer).magnitude;
                    if (dist <= use && d < (seated ? FocusRadius.y : FocusRadius.x) && d < best) { best = d; _focus = p; _focusPos = pos; }
                }
            }
        }

        private void Interact(Mouse mouse, bool menu, float dt)
        {
            if (mouse == null || menu) { _pressed = null; return; }
            bool usable = _focus != null && (_focus.Usable == null || _focus.Usable());
            if (mouse.leftButton.wasPressedThisFrame && usable)
            {
                _pressed = _focus;
                _pressTime = 0f;
                _holding = false;
                if (_focus.Hold == null) _focus.Primary?.Invoke();           // nothing to wait for: act on the press
            }
            if (_pressed != null)
            {
                if (mouse.leftButton.isPressed && _pressed == _focus)
                {
                    _pressTime += dt;
                    if (_pressed.Hold != null && _pressTime >= HoldDelay) { _holding = true; _pressed.Hold(); }
                }
                else
                {
                    if (_pressed.Hold != null && !_holding && _pressed == _focus) _pressed.Primary?.Invoke();     // a short click on something that also has a hold
                    _pressed = null;
                }
            }
            if (mouse.rightButton.wasPressedThisFrame && usable) _focus.Secondary?.Invoke();
        }

        private void UpdateTag(float dt, float w, float h)
        {
            if (_focus != null) _shownFocus = _focus;
            _focusT = Mathf.MoveTowards(_focusT, _focus != null ? 1f : 0f, dt / (UiTheme.ReducedMotion ? 0.08f : 0.14f));
            InteractionPoint p = _shownFocus;
            if (p == null || _focusT <= 0f) { _tag.style.opacity = 0f; return; }

            bool usable = p.Usable == null || p.Usable();
            string state = p.State != null ? p.State() : null;
            _tagTitle.text = UiStrings.Get(p.LabelKey);
            _tagState.text = UiStrings.Get(state);
            _tagState.style.display = string.IsNullOrEmpty(state) ? DisplayStyle.None : DisplayStyle.Flex;
            _tagState.style.color = usable ? UiTheme.Accent : UiTheme.Alert;
            _tagBar.style.backgroundColor = usable ? UiTheme.Accent : UiTheme.Alert;

            // An "open" action reads "close" while the part is open.
            string primary = p.PrimaryKey == "act.open" && state == "state.open" ? "act.close" : p.PrimaryKey;
            string secondary = p.SecondaryKey == "act.open" && state == "state.open" ? "act.close" : p.SecondaryKey;
            string key = p.LabelKey + primary + secondary + p.HoldKey + usable;
            if (key != _lastActionsKey)
            {
                _lastActionsKey = key;
                _actions.Clear();
                if (usable)
                {
                    if (p.Primary != null) _actions.Add(Action("LMB", UiStrings.Get(primary), p.PrimaryHint));
                    if (p.Hold != null) _actions.Add(Action("LMB", UiStrings.Get(p.HoldKey), p.SecondaryHint));
                    if (p.Secondary != null) _actions.Add(Action("RMB", UiStrings.Get(secondary), p.Hold == null ? p.SecondaryHint : null));
                }
            }

            // The tag sits up and to the right of the object, flipped if that would leave the screen.
            float eased = _focusT * _focusT * (3f - 2f * _focusT);
            bool right = _focusPos.x < w - 330f, up = _focusPos.y > 190f;
            Vector2 elbow = _focusPos + new Vector2(right ? 46f : -46f, up ? -46f : 46f);
            float tw = _tag.resolvedStyle.width, th = _tag.resolvedStyle.height;
            if (float.IsNaN(tw)) { tw = 200f; th = 80f; }
            _tag.style.left = right ? elbow.x + 26f : elbow.x - 26f - tw;
            _tag.style.top = up ? elbow.y - th + 10f : elbow.y - 10f;
            _tag.style.opacity = eased;
            _tag.style.scale = new Scale(UiTheme.ReducedMotion ? Vector3.one : new Vector3(0.6f + 0.4f * eased, 1f, 1f));
            _tag.style.transformOrigin = new TransformOrigin(Length.Percent(right ? 0f : 100f), Length.Percent(50f));
        }

        private void UpdateCluster(float dt)
        {
            NetVehicle nv = Player.Current;
            VehicleController vc = nv != null ? nv.Vehicle : null;
            bool show = vc != null && vc.Sim != null && !(NetSession.Instance != null && NetSession.Instance.MenuOpen);
            _clusterT = Mathf.MoveTowards(_clusterT, show ? 1f : 0f, dt * 4f);
            _cluster.style.opacity = _clusterT;
            if (!show) return;

            VehicleSim sim = vc.Sim;
            TransmissionSim tr = sim.Transmission;
            HaulerDriverInput drv = nv.Driver;
            bool auto = drv != null && drv.Mode == DrivingMode.Automatic;
            _speed.text = Mathf.RoundToInt(Mathf.Abs(vc.ForwardSpeed) * 3.6f).ToString();
            _gear.text = !auto ? (tr.Shifting ? "·" : tr.GearLabel) : drv.Selector < 0 ? "R" : drv.Selector == 0 ? "N" : tr.Gear > 0 ? "D" + tr.Gear : "D";
            _mode.text = drv == null ? "" : UiStrings.Get(drv.Mode == DrivingMode.Automatic ? "mode.auto" : drv.Mode == DrivingMode.Assisted ? "mode.assisted" : "mode.manual");
            float limit = Mathf.Max(500f, sim.Engine.P.LimiterRpm);
            _rpm01 = Mathf.Clamp01(sim.EngineRpm / (limit * 1.08f));
            _redline01 = limit / (limit * 1.08f);

            VehicleElectrics el = nv.Electrics;
            VehicleCabin cab = nv.Cabin;
            Chip(0, vc.Ignition, sim.Engine.Running ? UiTheme.Ink : UiTheme.Warn);
            Chip(1, cab != null && cab.ParkBrakeApplied, UiTheme.Alert);
            Chip(2, vc.Transfer == TransferMode.FourLow, UiTheme.Accent);
            Chip(3, vc.DiffLock, UiTheme.Warn);
            Chip(4, el != null && el.Lights != LightSwitch.Off, UiTheme.Ink);
            Chip(5, el != null && el.HighBeam && el.Lights == LightSwitch.Low, UiTheme.Accent);
            Chip(6, el != null && (el.Hazard || el.Turn != 0) && el.FlasherOn, UiTheme.Warn);
            Chip(7, cab != null && cab.Wipers, UiTheme.Ink);
            Chip(8, cab != null && cab.Air != null && cab.Air.LowPressure, UiTheme.Alert);
        }

        private void Chip(int i, bool on, Color lit)
        {
            Label c = _chipLabels[i];
            c.style.color = on ? new Color(0.02f, 0.02f, 0.03f) : UiTheme.Dim;
            c.style.backgroundColor = on ? lit : UiTheme.PanelSoft;
        }

        private void UpdateCtis()
        {
            VehicleCtis ctis = Player.Current != null ? Player.Current.Ctis : null;
            CtisSystem sys = ctis != null ? ctis.System : null;
            if (sys == null || !ctis.Showing) { _ctis.style.opacity = 0f; return; }
            _ctis.style.opacity = ctis.ShowFade;
            string mode = UiStrings.Get(sys.Mode == CtisMode.Road ? "ctis.road" : sys.Mode == CtisMode.Dirt ? "ctis.dirt" : sys.Mode == CtisMode.Mud ? "ctis.mud" : "ctis.sand");
            _ctisTitle.text = $"{UiStrings.Get("ctis.title")}   {mode}   {sys.Target:0.0} {UiStrings.Get("ctis.bar")}";
            while (_ctisBars.Count < sys.WheelCount)
            {
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.style.width = 124f; cell.style.marginRight = 10f; cell.style.marginTop = 6f;
                Label t = Text("", 12f, UiTheme.Ink, true);
                var track = new VisualElement { pickingMode = PickingMode.Ignore };
                track.style.height = 5f; track.style.marginTop = 3f;
                track.style.backgroundColor = new Color(1f, 1f, 1f, 0.18f);
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.style.height = 5f;
                track.Add(fill);
                cell.Add(t);
                cell.Add(track);
                _ctisRows.Add(cell);
                _ctisBars.Add((fill, t));
            }
            for (int i = 0; i < sys.WheelCount; i++)
            {
                float ratio = sys.Pressure[i] / sys.Nominal;
                Color c = sys.Punctured[i] ? UiTheme.Alert : ratio < 0.3f ? UiTheme.Warn : UiTheme.Ink;
                _ctisBars[i].text.text = $"{sys.Pressure[i]:0.00}{(sys.Punctured[i] ? "  " + UiStrings.Get("ctis.flat") : "")}";
                _ctisBars[i].text.style.color = c;
                _ctisBars[i].fill.style.backgroundColor = c;
                _ctisBars[i].fill.style.width = Length.Percent(Mathf.Clamp01(ratio) * 100f);
            }
        }

        private void UpdateNet(NetSession s, bool menu)
        {
            _net.style.display = menu ? DisplayStyle.Flex : DisplayStyle.None;
            if (!menu || s == null) return;
            if (s.HasLink != _netBuiltLink || s.Online != _netBuiltOnline || _netBody.childCount == 0)
            {
                _netBuiltLink = s.HasLink; _netBuiltOnline = s.Online;
                RebuildNet(s);
            }
            var sb = new System.Text.StringBuilder(160);
            sb.Append(s.HasLink ? s.Status : UiStrings.Get("net.single"));
            if (s.Online) sb.Append('\n').Append(UiStrings.Get(s.IsHost ? "net.host" : "net.guest")).Append(string.IsNullOrEmpty(s.PeerName) ? "" : " " + UiStrings.Get("net.with") + " " + s.PeerName.ToUpperInvariant());
            if (!string.IsNullOrEmpty(s.Note)) sb.Append('\n').Append(s.Note.ToUpperInvariant());
            foreach (NetVehicle v in s.Vehicles)
            {
                if (v == null) continue;
                sb.Append('\n').Append(v.DisplayName).Append("   ").Append(UiStrings.Get("net.driver")).Append(' ').Append(Who(s, v.DriverPeer))
                  .Append("   ").Append(UiStrings.Get("net.passenger")).Append(' ').Append(Who(s, v.PassengerPeer));
            }
            _netStatus.text = sb.ToString();
        }

        private static string Who(NetSession s, int peer) =>
            peer < 0 ? UiStrings.Get("net.empty") : peer == s.LocalPeer ? UiStrings.Get("net.you") : string.IsNullOrEmpty(s.PeerName) ? UiStrings.Get("net.other") : s.PeerName.ToUpperInvariant();

        // ---------------------------------------------------------------------------------------------- vector layer
        private void Paint(MeshGenerationContext ctx)
        {
            Painter2D g = ctx.painter2D;
            float w = _overlay.contentRect.width, h = _overlay.contentRect.height;
            if (w < 10f || Player == null) return;

            // where you are pointing, when the pointer is locked to the middle
            if (UnityEngine.Cursor.lockState == CursorLockMode.Locked && !Player.Orbit)
            {
                g.fillColor = new Color(1f, 1f, 1f, _focus != null ? 0.95f : 0.5f);
                g.BeginPath();
                g.Arc(_pointer, _focus != null ? 2.6f : 1.8f, Angle.Degrees(0f), Angle.Degrees(360f));
                g.Fill();
            }

            foreach (Mark m in _marks)
            {
                bool focus = m.Point == _focus;
                Color c = m.Usable ? UiTheme.Ink : UiTheme.Alert;
                c.a = m.Alpha * (focus ? 1f : 0.7f);
                // a small square on its corner: the mark of something usable
                float r = focus ? 5f : 4f;
                g.strokeColor = c; g.lineWidth = 1.6f;
                g.BeginPath();
                g.MoveTo(m.Pos + new Vector2(0f, -r)); g.LineTo(m.Pos + new Vector2(r, 0f)); g.LineTo(m.Pos + new Vector2(0f, r)); g.LineTo(m.Pos + new Vector2(-r, 0f));
                g.ClosePath();
                g.Stroke();
                if (focus) { g.fillColor = c; g.Fill(); }
            }

            if (_shownFocus != null && _focusT > 0f)
            {
                float t = _focusT * _focusT * (3f - 2f * _focusT);
                bool usable = _shownFocus.Usable == null || _shownFocus.Usable();
                Color line = usable ? UiTheme.Ink : UiTheme.Alert, acc = usable ? UiTheme.Accent : UiTheme.Alert;
                line.a = t; acc.a = t;
                float ring = 15f + (1f - t) * 10f;
                g.strokeColor = line; g.lineWidth = 2f;
                g.BeginPath(); g.Arc(_focusPos, ring, Angle.Degrees(0f), Angle.Degrees(360f)); g.Stroke();
                // three turning arcs outside the ring; the hold fills them in
                g.strokeColor = acc; g.lineWidth = 3f;
                float sweep = _pressed != null && _pressed.Hold != null ? Mathf.Lerp(50f, 118f, Mathf.Clamp01(_pressTime / Mathf.Max(0.01f, HoldDelay))) : 50f;
                for (int k = 0; k < 3; k++)
                {
                    float a = _spin + k * 120f;
                    g.BeginPath(); g.Arc(_focusPos, ring + 7f, Angle.Degrees(a), Angle.Degrees(a + sweep)); g.Stroke();
                }
                // leader: out along the diagonal, then level to the tag
                bool right = _focusPos.x < w - 330f, up = _focusPos.y > 190f;
                Vector2 dir = new Vector2(right ? 0.7071f : -0.7071f, up ? -0.7071f : 0.7071f);
                Vector2 a0 = _focusPos + dir * (ring + 9f), elbow = _focusPos + new Vector2(right ? 46f : -46f, up ? -46f : 46f);
                Vector2 end = elbow + new Vector2(right ? 26f : -26f, 0f);
                g.strokeColor = line; g.lineWidth = 2f;
                g.BeginPath(); g.MoveTo(a0); g.LineTo(Vector2.Lerp(a0, elbow, t)); if (t >= 1f) g.LineTo(end); g.Stroke();
                g.fillColor = acc;
                g.BeginPath(); g.MoveTo(elbow + new Vector2(-3f, -3f)); g.LineTo(elbow + new Vector2(3f, -3f)); g.LineTo(elbow + new Vector2(3f, 3f)); g.LineTo(elbow + new Vector2(-3f, 3f)); g.ClosePath(); g.Fill();
            }

            // rev band under the speed: a thin track, a bright fill, a mark at the limit
            if (_clusterT > 0.01f)
            {
                float x1 = w - 44f, x0 = x1 - 330f, y = h - 40f - _chips.resolvedStyle.height - _mode.resolvedStyle.height - 22f;
                if (!float.IsNaN(y))
                {
                    Color track = UiTheme.Ink; track.a = 0.22f * _clusterT;
                    g.strokeColor = track; g.lineWidth = 4f;
                    g.BeginPath(); g.MoveTo(new Vector2(x0, y)); g.LineTo(new Vector2(x1, y)); g.Stroke();
                    Color fill = _rpm01 > _redline01 * 0.96f ? UiTheme.Alert : UiTheme.Ink; fill.a = _clusterT;
                    g.strokeColor = fill;
                    g.BeginPath(); g.MoveTo(new Vector2(x0, y)); g.LineTo(new Vector2(Mathf.Lerp(x0, x1, _rpm01), y)); g.Stroke();
                    Color red = UiTheme.Alert; red.a = _clusterT;
                    g.strokeColor = red; g.lineWidth = 2f;
                    float xr = Mathf.Lerp(x0, x1, _redline01);
                    g.BeginPath(); g.MoveTo(new Vector2(xr, y - 7f)); g.LineTo(new Vector2(xr, y + 7f)); g.Stroke();
                }
            }
        }
    }
}
