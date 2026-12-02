using Breaker.Core;
using Breaker.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The player's thirst, hunger and warmth (<see cref="BodyNeeds"/>), fed with what the player is doing and
    /// where: sitting in a cab with the engine running or near the hut stove is shelter; outside it is as cold as
    /// the hour and as wet as the rain. Low needs slow the walk and are muttered about; nothing is announced.
    /// <para>What is carried: a flask of tea (six cups, filled at the hut) and a pack of sandwiches, taken with
    /// their keys. The <b>vitals panel</b>, top right, shows heart rate, body temperature and food and water; it
    /// stays out of the way until something is low or the pointer key is held.</para>
    /// Put on the player by <see cref="DeliveryGame"/> where the map has the story.
    /// </summary>
    public sealed class PlayerNeeds : MonoBehaviour
    {
        public static PlayerNeeds Instance { get; private set; }

        public readonly BodyNeeds Body = new BodyNeeds();
        /// <summary>Cups of tea left in the flask (−1 = no flask).</summary>
        public int Cups { get; private set; } = -1;
        public int Sandwiches { get; private set; }

        private PlayerRig _rig;
        private DeliveryGame _game;
        private BreakerHud _hud;
        private TimeOfDay _clock;
        private Transform _stove;
        private float _saidThirst = -999f, _saidHunger = -999f, _saidCold = -999f, _saveIn = 20f;
        private string Key => $"breaker.{(_game != null ? _game.MapName : "map")}.needs";

        private void Awake()
        {
            Instance = this;
            _rig = GetComponent<PlayerRig>();
        }

        private void Start()
        {
            _game = FindFirstObjectByType<DeliveryGame>();
            _clock = FindFirstObjectByType<TimeOfDay>();
            HutComforts hut = FindFirstObjectByType<HutComforts>();
            if (hut != null) _stove = hut.transform.Find("Stove");
            Body.Difficulty = (BodyNeeds.Level)Mathf.Clamp(PlayerPrefs.GetInt("settings.needs", (int)BodyNeeds.Level.Normal), 0, 3);
            string saved = PlayerPrefs.GetString(Key, "");
            string[] parts = saved.Split('|');
            if (parts.Length == 5
                && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t)
                && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float h)
                && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float w)
                && int.TryParse(parts[3], out int cups) && int.TryParse(parts[4], out int packs))
            {
                // A new morning starts fed and warm enough: nobody loads a game to find themselves fainting.
                Body.Thirst = Mathf.Max(0.5f, t); Body.Hunger = Mathf.Max(0.5f, h); Body.Warmth = Mathf.Max(0.7f, w);
                Cups = cups; Sandwiches = packs;
            }
        }

        private void OnDestroy()
        {
            _panel?.RemoveFromHierarchy();
            if (Instance == this) Instance = null;
        }

        private void Save()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            PlayerPrefs.SetString(Key, $"{Body.Thirst.ToString("0.###", inv)}|{Body.Hunger.ToString("0.###", inv)}|{Body.Warmth.ToString("0.###", inv)}|{Cups}|{Sandwiches}");
        }

        /// <summary>The stove the hut is warmed by (set by <see cref="HutComforts"/>).</summary>
        public void Stove(Transform stove) => _stove = stove;

        public void TakeFlask() { Cups = 6; Subtitle.Say("Flask's full. Six cups.", 2.5f); }
        public void TakeSandwiches() { Sandwiches += 2; Subtitle.Say("Sandwiches. Two.", 2.5f); }
        public void DrinkTea() => HeldCup.Ensure().Sip(() => { Body.Drink(0.35f, 0.3f); Subtitle.Say("That's better.", 2f); });
        public void EatStew() => HeldCup.Ensure().Sip(() => { Body.Eat(0.65f, 0.25f); Subtitle.Say("Hot stew. Good.", 2f); });

        /// <summary>How cold it is outside at this hour: about −4 °C at dawn, a little above freezing by afternoon.</summary>
        public float AirCelsius()
        {
            float hours = _clock != null ? _clock.Hours : 12f;
            return -1f + 3.5f * Mathf.Cos((hours - 15f) / 24f * 2f * Mathf.PI) - 1.5f * Weather.Rain;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_rig == null || dt <= 0f) return;
            Body.Difficulty = (BodyNeeds.Level)Mathf.Clamp(PlayerPrefs.GetInt("settings.needs", (int)BodyNeeds.Level.Normal), 0, 3);

            bool seated = _rig.Seated;
            bool cabWarm = seated && _rig.Current != null && _rig.Current.Vehicle != null && _rig.Current.Vehicle.Sim != null && _rig.Current.Vehicle.Sim.Engine.Running;
            bool byStove = _stove != null && (_stove.position - transform.position).sqrMagnitude < 4.5f * 4.5f;
            float effort = seated ? 0f : _rig.Moving > 3f ? 2f : _rig.Moving > 0.3f ? 1f : 0.2f;
            Body.Step(dt, effort, cabWarm || byStove, seated ? 0f : Weather.Rain, AirCelsius());
            _rig.PaceScale = Body.WalkSpeed;

            // Carried food and drink, on their keys.
            if (Controls.Drink.Pressed)
            {
                if (Cups > 0 && _rig.Seated) { Cups--; Body.Drink(0.3f, 0.22f); Subtitle.Say(Cups > 0 ? $"Tea. {Cups} left in the flask." : "That's the last of the tea.", 2.5f); }
                else if (Cups > 0) { Cups--; HeldCup.Ensure().Sip(() => { Body.Drink(0.3f, 0.22f); Subtitle.Say(Cups > 0 ? $"Tea. {Cups} left in the flask." : "That's the last of the tea.", 2.5f); }); }
                else Subtitle.Say(Cups < 0 ? "No flask. There's one in the hut." : "Flask's empty.", 2.5f);
            }
            if (Controls.Eat.Pressed)
            {
                if (Sandwiches > 0) { Sandwiches--; Body.Eat(0.4f); Subtitle.Say("Sandwich.", 2f); }
                else Subtitle.Say("Nothing to eat on me.", 2.5f);
            }

            // The body says so before any number does. Not more than once every few minutes each.
            float now = Time.time;
            if (Body.Thirst < 0.25f && now > _saidThirst + 240f && !Subtitle.Showing) { _saidThirst = now; Subtitle.Say("Mouth's like sandpaper.", 3f); }
            else if (Body.Hunger < 0.25f && now > _saidHunger + 300f && !Subtitle.Showing) { _saidHunger = now; Subtitle.Say("I could eat a horse.", 3f); }
            else if (Body.Warmth < 0.35f && now > _saidCold + 200f && !Subtitle.Showing) { _saidCold = now; Subtitle.Say("Can't feel my fingers.", 3f); }

            _saveIn -= dt;
            if (_saveIn <= 0f) { _saveIn = 30f; Save(); }
            Panel(effort, dt);
        }

        // ------------------------------------------------------------------ the monitor in the corner

        /// <summary>The heart's trace: a line that runs from right to left, a beat for every beat.</summary>
        private sealed class Trace : VisualElement
        {
            public readonly float[] Line = new float[96];
            public int Head;
            public Color Ink = Color.white;

            public Trace()
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.width < 4f) return;
                Painter2D p = ctx.painter2D;
                p.lineWidth = 1.6f;
                p.lineJoin = LineJoin.Round;
                p.strokeColor = Ink;
                p.BeginPath();
                for (int i = 0; i < Line.Length; i++)
                {
                    float v = Line[(Head + i) % Line.Length];
                    var at = new Vector2(r.width * i / (Line.Length - 1), r.height * (0.68f - 0.6f * v));
                    if (i == 0) p.MoveTo(at); else p.LineTo(at);
                }
                p.Stroke();
            }
        }

        /// <summary>A small picture drawn in lines: a heart, a loaf, a drop, a flame.</summary>
        private sealed class Glyph : VisualElement
        {
            public int Kind;
            public Color Ink = Color.white;
            public float Size = 1f, Lick;

            public Glyph(int kind)
            {
                Kind = kind;
                pickingMode = PickingMode.Ignore;
                style.width = 14f; style.height = 14f;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext ctx)
            {
                Painter2D p = ctx.painter2D;
                p.fillColor = Ink;
                // Drawn in a box of 12 by 14, grown about its middle (the foot of it for the flame).
                Vector2 P(float x, float y) => Kind == 3 ? new Vector2(7f + (x - 6f) * Size + Lick * (14f - y) * 0.12f, 14f - (14f - y) * Size) : new Vector2(7f + (x - 6f) * Size, 7f + (y - 7f) * Size);
                p.BeginPath();
                switch (Kind)
                {
                    case 0:         // heart
                        p.MoveTo(P(6f, 13f));
                        p.BezierCurveTo(P(-2f, 7f), P(1.5f, -0.5f), P(6f, 4f));
                        p.BezierCurveTo(P(10.5f, -0.5f), P(14f, 7f), P(6f, 13f));
                        break;
                    case 1:         // loaf
                        p.MoveTo(P(0.5f, 12.5f));
                        p.LineTo(P(0.5f, 7.5f));
                        p.BezierCurveTo(P(0.5f, 2f), P(11.5f, 2f), P(11.5f, 7.5f));
                        p.LineTo(P(11.5f, 12.5f));
                        break;
                    case 2:         // drop
                        p.MoveTo(P(6f, 0.5f));
                        p.BezierCurveTo(P(8f, 4f), P(11f, 6.5f), P(11f, 9f));
                        p.BezierCurveTo(P(11f, 14.5f), P(1f, 14.5f), P(1f, 9f));
                        p.BezierCurveTo(P(1f, 6.5f), P(4f, 4f), P(6f, 0.5f));
                        break;
                    default:        // flame
                        p.MoveTo(P(6.5f, 0f));
                        p.BezierCurveTo(P(8f, 4f), P(11.5f, 6f), P(11f, 10f));
                        p.BezierCurveTo(P(10.5f, 14.5f), P(1.5f, 14.5f), P(1f, 10f));
                        p.BezierCurveTo(P(0.8f, 7.5f), P(3f, 6.5f), P(3.5f, 4.5f));
                        p.BezierCurveTo(P(5f, 6f), P(5f, 3f), P(6.5f, 0f));
                        break;
                }
                p.ClosePath();
                p.Fill();
            }
        }

        private sealed class Gauge
        {
            public VisualElement Row;
            public Glyph Picture;
            public readonly VisualElement[] Pips = new VisualElement[10];
            public float Was = -1f, Pop;
        }

        private VisualElement _panel;
        private Trace _trace;
        private Glyph _heartMark;
        private Label _heart, _temp, _state, _carry;
        private readonly Gauge[] _gauges = new Gauge[3];
        private float _beat, _sample;

        private static Gauge MakeGauge(int kind)
        {
            var g = new Gauge { Row = new VisualElement { pickingMode = PickingMode.Ignore }, Picture = new Glyph(kind) };
            g.Row.style.flexDirection = FlexDirection.Row;
            g.Row.style.alignItems = Align.Center;
            g.Row.style.marginTop = 5f;
            g.Picture.style.marginRight = 8f;
            g.Row.Add(g.Picture);
            for (int i = 0; i < g.Pips.Length; i++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.style.width = 9f; pip.style.height = 9f; pip.style.marginRight = 2f;
                g.Pips[i] = pip;
                g.Row.Add(pip);
            }
            return g;
        }

        /// <summary>One heartbeat as a doctor's paper shows it: a small rise, the spike, the dip after, the slow hump.</summary>
        private static float Beat(float t)
        {
            float G(float at, float wide, float tall) { float d = (t - at) / wide; return tall * Mathf.Exp(-d * d); }
            return G(0.12f, 0.035f, 0.14f) - G(0.215f, 0.012f, 0.16f) + G(0.245f, 0.014f, 1f) - G(0.28f, 0.014f, 0.26f) + G(0.47f, 0.06f, 0.26f);
        }

        /// <summary>The vitals monitor: a heart trace, pulse and temperature, and a gauge each for food, water and warmth. Always in the corner while needs are on.</summary>
        private void Panel(float effort, float dt)
        {
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_panel == null)
            {
                _panel = new VisualElement { pickingMode = PickingMode.Ignore };
                _panel.style.position = Position.Absolute;
                _panel.style.right = 44f; _panel.style.top = 44f;
                _panel.style.width = 168f;
                _panel.style.backgroundColor = UiTheme.Panel;
                _panel.style.borderRightWidth = 5f;
                _panel.style.borderRightColor = UiTheme.Accent;
                _panel.style.paddingLeft = 12f; _panel.style.paddingRight = 12f; _panel.style.paddingTop = 8f; _panel.style.paddingBottom = 10f;
                _trace = new Trace();
                _trace.style.height = 30f;
                _trace.style.marginBottom = 2f;
                _panel.Add(_trace);
                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.style.flexDirection = FlexDirection.Row;
                top.style.alignItems = Align.Center;
                _heartMark = new Glyph(0);
                _heartMark.style.marginRight = 6f;
                top.Add(_heartMark);
                _heart = MenuUi.Text("", 15f, UiTheme.Ink, true);
                _heart.style.letterSpacing = 1.5f;
                _heart.style.flexGrow = 1f;
                top.Add(_heart);
                _temp = MenuUi.Text("", 15f, UiTheme.Ink, true);
                _temp.style.letterSpacing = 1.5f;
                top.Add(_temp);
                _panel.Add(top);
                for (int k = 0; k < 3; k++) { _gauges[k] = MakeGauge(k + 1); _panel.Add(_gauges[k].Row); }
                _state = MenuUi.Text("", 10f, UiTheme.Warn, true);
                _state.style.letterSpacing = 1.5f;
                _state.style.marginTop = 6f;
                _state.style.whiteSpace = WhiteSpace.Normal;
                _panel.Add(_state);
                _carry = MenuUi.Text("", 10f, UiTheme.Dim, true);
                _carry.style.letterSpacing = 1.5f;
                _carry.style.marginTop = 4f;
                _panel.Add(_carry);
            }
            if (_panel.parent != root) root.Add(_panel);

            NetSession net = NetSession.Instance;
            string status = Body.Status();
            bool show = Body.Difficulty != BodyNeeds.Level.Off && _hud.enabled && !(net != null && net.MenuOpen);
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;

            // The heart: its rate, the mark that swells on each beat, and the trace, which is the same beat drawn out.
            float rate = Body.HeartRate(effort);
            _beat += dt * rate / 60f;
            float inBeat = _beat % 1f;
            Color pulse = rate > 125f ? UiTheme.Alert : rate > 100f ? UiTheme.Warn : UiTheme.Accent;
            float weak = 1f - 0.45f * Body.Shiver;          // a cold heart beats small
            _sample += dt * 60f;
            while (_sample >= 1f)
            {
                _sample -= 1f;
                float back = _sample / 60f * rate / 60f;
                float t = Mathf.Repeat(_beat - back, 1f);
                _trace.Line[_trace.Head] = Beat(t) * weak * (0.8f + 0.2f * Mathf.Min(2f, effort)) + 0.03f * (Mathf.PerlinNoise(Time.time * 9f, 3f) - 0.5f) * (1f + 4f * Body.Shiver);
                _trace.Head = (_trace.Head + 1) % _trace.Line.Length;
            }
            _trace.Ink = pulse;
            _trace.MarkDirtyRepaint();
            _heartMark.Size = 0.82f + 0.3f * Mathf.Exp(-inBeat * 9f);
            _heartMark.Ink = pulse;
            _heartMark.MarkDirtyRepaint();
            _heart.text = Mathf.RoundToInt(rate).ToString();
            _heart.style.color = rate > 125f ? UiTheme.Alert : UiTheme.Ink;
            float celsius = Body.BodyCelsius;
            _temp.text = $"{celsius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}°";
            _temp.style.color = celsius < 35.3f ? UiTheme.Alert : celsius < 36f ? UiTheme.Warn : UiTheme.Ink;

            // The gauges: ten pips each, amber when low, red and blinking when nearly out, a jump when just filled.
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.7f) < 0.4f;
            for (int k = 0; k < 3; k++)
            {
                Gauge g = _gauges[k];
                float v = k == 0 ? Body.Hunger : k == 1 ? Body.Thirst : Body.Warmth;
                if (g.Was >= 0f && v > g.Was + 0.04f) g.Pop = 1f;
                g.Was = v;
                g.Pop = Mathf.Max(0f, g.Pop - dt * 2.6f);
                Color ink = v < 0.15f ? UiTheme.Alert : v < 0.3f ? UiTheme.Warn : UiTheme.Ink;
                float lit = v * g.Pips.Length;
                for (int i = 0; i < g.Pips.Length; i++)
                {
                    float share = Mathf.Clamp01(lit - i);
                    Color c = Color.Lerp(new Color(1f, 1f, 1f, 0.14f), ink, share);
                    if (g.Pop > 0f) c = Color.Lerp(c, UiTheme.Accent, g.Pop * Mathf.Clamp01(share + 0.2f));
                    g.Pips[i].style.backgroundColor = c;
                }
                float bounce = 1f + 0.35f * g.Pop * Mathf.Abs(Mathf.Sin(g.Pop * 9f));
                g.Row.style.scale = new Scale(new Vector3(1f, bounce, 1f));
                g.Picture.Ink = v < 0.15f && !blink ? new Color(ink.r, ink.g, ink.b, 0.25f) : ink;
                g.Picture.Size = 1f;
                g.Picture.Lick = 0f;
                if (k == 2)
                {
                    // The flame burns as tall as the body is warm, licks about, and gutters in the cold.
                    float gutter = 1f - v;
                    g.Picture.Size = 0.55f + 0.5f * v + (0.05f + 0.12f * gutter) * Mathf.Sin(Time.time * (9f + 14f * gutter)) * Mathf.PerlinNoise(Time.time * 3f, 0f);
                    g.Picture.Lick = (Mathf.PerlinNoise(Time.time * 4.5f, 7f) - 0.5f) * (1.2f + 2.5f * gutter);
                }
                g.Picture.MarkDirtyRepaint();
            }

            // Cold shakes it.
            float shake = Body.Shiver * 1.8f;
            _panel.style.translate = new Translate((Mathf.PerlinNoise(Time.time * 23f, 0f) - 0.5f) * 2f * shake, (Mathf.PerlinNoise(0f, Time.time * 27f) - 0.5f) * 2f * shake);

            _state.text = status;
            _state.style.display = status.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _carry.text = (Cups >= 0 ? $"{Controls.Drink.Key}  TEA {Cups}" : "") + (Sandwiches > 0 ? $"      {Controls.Eat.Key}  SANDWICH {Sandwiches}" : "");
            _carry.style.display = _carry.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
