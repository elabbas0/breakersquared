using System.Collections.Generic;
using Breaker.Net;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>Diesel in the tank. Burnt by the work the engine is doing; with none left the engine gets no fuel and stops.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleFuel : MonoBehaviour
    {
        [Tooltip("Tank size (L). 0 = sized from the truck's weight at start.")]
        public float Capacity;
        public float Litres = -1f;
        [Tooltip("Litres an hour at tick-over, and at full load and full revs, per tonne of truck.")]
        public Vector2 BurnPerTonne = new Vector2(0.35f, 6.5f);

        public float Share => Capacity > 0f ? Mathf.Clamp01(Litres / Capacity) : 0f;
        private VehicleController _vehicle;
        private float _tonnes = 1f;

        private void Start()
        {
            _vehicle = GetComponent<VehicleController>();
            _tonnes = _vehicle.Body != null ? Mathf.Max(1f, _vehicle.Body.mass / 1000f) : 5f;
            if (Capacity <= 0f) Capacity = Mathf.Round(50f + 30f * _tonnes);
            if (Litres < 0f) Litres = Capacity * 0.6f;
        }

        public float Fill(float litres)
        {
            float put = Mathf.Min(litres, Capacity - Litres);
            Litres += Mathf.Max(0f, put);
            return Mathf.Max(0f, put);
        }

        private void FixedUpdate()
        {
            VehicleSim sim = _vehicle.Sim;
            if (sim == null) return;
            if (sim.Engine.Running)
            {
                float work = Mathf.Clamp01(sim.Engine.EffectiveThrottle) * Mathf.Clamp01(sim.EngineRpm / 2400f);
                Litres = Mathf.Max(0f, Litres - Mathf.Lerp(BurnPerTonne.x, BurnPerTonne.y, work) * _tonnes / 3600f * Time.fixedDeltaTime);
            }
            _vehicle.FuelStarved = Litres <= 0f;
        }
    }
}
