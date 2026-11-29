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
        [Tooltip("Peak of the dipped-beam hot spot. The beam pattern spreads it: most of the cone gets far less.")]
        public float LowBeamCandela = 5500f;
        [Tooltip("Peak of the main-beam hot spot.")]
        public float HighBeamCandela = 18000f;
        public float FogCandela = 2500f;
        [Tooltip("A bare 21 W signal bulb.")]
        public float SignalCandela = 26f;
        [Tooltip("A bare 5 W marker bulb.")]
        public float MarkerCandela = 4f;
        [Tooltip("Emissive luminance of a headlamp filament at rated voltage (nits).")]
        public float FilamentNits = 18000f;
        [Tooltip("Emissive luminance of a lit headlamp lens at rated voltage (nits). Signal and marker lenses are dimmer.")]
        public float LensNits = 1100f;
        [Tooltip("Colour temperature the eye is adapted to (K). Lower = the lamps look whiter, higher = yellower.")]
        public float WhitePointKelvin = 4300f;
        [Tooltip("Additive sprite drawn at each lit lamp: the bulb's glare (HDRP/Unlit, additive, lamp_glare.png). None = no glare.")]
        public Material GlareMaterial;
        [Tooltip("Glare brightness relative to the lit lens.")]
        public float GlareGain = 1.6f;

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
            public Renderer Lens, Bulb, Glare;
            public Vector3 Facing;      // world direction the lamp shines in, in its parent's space
            public float Size;
            public bool Spot;
            public Light Light;
            public Circuit A, B;        // B = second filament in the same lamp (stop/tail), or A again
            public float WeightB;
            public float Candela;
            public float Glow;          // lens and filament brightness relative to a headlamp
            public Color Tint;
        }

        private readonly LampFilament[] _fil = new LampFilament[(int)Circuit.Count];
        private readonly bool[] _on = new bool[(int)Circuit.Count];
        private readonly List<Lamp> _lamps = new List<Lamp>(48);
        private Flasher _flasher;
        private MaterialPropertyBlock _block;
        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        private static Mesh _quad;
        private Camera _cam;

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
                lamp.Glow = spot ? 1f : a == Circuit.Marker || a == Circuit.Park ? 0.10f : a == Circuit.Dome ? 0.18f : 0.32f;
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
                    // The reflector and the fluted glass make the beam, not the cone: a wide cone carries the pattern.
                    bool fog = a == Circuit.Fog;
                    l.spotAngle = high ? 46f : fog ? 110f : 84f;
                    l.innerSpotAngle = l.spotAngle * 0.9f;
                    l.range = high ? 180f : fog ? 30f : 65f;
                    l.cookie = BeamPattern(high ? 1 : fog ? 2 : 0);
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
                lamp.Spot = spot;
                lamp.Size = Mathf.Max(0.05f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
                lamp.Facing = go.transform.parent.InverseTransformDirection(dir);
                PlanarUv(lamp.Lens, dir);
                if (GlareMaterial != null)
                {
                    var glare = new GameObject("glare_" + id);
                    glare.transform.SetParent(go.transform.parent, true);
                    glare.transform.position = bounds.center + dir * 0.025f;
                    glare.AddComponent<MeshFilter>().sharedMesh = Quad();
                    var mr = glare.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = GlareMaterial;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.enabled = false;
                    lamp.Glare = mr;
                }
                _lamps.Add(lamp);
            }
            if (_lamps.Count == 0) Debug.LogWarning($"{name}: no lens_* objects found under {Model.name}; lamps will not light.", this);
        }

        private static Mesh Quad()
        {
            if (_quad != null) return _quad;
            _quad = new Mesh { name = "LampGlareQuad" };
            _quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            _quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.RecalculateNormals();
            _quad.RecalculateBounds();
            return _quad;
        }

        /// <summary>
        /// The lens meshes come without texture coordinates. Lay each one flat along the way it shines, 0..1 across its
        /// own outline, so the pressed-glass normal map and the hot-spot mask sit centred on every lamp.
        /// </summary>
        private void PlanarUv(Renderer lens, Vector3 worldFacing)
        {
            if (lens == null) return;
            var mf = lens.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            Mesh m = Instantiate(mf.sharedMesh);
            m.name = mf.sharedMesh.name + "_uv";
            Transform t = lens.transform;
            Vector3 n = t.InverseTransformDirection(worldFacing).normalized, up = t.InverseTransformDirection(transform.up).normalized;
            Vector3 u = Vector3.Cross(up, n);
            if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(t.InverseTransformDirection(transform.forward), n);      // a lamp that shines straight up or down
            u.Normalize();
            Vector3 v = Vector3.Cross(n, u);
            Vector3[] verts = m.vertices;
            var uv = new Vector2[verts.Length];
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float a = Vector3.Dot(verts[i], u), b = Vector3.Dot(verts[i], v);
                uv[i] = new Vector2(a, b);
                u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); v0 = Mathf.Min(v0, b); v1 = Mathf.Max(v1, b);
            }
            float su = 1f / Mathf.Max(1e-5f, u1 - u0), sv = 1f / Mathf.Max(1e-5f, v1 - v0);
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((uv[i].x - u0) * su, (uv[i].y - v0) * sv);
            m.uv = uv;
            m.RecalculateTangents();
            mf.sharedMesh = m;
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
            else if (id.StartsWith("stop_", StringComparison.Ordinal)) { a = Circuit.Stop; b = Circuit.Tail; weightB = 0.14f; candela = SignalCandela * 0.8f; tint = red; facing = Vector3.back; }
            else if (id.StartsWith("reverse_", StringComparison.Ordinal)) { a = b = Circuit.Reverse; candela = SignalCandela * 1.5f; facing = Vector3.back; }
            else if (id.StartsWith("marker_side", StringComparison.Ordinal)) { tint = amber; facing = right ? Vector3.right : Vector3.left; }
            else if (id.StartsWith("marker_", StringComparison.Ordinal)) { tint = amber; facing = Vector3.up; }
            else if (id == "search") { a = b = Circuit.Search; candela = HighBeamCandela * 0.6f; spot = true; }
            else if (id == "dome") { a = b = Circuit.Dome; candela = 6f; tint = new Color(1f, 0.92f, 0.75f); facing = Vector3.down; }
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

        private float _whiteG = 1f, _whiteB = 1f;
        private static readonly Texture2D[] Patterns = new Texture2D[3];

        /// <summary>
        /// Beam pattern of a reflector lamp behind fluted glass, as a light cookie. 0 = dipped: a flat band with a
        /// soft cut-off at the horizon and a hot spot just under it; 1 = main: a round hot spot in a wide halo;
        /// 2 = fog: a very wide, very flat band. None has a hard edge and all are streaked by the lens flutes.
        /// </summary>
        private static Texture2D BeamPattern(int kind)
        {
            if (Patterns[kind] != null) return Patterns[kind];
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGB24, true, true)
            {
                name = kind == 0 ? "BeamDipped" : kind == 1 ? "BeamMain" : "BeamFog",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;       // −1..1, v up
                    float e;
                    if (kind == 1)
                    {
                        float r2 = u * u + v * v * 1.6f;
                        e = Mathf.Exp(-r2 / 0.012f) + 0.30f * Mathf.Exp(-r2 / 0.09f) + 0.07f * Mathf.Exp(-r2 / 0.5f);
                    }
                    else
                    {
                        float cut = kind == 0 ? 0.07f : 0.02f;                               // the lamp is aimed down: horizon sits above centre
                        float soft = kind == 0 ? 0.045f : 0.07f;
                        float below = 1f / (1f + Mathf.Exp((v - cut) / soft));               // soft cut-off, no line
                        float width = kind == 0 ? 0.55f : 1.4f;
                        float depth = kind == 0 ? 0.30f : 0.22f;
                        float bandShape = Mathf.Exp(-u * u / width) * Mathf.Exp(-Mathf.Pow(Mathf.Max(0f, cut - v), 2f) / depth);
                        float hot = kind == 0 ? Mathf.Exp(-((u - 0.06f) * (u - 0.06f) / 0.035f + (v - cut + 0.09f) * (v - cut + 0.09f) / 0.008f)) : 0f;
                        e = (0.34f * bandShape + hot) * below + 0.035f * Mathf.Exp(-(u * u + v * v) / 0.6f);   // a little stray light above
                    }
                    // Lens flutes smear the filament image sideways into faint vertical streaks.
                    e *= 0.88f + 0.12f * Mathf.Sin(u * 58f) * Mathf.Sin(u * 13f + 1f);
                    // Fade to nothing before the edge of the cone, so the cone itself is never seen.
                    float edge = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) / 0.12f);
                    byte c = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(e) * edge * edge);
                    px[y * n + x] = new Color32(c, c, c, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            Patterns[kind] = tex;
            return tex;
        }

        private void LateUpdate()
        {
            LampFilament.KelvinToRgb(Mathf.Clamp(WhitePointKelvin, 2500f, 6500f), out _, out _whiteG, out _whiteB);
            for (int i = 0; i < _lamps.Count; i++)
            {
                Lamp lamp = _lamps[i];
                LampFilament fa = _fil[(int)lamp.A], fb = _fil[(int)lamp.B];
                float output = Mathf.Max(fa.Output, fb.Output * lamp.WeightB);
                float kelvin = fa.Output >= fb.Output * lamp.WeightB ? fa.Kelvin : fb.Kelvin;
                LampFilament.KelvinToRgb(kelvin, out float r, out float g, out float b);
                // Seen by an eye (or camera) adapted to WhitePointKelvin: warm yellow-white, not orange.
                g = Mathf.Min(1f, g / _whiteG);
                b = Mathf.Min(1f, b / _whiteB);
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
                SetEmission(lamp.Bulb, glow * (FilamentNits * lamp.Glow * output));
                SetEmission(lamp.Lens, glow * (LensNits * lamp.Glow * output));

                // The bulb's glare: strongest looking into the lamp, gone from behind it. It grows with brightness,
                // which is what tells a 55 W headlamp from a 5 W marker at a glance.
                if (lamp.Glare == null) continue;
                if (_cam == null) _cam = Camera.main;
                Transform gt = lamp.Glare.transform;
                float view = 0f;
                Vector3 toCam = Vector3.zero;
                if (_cam != null && output > 0.004f)
                {
                    toCam = _cam.transform.position - gt.position;
                    float dist = toCam.magnitude;
                    Vector3 facing = gt.parent.TransformDirection(lamp.Facing);
                    float d = dist > 1e-3f ? Vector3.Dot(toCam / dist, facing) : 0f;
                    view = d <= 0f ? 0f : Mathf.Pow(d, lamp.Spot ? 1.6f : 0.6f);
                }
                float strength = output * view;
                bool show = strength > 0.01f;
                if (lamp.Glare.enabled != show) lamp.Glare.enabled = show;
                if (!show) continue;
                gt.rotation = Quaternion.LookRotation(-toCam, _cam.transform.up);
                gt.localScale = Vector3.one * (lamp.Size * (1.1f + (lamp.Spot ? 3.2f : 1.6f) * strength));
                lamp.Glare.GetPropertyBlock(_block);
                _block.SetColor(UnlitColorId, glow * (LensNits * GlareGain * lamp.Glow * strength));
                lamp.Glare.SetPropertyBlock(_block);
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
