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
            BreakerLog.Dev("[CTIS] ready. , or G = less air, . or H = more air (also Page Down / Page Up).", this);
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
            BreakerLog.Dev($"[CTIS] mode {System.Mode}, target {System.Target:0.0} bar, tyre 0 at {System.Pressure[0]:0.00} bar.", this);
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

        /// <summary>True for a few seconds after the mode is changed and while air is moving: the HUD shows the tyre panel then.</summary>
        public bool Showing => System != null && Time.unscaledTime <= _shownUntil;
        /// <summary>1 while showing, falling to 0 over the last half second.</summary>
        public float ShowFade => System == null ? 0f : Mathf.Clamp01((_shownUntil - Time.unscaledTime) * 2f);
    }
}
