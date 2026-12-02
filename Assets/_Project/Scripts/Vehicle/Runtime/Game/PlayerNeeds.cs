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
        private VisualElement _panel, _food, _water;
        private Label _heart, _temp, _state, _carry;
        private float _saidThirst = -999f, _saidHunger = -999f, _saidCold = -999f, _saveIn = 20f, _beat;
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
        public void DrinkTea() { Body.Drink(0.35f, 0.3f); Subtitle.Say("That's better.", 2f); }
        public void EatStew() { Body.Eat(0.65f, 0.25f); Subtitle.Say("Hot stew. Good.", 2f); }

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
                if (Cups > 0) { Cups--; Body.Drink(0.3f, 0.22f); Subtitle.Say(Cups > 0 ? $"Tea. {Cups} left in the flask." : "That's the last of the tea.", 2.5f); }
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

        private static VisualElement Meter(string name, out VisualElement fill)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 5f;
            Label l = MenuUi.Text(name, 10f, UiTheme.Dim, true);
            l.style.letterSpacing = 1.5f;
            l.style.width = 54f;
            row.Add(l);
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.width = 96f; track.style.height = 5f;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.18f);
            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.height = 5f;
            fill.style.backgroundColor = UiTheme.Ink;
            track.Add(fill);
            row.Add(track);
            return row;
        }

        /// <summary>The vitals panel: there when something is low or the pointer key is held, otherwise out of the way.</summary>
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
                _panel.style.backgroundColor = UiTheme.Panel;
                _panel.style.borderRightWidth = 5f;
                _panel.style.borderRightColor = UiTheme.Accent;
                _panel.style.paddingLeft = 14f; _panel.style.paddingRight = 14f; _panel.style.paddingTop = 10f; _panel.style.paddingBottom = 11f;
                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.style.flexDirection = FlexDirection.Row;
                top.style.justifyContent = Justify.SpaceBetween;
                _heart = MenuUi.Text("", 15f, UiTheme.Ink, true);
                _heart.style.letterSpacing = 1.5f;
                top.Add(_heart);
                _temp = MenuUi.Text("", 15f, UiTheme.Ink, true);
                _temp.style.letterSpacing = 1.5f;
                _temp.style.marginLeft = 18f;
                top.Add(_temp);
                _panel.Add(top);
                _panel.Add(Meter("FOOD", out _food));
                _panel.Add(Meter("WATER", out _water));
                _state = MenuUi.Text("", 10f, UiTheme.Warn, true);
                _state.style.letterSpacing = 1.5f;
                _state.style.marginTop = 6f;
                _panel.Add(_state);
                _carry = MenuUi.Text("", 10f, UiTheme.Dim, true);
                _carry.style.letterSpacing = 1.5f;
                _carry.style.marginTop = 4f;
                _panel.Add(_carry);
            }
            if (_panel.parent != root) root.Add(_panel);

            NetSession net = NetSession.Instance;
            string status = Body.Status();
            bool show = Body.Difficulty != BodyNeeds.Level.Off && _hud.enabled && !(net != null && net.MenuOpen) && (status.Length > 0 || Controls.Point.Down);
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            float rate = Body.HeartRate(effort);
            _beat += dt * rate / 60f;
            // The heart mark swells on each beat.
            _heart.text = $"{(_beat % 1f < 0.18f ? "♥" : "♡")} {Mathf.RoundToInt(rate)}";
            _heart.style.color = rate > 120f ? UiTheme.Alert : UiTheme.Ink;
            float celsius = Body.BodyCelsius;
            _temp.text = $"{celsius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}°";
            _temp.style.color = celsius < 35.3f ? UiTheme.Alert : celsius < 36f ? UiTheme.Warn : UiTheme.Ink;
            _food.style.width = Length.Percent(Body.Hunger * 100f);
            _food.style.backgroundColor = Body.Hunger < 0.15f ? UiTheme.Alert : Body.Hunger < 0.3f ? UiTheme.Warn : UiTheme.Ink;
            _water.style.width = Length.Percent(Body.Thirst * 100f);
            _water.style.backgroundColor = Body.Thirst < 0.15f ? UiTheme.Alert : Body.Thirst < 0.3f ? UiTheme.Warn : UiTheme.Ink;
            _state.text = status;
            _state.style.display = status.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _carry.text = (Cups >= 0 ? $"{Controls.Drink.Key}  TEA {Cups}" : "") + (Sandwiches > 0 ? $"      {Controls.Eat.Key}  SANDWICH {Sandwiches}" : "");
            _carry.style.display = _carry.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    /// <summary>
    /// What the hut has for the crew: tea at the table, stew on the stove, a flask and sandwiches to take along.
    /// The builder leaves a marker for each (children named Tea, Stew, Flask, Sandwiches, Stove); this makes them
    /// things that can be used.
    /// </summary>
    public sealed class HutComforts : MonoBehaviour
    {
        private void Start()
        {
            Make("Tea", "DRINK TEA", () => PlayerNeeds.Instance?.DrinkTea());
            Make("Stew", "EAT SOME STEW", () => PlayerNeeds.Instance?.EatStew());
            Make("Flask", "TAKE A FLASK OF TEA", () => PlayerNeeds.Instance?.TakeFlask());
            Make("Sandwiches", "TAKE SANDWICHES", () => PlayerNeeds.Instance?.TakeSandwiches());
            Transform stove = transform.Find("Stove");
            if (stove != null && PlayerNeeds.Instance != null) PlayerNeeds.Instance.Stove(stove);
        }

        private void Make(string child, string label, System.Action use)
        {
            Transform t = transform.Find(child);
            if (t == null) return;
            WorldUse u = t.gameObject.AddComponent<WorldUse>();
            u.Range = 2.4f;
            u.Label = () => label;
            u.Use = use;
            u.Available = () => PlayerNeeds.Instance != null;
        }
    }
}
