using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The working cab: gauges, tell-tales, switches, steering wheel, pedals, gear lever, parking-brake valve,
    /// stalks and wipers, plus the air-brake reservoir they report on. There is no HUD speedometer: the driver
    /// reads the instruments. Everything is found by name in the model (see the model README):
    /// bones <c>needle_*</c>, <c>steering_wheel</c>, <c>pedal_*</c>, <c>gear_lever</c>, <c>handbrake</c>,
    /// <c>stalk_*</c>, <c>wiper_*</c>; objects <c>tell_*</c> and <c>switch_*</c>.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class VehicleCabin : MonoBehaviour
    {
        public VehicleController Vehicle;
        public VehicleRig Rig;
        public VehicleElectrics Electrics;

        [Header("Controls latched by the driver")]
        [Tooltip("Parking-brake valve handle pulled.")]
        public bool ParkBrake = true;
        public bool Wipers;

        [Header("Air system")]
        [Tooltip("Reservoir pressure at start (bar). A truck parked overnight has usually lost most of it.")]
        public float InitialAirPressure = 7.0f;

        [Header("Instruments")]
        public float SpeedometerMaxKmh = 120f;
        public float TachometerMaxRpm = 3000f;
        [Range(0f, 1f)] public float FuelLevel = 0.72f;
        [Tooltip("Steering wheel turns lock to lock.")]
        public float SteeringWheelTurns = 4.5f;
        [Tooltip("Tell-tale luminance when lit (nits).")]
        public float TellTaleNits = 900f;
        public float DialBacklightNits = 14f;

        public PneumaticSystem Air { get; private set; }
        /// <summary>Coolant temperature (°C).</summary>
        public float Coolant { get; private set; } = 15f;
        /// <summary>Oil pressure (bar).</summary>
        public float OilPressure { get; private set; }
        /// <summary>True while the spring brakes hold the truck (handle pulled or not enough air).</summary>
        public bool ParkBrakeApplied => ParkBrake || (Air != null && Air.SpringBrakesOn);

        private sealed class Needle { public VehicleRig.Bone Bone; public float Sweep, Value, Shown; }
        private sealed class Tell { public Renderer Rend; public Color Color; public float Level; }
        private sealed class Switch { public Transform T; public Vector3 RestLocal; public float Level; }

        private readonly Dictionary<string, Needle> _needles = new Dictionary<string, Needle>(8);
        private readonly Dictionary<string, Tell> _tells = new Dictionary<string, Tell>(16);
        private readonly Dictionary<string, Switch> _switches = new Dictionary<string, Switch>(16);
        private VehicleRig.Bone _wheel, _lever, _hand, _stalkTurn, _stalkWiper, _wiperL, _wiperR, _pClutch, _pBrake, _pThrottle;
        private Renderer _dialFaces;
        private float _wiperPhase;
        private float _steerShown, _leverFore, _leverSide;
        private bool _ready;

        // Vehicle-frame directions from the model build, converted to Unity (x = −left, y = up, z = forward).
        private static readonly Vector3 ColumnAxis = new Vector3(0f, Mathf.Cos(24f * Mathf.Deg2Rad), -Mathf.Sin(24f * Mathf.Deg2Rad));
        private static readonly Vector3 ScreenNormal = new Vector3(0f, 0.342f, 0.940f);

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            if (Rig == null) Rig = GetComponent<VehicleRig>();
            if (Electrics == null) Electrics = GetComponent<VehicleElectrics>();
            Air = new PneumaticSystem(InitialAirPressure);
        }

        private void Start()
        {
            if (Rig == null || !Rig.Ready) { Debug.LogWarning($"{name}: VehicleCabin needs a ready VehicleRig.", this); enabled = false; return; }
            foreach (var (bone, sweep) in new[] { ("speed", 270f), ("tacho", 270f), ("fuel", 180f), ("coolant", 180f), ("oil", 180f), ("volt", 180f), ("air_front", 180f), ("air_rear", 180f) })
            {
                VehicleRig.Bone b = Rig.Bind("needle_" + bone);
                if (b != null) _needles[bone] = new Needle { Bone = b, Sweep = sweep };
            }
            _wheel = Rig.Bind("steering_wheel");
            _lever = Rig.Bind("gear_lever");
            _hand = Rig.Bind("handbrake");
            _stalkTurn = Rig.Bind("stalk_turn");
            _stalkWiper = Rig.Bind("stalk_wiper");
            _wiperL = Rig.Bind("wiper_L");
            _wiperR = Rig.Bind("wiper_R");
            _pClutch = Rig.Bind("pedal_clutch");
            _pBrake = Rig.Bind("pedal_brake");
            _pThrottle = Rig.Bind("pedal_throttle");

            Color red = new Color(1f, 0.05f, 0.03f), amber = new Color(1f, 0.5f, 0.05f), green = new Color(0.1f, 1f, 0.2f), blue = new Color(0.15f, 0.35f, 1f);
            var colors = new Dictionary<string, Color>
            {
                { "turn_left", green }, { "turn_right", green }, { "high_beam", blue }, { "lights", green }, { "diff_lock", amber }, { "low_range", amber },
                { "oil", red }, { "charge", red }, { "coolant", red }, { "air_front", red }, { "air_rear", red }, { "park_brake", red }, { "stop", red },
            };
            foreach (Transform t in Rig.Model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("tell_", StringComparison.Ordinal))
                {
                    string key = t.name.Substring(5);
                    Renderer r = t.GetComponent<Renderer>();
                    if (r != null && colors.TryGetValue(key, out Color c)) _tells[key] = new Tell { Rend = r, Color = c };
                }
                else if (t.name.StartsWith("switch_", StringComparison.Ordinal))
                    _switches[t.name.Substring(7)] = new Switch { T = t, RestLocal = t.localPosition };
                else if (t.name == "instrument_faces")
                    _dialFaces = t.GetComponent<Renderer>();
            }
            _ready = true;
        }

        private void FixedUpdate()
        {
            VehicleSim sim = Vehicle.Sim;
            if (sim == null) return;
            float dt = Time.fixedDeltaTime;
            bool running = sim.Engine.Running;
            Air.Step(dt, running, sim.EngineRpm, Vehicle.LastControls.Brake, ParkBrakeApplied);

            // Lumped coolant: warms towards the thermostat temperature under load, cools slowly when stopped.
            float load = running ? 0.35f + 0.65f * sim.Engine.EffectiveThrottle : 0f;
            float target = running ? 78f + 14f * load : 15f;
            Coolant += (target - Coolant) * dt / (running ? 160f : 900f);
            // Oil pressure follows engine speed, a little higher when cold.
            float oilTarget = running ? Mathf.Clamp(1.2f + sim.EngineRpm / 520f, 0f, 6.2f) * Mathf.Lerp(1.25f, 1f, Mathf.InverseLerp(15f, 80f, Coolant)) : 0f;
            OilPressure += (oilTarget - OilPressure) * (1f - Mathf.Exp(-dt / 0.5f));

            if (Electrics != null)
            {
                Electrics.BrakeLamps = Vehicle.Ignition && Vehicle.LastControls.Brake > 0.04f;
                Electrics.ReverseLamps = Vehicle.Ignition && sim.Transmission.Gear < 0;
            }
        }

        private void LateUpdate()
        {
            if (!_ready) return;
            VehicleSim sim = Vehicle.Sim;
            float dt = Time.deltaTime;
            bool key = Vehicle.Ignition;
            bool running = sim.Engine.Running;
            float volts = Electrics != null ? Electrics.Volts : 24f;

            // ---- gauges (electric ones fall to zero with the key off; the air gauges are mechanical)
            SetNeedle("speed", Mathf.Abs(Vehicle.SpeedKmh) / SpeedometerMaxKmh, dt, 6f);
            SetNeedle("tacho", sim.EngineRpm / TachometerMaxRpm, dt, 10f);
            SetNeedle("fuel", key ? FuelLevel : 0f, dt, 1.2f);
            SetNeedle("coolant", key ? Mathf.InverseLerp(40f, 120f, Coolant) : 0f, dt, 1.5f);
            SetNeedle("oil", OilPressure / 10f, dt, 6f);
            SetNeedle("volt", key ? Mathf.InverseLerp(16f, 32f, volts) : 0f, dt, 4f);
            SetNeedle("air_front", Air.Pressure / 10f, dt, 5f);
            SetNeedle("air_rear", Air.Pressure / 10f * 0.985f, dt, 5f);

            // ---- tell-tales
            if (Electrics != null)
            {
                SetTell("turn_left", Electrics.TurnLeftLit, dt);
                SetTell("turn_right", Electrics.TurnRightLit, dt);
                SetTell("high_beam", Electrics.Lights == LightSwitch.Low && Electrics.HighBeam, dt);
                SetTell("lights", Electrics.Lights != LightSwitch.Off, dt);
            }
            SetTell("diff_lock", key && Vehicle.DiffLock, dt);
            SetTell("low_range", key && Vehicle.Transfer == TransferMode.FourLow, dt);
            SetTell("oil", key && OilPressure < 1.0f, dt);
            SetTell("charge", key && !running, dt);
            SetTell("coolant", key && Coolant > 105f, dt);
            SetTell("air_front", key && Air.LowPressure, dt);
            SetTell("air_rear", key && Air.LowPressure, dt);
            SetTell("park_brake", key && ParkBrakeApplied, dt);
            SetTell("stop", key && Vehicle.LastControls.Brake > 0.04f, dt);
            if (_dialFaces != null && Electrics != null)
                Electrics.SetEmission(_dialFaces, new Color(1f, 0.86f, 0.62f) * (DialBacklightNits * Electrics.PanelLight));

            // ---- switches follow their state
            if (Electrics != null)
            {
                SetSwitch("lights", Electrics.Lights != LightSwitch.Off, dt);
                SetSwitch("fog", Electrics.Fog, dt);
                SetSwitch("drive_lamps", Electrics.DriveLamps, dt);
                SetSwitch("hazard", Electrics.Hazard, dt);
                SetSwitch("dome", Electrics.Dome, dt);
                SetSwitch("search", Electrics.Search, dt);
            }
            SetSwitch("wiper", Wipers, dt);
            SetSwitch("diff_lock", Vehicle.DiffLock, dt);
            SetSwitch("low_range", Vehicle.Transfer == TransferMode.FourLow, dt);
            SetSwitch("starter", Vehicle.LastControls.Starter, dt);

            // ---- hand and foot controls
            VehicleControls c = Vehicle.LastControls;
            _steerShown = Mathf.Lerp(_steerShown, Vehicle.SteerInput, 1f - Mathf.Exp(-dt * 12f));
            if (_wheel != null)
                Rig.ApplyCab(_wheel, VehicleRig.Pose.About(_wheel.RestPos, Quaternion.AngleAxis(_steerShown * SteeringWheelTurns * 180f, ColumnAxis)));
            Pedal(_pThrottle, c.Throttle, 20f);
            Pedal(_pBrake, c.Brake, 18f);
            Pedal(_pClutch, sim.Transmission.EffectiveClutchPedal, 22f);
            if (_hand != null)
                Rig.ApplyCab(_hand, VehicleRig.Pose.About(_hand.RestPos, Quaternion.AngleAxis(ParkBrake ? -38f : 0f, Vector3.right)));

            // Gear lever through an H gate: R/1 on the left plane, 2/3 in the middle, 4/5 on the right; odd gears and R... see plate.
            int gear = sim.Transmission.Gear;
            float fore = 0f, side = 0f;
            if (gear != 0 && !sim.Transmission.Shifting)
            {
                int slot = gear < 0 ? 0 : gear;          // 0 = R, 1..5
                side = slot <= 1 ? -1f : slot <= 3 ? 0f : 1f;
                fore = (slot % 2 == 0) ? 1f : -1f;       // R, 2, 4 forward; 1, 3, 5 back
            }
            float k = 1f - Mathf.Exp(-dt * 14f);
            _leverFore = Mathf.Lerp(_leverFore, fore, k);
            _leverSide = Mathf.Lerp(_leverSide, side, k);
            if (_lever != null)
                Rig.ApplyCab(_lever, VehicleRig.Pose.About(_lever.RestPos,
                    Quaternion.AngleAxis(_leverFore * 9f, Vector3.right) * Quaternion.AngleAxis(-_leverSide * 7f, Vector3.forward)));

            if (Electrics != null && _stalkTurn != null)
                Rig.ApplyCab(_stalkTurn, VehicleRig.Pose.About(_stalkTurn.RestPos, Quaternion.AngleAxis(Electrics.Turn * 10f, ColumnAxis)));
            if (_stalkWiper != null)
                Rig.ApplyCab(_stalkWiper, VehicleRig.Pose.About(_stalkWiper.RestPos, Quaternion.AngleAxis(Wipers ? -9f : 0f, ColumnAxis)));

            // ---- wipers: electric motor, so they slow with a tired battery and park at the bottom of the stroke
            bool wiping = Wipers && key;
            if (wiping || _wiperPhase > 0.001f)
            {
                _wiperPhase += dt * 0.75f * Mathf.Clamp(volts / 27f, 0.5f, 1.1f);
                if (_wiperPhase >= 1f) _wiperPhase = wiping ? _wiperPhase - 1f : 0f;
            }
            float sweep = 0.5f - 0.5f * Mathf.Cos(_wiperPhase * 2f * Mathf.PI);
            Quaternion wq = Quaternion.AngleAxis(sweep * 88f, ScreenNormal);
            if (_wiperL != null) Rig.ApplyCab(_wiperL, VehicleRig.Pose.About(_wiperL.RestPos, wq));
            if (_wiperR != null) Rig.ApplyCab(_wiperR, VehicleRig.Pose.About(_wiperR.RestPos, wq));
        }

        /// <summary>Current reading of a gauge, 0..1 of full scale (what the needle shows, including its lag).</summary>
        public float Reading(string gauge) => _needles.TryGetValue(gauge, out Needle n) ? n.Shown : 0f;

        private void SetNeedle(string name, float value, float dt, float speed)
        {
            if (!_needles.TryGetValue(name, out Needle n)) return;
            n.Value = Mathf.Clamp01(value);
            n.Shown = Mathf.Lerp(n.Shown, n.Value, 1f - Mathf.Exp(-dt * speed));
            // Clockwise as the driver sees it = negative about the vehicle's forward axis.
            Rig.ApplyCab(n.Bone, VehicleRig.Pose.About(n.Bone.RestPos, Quaternion.AngleAxis(-n.Sweep * n.Shown, Vector3.forward)));
        }

        private void SetTell(string name, bool lit, float dt)
        {
            if (!_tells.TryGetValue(name, out Tell t)) return;
            // Small 2 W bulbs: quick, but still a filament.
            t.Level = Mathf.MoveTowards(t.Level, lit ? 1f : 0f, dt / (lit ? 0.05f : 0.09f));
            if (Electrics != null) Electrics.SetEmission(t.Rend, t.Color * (TellTaleNits * t.Level * t.Level));
        }

        private void SetSwitch(string name, bool on, float dt)
        {
            if (!_switches.TryGetValue(name, out Switch s)) return;
            s.Level = Mathf.MoveTowards(s.Level, on ? 1f : 0f, dt / 0.06f);
            Transform parent = s.T.parent;
            Vector3 push = transform.forward * (0.005f * s.Level);          // pressed into the dash
            s.T.localPosition = s.RestLocal + (parent != null ? parent.InverseTransformVector(push) : push);
        }

        private void Pedal(VehicleRig.Bone b, float press, float degrees)
        {
            if (b != null) Rig.ApplyCab(b, VehicleRig.Pose.About(b.RestPos, Quaternion.AngleAxis(-Mathf.Clamp01(press) * degrees, Vector3.right)));
        }
    }
}
