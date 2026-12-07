using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The job: haul loads between the sites of the map. Stop an empty truck in any yard and that yard offers it
    /// loads, each for a different site and each a load that truck is built to carry (<see cref="CargoCatalogue"/>);
    /// pick one and it is stacked on the bed. Stop in the yard it is for and it is taken off and paid for, by what it
    /// is and how far it came. Money and runs done are kept between sessions, per map.
    /// <para>A small map has two yards (<see cref="Depot"/> and <see cref="Yard"/>); a world has as many sites as its
    /// generator made (<see cref="SitePositions"/>).</para>
    /// <para>There is no map. A yard is known once it has been found: by coming near it (the scout car sees one
    /// from much further off), by reading a signpost that names it, or from the radio mast, which overlooks them
    /// all. The compass marks the known ones. A load can be taken for a yard nobody has found yet; it pays more,
    /// and the signposts at the junctions are the way there. What is known is kept between sessions.</para>
    /// This holds the job and reads its keys (4 5 6 choose a load; R U Y work the winch). It draws
    /// nothing: <see cref="JobHud"/> shows it, in the same interface as the rest. It also gives every truck in the
    /// scene a fuel tank, a load bed and a winch if it has none.
    /// </summary>
    public sealed class DeliveryGame : MonoBehaviour
    {
        public string MapName = "map";
        public PlayerRig Player;
        [Header("Two yards (small maps)")]
        [Tooltip("The depot: there is fuel here.")]
        public Vector3 Depot;
        public float DepotRadius = 14f;
        [Tooltip("The far yard.")]
        public Vector3 Yard;
        public float YardRadius = 13f;

        [Header("Many sites (worlds)")]
        public Vector3[] SitePositions = new Vector3[0];
        public string[] SiteNames = new string[0];
        [Tooltip("Sites with a fuel pump. Empty = only the first.")]
        public bool[] SiteFuel = new bool[0];
        public float SiteRadius = 30f;
        [Tooltip("Sites that belong to the story (a washout, not a yard): nothing is hauled to them by chance.")]
        public bool[] SiteStory = new bool[0];

        [Header("Scouting")]
        [Tooltip("How near a yard must be to be found, on foot or in a truck (m).")]
        public float ScoutRange = 120f;
        [Tooltip("The same for the scout car.")]
        public float ScoutCarRange = 380f;
        [Tooltip("Signposts: where each stands and the site it names. Passing one is reading it.")]
        public Vector3[] SignPositions = new Vector3[0];
        public int[] SignSites = new int[0];
        [Tooltip("More pay for a load to a yard nobody has found yet.")]
        public float BlindBonus = 0.25f;

        [Header("Pay")]
        public float BasePay = 900f;
        [Tooltip("Seconds standing still to load or unload.")]
        public float HandlingTime = 4f;
        [Tooltip("Fuel pump (L/s).")]
        public float PumpRate = 9f;
        [Tooltip("What a litre of diesel costs.")]
        public float FuelPrice = 1.4f;
        private float _fuelBill;

        /// <summary>A load on offer in a yard.</summary>
        public sealed class Offer
        {
            public CargoType Cargo;
            public int To;
            public int Pay;
            /// <summary>One of the story's own loads (Marta's), marked as such in the yard's list.</summary>
            public bool Story;
        }

        public int Money { get; private set; }
        public int Runs { get; private set; }
        public int SiteCount => _at.Length;
        /// <summary>The loads the yard you are standing in has for this truck (empty unless you are stopped in one with nothing on).</summary>
        public IReadOnlyList<Offer> Offers => _offers;
        /// <summary>The yard the truck is in, or −1.</summary>
        public int SiteHere { get; private set; } = -1;
        /// <summary>Where the load on the truck is going, or −1 with nothing on.</summary>
        public int To => Cargo != null && Cargo.Type != null ? Cargo.To : -1;
        public int Pay => Cargo != null && Cargo.Type != null ? Cargo.Worth : 0;
        /// <summary>The load going on (+) or coming off (−), 0..1; 0 when neither.</summary>
        public float Handling { get; private set; }
        public bool Unloading { get; private set; }
        public bool Refuelling { get; private set; }
        public string Note { get; private set; } = "";
        public float NoteUntil { get; private set; }
        public VehicleController Truck { get; private set; }
        public string TruckName { get; private set; } = "";
        public VehicleCargo Cargo { get; private set; }
        public VehicleFuel Fuel { get; private set; }
        public VehicleWinch Winch { get; private set; }

        private Vector3[] _at = new Vector3[0];
        private string[] _names = new string[0];
        private float[] _radius = new float[0];
        private bool[] _fuel = new bool[0];
        private bool[] _known = new bool[0];
        /// <summary>The story's own load for this yard and truck, if it has one now. It is offered first.</summary>
        public System.Func<int, string, Offer> StoryOffer;
        /// <summary>A load has come off at a site: what it was, and where.</summary>
        public event System.Action<string, int> Delivered;

        /// <summary>The site of that name, or −1.</summary>
        public int SiteIndex(string name)
        {
            for (int i = 0; i < _names.Length; i++) if (_names[i] == name) return i;
            return -1;
        }

        private bool StoryOnly(int i) => SiteStory != null && i >= 0 && i < SiteStory.Length && SiteStory[i];
        private float _scoutIn;
        private readonly List<Offer> _offers = new List<Offer>(4);
        private int _offersFor = -1;
        private VehicleController _offersTruck;
        private float _handling;
        private bool _loading;
        private static readonly string[] Winds = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        private string Key(string what) => $"breaker.{MapName}.{what}";

        /// <summary>
        /// Forgets everything saved for <paramref name="map"/>: money, runs, the sites known, the story, the body's needs.
        /// A new game starts from here.
        /// </summary>
        public static void ClearSave(string map)
        {
            foreach (string what in new[] { "money", "runs", "known", "story", "story.drums", "story.box", "needs" })
                PlayerPrefs.DeleteKey($"breaker.{map}.{what}");
            GameSave.Flush();
        }

        private void Awake()
        {
            if (SitePositions != null && SitePositions.Length >= 2)
            {
                int n = SitePositions.Length;
                _at = SitePositions;
                _names = new string[n];
                _radius = new float[n];
                _fuel = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    _names[i] = SiteNames != null && i < SiteNames.Length ? SiteNames[i] : "SITE " + (i + 1);
                    _radius[i] = SiteRadius;
                    _fuel[i] = SiteFuel != null && i < SiteFuel.Length ? SiteFuel[i] : i == 0;
                }
            }
            else
            {
                _at = new[] { Depot, Yard };
                _names = new[] { "DEPOT", "FAR YARD" };
                _radius = new[] { DepotRadius, YardRadius };
                _fuel = new[] { true, false };
            }
            _known = new bool[_at.Length];
        }

        private void Start()
        {
            Money = PlayerPrefs.GetInt(Key("money"), 0);
            Runs = PlayerPrefs.GetInt(Key("runs"), 0);
            int known = PlayerPrefs.GetInt(Key("known"), 0);
            for (int i = 0; i < _known.Length; i++) _known[i] = i == 0 || _known.Length <= 2 || (i < 31 && (known & (1 << i)) != 0);
            if (Player == null) Player = FindFirstObjectByType<PlayerRig>();
            foreach (VehicleController v in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
            {
                if (v.GetComponent<VehicleFuel>() == null) v.gameObject.AddComponent<VehicleFuel>();
                if (v.GetComponent<VehicleCargo>() == null) v.gameObject.AddComponent<VehicleCargo>();
                if (v.GetComponent<VehicleWinch>() == null) v.gameObject.AddComponent<VehicleWinch>();
                if (v.GetComponent<VehicleRecovery>() == null) v.gameObject.AddComponent<VehicleRecovery>();
            }
            if (GetComponent<JobHud>() == null) gameObject.AddComponent<JobHud>().Game = this;
            // Where the map has a washout and a mast, it has the story, and the phone the story is told on.
            if (SiteIndex("WASHOUT") >= 0 && SiteIndex("RADIO MAST") >= 0)
            {
                if (GetComponent<Phone>() == null) gameObject.AddComponent<Phone>();
                if (GetComponent<StoryDirector>() == null) gameObject.AddComponent<StoryDirector>();
                if (GetComponent<AnomalyDirector>() == null) gameObject.AddComponent<AnomalyDirector>();
                if (Player != null && Player.GetComponent<PlayerNeeds>() == null) Player.gameObject.AddComponent<PlayerNeeds>();
                if (Player != null && Player.GetComponent<PlayerCondition>() == null) Player.gameObject.AddComponent<PlayerCondition>();
            }
        }

        public string SiteName(int i) => i >= 0 && i < _names.Length ? _names[i] : "";
        public Vector3 SiteAt(int i) => i >= 0 && i < _at.Length ? _at[i] : Vector3.zero;
        public bool SiteHasFuel(int i) => i >= 0 && i < _fuel.Length && _fuel[i];

        /// <summary>Take money for something (a recovery, fuel, a repair). The account can go into the red: the work still has to be paid for.</summary>
        public void Charge(int amount, string what)
        {
            if (amount <= 0) return;
            Money -= amount;
            PlayerPrefs.SetInt(Key("money"), Money);
            GameSave.Flush();
            Say(News.Kind.Money, "CHARGED", $"{what}   −{amount:N0}", 4f);
        }

        /// <summary>Has this yard been found?</summary>
        public bool Known(int i) => i >= 0 && i < _known.Length && _known[i];

        /// <summary>A yard is found. Says so unless <paramref name="quiet"/>.</summary>
        public void Reveal(int i, bool quiet = false)
        {
            if (i < 0 || i >= _known.Length || _known[i]) return;
            _known[i] = true;
            int bits = 0;
            for (int k = 0; k < _known.Length && k < 31; k++) if (_known[k]) bits |= 1 << k;
            PlayerPrefs.SetInt(Key("known"), bits);
            GameSave.Flush();
            if (!quiet) Say(News.Kind.Found, "FOUND", SiteName(i), 3.5f);
        }

        /// <summary>"2.4 KM NE" to a yard, or nothing if it has not been found.</summary>
        public string WayTo(int site) => Known(site) ? Way(Here(), SiteAt(site)) : "NOT FOUND YET";

        private void Scout()
        {
            _scoutIn -= Time.deltaTime;
            if (_scoutIn > 0f || Player == null) return;
            _scoutIn = 0.5f;
            Vector3 p = Here();
            bool scoutCar = Player.Seated && Player.Current != null && Player.Current.DisplayName.ToUpperInvariant().Contains("BANZ");
            float range = scoutCar ? ScoutCarRange : ScoutRange;
            for (int i = 0; i < _at.Length; i++)
            {
                if (_known[i]) continue;
                float dx = p.x - _at[i].x, dz = p.z - _at[i].z;
                if (dx * dx + dz * dz < range * range) Reveal(i);
            }
            for (int k = 0; k < SignPositions.Length && k < SignSites.Length; k++)
            {
                float dx = p.x - SignPositions[k].x, dz = p.z - SignPositions[k].z;
                if (dx * dx + dz * dz < 16f * 16f) Reveal(SignSites[k]);
            }
            // From the mast the whole country lies open.
            for (int i = 0; i < _at.Length; i++)
            {
                if (_names[i] != "RADIO MAST") continue;
                float dx = p.x - _at[i].x, dz = p.z - _at[i].z;
                if (dx * dx + dz * dz > _radius[i] * _radius[i]) continue;
                bool any = false;
                for (int k = 0; k < _known.Length; k++) if (!_known[k]) { any = true; Reveal(k, true); }
                if (any) Say(News.Kind.Found, "FROM THE MAST", "EVERY YARD FOUND", 5f);
            }
        }

        /// <summary>Where the player is: the truck they sit in, or their feet.</summary>
        public Vector3 Here()
        {
            if (Player == null) return Vector3.zero;
            return Player.Seated && Player.Current != null ? Player.Current.transform.position : Player.transform.position;
        }

        /// <summary>Which way the player faces (compass degrees).</summary>
        public float Heading()
        {
            if (Player == null) return 0f;
            return Player.Seated && Player.Current != null ? Player.Current.transform.eulerAngles.y : Player.Yaw;
        }

        /// <summary>"2.4 KM NE" from one place to another.</summary>
        public static string Way(Vector3 from, Vector3 to)
        {
            float dx = to.x - from.x, dz = to.z - from.z, d = Mathf.Sqrt(dx * dx + dz * dz);
            int wind = Mathf.RoundToInt(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg / 45f);
            return (d >= 1000f ? $"{d / 1000f:0.0} KM " : $"{Mathf.Round(d / 10f) * 10f:0} M ") + Winds[((wind % 8) + 8) % 8];
        }

        /// <summary>The nearest yard to a place.</summary>
        public int Nearest(Vector3 p)
        {
            int best = -1;
            float bestSq = float.MaxValue;
            for (int i = 0; i < _at.Length; i++)
            {
                float d = (p.x - _at[i].x) * (p.x - _at[i].x) + (p.z - _at[i].z) * (p.z - _at[i].z);
                if (d < bestSq) { bestSq = d; best = i; }
            }
            return best;
        }

        private void Say(News.Kind kind, string label, string title, float seconds = 3.5f) { Note = title; NoteUntil = Time.time + seconds; News.Post(kind, label, title, seconds); }

        private int Inside(Vector3 p)
        {
            for (int i = 0; i < _at.Length; i++)
            {
                float dx = p.x - _at[i].x, dz = p.z - _at[i].z;
                if (dx * dx + dz * dz < _radius[i] * _radius[i]) return i;
            }
            return -1;
        }

        /// <summary>What this yard has for this truck today: three of the truck's loads, each for a different site where there are enough.</summary>
        private void MakeOffers(int site, string truckName)
        {
            _offers.Clear();
            CargoType[] kinds = CargoCatalogue.For(truckName);
            int n = _at.Length;
            uint h;
            unchecked { h = (uint)(Runs * 2654435761u) ^ (uint)(site * 40503 + 977) ^ (uint)truckName.GetHashCode(); h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; }
            int firstKind = (int)(h % (uint)kinds.Length), firstSite = (int)((h >> 8) % (uint)Mathf.Max(1, n - 1));
            for (int k = 0; k < 3 && k < kinds.Length; k++)
            {
                CargoType cargo = kinds[(firstKind + k) % kinds.Length];
                int to = n <= 2 ? 1 - site : (site + 1 + (firstSite + k * (n > 4 ? 3 : 1)) % (n - 1)) % n;
                for (int tries = 0; tries < n && (StoryOnly(to) || to == site); tries++) to = (to + 1) % n;
                float km = Vector3.Distance(_at[site], _at[to]) / 1000f;
                int pay = Mathf.RoundToInt(BasePay * cargo.Value * (0.6f + 0.5f * km) * (1f + 0.06f * Runs) * (Known(to) ? 1f : 1f + BlindBonus) / 10f) * 10;
                _offers.Add(new Offer { Cargo = cargo, To = to, Pay = pay });
            }
            Offer story = StoryOffer != null ? StoryOffer(site, truckName) : null;
            if (story != null)
            {
                _offers.Insert(0, story);
                if (_offers.Count > 3) _offers.RemoveAt(3);
            }
        }

        /// <summary>Take the load at <paramref name="index"/> of <see cref="Offers"/>.</summary>
        public void Choose(int index)
        {
            if (index < 0 || index >= _offers.Count || Cargo == null || Cargo.Type != null) return;
            Offer o = _offers[index];
            Cargo.Put(o.Cargo);
            Cargo.To = o.To;
            Cargo.Worth = o.Pay;
            _loading = true;
            _handling = 0f;
            _offers.Clear();
            Say(News.Kind.Job, "JOB", $"{o.Cargo.Name} → {SiteName(o.To)}", 3.5f);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Scout();

            NetVehicle seat = Player != null && Player.Driving ? Player.Current : null;
            VehicleController v = seat != null ? seat.Vehicle : null;
            if (v != Truck)
            {
                Truck = v;
                TruckName = seat != null ? seat.DisplayName : "";
                Cargo = v != null ? v.GetComponent<VehicleCargo>() : null;
                Fuel = v != null ? v.GetComponent<VehicleFuel>() : null;
                Winch = v != null ? v.GetComponent<VehicleWinch>() : null;
                _offers.Clear();
                _offersFor = -1;
                _loading = false;
                _handling = 0f;
                if (Cargo != null && Cargo.Type != null) Cargo.Show(1f);       // a truck you get into carries what was put on it, and knows where it is for
            }
            Handling = 0f;
            Unloading = false;
            Refuelling = false;
            SiteHere = -1;
            if (v == null) return;

            if (Winch != null && kb != null)
            {
                if (Controls.WinchHook.Pressed)
                {
                    bool was = Winch.Hooked;
                    bool now = Winch.Toggle();
                    Say(News.Kind.Job, "WINCH", now ? "ON" : was ? "OFF" : "NOTHING TO HOOK", 2.5f);
                }
                Winch.Wind = Controls.WinchIn.Down ? 1f : Controls.WinchOut.Down ? -1f : 0f;
            }

            bool still = Mathf.Abs(v.ForwardSpeed) < 0.4f;
            Vector3 at = v.transform.position;
            SiteHere = Inside(at);
            if (still && SiteHere >= 0 && _fuel[SiteHere] && Fuel != null && Fuel.Litres < Fuel.Capacity - 0.5f)
            {
                Fuel.Fill(PumpRate * Time.deltaTime);
                Refuelling = true;
                _fuelBill += PumpRate * Time.deltaTime * FuelPrice;
            }
            else if (_fuelBill >= 1f)
            {
                // The pump has stopped: the bill for what went in.
                Charge(Mathf.RoundToInt(_fuelBill), "DIESEL");
                _fuelBill = 0f;
            }
            if (Cargo == null) return;

            if (Cargo.Type == null)
            {
                // Empty and stopped in a yard: it has loads for you.
                if (still && SiteHere >= 0)
                {
                    if (_offersFor != SiteHere || _offersTruck != v || _offers.Count == 0) { MakeOffers(SiteHere, TruckName); _offersFor = SiteHere; _offersTruck = v; }
                    if (kb != null)
                    {
                        if (Controls.Load1.Pressed) Choose(0);
                        else if (Controls.Load2.Pressed) Choose(1);
                        else if (Controls.Load3.Pressed) Choose(2);
                    }
                }
                else if (_offers.Count > 0) { _offers.Clear(); _offersFor = -1; }
                return;
            }

            if (_loading)
            {
                // Going on: piece by piece while the truck stands; if it drives off, the rest is thrown on.
                _handling = still && SiteHere >= 0 ? _handling + Time.deltaTime / Mathf.Max(0.1f, HandlingTime) : 1f;
                Cargo.Show(_handling);
                Handling = Mathf.Clamp01(_handling);
                if (_handling >= 1f) { _loading = false; _handling = 0f; Handling = 0f; }
                return;
            }

            if (To >= 0 && SiteHere == To && still)
            {
                _handling += Time.deltaTime / Mathf.Max(0.1f, HandlingTime);
                Cargo.Show(1f - _handling);
                Handling = Mathf.Clamp01(_handling);
                Unloading = true;
                if (_handling < 1f) return;
                int paid = Pay;
                Delivered?.Invoke(Cargo.What, To);
                Say(News.Kind.Money, "PAID", $"{Cargo.What} → {SiteName(To)}   +{paid:N0}", 4f);
                Cargo.Clear();
                Money += paid;
                Runs++;
                _handling = 0f;
                _offersFor = -1;
                PlayerPrefs.SetInt(Key("money"), Money);
                PlayerPrefs.SetInt(Key("runs"), Runs);
                GameSave.Flush();
            }
            else if (_handling > 0f)
            {
                // Moved off before it was all down: it goes back on.
                _handling = 0f;
                Cargo.Show(1f);
            }
        }
    }
}
