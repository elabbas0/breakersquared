using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Central tyre inflation: applies <see cref="CtisSystem"/> to the six wheels. The tyre carries on from there:
    /// radial stiffness (so it squashes and the rim can bottom out), contact patch (grip and flotation on soft
    /// ground), rolling resistance and slip lag all follow pressure. Air for inflation comes from the brake reservoir.
    /// Keys: <c>,</c> steps to a lower-pressure mode, <c>.</c> to a higher one.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleCtis : MonoBehaviour
    {
        public VehicleCabin Cabin;
        [Tooltip("Nominal pressure comes from the tyre config; this only overrides it when above 0 (bar).")]
        public float NominalOverride;

        public CtisSystem System { get; private set; }

        private VehicleController _vehicle;
        private float _shownUntil;
        private float _reservoir = 8f;
        private static readonly string[] ModeNames = { "ROAD", "DIRT", "MUD", "SAND / SNOW" };

        private void Awake()
        {
            _vehicle = GetComponent<VehicleController>();
            if (Cabin == null) Cabin = GetComponent<VehicleCabin>();
            Debug.Log("[CTIS] ready. , or G = less air, . or H = more air (also Page Down / Page Up).", this);
        }

        private void EnsureSystem()
        {
            if (System != null || _vehicle == null || _vehicle.Sim == null) return;
            WheelSim[] w = _vehicle.Sim.Wheels;
            float nominal = NominalOverride > 0f ? NominalOverride : w[0].Tire.NominalPressure;
            System = new CtisSystem(w.Length, nominal);
        }

        /// <summary>Step the selector. +1 = more air, −1 = less.</summary>
        public void StepMode(int direction)
        {
            EnsureSystem();
            if (System == null) { Debug.LogWarning("[CTIS] No tyre system yet: the vehicle sim has not started.", this); return; }
            System.Step(direction);
            _shownUntil = Time.unscaledTime + 4f;
            Debug.Log($"[CTIS] mode {System.Mode}, target {System.Target:0.0} bar, tyre 0 at {System.Pressure[0]:0.00} bar.", this);
        }

        public void PunctureWheel(int wheel)
        {
            EnsureSystem();
            System?.Puncture(wheel);
            _shownUntil = Time.unscaledTime + 4f;
        }

        public void Repair() { System?.Repair(); }

        private void FixedUpdate()
        {
            EnsureSystem();
            if (System == null) return;
            if (Cabin != null) _reservoir = Cabin.Air.Pressure;
            System.Update(Time.fixedDeltaTime, ref _reservoir);
            if (Cabin != null) Cabin.Air.Pressure = _reservoir;

            WheelSim[] w = _vehicle.Sim.Wheels;
            for (int i = 0; i < w.Length; i++)
            {
                float r = System.Ratio(i);
                float soft = CtisSystem.Softness(w[i].Surface.RollingResistance);
                w[i].StiffnessScale = CtisSystem.StiffnessScale(r);
                w[i].PressureGripScale = CtisSystem.GripScale(r, soft);
                w[i].RollingScale = CtisSystem.RollingScale(r, soft);
                w[i].RelaxationScale = CtisSystem.RelaxationScale(r);
            }
            if (System.Active) _shownUntil = Mathf.Max(_shownUntil, Time.unscaledTime + 1.5f);
        }

        private void OnGUI()
        {
            if (System == null || Time.unscaledTime > _shownUntil) return;
            float fade = Mathf.Clamp01((_shownUntil - Time.unscaledTime) * 2f);
            const float w = 250f, h = 150f;
            var box = new Rect(24f, Screen.height - h - 24f, w, h);
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.Box(box, GUIContent.none);
            var title = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, w - 20f, 22f), $"CTIS   {ModeNames[(int)System.Mode]}   →  {System.Target:0.0} bar", title);

            // Tyre pressures, vehicle layout: front axle, middle axle, rear axle; left and right.
            for (int i = 0; i < System.WheelCount; i++)
            {
                int axle = i / 2, side = i % 2;
                float x = box.x + 18f + side * 118f, y = box.y + 36f + axle * 36f;
                float p = System.Pressure[i], ratio = p / System.Nominal;
                Color c = System.Punctured[i] ? Color.red : ratio < 0.3f ? new Color(1f, 0.55f, 0.1f) : Color.white;
                GUI.color = new Color(c.r, c.g, c.b, fade);
                GUI.Label(new Rect(x, y, 100f, 18f), $"{p:0.00} bar{(System.Punctured[i] ? "  FLAT" : "")}");
                GUI.color = new Color(0.25f, 0.25f, 0.25f, fade);
                GUI.DrawTexture(new Rect(x, y + 19f, 100f, 6f), Texture2D.whiteTexture);
                GUI.color = new Color(c.r, c.g, c.b, fade);
                GUI.DrawTexture(new Rect(x, y + 19f, 100f * Mathf.Clamp01(ratio), 6f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }
    }
}
