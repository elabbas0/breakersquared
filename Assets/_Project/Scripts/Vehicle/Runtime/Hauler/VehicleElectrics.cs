using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    public enum LightSwitch { Off = 0, Park = 1, Low = 2 }

    /// <summary>
    /// 24 V electrics of the truck: battery/alternator voltage, the lamp circuits and the flasher.
    /// Every lamp is a tungsten filament (<see cref="LampFilament"/>), so nothing snaps on or off: lamps swell
    /// and fade, go yellow and dim while the starter drags the battery down, and brighten once the alternator
    /// charges. Lamps are found in the model by name: <c>lens_&lt;id&gt;</c> (glass) and <c>bulb_&lt;id&gt;</c>
    /// (filament); the id's prefix selects the circuit (low, high, fog, drive, park, turn_F/R + L/R, side_F,
    /// stop, reverse, marker_*, search, dome).
    /// </summary>
    [DefaultExecutionOrder(65)]
    public sealed class VehicleElectrics : MonoBehaviour
    {
        public VehicleController Vehicle;
        public Transform Model;

        [Header("Switches")]
        public LightSwitch Lights = LightSwitch.Off;
        public bool HighBeam;
        public bool Fog;
        public bool DriveLamps;
        public bool Dome;
        public bool Search;
        public bool Hazard;
        [Tooltip("−1 = left indicator, +1 = right, 0 = off.")]
        public int Turn;
        public bool BrakeLamps;
        public bool ReverseLamps;

        [Header("Supply")]
        public float BatteryVolts = 24.6f;
        public float ChargingVolts = 27.8f;
        public float CrankingVolts = 18.5f;
        public float RatedVolts = 27f;

        [Header("Output (candela at rated voltage)")]
        public float LowBeamCandela = 14000f;
        public float HighBeamCandela = 38000f;
        public float FogCandela = 6000f;
        public float SignalCandela = 180f;
        public float MarkerCandela = 25f;
        [Tooltip("Emissive luminance of a filament at rated voltage (nits).")]
        public float FilamentNits = 60000f;
        [Tooltip("Emissive luminance of a lit lens at rated voltage (nits).")]
        public float LensNits = 2500f;

        /// <summary>Supply voltage right now (V).</summary>
        public float Volts { get; private set; }
        public bool TurnLeftLit { get; private set; }
        public bool TurnRightLit { get; private set; }
        /// <summary>Flasher relay state, for the click and the tell-tale.</summary>
        public bool FlasherOn => _flasher.On;
        /// <summary>Relative output (0..1) of the instrument lighting circuit.</summary>
        public float PanelLight { get; private set; }

        private enum Circuit { Low, High, Fog, Drive, Park, TurnL, TurnR, Stop, Tail, Reverse, Marker, Search, Dome, Panel, Count }

        private sealed class Lamp
        {
            public Renderer Lens, Bulb;
            public Light Light;
            public Circuit A, B;        // B = second filament in the same lamp (stop/tail), or A again
            public float WeightB;
            public float Candela;
            public Color Tint;
        }

        private readonly LampFilament[] _fil = new LampFilament[(int)Circuit.Count];
        private readonly bool[] _on = new bool[(int)Circuit.Count];
        private readonly List<Lamp> _lamps = new List<Lamp>(48);
        private Flasher _flasher;
        private MaterialPropertyBlock _block;
        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        // Big headlamp filaments are slow, small signal bulbs quick (seconds to ~63 %).
        private static readonly float[] Rise = { 0.16f, 0.16f, 0.14f, 0.16f, 0.07f, 0.09f, 0.09f, 0.09f, 0.07f, 0.09f, 0.07f, 0.16f, 0.07f, 0.06f };
        private static readonly float[] Fall = { 0.30f, 0.30f, 0.26f, 0.30f, 0.14f, 0.17f, 0.17f, 0.17f, 0.14f, 0.17f, 0.14f, 0.30f, 0.14f, 0.12f };

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            _block = new MaterialPropertyBlock();
            Volts = BatteryVolts;
        }

        private void Start()
        {
            if (Model == null) { enabled = false; return; }
            var byName = new Dictionary<string, Transform>(256);
            foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
                if ((t.name.StartsWith("lens_", StringComparison.Ordinal) || t.name.StartsWith("bulb_", StringComparison.Ordinal)) && !byName.ContainsKey(t.name))
                    byName.Add(t.name, t);

            foreach (KeyValuePair<string, Transform> kv in byName)
            {
                if (!kv.Key.StartsWith("lens_", StringComparison.Ordinal)) continue;
                string id = kv.Key.Substring(5);
                if (!Classify(id, out Circuit a, out Circuit b, out float wb, out float cd, out Color tint, out bool spot, out Vector3 facing)) continue;
                var lamp = new Lamp { Lens = kv.Value.GetComponent<Renderer>(), A = a, B = b, WeightB = wb, Candela = cd, Tint = tint };
                if (byName.TryGetValue("bulb_" + id, out Transform bulb)) lamp.Bulb = bulb.GetComponent<Renderer>();

                // A real light at the lens. Headlamps are spots with a cut-off; the rest are small point lights.
                Bounds bounds = lamp.Lens != null ? lamp.Lens.bounds : new Bounds(kv.Value.position, Vector3.zero);
                var go = new GameObject("light_" + id);
                go.transform.SetParent(kv.Value.parent != null ? kv.Value.parent : kv.Value, true);
                Vector3 dir = transform.TransformDirection(facing);
                go.transform.SetPositionAndRotation(bounds.center + dir * 0.03f, Quaternion.LookRotation(dir, transform.up));
                Light l = go.AddComponent<Light>();
                l.type = spot ? LightType.Spot : LightType.Point;
                l.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
                l.color = tint;
                l.intensity = 0f;
                l.enabled = false;
                if (spot)
                {
                    bool high = a == Circuit.High || a == Circuit.Drive || a == Circuit.Search;
                    l.spotAngle = high ? 34f : 72f;
                    l.innerSpotAngle = high ? 12f : 40f;
                    l.range = high ? 220f : 70f;
                    l.shadows = a == Circuit.Low ? LightShadows.Soft : LightShadows.None;
                    // Dipped beam points down at the road, main beam straight ahead.
                    if (!high) go.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(4f, transform.right) * dir, transform.up);
                }
                else
                {
                    l.range = a == Circuit.Dome ? 3.5f : 6f;
                    l.shadows = LightShadows.None;
                }
                lamp.Light = l;
                _lamps.Add(lamp);
            }
            if (_lamps.Count == 0) Debug.LogWarning($"{name}: no lens_* objects found under {Model.name}; lamps will not light.", this);
        }

        private bool Classify(string id, out Circuit a, out Circuit b, out float weightB, out float candela, out Color tint, out bool spot, out Vector3 facing)
        {
            Color amber = new Color(1f, 0.55f, 0.08f), red = new Color(1f, 0.06f, 0.03f), white = Color.white;
            a = b = Circuit.Marker; weightB = 0f; candela = MarkerCandela; tint = white; spot = false; facing = Vector3.forward;
            bool right = id.EndsWith("R", StringComparison.Ordinal);
            if (id.StartsWith("low_", StringComparison.Ordinal)) { a = b = Circuit.Low; candela = LowBeamCandela; spot = true; }
            else if (id.StartsWith("high_", StringComparison.Ordinal)) { a = b = Circuit.High; candela = HighBeamCandela; spot = true; }
            else if (id.StartsWith("fog_", StringComparison.Ordinal)) { a = b = Circuit.Fog; candela = FogCandela; spot = true; tint = new Color(1f, 0.93f, 0.7f); }
            else if (id.StartsWith("drive_", StringComparison.Ordinal)) { a = b = Circuit.Drive; candela = HighBeamCandela * 0.8f; spot = true; }
            else if (id.StartsWith("park_", StringComparison.Ordinal)) { a = b = Circuit.Park; candela = MarkerCandela * 2f; }
            else if (id.StartsWith("turn_F", StringComparison.Ordinal) || id.StartsWith("side_F", StringComparison.Ordinal))
            { a = b = right ? Circuit.TurnR : Circuit.TurnL; candela = SignalCandela; tint = amber; facing = id.StartsWith("side", StringComparison.Ordinal) ? (right ? Vector3.right : Vector3.left) : Vector3.forward; }
            else if (id.StartsWith("turn_R", StringComparison.Ordinal)) { a = b = right ? Circuit.TurnR : Circuit.TurnL; candela = SignalCandela; tint = amber; facing = Vector3.back; }
            else if (id.StartsWith("stop_", StringComparison.Ordinal)) { a = Circuit.Stop; b = Circuit.Tail; weightB = 0.12f; candela = SignalCandela; tint = red; facing = Vector3.back; }
            else if (id.StartsWith("reverse_", StringComparison.Ordinal)) { a = b = Circuit.Reverse; candela = SignalCandela * 1.5f; facing = Vector3.back; }
            else if (id.StartsWith("marker_side", StringComparison.Ordinal)) { tint = amber; facing = right ? Vector3.right : Vector3.left; }
            else if (id.StartsWith("marker_", StringComparison.Ordinal)) { tint = amber; facing = Vector3.up; }
            else if (id == "search") { a = b = Circuit.Search; candela = HighBeamCandela * 0.6f; spot = true; }
            else if (id == "dome") { a = b = Circuit.Dome; candela = 40f; tint = new Color(1f, 0.92f, 0.75f); facing = Vector3.down; }
            else return false;
            return true;
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            VehicleSim sim = Vehicle != null ? Vehicle.Sim : null;
            bool running = sim != null && sim.Engine.Running;
            bool cranking = sim != null && !running && Vehicle.Ignition && Vehicle.LastControls.Starter;

            bool sidelights = Lights != LightSwitch.Off;
            bool dipped = Lights == LightSwitch.Low;
            _on[(int)Circuit.Low] = dipped && !HighBeam;
            _on[(int)Circuit.High] = dipped && HighBeam;
            _on[(int)Circuit.Fog] = sidelights && Fog;
            _on[(int)Circuit.Drive] = dipped && HighBeam && DriveLamps;
            _on[(int)Circuit.Park] = sidelights;
            _on[(int)Circuit.Tail] = sidelights;
            _on[(int)Circuit.Marker] = sidelights;
            _on[(int)Circuit.Panel] = sidelights;
            _on[(int)Circuit.Stop] = BrakeLamps;
            _on[(int)Circuit.Reverse] = ReverseLamps;
            _on[(int)Circuit.Search] = Search;
            _on[(int)Circuit.Dome] = Dome;

            _flasher.Step(dt, Hazard || Turn != 0);
            _on[(int)Circuit.TurnL] = _flasher.On && (Hazard || Turn < 0);
            _on[(int)Circuit.TurnR] = _flasher.On && (Hazard || Turn > 0);
            TurnLeftLit = _on[(int)Circuit.TurnL];
            TurnRightLit = _on[(int)Circuit.TurnR];

            // Supply: alternator when running, battery otherwise (sagging with load), starter drags it right down.
            float load = 0f;
            for (int c = 0; c < (int)Circuit.Count; c++) if (_on[c]) load += c <= (int)Circuit.Drive ? 1f : 0.15f;
            float target = cranking ? CrankingVolts : running ? ChargingVolts - 0.08f * load : BatteryVolts - 0.22f * load;
            Volts += (target - Volts) * (1f - Mathf.Exp(-dt / 0.12f));

            float ratio = Volts / RatedVolts;
            for (int c = 0; c < (int)Circuit.Count; c++)
                _fil[c].Step(dt, _on[c], ratio, Rise[c], Fall[c]);
            PanelLight = _fil[(int)Circuit.Panel].Output;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _lamps.Count; i++)
            {
                Lamp lamp = _lamps[i];
                LampFilament fa = _fil[(int)lamp.A], fb = _fil[(int)lamp.B];
                float output = Mathf.Max(fa.Output, fb.Output * lamp.WeightB);
                float kelvin = fa.Output >= fb.Output * lamp.WeightB ? fa.Kelvin : fb.Kelvin;
                LampFilament.KelvinToRgb(kelvin, out float r, out float g, out float b);
                Color glow = new Color(r * lamp.Tint.r, g * lamp.Tint.g, b * lamp.Tint.b, 1f);

                if (lamp.Light != null)
                {
                    bool lit = output > 0.002f;
                    if (lamp.Light.enabled != lit) lamp.Light.enabled = lit;
                    if (lit)
                    {
                        lamp.Light.intensity = lamp.Candela * output;
                        lamp.Light.color = glow;
                    }
                }
                SetEmission(lamp.Bulb, glow * (FilamentNits * output));
                SetEmission(lamp.Lens, glow * (LensNits * output));
            }
        }

        /// <summary>Set the emissive colour (HDR, nits in HDRP) of every material slot of a renderer.</summary>
        public void SetEmission(Renderer rend, Color emissive)
        {
            if (rend == null) return;
            rend.GetPropertyBlock(_block);
            _block.SetColor(EmissiveId, emissive);
            _block.SetColor(EmissionId, emissive);
            rend.SetPropertyBlock(_block);
        }
    }
}
