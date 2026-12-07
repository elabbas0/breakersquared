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
        private VisualElement _root, _overlay, _tag, _tagBar, _actions, _cluster, _ctis, _ctisRows, _net, _netBody, _clockBox, _hint;
        private bool _hintSeated;
        private float _hintUntil, _hintK;
        private string _hintShown = "";
        private Label _tagTitle, _tagState, _gear, _mode, _clock, _ctisTitle, _netStatus;
        private TextField _address;
        private readonly List<(VisualElement fill, Label text)> _ctisBars = new List<(VisualElement, Label)>();
        private readonly List<Mark> _marks = new List<Mark>(48);
        private VehicleInteractions[] _vehicles = new VehicleInteractions[0];
        private InteractionPoint _focus, _shownFocus, _pressed;
        private Vector2 _focusPos, _pointer;
        private float _focusT, _spin, _pressTime, _clusterT, _rescan;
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

            // The clock, when the time is being changed: left of the compass strip (zone A starts at x 680).
            _clock = UiKit.Text("", 22f, UiTheme.Paper, UiKit.Face.MonoMedium);
            _clock.style.backgroundColor = UiTheme.Plate;
            _clock.style.height = 36f;
            _clock.style.paddingLeft = 12f; _clock.style.paddingRight = 12f;
            _clock.style.unityTextAlign = TextAnchor.MiddleCenter;
            _clockBox = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(_clockBox, 0f, 54f, 0f, null);
            _clockBox.style.flexDirection = FlexDirection.Row;
            _clockBox.style.justifyContent = Justify.Center;
            var clockSlot = new VisualElement { pickingMode = PickingMode.Ignore };
            clockSlot.style.width = 560f + 2f * 140f;
            clockSlot.style.flexDirection = FlexDirection.Row;
            clockSlot.Add(_clock);
            _clockBox.Add(clockSlot);
            _root.Add(_clockBox);

            // The keys, for a few seconds after getting in or out: key caps along the bottom, under the subtitles.
            _hint = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(_hint, 0f, null, 0f, 54f);
            _hint.style.flexDirection = FlexDirection.Row;
            _hint.style.justifyContent = Justify.Center;
            _root.Add(_hint);
        }

        private void Awake()
        {
            // The parts of the screen that only listen (news, saving, speech) live beside the HUD, on its document.
            if (GetComponent<Toasts>() == null) gameObject.AddComponent<Toasts>();
            if (GetComponent<SaveIndicator>() == null) gameObject.AddComponent<SaveIndicator>();
            if (GetComponent<SubtitleView>() == null) gameObject.AddComponent<SubtitleView>();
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

        // Text in the system's faces: bold is Barlow Condensed 700, plain 500 (UiKit).
        private static Label Text(string text, float size, Color color, bool bold) =>
            UiKit.Text(text, size, color, bold ? UiKit.Face.CondBold : UiKit.Face.Cond);

        private static VisualElement Panel(float pad) => UiKit.Plate(pad + 2f, pad);

        /// <summary>A key cap and what it does (the cap outlined, the word beside it), and the keyboard key for the same thing.</summary>
        private static VisualElement Action(string key, string word, string alsoKey)
        {
            VisualElement row = UiKit.Row();
            row.style.marginTop = 8f;
            Label cap = UiKit.KeyCap(key, UiTheme.Paper);
            cap.style.marginRight = 10f;
            row.Add(cap);
            row.Add(UiKit.Text(word, 22f, UiTheme.Paper, UiKit.Face.CondSemi, 0.03f));
            if (!string.IsNullOrEmpty(alsoKey))
            {
                Label k = UiKit.Caps(alsoKey, UiTheme.Muted);
                k.style.marginLeft = 12f;
                row.Add(k);
            }
            return row;
        }

        private void BuildTag()
        {
            _tag = new VisualElement { pickingMode = PickingMode.Ignore };
            _tag.style.position = Position.Absolute;
            _tag.style.flexDirection = FlexDirection.Column;
            _tag.style.opacity = 0f;
            _tag.style.transformOrigin = new TransformOrigin(Length.Percent(0f), Length.Percent(100f));
            _tagBar = new VisualElement { pickingMode = PickingMode.Ignore };
            _tagBar.style.height = 3f;
            _tagBar.style.backgroundColor = UiTheme.Accent;
            _tag.Add(_tagBar);
            VisualElement body = UiKit.Plate(18f, 12f);
            body.style.minWidth = 220f;
            _tagTitle = UiKit.Text("", 26f, UiTheme.Paper, UiKit.Face.CondBold, 0.03f);
            _tagState = UiKit.Caps("", UiTheme.Accent);
            _tagState.style.marginTop = 2f;
            _actions = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(_tagTitle);
            body.Add(_tagState);
            body.Add(_actions);
            _tag.Add(body);
            _root.Add(_tag);
        }

        /// <summary>
        /// The optional gear readout (Settings › Accessibility): the dashboard is the speed, rpm and warning display,
        /// so the screen never shows speed. Bottom right, above the save indicator.
        /// </summary>
        private void BuildCluster()
        {
            _cluster = UiKit.Plate(16f, 8f);
            Place(_cluster, null, null, 96f, 166f);
            _cluster.style.flexDirection = FlexDirection.Row;
            _cluster.style.alignItems = Align.Center;
            _cluster.style.opacity = 0f;
            _cluster.Add(UiKit.Caps("GEAR", UiTheme.Muted));
            _gear = UiKit.Text("N", 36f, UiTheme.Paper, UiKit.Face.MonoMedium);
            _gear.style.marginLeft = 12f; _gear.style.marginRight = 14f;
            _gear.style.minWidth = 52f;
            _gear.style.unityTextAlign = TextAnchor.MiddleCenter;
            _cluster.Add(_gear);
            _mode = UiKit.Caps("", UiTheme.Accent);
            _cluster.Add(_mode);
            _root.Add(_cluster);
        }

        private void BuildCtis()
        {
            // Above the vitals (zone E) on the left.
            _ctis = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(_ctis, 96f, null, null, 270f);
            _ctis.style.opacity = 0f;
            VisualElement body = UiKit.Plate(18f, 14f);
            body.style.borderTopWidth = 3f; body.style.borderTopColor = UiTheme.Accent;
            _ctisTitle = UiKit.Caps("", UiTheme.Paper);
            body.Add(_ctisTitle);
            _ctisRows = new VisualElement { pickingMode = PickingMode.Ignore };
            _ctisRows.style.flexDirection = FlexDirection.Row;
            _ctisRows.style.flexWrap = Wrap.Wrap;
            _ctisRows.style.width = 300f;
            _ctisRows.style.marginTop = 4f;
            body.Add(_ctisRows);
            _ctis.Add(body);
            _root.Add(_ctis);
        }

        private Button Btn(string key, System.Action onClick)
        {
            var b = new Button(onClick) { text = UiStrings.Get(key) };
            UiKit.Use(b, UiKit.Face.CondSemi);
            b.style.fontSize = UiTheme.Size(22f);
            b.style.letterSpacing = 0.9f;
            b.style.color = UiTheme.Paper;
            b.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            UiKit.Border(b, 2f, UiTheme.Line);
            b.style.marginLeft = 0f; b.style.marginRight = 0f; b.style.marginTop = 10f; b.style.marginBottom = 0f;
            b.style.height = 48f;
            b.RegisterCallback<PointerEnterEvent>(_ => { UiKit.Border(b, 2f, UiTheme.Amber); b.style.color = UiTheme.Amber; });
            b.RegisterCallback<PointerLeaveEvent>(_ => { UiKit.Border(b, 2f, UiTheme.Line); b.style.color = UiTheme.Paper; });
            return b;
        }

        private void BuildNet()
        {
            _net = new VisualElement();
            Place(_net, 96f, 54f, null, null);
            _net.style.display = DisplayStyle.None;
            VisualElement body = UiKit.Plate(24f, 20f);
            body.style.backgroundColor = new Color(UiTheme.Menu.r, UiTheme.Menu.g, UiTheme.Menu.b, 0.94f);
            body.style.borderTopWidth = 3f; body.style.borderTopColor = UiTheme.Accent;
            body.pickingMode = PickingMode.Position;
            body.style.width = 420f;
            body.Add(UiKit.Text(UiStrings.Get("net.title"), 40f, UiTheme.Paper, UiKit.Face.CondBold));
            _netStatus = UiKit.Text("", 20f, UiTheme.Soft, UiKit.Face.Body);
            _netStatus.style.whiteSpace = WhiteSpace.Normal;
            _netStatus.style.marginTop = 6f;
            body.Add(_netStatus);
            _netBody = new VisualElement();
            body.Add(_netBody);
            Label close = UiKit.Caps(UiStrings.Get("net.close"), UiTheme.Muted);
            close.style.marginTop = 14f;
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
                    Label j = UiKit.Text(UiStrings.Get("net.steam_join"), 18f, UiTheme.Muted, UiKit.Face.Body);
                    j.style.whiteSpace = WhiteSpace.Normal; j.style.marginTop = 6f;
                    _netBody.Add(j);
                }
                else _netBody.Add(UiKit.Text(UiStrings.Get("net.no_steam"), 18f, UiTheme.Muted, UiKit.Face.Body));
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
            Player.FreeCursor = alt || menu || PlayerCondition.Choosing;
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
            bool hint = !menu && !Player.Orbit && Time.unscaledTime <= _hintUntil;
            _hintK = UiKit.Fade(_hintK, hint, dt);
            UiKit.Show(_hint, _hintK, new Vector2(0f, 8f));
            string hintKey = Player.Seated + Controls.Use.Key + Controls.Point.Key + Controls.Read.Key;
            if (hint && hintKey != _hintShown)
            {
                _hintShown = hintKey;
                _hint.Clear();
                var plate = UiKit.Plate(14f, 6f);
                plate.style.flexDirection = FlexDirection.Row;
                plate.style.alignItems = Align.Center;
                plate.Add(UiKit.Hint(Player.Seated ? "GET OUT" : "GET IN", UiTheme.Paper, Controls.Use.Key));
                plate.Add(UiKit.Hint("POINT", UiTheme.Paper, Controls.Point.Key));
                if (Player.Seated) plate.Add(BreakerBuild.Dev ? UiKit.Hint("LOOK FROM OUTSIDE", UiTheme.Paper, "Tab") : UiKit.Hint("MENU", UiTheme.Paper, "Esc"));
                else plate.Add(UiKit.Hint("READ", UiTheme.Paper, Controls.Read.Key));
                _hint.Add(plate);
            }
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
            bool show = UiTheme.ScreenGear && vc != null && vc.Sim != null && Player.Driving && !(NetSession.Instance != null && NetSession.Instance.MenuOpen);
            _clusterT = UiKit.Fade(_clusterT, show, dt);
            _cluster.style.opacity = _clusterT;
            _cluster.style.display = _clusterT > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;

            VehicleSim sim = vc.Sim;
            TransmissionSim tr = sim.Transmission;
            HaulerDriverInput drv = nv.Driver;
            bool auto = drv != null && drv.Mode == DrivingMode.Automatic;
            _gear.text = !auto ? (tr.Shifting ? "·" : tr.GearLabel) : drv.Selector < 0 ? "R" : drv.Selector == 0 ? "N" : tr.Gear > 0 ? "D" + tr.Gear : "D";
            string mode = drv == null ? "" : UiStrings.Get(drv.Mode == DrivingMode.Automatic ? "mode.auto" : drv.Mode == DrivingMode.Assisted ? "mode.assisted" : "mode.manual");
            if (vc.Transfer == TransferMode.FourLow) mode += "  ·  LOW";
            if (vc.DiffLock) mode += "  ·  DIFF";
            _mode.text = mode;
        }

        private void UpdateCtis()
        {
            VehicleCtis ctis = Player.Current != null ? Player.Current.Ctis : null;
            CtisSystem sys = ctis != null ? ctis.System : null;
            if (sys == null || !ctis.Showing) { _ctis.style.opacity = 0f; return; }
            _ctis.style.opacity = ctis.ShowFade;
            string mode = UiStrings.Get(sys.Mode == CtisMode.Road ? "ctis.road" : sys.Mode == CtisMode.Dirt ? "ctis.dirt" : sys.Mode == CtisMode.Mud ? "ctis.mud" : "ctis.sand");
            _ctisTitle.text = $"{UiStrings.Get("ctis.title")}  ·  {mode}  ·  {sys.Target:0.0} {UiStrings.Get("ctis.bar")}";
            while (_ctisBars.Count < sys.WheelCount)
            {
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.style.width = 140f; cell.style.marginRight = 10f; cell.style.marginTop = 8f;
                Label t = UiKit.Text("", 18f, UiTheme.Paper, UiKit.Face.Mono);
                var track = UiKit.Box(-1f, 8f, UiTheme.Line);
                track.style.marginTop = 3f;
                var fill = UiKit.Box(-1f, 8f);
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

            // The focus dot (H9): 6 px at the middle with a 1 px dark halo; a 28 px ring round it while it is on
            // something. Not while the phone is up: the hands are full.
            bool phoneUp = Phone.Instance != null && Phone.Instance.Out;
            if (UnityEngine.Cursor.lockState == CursorLockMode.Locked && !Player.Orbit && !phoneUp)
            {
                g.fillColor = new Color(0f, 0f, 0f, 0.5f);
                g.BeginPath(); g.Arc(_pointer, 4f, Angle.Degrees(0f), Angle.Degrees(360f)); g.Fill();
                g.fillColor = UiTheme.Paper;
                g.BeginPath(); g.Arc(_pointer, 3f, Angle.Degrees(0f), Angle.Degrees(360f)); g.Fill();
                if (_focus != null)
                {
                    g.strokeColor = new Color(0f, 0f, 0f, 0.5f); g.lineWidth = 4f;
                    g.BeginPath(); g.Arc(_pointer, 13f, Angle.Degrees(0f), Angle.Degrees(360f)); g.Stroke();
                    g.strokeColor = UiTheme.Paper; g.lineWidth = 2f;
                    g.BeginPath(); g.Arc(_pointer, 13f, Angle.Degrees(0f), Angle.Degrees(360f)); g.Stroke();
                }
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
        }
    }
}
