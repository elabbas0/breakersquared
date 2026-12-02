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
    /// their keys. The <b>vitals monitor</b>, top right, shows the heart, body temperature, food, water and warmth; it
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
        // A bedside monitor for the body (design/quick-specs/vitals-trace-monitor-2026-12-03.md): three rows of glowing
        // traces running into a bright scan bar, dim and thin where they are old, hot and blooming where they are written.
        // Every trace is a chart of a real value, nothing made up: HEART is the beat at the body's heart rate, TEMP the
        // body's temperature over the last minutes, and the bottom row food and water over the same minutes.

        private const int Samples = 150;
        private const float MonW = 270f, MonH = 156f, HeadX = 196f, ReadX = 208f, RowH = 50f, RowTop = 4f;
        /// <summary>The slow rows take a sample every this many seconds: 150 of them show the last two and a half minutes.</summary>
        private const float SlowEvery = 1f;
        /// <summary>The temperature row spans these degrees, bottom to top (the body runs 34 to 36.8 °C).</summary>
        private const float TempLow = 33.8f, TempHigh = 37.2f, TempMark = 36f;
        private static readonly Color Ecg = new Color(0.3f, 1f, 0.55f), EmberCold = new Color(0.62f, 0.1f, 0.07f), EmberHot = new Color(1f, 0.6f, 0.15f),
            Food = new Color(0.98f, 0.78f, 0.42f), Water = new Color(0.4f, 0.85f, 1f), Scan = new Color(1f, 0.93f, 0.76f),
            Face = new Color(0.008f, 0.012f, 0.016f, 0.94f);

        /// <summary>Everything the monitor draws, worked out in <see cref="Panel"/> and painted here.</summary>
        private sealed class Monitor : VisualElement
        {
            /// <summary>The channels: 0 the beat, 1 body temperature, 2 food, 3 water. Each value is −1 (row bottom) .. 1 (row top).</summary>
            public readonly float[][] Line = { new float[Samples], new float[Samples], new float[Samples], new float[Samples] };
            /// <summary>Where each channel's next sample goes; the newest is the one before it.</summary>
            public readonly int[] Head = new int[4];
            public readonly Color[] New = new Color[4];
            public readonly float[] Glow = { 1f, 1f, 1f, 1f };
            public Color HeartInk = Ecg;
            public float HeartPump, Frost;
            private static readonly int[] RowOf = { 0, 1, 2, 2 };

            public Monitor()
            {
                pickingMode = PickingMode.Ignore;
                style.width = MonW; style.height = MonH;
                generateVisualContent += Draw;
            }

            private static Color A(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);
            private static float Mid(int row) => RowTop + RowH * (row + 0.5f);
            private const float Amp = RowH * 0.42f;

            private void Draw(MeshGenerationContext ctx)
            {
                Painter2D p = ctx.painter2D;
                p.lineJoin = LineJoin.Round;
                p.lineCap = LineCap.Round;

                // ---- the face: a faint grid and the row edges
                p.lineWidth = 1f;
                p.strokeColor = new Color(0.5f, 1f, 0.8f, 0.03f);
                for (float x = 0f; x <= HeadX; x += 14f) { p.BeginPath(); p.MoveTo(new Vector2(x, RowTop)); p.LineTo(new Vector2(x, RowTop + 3f * RowH)); p.Stroke(); }
                for (int r = 0; r <= 3; r++) { float y = RowTop + RowH * r; p.BeginPath(); p.MoveTo(new Vector2(0f, y)); p.LineTo(new Vector2(HeadX, y)); p.Stroke(); }
                // the temperature row's mark at 36 °C (below it the body is getting cold), dashed
                float markY = Mid(1) - Amp * Mathf.Lerp(-1f, 1f, Mathf.InverseLerp(TempLow, TempHigh, TempMark));
                p.strokeColor = new Color(1f, 1f, 1f, 0.16f);
                for (float x = 0f; x < HeadX; x += 8f) { p.BeginPath(); p.MoveTo(new Vector2(x, markY)); p.LineTo(new Vector2(x + 4f, markY)); p.Stroke(); }

                for (int c = 0; c < 4; c++) Trace(p, c);

                // ---- the scan bar, writing them all
                float bx = HeadX + 3f;
                float[] wide = { 11f, 5f, 1.5f }, alpha = { 0.05f, 0.14f, 0.95f };
                for (int k = 0; k < 3; k++)
                {
                    p.lineWidth = wide[k];
                    p.strokeColor = A(Scan, alpha[k]);
                    p.BeginPath(); p.MoveTo(new Vector2(bx, 0f)); p.LineTo(new Vector2(bx, MonH)); p.Stroke();
                }

                // ---- the heart, pumping itself on the real beat: a lub and a smaller dub
                Vector2 hc = new Vector2(ReadX + 8f, RowTop + 15f);
                float pump = HeartPump;
                float sx = 1.05f * (1f + 0.30f * pump), sy = 1.05f * (1f + 0.16f * pump - 0.07f * pump * pump);
                Vector2 H(float x, float y) => hc + new Vector2((x - 6f) * sx, (y - 7.5f) * sy);
                for (int g = 2; g >= 0; g--)
                {
                    float grow = 1f + g * 0.35f * (0.4f + pump);
                    Vector2 G(float x, float y) => hc + (H(x, y) - hc) * grow;
                    p.fillColor = g == 0 ? HeartInk : A(HeartInk, 0.1f + 0.1f * pump);
                    p.BeginPath();
                    p.MoveTo(G(6f, 13f));
                    p.BezierCurveTo(G(-2f, 7f), G(1.5f, -0.5f), G(6f, 4f));
                    p.BezierCurveTo(G(10.5f, -0.5f), G(14f, 7f), G(6f, 13f));
                    p.ClosePath(); p.Fill();
                }
                p.fillColor = new Color(1f, 1f, 1f, 0.4f);
                p.BeginPath(); p.Arc(H(3.4f, 4.6f), 1.2f * sx, 0f, 360f); p.Fill();

                // ---- frost growing in from the top-left corner when the body is cold (the right one would cover the readouts)
                if (Frost > 0.01f)
                {
                    p.strokeColor = new Color(0.85f, 0.95f, 1f, 0.5f * Mathf.Clamp01(Frost * 2f));
                    p.lineWidth = 1f;
                    for (int b = 0; b < 4; b++)
                    {
                        float ang = (12f + b * 22f) * Mathf.Deg2Rad, len = (8f + 6f * ((b * 7) % 4)) * (0.5f + 2f * Frost);
                        Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        p.BeginPath(); p.MoveTo(Vector2.zero); p.LineTo(dir * len); p.Stroke();
                        Vector2 side = new Vector2(-dir.y, dir.x) * (len * 0.22f);
                        for (int s = 1; s <= 2; s++)
                        {
                            Vector2 at = dir * (len * s / 3f);
                            p.BeginPath(); p.MoveTo(at); p.LineTo(at + side + dir * len * 0.12f); p.Stroke();
                            p.BeginPath(); p.MoveTo(at); p.LineTo(at - side + dir * len * 0.12f); p.Stroke();
                        }
                    }
                }
            }

            /// <summary>One channel: the line old-to-new (thin and dim to thick and bright), a glow on the fresh part, the bloom at the head.</summary>
            private void Trace(Painter2D p, int ch)
            {
                float mid = Mid(RowOf[ch]);
                float[] line = Line[ch];
                int head = Head[ch];
                Color fresh = New[ch], old = new Color(fresh.r * 0.5f, fresh.g * 0.5f, fresh.b * 0.5f, fresh.a);
                float glow = Glow[ch];
                Vector2 Pt(int i) => new Vector2(HeadX * i / (Samples - 1f), mid - Amp * line[(head + i) % Samples]);

                int from = Mathf.FloorToInt(Samples * 0.55f);
                for (int i = from; i < Samples; i++)
                {
                    float k = Mathf.InverseLerp(0.55f, 1f, (float)i / (Samples - 1));
                    p.lineWidth = 2f + 5f * k;
                    p.strokeColor = A(fresh, 0.13f * k * k * glow);
                    p.BeginPath(); p.MoveTo(Pt(i - 1)); p.LineTo(Pt(i)); p.Stroke();
                }
                for (int i = 1; i < Samples; i++)
                {
                    float age = (float)i / (Samples - 1);
                    p.lineWidth = 0.8f + 1.8f * age * age * age;
                    p.strokeColor = A(Color.Lerp(old, fresh, Mathf.Pow(age, 1.5f)), 0.12f + 0.88f * age * age);
                    p.BeginPath(); p.MoveTo(Pt(i - 1)); p.LineTo(Pt(i)); p.Stroke();
                }
                Vector2 tip = Pt(Samples - 1);
                for (int b = 0; b < 5; b++)
                {
                    p.fillColor = A(fresh, 0.06f * glow);
                    p.BeginPath(); p.Arc(tip, 4f + b * 4.5f * (0.6f + 0.4f * glow), 0f, 360f); p.Fill();
                }
                p.fillColor = fresh; p.BeginPath(); p.Arc(tip, 3f, 0f, 360f); p.Fill();
                p.fillColor = Color.white; p.BeginPath(); p.Arc(tip, 1.6f, 0f, 360f); p.Fill();
            }

            /// <summary>Writes one sample to a channel.</summary>
            public void Write(int ch, float v)
            {
                Line[ch][Head[ch]] = v;
                Head[ch] = (Head[ch] + 1) % Samples;
            }

            /// <summary>Fills a channel's whole history with one value (what is known when the monitor starts).</summary>
            public void Fill(int ch, float v)
            {
                for (int i = 0; i < Samples; i++) Line[ch][i] = v;
            }
        }

        private VisualElement _panel;
        private Monitor _mon;
        private Label _bpm, _temp, _food, _water, _carry;
        private float _beat, _sample, _slow, _beatAmp = 1f, _beatRate = 1f;
        private int _beatCount = -1;
        private bool _filled;

        /// <summary>One heartbeat as a doctor's paper shows it: a small rise, the spike, the dip after, the slow hump.</summary>
        private static float Beat(float t)
        {
            float G(float at, float wide, float tall) { float d = (t - at) / wide; return tall * Mathf.Exp(-d * d); }
            return G(0.12f, 0.035f, 0.14f) - G(0.215f, 0.012f, 0.16f) + G(0.245f, 0.014f, 1f) - G(0.28f, 0.014f, 0.26f) + G(0.47f, 0.06f, 0.26f);
        }

        private static Label Put(VisualElement into, string text, float size, Color colour, float left, float top, float spacing = 1.2f)
        {
            Label l = MenuUi.Text(text, size, colour, true);
            l.style.position = Position.Absolute;
            l.style.left = left; l.style.top = top;
            l.style.letterSpacing = spacing;
            into.Add(l);
            return l;
        }

        private static float TempRow(float celsius) => Mathf.Lerp(-1f, 1f, Mathf.InverseLerp(TempLow, TempHigh, celsius));
        private static float LevelRow(float level) => Mathf.Lerp(-0.9f, 0.9f, Mathf.Clamp01(level));
        private static Color NeedInk(float level, Color ok) => level < 0.15f ? UiTheme.Alert : level < 0.3f ? UiTheme.Warn : ok;

        /// <summary>The vitals monitor, top right while needs are on.</summary>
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
                _panel.style.width = MonW + 13f;
                _panel.style.backgroundColor = Face;
                _panel.style.paddingLeft = 8f; _panel.style.paddingRight = 5f; _panel.style.paddingTop = 6f; _panel.style.paddingBottom = 8f;
                _panel.style.transformOrigin = new TransformOrigin(Length.Percent(100f), Length.Percent(0f));
                _mon = new Monitor();
                _panel.Add(_mon);
                Put(_mon, "HEART", 8f, UiTheme.Dim, 2f, RowTop + 2f, 1.6f);
                Put(_mon, "TEMP  2 MIN", 8f, UiTheme.Dim, 2f, RowTop + RowH + 2f, 1.6f);
                Put(_mon, "FOOD", 8f, Food, 2f, RowTop + 2f * RowH + 2f, 1.6f);
                Put(_mon, "WATER", 8f, Water, 34f, RowTop + 2f * RowH + 2f, 1.6f);
                Put(_mon, "2 MIN", 8f, UiTheme.Dim, 74f, RowTop + 2f * RowH + 2f, 1.6f);
                Put(_mon, "36°", 7f, UiTheme.Dim, HeadX - 20f, RowTop + RowH + 3f, 0.5f).style.top =
                    TempMarkY() - 12f;
                _bpm = Put(_mon, "", 19f, UiTheme.Ink, ReadX + 22f, RowTop + 4f, 0f);
                Put(_mon, "BPM", 8f, UiTheme.Dim, ReadX + 23f, RowTop + 28f, 1.6f);
                _temp = Put(_mon, "", 17f, UiTheme.Ink, ReadX, RowTop + RowH + 6f, 0f);
                Put(_mon, "BODY °C", 8f, UiTheme.Dim, ReadX + 1f, RowTop + RowH + 28f, 1.6f);
                _food = Put(_mon, "", 10f, Food, ReadX, RowTop + 2f * RowH + 8f, 0.6f);
                _water = Put(_mon, "", 10f, Water, ReadX, RowTop + 2f * RowH + 24f, 0.6f);
                _carry = MenuUi.Text("", 10f, UiTheme.Dim, true);
                _carry.style.letterSpacing = 1.5f;
                _carry.style.marginTop = 6f;
                _panel.Add(_carry);
            }
            if (_panel.parent != root) root.Add(_panel);

            NetSession net = NetSession.Instance;
            bool show = Body.Difficulty != BodyNeeds.Level.Off && _hud.enabled && !(net != null && net.MenuOpen);
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            bool calm = UiTheme.ReducedMotion;
            float now = Time.time;
            float celsius = Body.BodyCelsius, food = Body.Hunger, water = Body.Thirst;

            // What is known when the monitor first shows: the slow rows start flat at today's values.
            if (!_filled)
            {
                _filled = true;
                _mon.Fill(0, -0.45f);
                _mon.Fill(1, TempRow(celsius));
                _mon.Fill(2, LevelRow(food));
                _mon.Fill(3, LevelRow(water));
            }

            // ---- HEART: the beat at the body's real rate. With a need run out (Spent) it misses beats and stumbles.
            float rate = Body.HeartRate(effort);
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
            Color pulse = rate > 125f ? UiTheme.Alert : rate > 100f ? UiTheme.Warn : Ecg;
            float weak = (1f - 0.45f * Body.Shiver) * _beatAmp;          // a cold heart beats small
            float lub = Mathf.Exp(-inBeat * 9f) * Mathf.Min(1f, inBeat * 30f);
            float dub = inBeat > 0.2f ? 0.55f * Mathf.Exp(-(inBeat - 0.2f) * 10f) * Mathf.Min(1f, (inBeat - 0.2f) * 30f) : 0f;
            _mon.HeartPump = _beatAmp * (lub + dub);
            _mon.HeartInk = pulse;
            _mon.New[0] = pulse;
            _mon.Glow[0] = calm ? 0.8f : 0.55f + 0.45f * lub;
            _bpm.text = Mathf.RoundToInt(rate).ToString();
            _bpm.style.color = rate > 125f ? UiTheme.Alert : UiTheme.Ink;
            _sample += dt * 60f;
            while (_sample >= 1f)
            {
                _sample -= 1f;
                _mon.Write(0, Beat(inBeat) * weak * (1.35f + 0.25f * Mathf.Min(2f, effort)) - 0.45f);
            }

            // ---- TEMP and FOOD / WATER: the real values, one sample a second, the last two and a half minutes
            _slow += dt;
            while (_slow >= SlowEvery)
            {
                _slow -= SlowEvery;
                _mon.Write(1, TempRow(celsius));
                _mon.Write(2, LevelRow(food));
                _mon.Write(3, LevelRow(water));
            }
            // The newest point follows the value between samples, so a drink shows at once.
            _mon.Line[1][(_mon.Head[1] + Samples - 1) % Samples] = TempRow(celsius);
            _mon.Line[2][(_mon.Head[2] + Samples - 1) % Samples] = LevelRow(food);
            _mon.Line[3][(_mon.Head[3] + Samples - 1) % Samples] = LevelRow(water);

            float warm = Body.Warmth;
            _mon.New[1] = celsius < 35.3f ? UiTheme.Alert : Color.Lerp(EmberCold, EmberHot, warm);
            _mon.Glow[1] = 0.35f + 0.6f * warm;
            _temp.text = $"{celsius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}°";
            _temp.style.color = celsius < 35.3f ? UiTheme.Alert : celsius < 36f ? UiTheme.Warn : UiTheme.Ink;
            _mon.Frost = Mathf.MoveTowards(_mon.Frost, Body.Shiver, dt * 0.3f);

            _mon.New[2] = NeedInk(food, Food); _mon.Glow[2] = 0.4f + 0.5f * food;
            _mon.New[3] = NeedInk(water, Water); _mon.Glow[3] = 0.4f + 0.5f * water;
            _food.text = $"FOOD {Mathf.RoundToInt(Mathf.Clamp01(food) * 100f)}";
            _water.text = $"WATER {Mathf.RoundToInt(Mathf.Clamp01(water) * 100f)}";
            _food.style.color = NeedInk(food, Food);
            _water.style.color = NeedInk(water, Water);
            _mon.MarkDirtyRepaint();

            // ---- the whole panel: trembles with the shiver, swells a touch on each beat of a racing heart
            float shake = calm ? 0f : Body.Shiver * 1.8f;
            _panel.style.translate = new Translate((Mathf.PerlinNoise(now * 23f, 0f) - 0.5f) * 2f * shake, (Mathf.PerlinNoise(0f, now * 27f) - 0.5f) * 2f * shake);
            float throb = !calm && rate > 120f ? 0.015f * lub : 0f;
            _panel.style.scale = new Scale(new Vector3(1f + throb, 1f + throb, 1f));

            _carry.text = (Cups >= 0 ? $"{Controls.Drink.Key}  TEA {Cups}" : "") + (Sandwiches > 0 ? $"      {Controls.Eat.Key}  SANDWICH {Sandwiches}" : "");
            _carry.style.display = _carry.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static float TempMarkY() => RowTop + RowH * 1.5f - RowH * 0.42f * TempRow(TempMark);
    }
}
