using System.Collections.Generic;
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
    /// their keys. The <b>vitals</b>, bottom left, show the heart, body temperature, food and water; they
    /// stay out of the way until something is low or the pointer key is held.</para>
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
            _carry?.RemoveFromHierarchy();
            if (Instance == this) Instance = null;
        }

        private void Save()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            PlayerPrefs.SetString(Key, $"{Body.Thirst.ToString("0.###", inv)}|{Body.Hunger.ToString("0.###", inv)}|{Body.Warmth.ToString("0.###", inv)}|{Cups}|{Sandwiches}");
        }

        /// <summary>The stove the hut is warmed by (set by <see cref="HutComforts"/>).</summary>
        public void Stove(Transform stove) => _stove = stove;

        /// <summary>What is left in the flask after a cup, said aloud (one recorded line per count).</summary>
        private void SayTeaLeft()
        {
            if (Cups > 0) DriverVoice.Say($"driver.tea.left.{Cups}", $"Tea. {Cups} left in the flask.", 2.5f);
            else DriverVoice.Say("driver.tea.last", "That's the last of the tea.", 2.5f);
        }

        public void TakeFlask() { Cups = 6; DriverVoice.Say("driver.flask.full", "Flask's full. Six cups.", 2.5f); }
        public void TakeSandwiches() { Sandwiches += 2; DriverVoice.Say("driver.sandwiches.take", "Sandwiches. Two.", 2.5f); }
        public void DrinkTea() => HeldCup.Ensure().Sip(() => { Body.Drink(0.35f, 0.3f); DriverVoice.Say("driver.tea.better", "That's better.", 2f); });
        public void EatStew() => HeldCup.Ensure().Sip(() => { Body.Eat(0.65f, 0.25f); DriverVoice.Say("driver.stew.good", "Hot stew. Good.", 2f); });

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
                if (Cups > 0 && _rig.Seated) { Cups--; Body.Drink(0.3f, 0.22f); SayTeaLeft(); }
                else if (Cups > 0) { Cups--; HeldCup.Ensure().Sip(() => { Body.Drink(0.3f, 0.22f); SayTeaLeft(); }); }
                else if (Cups < 0) DriverVoice.Say("driver.flask.none", "No flask. There's one in the hut.", 2.5f);
                else DriverVoice.Say("driver.flask.empty", "Flask's empty.", 2.5f);
            }
            if (Controls.Eat.Pressed)
            {
                if (Sandwiches > 0) { Sandwiches--; Body.Eat(0.4f); DriverVoice.Say("driver.sandwich.eat", "Sandwich.", 2f); }
                else DriverVoice.Say("driver.food.none", "Nothing to eat on me.", 2.5f);
            }

            // The body says so before any number does. Not more than once every few minutes each.
            float now = Time.time;
            if (Body.Thirst < 0.25f && now > _saidThirst + 240f && !Subtitle.Showing) { _saidThirst = now; DriverVoice.Say("driver.thirst", "Mouth's like sandpaper.", 3f); }
            else if (Body.Hunger < 0.25f && now > _saidHunger + 300f && !Subtitle.Showing) { _saidHunger = now; DriverVoice.Say("driver.hunger", "I could eat a horse.", 3f); }
            else if (Body.Warmth < 0.35f && now > _saidCold + 200f && !Subtitle.Showing) { _saidCold = now; DriverVoice.Say("driver.cold", "Can't feel my fingers.", 3f); }

            _saveIn -= dt;
            if (_saveIn <= 0f) { _saveIn = 30f; Save(); }
            Panel(effort, dt);
        }


        // ------------------------------------------------------------------ vitals, bottom left
        // H3 of the UI system (design/quick-specs/ui-overhaul-2026-12-07.md): a 300×168 plate in zone E. HEART is a short
        // trace at the body's real rate with the beats a minute; BODY the temperature with which way it is going; FOOD
        // and WATER bars with their share. It comes up when anything is not normal or the pointer key is held, and goes
        // VitalsHideAfter s after everything is normal again. Critical: a red edge that pulses (still with reduced motion).

        [Tooltip("Seconds the vitals stay on screen after everything is normal again.")]
        public float VitalsHideAfter = 6f;

        private const int Samples = 90;
        private const float TraceW = 120f, TraceH = 26f;
        private static readonly Color Ecg = new Color(0.55f, 0.8f, 0.42f);

        /// <summary>The heart's trace: the last second and a half of the beat, oldest left.</summary>
        private sealed class Trace : VisualElement
        {
            public readonly float[] Line = new float[Samples];
            public int Head;
            public Color Ink = Ecg;
            public Trace()
            {
                pickingMode = PickingMode.Ignore;
                style.width = TraceW; style.height = TraceH;
                generateVisualContent += ctx =>
                {
                    Painter2D p = ctx.painter2D;
                    p.lineJoin = LineJoin.Round; p.lineCap = LineCap.Round;
                    p.lineWidth = 2f;
                    p.strokeColor = Ink;
                    p.BeginPath();
                    for (int i = 0; i < Samples; i++)
                    {
                        var pt = new Vector2(TraceW * i / (Samples - 1f), TraceH * 0.5f - TraceH * 0.45f * Line[(Head + i) % Samples]);
                        if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                    }
                    p.Stroke();
                };
            }
            public void Write(float v) { Line[Head] = v; Head = (Head + 1) % Samples; }
        }

        private VisualElement _panel, _foodFill, _waterFill;
        private Trace _trace;
        private Label _bpm, _temp, _trend, _food, _water, _carry;
        private float _beat, _sample, _beatAmp = 1f, _beatRate = 1f, _k, _normalSince, _lastC = -1f, _trendAt;
        private int _beatCount = -1, _trendDir;

        /// <summary>One heartbeat as a doctor's paper shows it: a small rise, the spike, the dip after, the slow hump.</summary>
        private static float Beat(float t)
        {
            float G(float at, float wide, float tall) { float d = (t - at) / wide; return tall * Mathf.Exp(-d * d); }
            return G(0.12f, 0.035f, 0.14f) - G(0.215f, 0.012f, 0.16f) + G(0.245f, 0.014f, 1f) - G(0.28f, 0.014f, 0.26f) + G(0.47f, 0.06f, 0.26f);
        }

        private static Color NeedInk(float level) => level < 0.15f ? UiTheme.Red : level < 0.3f ? UiTheme.Amber : UiTheme.Paper;

        private static VisualElement Line(string caption, out Label value, float valueWidth = 96f)
        {
            VisualElement row = UiKit.Row();
            row.style.height = 32f;
            Label cap = UiKit.Caps(caption, UiTheme.Muted);
            cap.style.width = 70f;
            row.Add(cap);
            value = UiKit.Text("", 20f, UiTheme.Paper, UiKit.Face.MonoMedium);
            value.style.width = valueWidth;
            return row;
        }

        private static VisualElement NeedBar(string caption, out VisualElement fill, out Label value)
        {
            VisualElement row = Line(caption, out value, 56f);
            VisualElement track = UiKit.Box(-1f, 8f, UiTheme.Line);
            track.style.flexGrow = 1f;
            track.style.marginRight = 10f;
            fill = UiKit.Box(-1f, 8f, UiTheme.Paper);
            track.Add(fill);
            row.Add(track);
            value.style.unityTextAlign = TextAnchor.MiddleRight;
            value.style.fontSize = UiTheme.Size(17f);
            row.Add(value);
            return row;
        }

        private void Build()
        {
            _panel = UiKit.Plate(16f, 10f);
            _panel.pickingMode = PickingMode.Ignore;
            _panel.style.position = Position.Absolute;
            _panel.style.left = 96f; _panel.style.bottom = 54f;
            _panel.style.width = 300f; _panel.style.minHeight = 168f;
            UiKit.Border(_panel, 2f, Color.clear);

            VisualElement heart = Line("HEART", out _bpm, 64f);
            _trace = new Trace();
            _trace.style.marginRight = 8f;
            heart.Add(_trace);
            _bpm.style.unityTextAlign = TextAnchor.MiddleRight;
            heart.Add(_bpm);
            _panel.Add(heart);

            VisualElement body = Line("BODY", out _temp);
            body.Add(_temp);
            _trend = UiKit.Text("", 20f, UiTheme.Muted, UiKit.Face.Mono);
            body.Add(_trend);
            _panel.Add(body);

            _panel.Add(NeedBar("FOOD", out _foodFill, out _food));
            _panel.Add(NeedBar("WATER", out _waterFill, out _water));

            // What is carried, just above the plate.
            _carry = UiKit.Text("", 17f, UiTheme.Soft, UiKit.Face.Mono);
            _carry.style.position = Position.Absolute;
            _carry.style.left = 96f; _carry.style.bottom = 230f;
            _carry.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0.7f), offset = new Vector2(0f, 1f), blurRadius = 2f };
        }

        /// <summary>The vitals (H3), bottom left while needs are on.</summary>
        private void Panel(float effort, float dt)
        {
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_panel == null) Build();
            if (_panel.parent != root) root.Add(_panel);
            if (_carry.parent != root) root.Add(_carry);

            NetSession net = NetSession.Instance;
            bool phone = Phone.Instance != null && Phone.Instance.Out;
            bool allowed = Body.Difficulty != BodyNeeds.Level.Off && _hud.enabled && !(net != null && net.MenuOpen) && !phone && !DayResults.Open;
            float ud = Time.unscaledDeltaTime, now = Time.unscaledTime;
            float celsius = Body.BodyCelsius, food = Body.Hunger, water = Body.Thirst;
            float rate = Body.HeartRate(effort);

            bool critical = Body.Spent || food < 0.15f || water < 0.15f || celsius < 35.3f || rate > 125f;
            bool off = critical || food < 0.3f || water < 0.3f || celsius < 36f || rate > 100f;
            if (off) _normalSince = now;
            bool want = allowed && (off || Controls.Point.Down || now - _normalSince < VitalsHideAfter);
            _k = UiKit.Fade(_k, want, ud);
            UiKit.Show(_panel, _k, new Vector2(-8f, 0f));

            _carry.text = (Cups >= 0 ? $"{Controls.Drink.Key}  TEA {Cups}" : "") + (Sandwiches > 0 ? $"     {Controls.Eat.Key}  SANDWICH {Sandwiches}" : "");
            _carry.style.display = allowed && _k > 0f && _carry.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _carry.style.opacity = _k;

            // The beat runs even when hidden, so it is right the moment it shows.
            _beat += dt * rate * _beatRate / 60f;
            int count = Mathf.FloorToInt(_beat);
            if (count != _beatCount)
            {
                _beatCount = count;
                bool trouble = Body.Spent;
                _beatAmp = trouble && Random.value < 0.3f ? 0.12f : 1f;
                _beatRate = trouble ? Random.Range(0.7f, 1.35f) : 1f;
            }
            float inBeat = _beat - count;
            float weak = (1f - 0.45f * Body.Shiver) * _beatAmp;
            _sample += dt * 60f;
            while (_sample >= 1f) { _sample -= 1f; _trace.Write(Beat(inBeat) * weak * 1.6f - 0.35f); }

            // Which way the temperature is going, over ten seconds.
            if (_lastC < 0f) { _lastC = celsius; _trendAt = now; }
            if (now - _trendAt > 10f)
            {
                float d = celsius - _lastC;
                _trendDir = d > 0.03f ? 1 : d < -0.03f ? -1 : 0;
                _lastC = celsius; _trendAt = now;
            }
            if (_k <= 0f) return;

            Color pulse = rate > 125f ? UiTheme.Red : rate > 100f ? UiTheme.Amber : Ecg;
            _trace.Ink = pulse;
            _trace.MarkDirtyRepaint();
            _bpm.text = Mathf.RoundToInt(rate).ToString();
            _bpm.style.color = rate > 125f ? UiTheme.Red : rate > 100f ? UiTheme.Amber : UiTheme.Paper;

            _temp.text = $"{celsius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} °C";
            _temp.style.color = celsius < 35.3f ? UiTheme.Red : celsius < 36f ? UiTheme.Amber : UiTheme.Paper;
            _trend.text = _trendDir > 0 ? "↑" : _trendDir < 0 ? "↓" : "→";
            _trend.style.color = _trendDir < 0 && celsius < 36.2f ? UiTheme.Amber : UiTheme.Muted;

            _food.text = $"{Mathf.RoundToInt(Mathf.Clamp01(food) * 100f)}%";
            _water.text = $"{Mathf.RoundToInt(Mathf.Clamp01(water) * 100f)}%";
            _food.style.color = NeedInk(food); _water.style.color = NeedInk(water);
            _foodFill.style.width = Length.Percent(Mathf.Clamp01(food) * 100f);
            _waterFill.style.width = Length.Percent(Mathf.Clamp01(water) * 100f);
            _foodFill.style.backgroundColor = NeedInk(food);
            _waterFill.style.backgroundColor = NeedInk(water);

            // Critical: a red edge, pulsing once a second (held steady with reduced motion).
            float a = !critical ? 0f : UiTheme.ReducedMotion ? 1f : 0.55f + 0.45f * Mathf.Cos(now * Mathf.PI * 2f);
            UiKit.Border(_panel, 2f, new Color(UiTheme.Red.r, UiTheme.Red.g, UiTheme.Red.b, a));
        }
    }
}
