using System;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Every sound the truck makes, driven by what the simulation is doing rather than by the keys.
    /// <para>Engine: loops cut from field recordings at the speeds the engine was actually held at. They are
    /// cross-faded by crank speed and bent in pitch between those speeds, so a lugging engine really drops below
    /// its idle note and a stall is heard coming. The recordings are all off-load, so load is played: on the
    /// overrun the engine is quieter and duller, under power it opens up.</para>
    /// <para>Around it: starter, first fires, run-down and stall shudder, turbo, air brakes and the governor
    /// blowing off, gearbox, tyres on hard ground and in mud, wind, the cab creaking on its mounts, relays,
    /// switches, wipers, the low-air buzzer and the door. From inside the cab the outside is muffled.</para>
    /// <para>Mix: one-shots that are heard often have several takes and never play the same one twice running,
    /// each with a little pitch scatter. Buses sit at fixed levels below the loudest (feedback one-shots, then the
    /// engine, cab, tyres, ambience), the big events duck everything else for a moment, distance rolls the top
    /// end off, and a loop that has faded to nothing is paused rather than left running.</para>
    /// Clip fields are filled by the scene builder from <c>Assets/_Project/Audio/Vehicles/Hauler</c>
    /// (field <c>EngineStop</c> ⇄ <c>engine_stop.wav</c>, array <c>GearEngage</c> ⇄ <c>gear_engage_1.wav</c>…,
    /// engine loops <c>engine_&lt;rpm&gt;.wav</c>); the clips are cut from recordings by
    /// <c>tools/audio/build_hauler_library.py</c>. A field with no recording behind it stays empty and silent.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(80)]
    public sealed class VehicleAudio : MonoBehaviour
    {
        public VehicleController Vehicle;
        public VehicleCabin Cabin;
        public VehicleElectrics Electrics;
        public VehicleCabMount CabMount;
        public VehicleCtis Ctis;
        public HaulerDriverInput Driver;

        [Header("Engine loops (same order as EngineRpm, slowest first)")]
        [Tooltip("Crank speed each loop was recorded at.")]
        public float[] EngineRpm = new float[0];
        public AudioClip[] EngineLoops = new AudioClip[0];
        [Tooltip("Low-pass on the engine with the throttle closed (Hz). It opens fully under load.")]
        public float OverrunCutoff = 2600f;
        [Tooltip("How much quieter the engine is with the throttle closed (dB).")]
        [Range(0f, 12f)] public float OverrunDb = 5f;

        [Header("Engine one-shots and loops")]
        public AudioClip Starter;
        public AudioClip[] StarterEngage = new AudioClip[0];
        public AudioClip[] EngineStart = new AudioClip[0];
        public AudioClip EngineStop;
        public AudioClip EngineStall;
        public AudioClip Turbo;

        [Header("Air")]
        public AudioClip[] AirBrakeRelease = new AudioClip[0];
        public AudioClip[] ParkBrakeApply = new AudioClip[0];
        public AudioClip[] ParkBrakeRelease = new AudioClip[0];
        public AudioClip[] GovernorPurge = new AudioClip[0];
        public AudioClip CtisHiss;
        public AudioClip AirBuzzer;
        [Tooltip("Electric lift pump: hums in the cab from ignition-on until the engine runs. Only played when HasFuelPrimer is set.")]
        public AudioClip FuelPrimer;
        public bool HasFuelPrimer;

        [Header("Driveline")]
        public AudioClip GearWhine;
        public AudioClip[] GearEngage = new AudioClip[0];
        public AudioClip[] GearGrind = new AudioClip[0];

        [Header("Chassis and cab")]
        [Tooltip("Separate creaks and groans. One plays each time the cab is thrown about hard enough; never the same twice running.")]
        public AudioClip[] CabCreak = new AudioClip[0];
        [Tooltip("Seconds between creaks at the least and at the most.")]
        public Vector2 CreakGap = new Vector2(0.5f, 2.2f);
        public AudioClip CabRattle;
        public AudioClip[] SuspensionThump = new AudioClip[0];
        public AudioClip TyreRoll;
        public AudioClip TyreMud;
        public AudioClip TyreScrub;
        public AudioClip Wind;
        public AudioClip[] RelayTick = new AudioClip[0];
        public AudioClip[] RelayTock = new AudioClip[0];
        public AudioClip[] SwitchClick = new AudioClip[0];
        public AudioClip Wiper;
        public AudioClip[] DoorOpen = new AudioClip[0];
        public AudioClip[] DoorClose = new AudioClip[0];

        [Header("Mix (dB below full scale)")]
        [Range(0f, 1.5f)] public float Master = 1f;
        [Tooltip("Feedback for what the driver just did: brakes, gears, switches, door.")]
        [Range(-30f, 0f)] public float OneShotDb = -3f;
        [Range(-30f, 0f)] public float EngineDb = -4f;
        [Range(-30f, 0f)] public float DrivelineDb = -9f;
        [Range(-30f, 0f)] public float TyreDb = -10f;
        [Range(-30f, 0f)] public float CabDb = -12f;
        [Range(-30f, 0f)] public float AmbientDb = -15f;
        [Tooltip("How far a stall, a door slam or the parking brake pushes everything else down (dB), and for how long (s).")]
        [Range(0f, 12f)] public float DuckDb = 5f;
        public float DuckTime = 0.6f;
        [Tooltip("Pitch scatter between takes of the same one-shot (±).")]
        [Range(0f, 0.1f)] public float PitchScatter = 0.035f;
        [Tooltip("Distance over which the top end of outside sounds rolls off (m).")]
        public Vector2 DistanceFilter = new Vector2(12f, 140f);
        [Tooltip("Low-pass cut-off for outside sounds heard from the driver's seat (Hz).")]
        public float InsideCutoff = 1500f;
        [Tooltip("How much quieter the outside is from inside (0 = silent, 1 = no change).")]
        [Range(0f, 1f)] public float InsideLevel = 0.7f;

        [Header("Places (vehicle space)")]
        public Vector3 EnginePosition = new Vector3(0f, 1.25f, 0.1f);
        public Vector3 ExhaustPosition = new Vector3(1.0f, 0.72f, 0.76f);
        public Vector3 CabPosition = new Vector3(-0.3f, 2.2f, 0.3f);
        public Vector3 GearboxPosition = new Vector3(0f, 0.9f, -1.3f);
        public Vector3 CabBoxCentre = new Vector3(0f, 2.06f, 0.30f);
        public Vector3 CabBoxSize = new Vector3(2.28f, 1.72f, 1.86f);

        private sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public bool Outside;
            public float Level;         // 0..1 before the mix and the inside/outside weighting
            public float Bus = 1f;      // linear gain of the voice's bus
            public bool Loop, Ducks;    // Ducks = pushed down while a big event plays
            public bool Engine;         // also follows the throttle's low-pass
        }

        private static float Db(float db) => Mathf.Pow(10f, db / 20f);
        private readonly System.Collections.Generic.Dictionary<AudioClip[], int> _lastTake = new System.Collections.Generic.Dictionary<AudioClip[], int>();
        private float _duck;            // seconds of ducking left
        private float _engineCutoff = 22000f;

        private Voice[] _eng;
        private Voice _starter, _turbo, _whine, _ctisHiss, _buzzer, _primer, _rattle, _roll, _mud, _scrub, _wind, _wiper;
        private Voice _shotEngine, _shotExhaust, _shotCab, _shotChassis, _shotCreak;
        private float _creakWait, _lastActivity;
        private readonly System.Collections.Generic.List<Voice> _all = new System.Collections.Generic.List<Voice>(40);
        private Transform _listener;
        private float _inside, _primerTime;

        private float _firing, _load, _boost;
        private bool _wasRunning, _wasCranking, _wasPark, _wasLoading, _wasFlasher, _wasOccupied;
        private int _lastStall, _lastGear = int.MinValue, _lastGrind, _switchHash;
        private float _brakePeak, _doorCloseAt = -1f, _thumpCooldown;
        private float[] _lastCompression = Array.Empty<float>();
        private float _thump;

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            if (Cabin == null) Cabin = GetComponent<VehicleCabin>();
            if (Electrics == null) Electrics = GetComponent<VehicleElectrics>();
            if (CabMount == null) CabMount = GetComponent<VehicleCabMount>();
            if (Ctis == null) Ctis = GetComponent<VehicleCtis>();
            if (Driver == null) Driver = GetComponent<HaulerDriverInput>();
        }

        private void Start()
        {
            int n = Mathf.Min(EngineRpm.Length, EngineLoops.Length);
            _eng = new Voice[n];
            for (int i = 0; i < n; i++)
                _eng[i] = Loop("engine_" + i, EngineLoops[i], Vector3.Lerp(EnginePosition, ExhaustPosition, 0.35f), true, 3f, 260f);
            if (n == 0) Debug.LogWarning($"{name}: VehicleAudio has no engine loops. Run tools/audio/build_hauler_library.py, then rebuild the test scene.", this);
            _starter = Loop("starter", Starter, EnginePosition, true, 2f, 90f);
            _turbo = Loop("turbo", Turbo, EnginePosition, true, 1.5f, 70f);
            _whine = Loop("gear_whine", GearWhine, GearboxPosition, true, 1.5f, 60f);
            _ctisHiss = Loop("ctis_hiss", CtisHiss, GearboxPosition, true, 1.5f, 40f);
            _roll = Loop("tyre_roll", TyreRoll, new Vector3(0f, 0.4f, -2f), true, 3f, 90f);
            _mud = Loop("tyre_mud", TyreMud, new Vector3(0f, 0.4f, -2f), true, 3f, 70f);
            _scrub = Loop("tyre_scrub", TyreScrub, new Vector3(0f, 0.4f, -2f), true, 3f, 90f);
            _buzzer = Loop("air_buzzer", AirBuzzer, CabPosition, false, 0.6f, 12f);
            _primer = Loop("fuel_primer", HasFuelPrimer ? FuelPrimer : null, CabPosition + new Vector3(0f, -0.6f, -0.4f), false, 0.6f, 14f);
            _rattle = Loop("cab_rattle", CabRattle, CabPosition, false, 0.8f, 18f);
            _wind = Loop("wind", Wind, CabPosition, false, 1.5f, 25f);
            _wiper = Loop("wiper", Wiper, CabPosition + new Vector3(0.3f, 0.1f, 0.7f), false, 0.6f, 14f);
            _shotEngine = Shot("shots_engine", EnginePosition, true, 2.5f, 160f);
            _shotExhaust = Shot("shots_exhaust", ExhaustPosition, true, 3f, 220f);
            _shotChassis = Shot("shots_chassis", GearboxPosition, true, 2f, 90f);
            _shotCab = Shot("shots_cab", CabPosition, false, 0.7f, 20f);

            VehicleSim sim = Vehicle.Sim;
            if (sim != null)
            {
                _wasRunning = sim.Engine.Running;
                _firing = _wasRunning ? 1f : 0f;
                _lastStall = sim.Engine.StallCount;
                _lastGear = sim.Transmission.Gear;
                _lastGrind = sim.Transmission.GrindCount;
                _lastCompression = new float[sim.Wheels.Length];
            }
            foreach (Voice v in _eng) v.Bus = Db(EngineDb);
            _starter.Bus = _turbo.Bus = Db(EngineDb);
            _whine.Bus = _ctisHiss.Bus = Db(DrivelineDb);
            _roll.Bus = _mud.Bus = _scrub.Bus = Db(TyreDb);
            _buzzer.Bus = _wiper.Bus = _primer.Bus = Db(CabDb);
            _rattle.Bus = _wind.Bus = Db(AmbientDb);
            _shotCreak = Shot("shots_creak", CabPosition, false, 0.8f, 18f);
            _shotCreak.Bus = Db(CabDb);
            _shotEngine.Bus = _shotExhaust.Bus = _shotChassis.Bus = _shotCab.Bus = Db(OneShotDb);
            _wasPark = Cabin == null || Cabin.ParkBrakeApplied;
            _wasLoading = Cabin != null && Cabin.Air != null && Cabin.Air.Loading;
            _wasOccupied = Driver != null && Driver.Occupied;
            _switchHash = SwitchHash();
        }

        private Voice Make(string name, Vector3 at, bool outside, float min, float max)
        {
            var go = new GameObject("snd_" + name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = min;
            s.maxDistance = max;
            s.dopplerLevel = 0f;                 // pitch already means engine speed
            s.volume = 0f;
            var v = new Voice { Source = s, Outside = outside };
            if (outside)
            {
                v.Filter = go.AddComponent<AudioLowPassFilter>();
                v.Filter.cutoffFrequency = 22000f;
            }
            _all.Add(v);
            return v;
        }

        private Voice Loop(string name, AudioClip clip, Vector3 at, bool outside, float min, float max)
        {
            Voice v = Make(name, at, outside, min, max);
            v.Source.clip = clip;
            v.Source.loop = true;
            v.Loop = true;
            v.Ducks = true;
            if (clip != null)
            {
                v.Source.time = UnityEngine.Random.value * clip.length * 0.9f;   // loops of one family must not line up
                v.Source.Play();
                v.Source.Pause();                                                 // silent until it has something to say
            }
            return v;
        }

        private Voice Shot(string name, Vector3 at, bool outside, float min, float max)
        {
            Voice v = Make(name, at, outside, min, max);
            v.Level = 1f;
            return v;
        }

        private void Play(Voice v, AudioClip clip, float volume = 1f, bool duck = false)
        {
            if (v == null || clip == null || volume <= 0.01f) return;
            v.Source.pitch = 1f + UnityEngine.Random.Range(-PitchScatter, PitchScatter);
            v.Source.PlayOneShot(clip, Mathf.Clamp01(volume));
            if (duck) _duck = Mathf.Max(_duck, DuckTime);
        }

        /// <summary>Play one take of a sound, never the one that played last.</summary>
        private void Play(Voice v, AudioClip[] takes, float volume = 1f, bool duck = false)
        {
            if (takes == null || takes.Length == 0) return;
            _lastTake.TryGetValue(takes, out int last);
            int i = takes.Length == 1 ? 0 : (last + 1 + UnityEngine.Random.Range(0, takes.Length - 1)) % takes.Length;
            _lastTake[takes] = i;
            Play(v, takes[i], volume, duck);
        }

        private int SwitchHash()
        {
            int h = Vehicle.Ignition ? 1 : 0;
            h = h * 3 + (Vehicle.DiffLock ? 1 : 0);
            h = h * 5 + (int)Vehicle.Transfer;
            if (Cabin != null) h = h * 3 + (Cabin.Wipers ? 1 : 0);
            if (Electrics != null)
            {
                h = h * 5 + (int)Electrics.Lights;
                h = h * 3 + (Electrics.HighBeam ? 1 : 0);
                h = h * 3 + (Electrics.Fog ? 1 : 0);
                h = h * 3 + (Electrics.DriveLamps ? 1 : 0);
                h = h * 3 + (Electrics.Dome ? 1 : 0);
                h = h * 3 + (Electrics.Search ? 1 : 0);
                h = h * 3 + (Electrics.Hazard ? 1 : 0);
                h = h * 5 + Electrics.Turn + 1;
            }
            return h;
        }

        private void FixedUpdate()
        {
            // Wheels slamming into their travel: the largest closing speed this tick.
            VehicleSim sim = Vehicle.Sim;
            if (sim == null || _lastCompression.Length != sim.Wheels.Length) return;
            float worst = 0f;
            for (int i = 0; i < sim.Wheels.Length; i++)
            {
                float c = sim.Wheels[i].Compression;
                worst = Mathf.Max(worst, Mathf.Abs(c - _lastCompression[i]) / Time.fixedDeltaTime);
                _lastCompression[i] = c;
            }
            _thump = Mathf.Max(_thump, worst);
        }

        private void Update()
        {
            VehicleSim sim = Vehicle.Sim;
            if (sim == null || _eng == null) return;
            float dt = Time.deltaTime;
            EngineSim eng = sim.Engine;
            TransmissionSim tr = sim.Transmission;
            VehicleControls ctl = Vehicle.LastControls;
            float rpm = Mathf.Max(0f, sim.EngineRpm);
            bool running = eng.Running;
            bool cranking = !running && Vehicle.Ignition && ctl.Starter;

            // ---- where is the listener?
            if (_listener == null)
            {
                AudioListener l = FindFirstObjectByType<AudioListener>();
                if (l != null) _listener = l.transform;
            }
            bool inside = false;
            if (_listener != null)
            {
                Vector3 p = transform.InverseTransformPoint(_listener.position) - CabBoxCentre;
                inside = Mathf.Abs(p.x) < CabBoxSize.x * 0.5f && Mathf.Abs(p.y) < CabBoxSize.y * 0.5f && Mathf.Abs(p.z) < CabBoxSize.z * 0.5f;
            }
            _inside = Mathf.MoveTowards(_inside, inside ? 1f : 0f, dt * 4f);

            // ---- engine
            _firing = Mathf.MoveTowards(_firing, running ? 1f : 0f, dt / (running ? 0.18f : 0.45f));
            float load = running ? Mathf.Clamp01(eng.EffectiveThrottle) : 0f;
            _load = Mathf.Lerp(_load, load, 1f - Mathf.Exp(-dt * (load > _load ? 9f : 5f)));
            int n = _eng.Length;
            float rpmNorm = n > 1 ? Mathf.InverseLerp(EngineRpm[0], EngineRpm[n - 1], rpm) : 0f;
            // Under power the engine is louder and brighter; on the overrun it falls back and dulls.
            float open = Mathf.Sqrt(Mathf.Clamp01(_load));
            // At tick-over there is no overrun: the recording is already an engine idling with the pedal up.
            float overrun = Mathf.Clamp01(rpmNorm * 2.5f);
            float level = _firing * (0.6f + 0.4f * rpmNorm) * Mathf.Lerp(1f, Db(-OverrunDb), (1f - open) * overrun);
            _engineCutoff = Mathf.Lerp(22000f, OverrunCutoff * (1f + 1.5f * rpmNorm), (1f - open * open) * overrun);
            int lo = 0;
            while (lo < n - 2 && rpm >= EngineRpm[lo + 1]) lo++;
            float t = n > 1 ? Mathf.Clamp01(Mathf.Log(Mathf.Max(rpm, 1f) / EngineRpm[lo]) / Mathf.Log(EngineRpm[lo + 1] / EngineRpm[lo])) : 0f;
            for (int i = 0; i < n; i++)
            {
                float w = n == 1 ? 1f : i == lo ? Mathf.Cos(t * Mathf.PI * 0.5f) : i == lo + 1 ? Mathf.Sin(t * Mathf.PI * 0.5f) : 0f;
                _eng[i].Source.pitch = Mathf.Clamp(rpm / EngineRpm[i], 0.25f, 2.5f);
                _eng[i].Level = w * level;
                _eng[i].Engine = true;
            }

            if (running && !_wasRunning) Play(_shotExhaust, EngineStart, 0.9f);
            if (!running && _wasRunning)
            {
                bool stalled = eng.StallCount != _lastStall;
                Play(_shotEngine, stalled ? EngineStall : EngineStop, stalled ? 1f : 0.8f, stalled);
            }
            _lastStall = eng.StallCount;
            _wasRunning = running;

            if (cranking && !_wasCranking) Play(_shotEngine, StarterEngage, 0.8f);
            _wasCranking = cranking;
            _starter.Level = Mathf.MoveTowards(_starter.Level, cranking ? 0.85f : 0f, dt / (cranking ? 0.05f : 0.12f));
            _starter.Source.pitch = Mathf.Clamp(0.75f + rpm / 600f, 0.7f, 1.35f) * (Electrics != null ? Mathf.Clamp(Electrics.Volts / 20f, 0.7f, 1.1f) : 1f);

            // Turbo spools with exhaust energy and lags behind the pedal.
            float boostTarget = running ? _load * Mathf.Clamp01((rpm - 900f) / 1100f) : 0f;
            _boost = Mathf.Lerp(_boost, boostTarget, 1f - Mathf.Exp(-dt * (boostTarget > _boost ? 1.6f : 2.6f)));
            _turbo.Level = _boost * _boost * 0.5f;
            _turbo.Source.pitch = 0.5f + 0.85f * _boost;

            // ---- gearbox
            if (tr.Gear != _lastGear)
            {
                if (_lastGear != int.MinValue && tr.Gear != 0) Play(_shotCab, GearEngage, 0.7f);
                _lastGear = tr.Gear;
            }
            if (tr.GrindCount != _lastGrind) { Play(_shotChassis, GearGrind, 1f); _lastGrind = tr.GrindCount; }
            float speed = Mathf.Abs(Vehicle.ForwardSpeed);
            _whine.Level = tr.Gear != 0 ? Mathf.Clamp01(speed / 2.5f) * (0.18f + 0.3f * _load) : 0f;
            _whine.Source.pitch = Mathf.Clamp(0.45f + speed / 11f, 0.4f, 2.6f);

            // ---- air
            if (Cabin != null && Cabin.Air != null)
            {
                _brakePeak = Mathf.Max(_brakePeak, ctl.Brake);
                if (ctl.Brake < 0.05f && _brakePeak > 0.25f)
                {
                    Play(_shotChassis, AirBrakeRelease, 0.35f + 0.65f * _brakePeak * Mathf.Clamp01(Cabin.Air.Pressure / 7f));
                    _brakePeak = 0f;
                }
                bool park = Cabin.ParkBrakeApplied;
                if (park != _wasPark) Play(_shotChassis, park ? ParkBrakeApply : ParkBrakeRelease, 0.9f, park);
                _wasPark = park;
                bool loading = Cabin.Air.Loading;
                if (_wasLoading && !loading && running) Play(_shotChassis, GovernorPurge, 0.9f);
                _wasLoading = loading;
                _buzzer.Level = Vehicle.Ignition && Cabin.Air.LowPressure ? 0.8f : 0f;
            }
            // The lift pump primes hard for a few seconds after the key is turned, then settles; it stops once the engine runs.
            _primerTime = Vehicle.Ignition && !running ? _primerTime + dt : 0f;
            float prime = _primerTime <= 0f ? 0f : _primerTime < 4f ? 0.85f : 0.4f;
            _primer.Level = Mathf.MoveTowards(_primer.Level, prime, dt * 4f);
            if (_primer.Source != null) _primer.Source.pitch = _primerTime < 4f ? 1.06f : 1f;
            bool moving = Ctis != null && Ctis.System != null && Ctis.System.Active;
            _ctisHiss.Level = Mathf.MoveTowards(_ctisHiss.Level, moving ? 0.45f : 0f, dt * 3f);

            // ---- tyres and wind
            float ground = 0f, mud = 0f, slip = 0f, tread = 0f;
            WheelRuntime[] wr = Vehicle.Wheels;
            for (int i = 0; i < sim.Wheels.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                if (!ws.Grounded) continue;
                ground += 1f;
                float rim = Mathf.Abs(ws.AngularVelocity * ws.CurrentRadius);
                tread += rim;
                slip += Mathf.Abs(rim - speed);
                if (i < wr.Length && wr[i].Surface != null) mud += wr[i].Surface.Mud;
            }
            if (ground > 0f) { mud /= ground; slip /= ground; tread /= ground; }
            float contact = ground / Mathf.Max(1, sim.Wheels.Length);
            _roll.Level = contact * Mathf.Clamp01(tread / 14f) * (1f - 0.75f * mud);
            _roll.Source.pitch = Mathf.Clamp(0.55f + tread / 22f, 0.5f, 1.8f);
            _mud.Level = contact * mud * Mathf.Clamp01((tread + slip) / 3.5f);
            _mud.Source.pitch = Mathf.Clamp(0.75f + tread / 14f, 0.7f, 1.5f);
            _scrub.Level = contact * (1f - mud) * Mathf.Clamp01((slip - 0.6f) / 5f);
            _scrub.Source.pitch = Mathf.Clamp(0.8f + slip / 14f, 0.8f, 1.5f);
            _wind.Level = Mathf.Pow(Mathf.Clamp01((speed - 6f) / 22f), 1.5f);

            // ---- cab
            float activity = CabMount != null ? CabMount.Activity : 0f, shake = CabMount != null ? CabMount.Shake : 0f;
            // A creak is an event, not a drone: one take when the cab is thrown onto its mounts, then a pause that is
            // shorter the harder it is working. A cab sitting still is silent.
            _creakWait -= dt;
            if (activity > 0.22f && activity > _lastActivity && _creakWait <= 0f)
            {
                Play(_shotCreak, CabCreak, Mathf.Clamp01(0.35f + activity));
                _creakWait = Mathf.Lerp(CreakGap.y, CreakGap.x, activity) * UnityEngine.Random.Range(0.8f, 1.3f);
            }
            _lastActivity = Mathf.Lerp(_lastActivity, activity, 1f - Mathf.Exp(-dt * 4f));
            float idleShake = _firing * Mathf.Clamp01(1.5f - rpm / 600f) * 0.5f;       // a lumpy idle shakes everything loose
            _rattle.Level = Mathf.Lerp(_rattle.Level, Mathf.Clamp01(shake * 1.3f + idleShake + Mathf.Clamp01(tread / 30f) * 0.15f), 1f - Mathf.Exp(-dt * 10f));
            _thumpCooldown -= dt;
            if (_thump > 1.1f && _thumpCooldown <= 0f)
            {
                Play(_shotChassis, SuspensionThump, Mathf.Clamp01((_thump - 0.8f) / 2.2f));
                _thumpCooldown = 0.16f;
            }
            _thump = 0f;

            if (Electrics != null)
            {
                bool fl = Electrics.FlasherOn && (Electrics.Hazard || Electrics.Turn != 0);
                if (fl != _wasFlasher) Play(_shotCab, fl ? RelayTick : RelayTock, 0.8f);
                _wasFlasher = fl;
            }
            int hash = SwitchHash();
            if (hash != _switchHash) { Play(_shotCab, SwitchClick, 0.7f); _switchHash = hash; }
            _wiper.Level = Cabin != null && Cabin.Wipers && Vehicle.Ignition ? 0.8f : 0f;
            _wiper.Source.pitch = 1.05f;

            if (Driver != null && Driver.Occupied != _wasOccupied)
            {
                Play(_shotCab, DoorOpen, 0.9f);
                _doorCloseAt = Time.time + 0.55f;
                _wasOccupied = Driver.Occupied;
            }
            if (_doorCloseAt > 0f && Time.time >= _doorCloseAt) { Play(_shotCab, DoorClose, 1f, true); _doorCloseAt = -1f; }

            // ---- mix: outside sounds are muffled from the seat, cab sounds are faint from outside, distance takes
            // the top end off, big events push the rest down for a moment, and silent loops are parked.
            float away = _listener != null ? Vector3.Distance(_listener.position, transform.TransformPoint(EnginePosition)) : 0f;
            float far = Mathf.InverseLerp(DistanceFilter.x, DistanceFilter.y, away);
            float cutoff = Mathf.Min(Mathf.Lerp(22000f, InsideCutoff, _inside), Mathf.Lerp(22000f, 2200f, Mathf.Sqrt(far)));
            float outLevel = Mathf.Lerp(1f, InsideLevel, _inside), cabLevel = Mathf.Lerp(0.2f, 1f, _inside);
            _duck = Mathf.Max(0f, _duck - dt);
            float duck = Mathf.Lerp(1f, Db(-DuckDb), Mathf.Clamp01(_duck / Mathf.Max(0.05f, DuckTime * 0.5f)));
            for (int i = 0; i < _all.Count; i++)
            {
                Voice v = _all[i];
                float vol = Mathf.Clamp01(v.Level * v.Bus * Master * (v.Outside ? outLevel : cabLevel) * (v.Ducks ? duck : 1f));
                v.Source.volume = vol;
                if (v.Filter != null) v.Filter.cutoffFrequency = v.Engine ? Mathf.Min(cutoff, _engineCutoff) : cutoff;
                if (!v.Loop || v.Source.clip == null) continue;
                bool audible = vol > 0.0015f;
                if (audible && !v.Source.isPlaying) v.Source.UnPause();
                else if (!audible && v.Source.isPlaying) v.Source.Pause();
            }
        }
    }
}
