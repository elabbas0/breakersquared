using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A stake the scout has driven in beside a track: "this way holds a truck". It is the scout's word, left in
    /// the ground for whoever comes after with the load. Placed from the scout car with the stake key; twelve to a car.
    /// </summary>
    public sealed class RouteStake : MonoBehaviour
    {
        public static readonly List<RouteStake> All = new List<RouteStake>();
        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public static RouteStake Plant(Vector3 at)
        {
            var root = new GameObject("RouteStake");
            root.transform.position = at;
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(post.GetComponent<Collider>());
            post.transform.SetParent(root.transform, false);
            post.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            post.transform.localScale = new Vector3(0.05f, 0.75f, 0.05f);
            GameObject flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(flag.GetComponent<Collider>());
            flag.transform.SetParent(root.transform, false);
            flag.transform.localPosition = new Vector3(0.11f, 1.36f, 0f);
            flag.transform.localScale = new Vector3(0.22f, 0.15f, 0.012f);
            Renderer cloth = flag.GetComponent<Renderer>();
            cloth.material.color = new Color(0.95f, 0.38f, 0.05f);
            if (cloth.material.HasProperty("_BaseColor")) cloth.material.SetColor("_BaseColor", new Color(0.95f, 0.38f, 0.05f));
            Renderer wood = post.GetComponent<Renderer>();
            if (wood.material.HasProperty("_BaseColor")) wood.material.SetColor("_BaseColor", new Color(0.55f, 0.45f, 0.30f));
            return root.AddComponent<RouteStake>();
        }
    }

    /// <summary>
    /// The story of the demo, day by day. It owns what the crew is asked to do next, rings the phone to say so,
    /// writes the list into the phone's notes, puts the loads the story needs on offer in the right yards, and
    /// notices when each stage is done. Progress is kept per map and resumed.
    /// <para><b>Day 1, "The village is cut off":</b> (1) get up to the radio mast, from where the washout and every
    /// yard can be seen; (2) bring the bridge section from the sawmill to the washout, which puts the span back;
    /// (3) fuel drums and the clinic box from the depot to the village. Days 2 and 3 are not written yet.</para>
    /// In a session of two the host's game runs the story; the guest's follows its stage.
    /// </summary>
    public sealed class StoryDirector : MonoBehaviour
    {
        public enum Stage { Hut, Mast, Section, Supply, DayDone }

        public static StoryDirector Instance { get; private set; }
        public Stage Now { get; private set; } = Stage.Hut;
        /// <summary>What there is to do now, in a line, for under the compass.</summary>
        public string Objective { get; private set; } = "";
        public float ObjectiveUntil { get; private set; }

        [Tooltip("Real minutes for one in-game hour while there is work to do. The clock stops in the hut and once the day is done: nobody fails for being slow.")]
        public float MinutesPerGameHour = 4f;
        private TimeOfDay _clock;
        private Stage _clockSetFor = (Stage)(-1);

        private DeliveryGame _game;
        private Phone _phone;
        private StoryBridge _bridge;
        private int _mast = -1, _sawmill = -1, _washout = -1, _village = -1;
        private float _started;
        private bool _called, _drums, _box;
        private int _stakes = 12;
        private static readonly CargoType Section = new CargoType("BRIDGE SECTION", 6200f, 2.2f, CargoShape.Beams, new Color(0.45f, 0.17f, 0.10f));
        private static readonly CargoType Drums = new CargoType("FUEL DRUMS", 3800f, 1.6f, CargoShape.Drums, new Color(0.10f, 0.22f, 0.36f));
        private static readonly CargoType Box = new CargoType("CLINIC BOX", 340f, 1.4f, CargoShape.SmallCrates, new Color(0.86f, 0.86f, 0.82f));

        private string Key => $"breaker.{_game.MapName}.story";

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            _game = GetComponent<DeliveryGame>();
            _phone = GetComponent<Phone>();
            _bridge = FindFirstObjectByType<StoryBridge>();
            _mast = _game.SiteIndex("RADIO MAST");
            _sawmill = _game.SiteIndex("SAWMILL");
            _washout = _game.SiteIndex("WASHOUT");
            _village = _game.SiteIndex("VILLAGE");
            if (_mast < 0 || _sawmill < 0 || _washout < 0 || _village < 0 || _phone == null) { enabled = false; return; }

            Coverage.Mast = _game.SiteAt(_mast);
            Coverage.HasMast = true;
            Coverage.FullPower = false;
            _game.StoryOffer = Offer;
            _game.Delivered += Delivered;
            _started = Time.time;
            TimeOfDay clockAtStart = FindFirstObjectByType<TimeOfDay>();
            _dayStartHours = clockAtStart != null ? clockAtStart.Hours : 0f;
            _dayStartRecoveries = VehicleRecovery.Count;
            _dayStartMoney = _game.Money;

            int saved = Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, (int)Stage.DayDone);
            Now = (Stage)saved;
            _drums = PlayerPrefs.GetInt(Key + ".drums", 0) == 1;
            _box = PlayerPrefs.GetInt(Key + ".box", 0) == 1;
            if (_bridge != null) { if (Now > Stage.Section) _bridge.Repair(); else _bridge.Break(); }
            if (Now > Stage.Hut) { Notes(); Tell(); }
        }

        /// <summary>The card at the end of a day: how long it took, what it cost, what it paid, and one to three stars.</summary>
        private void Results()
        {
            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            float hours = clock != null ? Mathf.Repeat(clock.Hours - _dayStartHours, 24f) : 0f;
            int recoveries = VehicleRecovery.Count - _dayStartRecoveries, earned = _game.Money - _dayStartMoney;
            // Three stars, each for a goal: the day done; no more than one recovery; none at all, inside eleven hours.
            int lost = PlayerCondition.Instance != null ? PlayerCondition.Instance.Deaths : 0;
            DayResults.Show("DAY ONE  ·  THE VILLAGE IS CUT OFF", new[]
            {
                ("THE VILLAGE HAS ITS BRIDGE", true),
                ("NO MORE THAN ONE RECOVERY", recoveries <= 1),
                ("NO RECOVERY, INSIDE 11 HOURS", recoveries == 0 && hours < 11f),
            }, new[]
            {
                ("TIME ON THE JOB", $"{Mathf.FloorToInt(hours)} H {Mathf.FloorToInt((hours % 1f) * 60f):00} M"),
                ("RECOVERIES PAID FOR", recoveries.ToString()),
                ("DRIVERS LOST", lost.ToString()),
            }, ("EARNED", $"{earned:N0}"), DemoEnding.Play);   // day one is the whole demo: its card leads into the credits
        }

        private float _dayStartHours;
        private int _dayStartRecoveries, _dayStartMoney;

        private float _stuckFor;
        private bool _toldStuck, _toldDusk;

        /// <summary>Marta's texts for the moments a new driver gets wrong: sunk in mud with the wheels turning, and dusk without lamps.</summary>
        private void Help()
        {
            VehicleController truck = _game.Truck;
            if (!_toldStuck && truck != null && truck.Sim != null)
            {
                bool inMud = false;
                foreach (WheelRuntime w in truck.Wheels) if (w.Surface != null && w.Surface.Mud > 0.5f) inMud = true;
                bool trying = truck.LastControls.Throttle > 0.4f && Mathf.Abs(truck.ForwardSpeed) < 0.4f;
                _stuckFor = inMud && trying ? _stuckFor + Time.deltaTime : 0f;
                if (_stuckFor > 20f) { _toldStuck = true; _phone.Text(DialogueLines.Text("help.stuck")); }
            }
            if (!_toldDusk)
            {
                TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
                if (clock != null && clock.Hours > 17.5f && clock.Hours < 20f) { _toldDusk = true; _phone.Text(DialogueLines.Text("help.dusk")); }
            }
        }

        /// <summary>The day's clock runs only while the story has work out on the tracks (host and guest alike, from the stage).</summary>
        private void RunClock()
        {
            if (_clock == null) _clock = FindFirstObjectByType<TimeOfDay>();
            if (_clock == null) return;
            if (_clockSetFor == Now) return;                               // set on each new stage, so the dev key that holds the clock still works
            _clockSetFor = Now;
            _clock.DayLengthMinutes = Mathf.Max(0.1f, MinutesPerGameHour) * 24f;
            _clock.Running = Now > Stage.Hut && Now < Stage.DayDone;
        }

        private void Save()
        {
            PlayerPrefs.SetInt(Key, (int)Now);
            PlayerPrefs.SetInt(Key + ".drums", _drums ? 1 : 0);
            PlayerPrefs.SetInt(Key + ".box", _box ? 1 : 0);
            GameSave.Flush();
        }

        /// <summary>The list as it stands in the phone's notes.</summary>
        private void Notes()
        {
            _phone.SetNotes("MAST: SEE THE WAY", "SECTION TO WASHOUT", "DRUMS+BOX TO VILLAGE");
            if (Now > Stage.Mast) _phone.Tick(0);
            if (Now > Stage.Section) _phone.Tick(1);
            if (Now > Stage.Supply) _phone.Tick(2);
        }

        /// <summary>The yard the story points at now (−1 when none): it is marked on the compass and named under it until the player gets there.</summary>
        public int Goal { get; private set; } = -1;

        [Tooltip("Seconds a new line under the compass stands out before it settles (it stays while the step lasts).")]
        public float ObjectiveBright = 9f;
        [Tooltip("Seconds without getting closer to the story's place before Marta texts the way again (once per step).")]
        public float NudgeAfter = 240f;
        [Tooltip("Metres closer to the story's place that count as progress.")]
        public float NudgeProgress = 150f;
        private float _since, _closest;
        private float _aimIn;
        private bool _nudged;

        /// <summary>A new line stands out for a moment; the same line again does not.</summary>
        private void Tell()
        {
            Aim();
            ObjectiveUntil = Time.time + ObjectiveBright;
        }

        /// <summary>Work out the place the story points at and the line for it, from the stage and what is on the truck.</summary>
        private void Aim()
        {
            string carrying = _game.Cargo != null && _game.Cargo.Type != null ? _game.Cargo.Type.Name : "";
            bool scout = _game.TruckName.ToUpperInvariant().Contains("BANZ");
            int goal = -1;
            string line = "";
            switch (Now)
            {
                case Stage.Mast:
                    goal = _mast; line = "DRIVE UP TO THE RADIO MAST";
                    break;
                case Stage.Section:
                    if (carrying == Section.Name) { goal = _washout; line = "BRIDGE SECTION TO THE WASHOUT"; }
                    else if (scout) { goal = 0; line = "THE SECTION NEEDS A TRUCK: FORILLA OR GROG AT THE DEPOT"; }
                    else { goal = _sawmill; line = "LOAD THE BRIDGE SECTION AT THE SAWMILL"; }
                    break;
                case Stage.Supply:
                    if (carrying == Drums.Name) { goal = _village; line = "DRUMS TO THE VILLAGE"; }
                    else if (carrying == Box.Name) { goal = _village; line = "CLINIC BOX TO THE VILLAGE"; }
                    else
                    {
                        goal = 0;
                        line = !_drums && !_box ? "LOAD THE DRUMS (TRUCK) AND THE CLINIC BOX (BANZ) AT THE DEPOT"
                             : !_drums ? "LOAD THE DRUMS AT THE DEPOT, IN A TRUCK" : "LOAD THE CLINIC BOX AT THE DEPOT, IN THE BANZ";
                    }
                    break;
                case Stage.DayDone:
                    line = "DAY ONE DONE";
                    break;
            }
            // There: the line says what to do here, not where to go.
            if (goal >= 0 && Now != Stage.Mast && _game.Truck != null && Within(goal, _game.SiteRadius))
            {
                bool loaded = carrying.Length > 0;
                if (Now == Stage.Section && loaded) line = "HERE: STOP BY THE BROKEN BRIDGE AND HOLD STILL. THE SECTION GOES IN";
                else if (Now == Stage.Supply && loaded) line = "HERE: STOP IN THE VILLAGE AND HOLD STILL TO UNLOAD";
                else if (!loaded && !(Now == Stage.Section && scout)) line = $"HERE: STOP IN THE YARD, THEN PRESS {Controls.Load1.Key} TO TAKE THE LOAD";
            }
            // Marta has said where it is, so it is on the compass whether or not anyone has been there.
            if (goal >= 0 && !_game.Known(goal)) _game.Reveal(goal, true);
            if (line != Objective || goal != Goal)
            {
                if (line != Objective) ObjectiveUntil = Time.time + ObjectiveBright;
                Objective = line;
                Goal = goal;
                _since = Time.time;
                _closest = float.MaxValue;
                _nudged = false;
            }
        }

        /// <summary>The player is within <paramref name="reach"/> metres of a site (on the ground plan).</summary>
        private bool Within(int site, float reach)
        {
            Vector3 here = _game.Here(), there = _game.SiteAt(site);
            return (here.x - there.x) * (here.x - there.x) + (here.z - there.z) * (here.z - there.z) < reach * reach;
        }

        /// <summary>No closer for a long while: Marta texts the way again, from where the player is now.</summary>
        private void Nudge()
        {
            if (Goal < 0 || _nudged || _phone.Ringing || _phone.InCall) return;
            Vector3 here = _game.Here(), there = _game.SiteAt(Goal);
            float d = Vector2.Distance(new Vector2(here.x, here.z), new Vector2(there.x, there.z));
            if (_closest == float.MaxValue || d < _closest - NudgeProgress) { _closest = d; _since = Time.time; }
            if (d < 60f || Time.time < _since + NudgeAfter) return;
            _nudged = true;
            _phone.Text($"{Objective}. {_game.SiteName(Goal)} IS {DeliveryGame.Way(here, there)} OF YOU. SEE THE MAP ON YOUR PHONE. M");
        }

        /// <summary>Developer builds: jump the day to a stage (editor remote), with the bridge and notes to match.</summary>
        public void DevSet(Stage s)
        {
            if (!BreakerBuild.Dev) return;
            _called = s > Stage.Hut;
            if (s <= Stage.Supply) { _drums = false; _box = false; }
            if (_bridge != null) { if (s > Stage.Section) _bridge.Repair(); else _bridge.Break(); }
            Go(s);
        }

        private void Go(Stage next)
        {
            Now = next;
            Notes();
            Tell();
            Save();
        }

        /// <summary>The loads the story needs, offered first in the yard they start from.</summary>
        private DeliveryGame.Offer Offer(int site, string truck)
        {
            bool scout = truck.ToUpperInvariant().Contains("BANZ");
            if (Now == Stage.Section && site == _sawmill && !scout) return new DeliveryGame.Offer { Cargo = Section, To = _washout, Pay = 2400, Story = true };
            if (Now == Stage.Supply && site == 0)
            {
                if (!scout && !_drums) return new DeliveryGame.Offer { Cargo = Drums, To = _village, Pay = 1900, Story = true };
                if (scout && !_box) return new DeliveryGame.Offer { Cargo = Box, To = _village, Pay = 900, Story = true };
            }
            return null;
        }

        private void Delivered(string what, int site)
        {
            if (Now == Stage.Section && what == Section.Name && site == _washout)
            {
                if (_bridge != null) _bridge.Repair();
                Go(Stage.Supply);
                _phone.Call("day1.bridge", "MARTA", () => _phone.Text(DialogueLines.Text("day1.supply")));
            }
            else if (Now == Stage.Supply && site == _village)
            {
                if (what == Drums.Name) _drums = true;
                if (what == Box.Name) _box = true;
                Save();
                if (_drums && _box)
                {
                    Go(Stage.DayDone);
                    _phone.Call("day1.end", "MARTA", () => { _phone.Text(DialogueLines.Text("day1.done")); Results(); });
                }
            }
        }

        private void Update()
        {
            NetSession net = NetSession.Instance;
            RunClock();
            _aimIn -= Time.deltaTime;
            if (_aimIn <= 0f) { _aimIn = 0.25f; Aim(); }
            if (net != null && net.Online && !net.IsHost) return;          // the host's game tells the story

            switch (Now)
            {
                case Stage.Hut:
                    // The phone rings on its own clock: once the crew is in and has had a moment with its tea.
                    if (_called || (net != null && net.CrewHold) || Time.time < _started + (net != null && net.Online ? 20f : 28f)) break;
                    _called = true;
                    _phone.Call("day1.brief", "MARTA", () =>
                    {
                        _phone.Text(DialogueLines.Text("day1.list")); _phone.Text(DialogueLines.Text("help.map"));
                        _game.Reveal(_mast, true);
                        Go(Stage.Mast);
                    });
                    break;
                case Stage.Mast:
                    Vector3 here = _game.Here(), mast = _game.SiteAt(_mast);
                    if ((here.x - mast.x) * (here.x - mast.x) + (here.z - mast.z) * (here.z - mast.z) < 32f * 32f)
                    {
                        Go(Stage.Section);
                        _phone.Call("day1.mast", "MARTA", () => _phone.Text(DialogueLines.Text("day1.section")));
                    }
                    break;
            }

            Help();
            Nudge();

            // The scout's stakes: from the scout car, beside the track, while there are any left.
            if (Controls.Stake.Pressed && _game.Truck != null && _game.TruckName.ToUpperInvariant().Contains("BANZ"))
            {
                if (_stakes <= 0) DriverVoice.Say("driver.stake.out", "Out of stakes.", 2.5f);
                else
                {
                    Transform car = _game.Truck.transform;
                    Vector3 at = car.position + car.right * 2.4f;
                    if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, _game.Truck.GroundMask, QueryTriggerInteraction.Ignore)) at = hit.point;
                    RouteStake.Plant(at);
                    _stakes--;
                    DriverVoice.Say($"driver.stake.left.{_stakes}", _stakes > 0 ? $"Stake in. {_stakes} left." : "Stake in. That was the last one.", 2f);
                }
            }
        }
    }
}
