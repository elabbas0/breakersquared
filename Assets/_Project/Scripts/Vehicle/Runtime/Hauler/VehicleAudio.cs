using System;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Every sound the truck makes, driven by what the simulation is doing rather than by the keys.
    /// <para>Engine: five recorded speeds, each closed-throttle and full-load. The mechanical (off-load) layers sit
    /// at the engine, the exhaust (on-load) layers at the tailpipe; both are cross-faded by crank speed and bent in
    /// pitch, so a lugging engine really drops below its idle note and a stall is heard coming.</para>
    /// <para>Around it: starter, first fires, run-down and stall shudder, turbo, air brakes and the governor
    /// blowing off, gearbox, tyres on hard ground and in mud, wind, the cab creaking on its mounts, relays,
    /// switches, wipers, the low-air buzzer and the door. From inside the cab the outside is muffled.</para>
    /// Clip fields are filled by the scene builder from <c>Assets/_Project/Audio/Vehicles/Hauler</c>
    /// (field <c>ParkBrakeApply</c> ⇄ <c>park_brake_apply.wav</c>); the clips come from
    /// <c>tools/audio/generate_hauler_audio.py</c>.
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

        [Header("Engine loops (same order as EngineRpm)")]
        public float[] EngineRpm = { 600f, 900f, 1300f, 1800f, 2400f };
        public AudioClip[] EngineOff = new AudioClip[5];
        public AudioClip[] EngineOn = new AudioClip[5];

        [Header("Engine one-shots and loops")]
        public AudioClip Starter;
        public AudioClip StarterEngage;
        public AudioClip EngineStart;
        public AudioClip EngineStop;
        public AudioClip EngineStall;
        public AudioClip Turbo;

        [Header("Air")]
        public AudioClip AirBrakeRelease;
        public AudioClip ParkBrakeApply;
        public AudioClip ParkBrakeRelease;
        public AudioClip GovernorPurge;
        public AudioClip CtisHiss;
        public AudioClip AirBuzzer;

        [Header("Driveline")]
        public AudioClip GearWhine;
        public AudioClip GearEngage;
        public AudioClip GearGrind;

        [Header("Chassis and cab")]
        public AudioClip CabCreak;
        public AudioClip CabRattle;
        public AudioClip SuspensionThump;
        public AudioClip TyreRoll;
        public AudioClip TyreMud;
        public AudioClip TyreScrub;
        public AudioClip Wind;
        public AudioClip RelayTick;
        public AudioClip RelayTock;
        public AudioClip SwitchClick;
        public AudioClip Wiper;
        public AudioClip DoorOpen;
        public AudioClip DoorClose;

        [Header("Mix")]
        [Range(0f, 1.5f)] public float Master = 1f;
        [Range(0f, 1.5f)] public float EngineVolume = 0.9f;
        [Range(0f, 1.5f)] public float ExhaustVolume = 1f;
        [Range(0f, 1.5f)] public float TyreVolume = 0.7f;
        [Range(0f, 1.5f)] public float CabVolume = 0.8f;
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
        }

        private Voice[] _off, _on;
        private Voice _starter, _turbo, _whine, _ctisHiss, _buzzer, _creak, _rattle, _roll, _mud, _scrub, _wind, _wiper;
        private Voice _shotEngine, _shotExhaust, _shotCab, _shotChassis;
        private readonly System.Collections.Generic.List<Voice> _all = new System.Collections.Generic.List<Voice>(40);
        private Transform _listener;
        private float _inside;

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
            int n = Mathf.Min(EngineRpm.Length, Mathf.Min(EngineOff.Length, EngineOn.Length));
            _off = new Voice[n];
            _on = new Voice[n];
            for (int i = 0; i < n; i++)
            {
                _off[i] = Loop("engine_off_" + i, EngineOff[i], EnginePosition, true, 2.5f, 160f);
                _on[i] = Loop("engine_on_" + i, EngineOn[i], ExhaustPosition, true, 3f, 260f);
            }
            _starter = Loop("starter", Starter, EnginePosition, true, 2f, 90f);
            _turbo = Loop("turbo", Turbo, EnginePosition, true, 1.5f, 70f);
            _whine = Loop("gear_whine", GearWhine, GearboxPosition, true, 1.5f, 60f);
            _ctisHiss = Loop("ctis_hiss", CtisHiss, GearboxPosition, true, 1.5f, 40f);
            _roll = Loop("tyre_roll", TyreRoll, new Vector3(0f, 0.4f, -2f), true, 3f, 90f);
            _mud = Loop("tyre_mud", TyreMud, new Vector3(0f, 0.4f, -2f), true, 3f, 70f);
            _scrub = Loop("tyre_scrub", TyreScrub, new Vector3(0f, 0.4f, -2f), true, 3f, 90f);
            _buzzer = Loop("air_buzzer", AirBuzzer, CabPosition, false, 0.6f, 12f);
            _creak = Loop("cab_creak", CabCreak, CabPosition, false, 0.8f, 18f);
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
            if (clip != null)
            {
                v.Source.time = UnityEngine.Random.value * clip.length * 0.9f;   // loops of one family must not line up
                v.Source.Play();
            }
            return v;
        }

        private Voice Shot(string name, Vector3 at, bool outside, float min, float max)
        {
            Voice v = Make(name, at, outside, min, max);
            v.Level = 1f;
            return v;
        }

        private static void Play(Voice v, AudioClip clip, float volume = 1f)
        {
            if (v != null && clip != null && volume > 0.01f) v.Source.PlayOneShot(clip, Mathf.Clamp01(volume));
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
            if (sim == null || _off == null) return;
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
            float rpmNorm = Mathf.InverseLerp(EngineRpm[0], EngineRpm[EngineRpm.Length - 1], rpm);
            float level = _firing * (0.55f + 0.45f * rpmNorm);
            float onGain = Mathf.Sqrt(Mathf.Clamp01(0.12f + 0.88f * _load)), offGain = Mathf.Sqrt(Mathf.Clamp01(1f - 0.8f * _load));

            int n = _off.Length, lo = 0;
            while (lo < n - 2 && rpm >= EngineRpm[lo + 1]) lo++;
            float t = Mathf.Clamp01(Mathf.Log(Mathf.Max(rpm, 1f) / EngineRpm[lo]) / Mathf.Log(EngineRpm[lo + 1] / EngineRpm[lo]));
            for (int i = 0; i < n; i++)
            {
                float w = i == lo ? Mathf.Cos(t * Mathf.PI * 0.5f) : i == lo + 1 ? Mathf.Sin(t * Mathf.PI * 0.5f) : 0f;
                float pitch = Mathf.Clamp(rpm / EngineRpm[i], 0.25f, 2.5f);
                _off[i].Source.pitch = pitch;
                _on[i].Source.pitch = pitch;
                _off[i].Level = w * level * offGain * EngineVolume;
                _on[i].Level = w * level * onGain * ExhaustVolume;
            }

            if (running && !_wasRunning) Play(_shotExhaust, EngineStart, 0.9f);
            if (!running && _wasRunning)
            {
                bool stalled = eng.StallCount != _lastStall;
                Play(_shotEngine, stalled ? EngineStall : EngineStop, stalled ? 1f : 0.8f);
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
                if (park != _wasPark) Play(_shotChassis, park ? ParkBrakeApply : ParkBrakeRelease, 0.9f);
                _wasPark = park;
                bool loading = Cabin.Air.Loading;
                if (_wasLoading && !loading && running) Play(_shotChassis, GovernorPurge, 0.9f);
                _wasLoading = loading;
                _buzzer.Level = Vehicle.Ignition && Cabin.Air.LowPressure ? 0.5f : 0f;
            }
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
            _roll.Level = contact * Mathf.Clamp01(tread / 14f) * (1f - 0.75f * mud) * TyreVolume;
            _roll.Source.pitch = Mathf.Clamp(0.55f + tread / 22f, 0.5f, 1.8f);
            _mud.Level = contact * mud * Mathf.Clamp01((tread + slip) / 3.5f) * TyreVolume;
            _mud.Source.pitch = Mathf.Clamp(0.75f + tread / 14f, 0.7f, 1.5f);
            _scrub.Level = contact * (1f - mud) * Mathf.Clamp01((slip - 0.6f) / 5f) * TyreVolume;
            _scrub.Source.pitch = Mathf.Clamp(0.8f + slip / 14f, 0.8f, 1.5f);
            _wind.Level = Mathf.Pow(Mathf.Clamp01((speed - 6f) / 22f), 1.5f) * 0.6f;

            // ---- cab
            float activity = CabMount != null ? CabMount.Activity : 0f, shake = CabMount != null ? CabMount.Shake : 0f;
            _creak.Level = Mathf.Lerp(_creak.Level, Mathf.Clamp01(activity * 1.6f) * CabVolume, 1f - Mathf.Exp(-dt * 6f));
            _creak.Source.pitch = 0.9f + 0.25f * activity;
            float idleShake = _firing * Mathf.Clamp01(1.5f - rpm / 600f) * 0.5f;       // a lumpy idle shakes everything loose
            _rattle.Level = Mathf.Lerp(_rattle.Level, Mathf.Clamp01(shake * 1.3f + idleShake + Mathf.Clamp01(tread / 30f) * 0.15f) * CabVolume, 1f - Mathf.Exp(-dt * 10f));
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
            _wiper.Level = Cabin != null && Cabin.Wipers && Vehicle.Ignition ? 0.5f : 0f;
            _wiper.Source.pitch = 1.05f;

            if (Driver != null && Driver.Occupied != _wasOccupied)
            {
                Play(_shotCab, DoorOpen, 0.9f);
                _doorCloseAt = Time.time + 0.55f;
                _wasOccupied = Driver.Occupied;
            }
            if (_doorCloseAt > 0f && Time.time >= _doorCloseAt) { Play(_shotCab, DoorClose, 1f); _doorCloseAt = -1f; }

            // ---- mix: outside sounds are muffled from the seat, cab sounds are faint from outside
            float cutoff = Mathf.Lerp(22000f, InsideCutoff, _inside);
            float outLevel = Mathf.Lerp(1f, InsideLevel, _inside), cabLevel = Mathf.Lerp(0.2f, 1f, _inside);
            for (int i = 0; i < _all.Count; i++)
            {
                Voice v = _all[i];
                v.Source.volume = Mathf.Clamp01(v.Level * Master * (v.Outside ? outLevel : cabLevel));
                if (v.Filter != null) v.Filter.cutoffFrequency = cutoff;
            }
        }
    }
}
