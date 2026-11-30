using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Dust from the wheels on dry ground that is neither road nor mud: dirt tracks, gravel, the forest floor.
    /// Each wheel on such ground throws up a little as it rolls and a lot when it spins or slides; the dust hangs,
    /// spreads and drifts off behind the truck. A hard road gives almost none, mud none, and wet ground none
    /// (<see cref="Weather.Wetness"/>). It takes its colour from the light round it, like the exhaust smoke.
    /// <para>Every truck gets one of these when a scene loads; nothing has to be set up.</para>
    /// </summary>
    [DefaultExecutionOrder(86)]
    public sealed class VehicleDust : MonoBehaviour
    {
        [Tooltip("Puffs a second from one wheel rolling fast on dry dirt.")]
        public float Rate = 16f;
        [Tooltip("The colour of dry dirt in the air.")]
        public Color Colour = new Color(0.66f, 0.57f, 0.44f, 0.24f);
        [Tooltip("Seconds a puff hangs.")]
        public float Hang = 4.2f;

        private VehicleController _vehicle;
        private ParticleSystem _dust;
        private float[] _owed;
        private bool _built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToTrucks();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToTrucks();

        private static void AddToTrucks()
        {
            foreach (VehicleController v in FindObjectsByType<VehicleController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (v.GetComponent<VehicleDust>() == null) v.gameObject.AddComponent<VehicleDust>();
        }

        private static Texture2D Puff()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float lump = 0.75f + 0.5f * (Mathf.PerlinNoise(x * 0.11f + 3f, y * 0.11f) - 0.5f);
                    float a = Mathf.Clamp01(1f - d);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a * a * (3f - 2f * a) * lump));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        private bool Build()
        {
            _vehicle = GetComponent<VehicleController>();
            if (_vehicle == null) { enabled = false; return false; }
            if (_vehicle.Sim == null) return false;
            Shader shader = Shader.Find("Breaker/ParticleSmoke");
            if (shader == null) { enabled = false; return false; }

            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            _dust = go.AddComponent<ParticleSystem>();
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _dust.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;
            main.startLifetime = Hang;
            main.startSpeed = 0f;
            main.gravityModifier = -0.012f;                       // warm air off the ground carries it up a little
            ParticleSystem.EmissionModule emit = _dust.emission;
            emit.enabled = false;
            ParticleSystem.ShapeModule shape = _dust.shape;
            shape.enabled = false;
            // A puff starts the size of the tyre's footprint and spreads to a cloud.
            ParticleSystem.SizeOverLifetimeModule size = _dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.22f, 0f, 2.6f), new Keyframe(0.35f, 0.72f, 0.9f, 0.9f), new Keyframe(1f, 1f, 0.2f, 0f)));
            ParticleSystem.ColorOverLifetimeModule fade = _dust.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.55f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            // The air is never still, and it slows what is thrown into it.
            ParticleSystem.LimitVelocityOverLifetimeModule drag = _dust.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.6f;
            drag.multiplyDragByParticleSize = false;
            drag.multiplyDragByParticleVelocity = false;
            ParticleSystem.NoiseModule churn = _dust.noise;
            churn.enabled = true;
            churn.strength = 0.5f;
            churn.frequency = 0.25f;
            churn.scrollSpeed = 0.3f;
            ParticleSystem.RotationOverLifetimeModule turn = _dust.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.sortMode = ParticleSystemSortMode.Distance;
            var m = new Material(shader) { name = "Dust", hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_MainTex", Puff());
            m.SetFloat("_Brightness", 1.7f);
            m.SetFloat("_Soft", 0.9f);
            rend.sharedMaterial = m;
            _dust.Play();

            _owed = new float[_vehicle.Sim.Wheels.Length];
            _built = true;
            return true;
        }

        private void Update()
        {
            if (!_built && !Build()) return;
            float dry = 1f - Mathf.Clamp01(Weather.Wetness * 1.6f);
            if (dry <= 0f) return;
            WheelSim[] wheels = _vehicle.Sim.Wheels;
            WheelRuntime[] wr = _vehicle.Wheels;
            float dt = Time.deltaTime, speed = Mathf.Abs(_vehicle.ForwardSpeed);
            Vector3 back = -transform.forward * Mathf.Sign(_vehicle.ForwardSpeed + 0.01f), up = transform.up;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < wheels.Length && i < wr.Length; i++)
            {
                WheelSim ws = wheels[i];
                if (!ws.Grounded) { _owed[i] = 0f; continue; }
                SurfaceConfig ground = wr[i].Surface;
                float mud = ground != null ? ground.Mud : 0f;
                // Dirt gives dust in proportion to how little it is mud; a hard road has only what has blown onto it.
                float dusty = wr[i].Hard ? 0.06f : Mathf.Clamp01(1f - mud * 2.4f);
                if (dusty <= 0.01f) { _owed[i] = 0f; continue; }
                float rim = Mathf.Abs(ws.AngularVelocity * ws.CurrentRadius);
                float along = rim - speed, across = ws.TanSlipAngle * Mathf.Max(speed, rim);
                float slide = Mathf.Sqrt(along * along + across * across);
                float work = Mathf.Clamp01((rim - 1.5f) / 14f) + 1.3f * Mathf.Clamp01((slide - 0.6f) / 5f);
                if (work <= 0.01f) { _owed[i] = 0f; continue; }
                _owed[i] += Rate * work * dusty * dry * dt;
                while (_owed[i] >= 1f)
                {
                    _owed[i] -= 1f;
                    Vector3 foot = wr[i].HubWorld - wr[i].StrutUpWorld * (ws.CurrentRadius * 0.85f);
                    p.position = foot + Random.insideUnitSphere * 0.25f;
                    // Thrown back off the tread and outward, and carried along a little by the truck's own air.
                    p.velocity = back * (0.5f + 0.22f * rim) + up * (0.5f + 0.06f * rim) + transform.right * ((wr[i].Left ? -1f : 1f) * (0.3f + 0.05f * rim))
                               + transform.forward * (_vehicle.ForwardSpeed * 0.25f) + Random.insideUnitSphere * 0.5f;
                    p.startSize = Random.Range(2.6f, 4.4f) * (0.8f + 0.5f * Mathf.Clamp01(slide / 6f));
                    p.startLifetime = Hang * Random.Range(0.75f, 1.25f);
                    p.rotation = Random.Range(0f, 360f);
                    Color c = Colour;
                    c.a *= Random.Range(0.6f, 1f) * Mathf.Lerp(0.55f, 1f, work > 1f ? 1f : work);
                    p.startColor = c;
                    _dust.Emit(p, 1);
                }
            }
        }
    }
}
