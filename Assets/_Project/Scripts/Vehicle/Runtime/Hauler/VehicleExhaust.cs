using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Diesel exhaust plume. What comes out of the pipe follows the engine: thin grey at idle, a pulse per firing
    /// stroke when it is ticking over, blue-white haze while it is cold or being cranked, and a black cloud when the
    /// pedal goes down faster than the turbo can follow or the engine is lugged at low revs. A stall or a shut-down
    /// leaves one last puff. Puffs leave at gas speed, inherit the truck's motion, then slow, rise and spread.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(85)]
    public sealed class VehicleExhaust : MonoBehaviour
    {
        public VehicleController Vehicle;
        [Tooltip("Transparent, lit, soft-blob material (made by the scene builder).")]
        public Material SmokeMaterial;
        [Tooltip("Tailpipe mouth, vehicle space.")]
        public Vector3 Outlet = new Vector3(1.02f, 0.70f, 0.76f);
        [Tooltip("Direction the gas leaves, vehicle space.")]
        public Vector3 Direction = new Vector3(0.9f, -0.35f, -0.2f);

        [Header("Look")]
        public Color CleanSmoke = new Color(0.62f, 0.63f, 0.66f);
        public Color ColdSmoke = new Color(0.80f, 0.83f, 0.90f);
        public Color Soot = new Color(0.035f, 0.035f, 0.04f);
        [Range(0f, 2f)] public float Density = 1f;
        [Tooltip("Seconds for a cold engine to stop hazing.")]
        public float WarmUpTime = 40f;

        private ParticleSystem _ps;
        private float _emit, _soot, _cold = 1f, _lastThrottle, _phase;
        private bool _wasRunning;
        private float _ranFor;

        private void Awake() { if (Vehicle == null) Vehicle = GetComponent<VehicleController>(); }

        private void Start()
        {
            var go = new GameObject("ExhaustSmoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Outlet;
            _ps = go.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startLifetime = 3f;
            main.startSize = 0.1f;
            main.gravityModifier = -0.035f;              // hot gas rises
            main.maxParticles = 900;
            ParticleSystem.EmissionModule em = _ps.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = _ps.shape;
            shape.enabled = false;

            ParticleSystem.SizeOverLifetimeModule size = _ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.07f, 0f, 3.2f), new Keyframe(0.25f, 0.5f, 1.1f, 1.1f), new Keyframe(1f, 1f, 0.4f, 0f)));

            ParticleSystem.ColorOverLifetimeModule col = _ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.45f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = _ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 0.35f;                           // the jet stalls in still air within a metre or two
            lim.dampen = 0.09f;

            ParticleSystem.NoiseModule noise = _ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.45f;
            noise.scrollSpeed = 0.3f;
            noise.damping = true;

            ParticleSystem.RotationOverLifetimeModule rot = _ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sortMode = ParticleSystemSortMode.Distance;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = true;
            if (SmokeMaterial != null) rend.sharedMaterial = SmokeMaterial;
            else Debug.LogWarning($"{name}: VehicleExhaust has no smoke material; the plume will not draw.", this);
            _ps.Play();

            VehicleSim sim = Vehicle.Sim;
            _wasRunning = sim != null && sim.Engine.Running;
            if (_wasRunning) { _cold = 0.4f; }
        }

        private void LateUpdate()
        {
            VehicleSim sim = Vehicle != null ? Vehicle.Sim : null;
            if (sim == null || _ps == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            EngineSim eng = sim.Engine;
            bool running = eng.Running;
            bool cranking = !running && Vehicle.Ignition && Vehicle.LastControls.Starter;
            float rpm = Mathf.Max(0f, sim.EngineRpm);
            float rpmNorm = Mathf.Clamp01(rpm / 2400f);
            float throttle = running ? Mathf.Clamp01(eng.EffectiveThrottle) : 0f;

            // Soot: fuel the air cannot burn. A stab of the pedal before the turbo spools, or full fuel at low revs.
            float stab = Mathf.Max(0f, (throttle - _lastThrottle) / dt);
            _lastThrottle = throttle;
            float lug = throttle * Mathf.Clamp01((1250f - rpm) / 600f);
            _soot = Mathf.Clamp01(_soot + stab * 0.22f * dt * 8f + lug * dt * 2.2f);
            _soot = Mathf.MoveTowards(_soot, 0.12f * throttle, dt * 0.55f);

            if (running) { _ranFor += dt; _cold = Mathf.MoveTowards(_cold, 0f, dt / Mathf.Max(1f, WarmUpTime)); }
            else _cold = Mathf.MoveTowards(_cold, 1f, dt / 600f);            // it takes a long while to go cold again

            Transform root = transform;
            Vector3 pos = root.TransformPoint(Outlet);
            Vector3 dir = root.TransformDirection(Direction.normalized);
            Vector3 carried = Vehicle.Body != null ? Vehicle.Body.GetPointVelocity(pos) : Vector3.zero;

            if (running && !_wasRunning) { Puff(pos, dir, carried, 26, 0.75f, 0.55f, 4.5f); _ranFor = 0f; }   // first fires: unburnt fuel
            if (!running && _wasRunning) Puff(pos, dir, carried, 16, 0.5f, 0.35f, 2.2f);
            _wasRunning = running;

            float rate = 0f, gas = 0f, alpha = 0f, soot = _soot, cold = _cold;
            if (running)
            {
                rate = Mathf.Lerp(16f, 85f, rpmNorm) * (0.7f + 0.6f * throttle);
                gas = 1.6f + 11f * rpmNorm * (0.35f + 0.65f * throttle);
                alpha = 0.035f + 0.07f * throttle + 0.42f * soot + 0.20f * cold;
                // At tick-over each firing stroke is a separate puff; by 1200 rpm they have merged.
                _phase += rpm / 60f * 4f * dt;
                float pulse = 0.5f + 0.5f * Mathf.Sin(_phase * 2f * Mathf.PI * 0.25f);
                rate *= Mathf.Lerp(0.35f + 1.3f * pulse, 1f, Mathf.Clamp01((rpm - 650f) / 550f));
            }
            else if (cranking)
            {
                rate = 14f;
                gas = 1.2f;
                alpha = 0.16f;
                cold = 1f;
                soot = 0.1f;
            }
            if (rate <= 0f || alpha <= 0.002f) return;

            _emit += rate * dt;
            int count = Mathf.FloorToInt(_emit);
            _emit -= count;
            Color c = Color.Lerp(Color.Lerp(CleanSmoke, ColdSmoke, cold), Soot, Mathf.Clamp01(soot * 1.3f));
            c.a = Mathf.Clamp01(alpha * Density);
            for (int i = 0; i < Mathf.Min(count, 24); i++)
            {
                float big = 0.45f + 0.9f * rpmNorm + 0.9f * soot + 0.5f * cold;
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + Random.insideUnitSphere * 0.02f + dir * (gas * dt * Random.value),
                    velocity = carried + (dir + Random.insideUnitSphere * 0.16f) * (gas * Random.Range(0.75f, 1.2f)),
                    startSize = big * Random.Range(0.8f, 1.35f),
                    startLifetime = Random.Range(1.6f, 3.0f) * (1f + 0.8f * soot + 0.6f * cold),
                    startColor = c,
                    rotation = Random.Range(0f, 360f),
                };
                _ps.Emit(p, 1);
            }
        }

        private void Puff(Vector3 pos, Vector3 dir, Vector3 carried, int count, float alpha, float soot, float gas)
        {
            Color c = Color.Lerp(ColdSmoke, Soot, soot);
            c.a = Mathf.Clamp01(alpha * Density);
            for (int i = 0; i < count; i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + Random.insideUnitSphere * 0.04f,
                    velocity = carried + (dir + Random.insideUnitSphere * 0.4f) * (gas * Random.Range(0.3f, 1.2f)),
                    startSize = Random.Range(0.8f, 1.7f),
                    startLifetime = Random.Range(2.5f, 4.5f),
                    startColor = c,
                    rotation = Random.Range(0f, 360f),
                };
                _ps.Emit(p, 1);
            }
        }
    }
}
