using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The weather: dry spells and showers, and how wet the ground is because of them.
    /// <para>Rain comes and goes on its own (a few minutes of it, then longer without). While it falls the sky
    /// closes in, the air goes grey, streaks fall round the camera and the rain is heard, on the ground outside or
    /// on the cab roof from inside. The ground gets wet in under a minute and takes several to dry.
    /// <see cref="Wetness"/> is what the rest of the game reads: wet asphalt has a third less grip, wet dirt is
    /// slower and slides sooner, tyres do not howl on a wet road, and no dust rises from wet ground.</para>
    /// One of these makes itself in any scene with a player in it. In a developer build F6 starts or stops the rain by hand.
    /// </summary>
    public sealed class Weather : MonoBehaviour
    {
        /// <summary>How hard it is raining now, 0..1.</summary>
        public static float Rain { get; private set; }
        /// <summary>How wet the ground is, 0..1.</summary>
        public static float Wetness { get; private set; }

        [Tooltip("Minutes without rain, least and most.")]
        public Vector2 DrySpell = new Vector2(5f, 11f);
        [Tooltip("Minutes a shower lasts, least and most.")]
        public Vector2 Shower = new Vector2(2.5f, 6f);
        [Tooltip("Seconds of full rain to wet the ground through, and seconds for it to dry.")]
        public Vector2 WetAndDry = new Vector2(50f, 420f);
        [Tooltip("Streaks a second in the heaviest rain.")]
        public float Streaks = 3800f;
        [Range(0f, 1f)] public float Loudness = 0.5f;

        private static Weather _instance;
        private float _until, _strength, _sky;
        private bool _raining;
        private ParticleSystem _fall;
        private Volume _overcast;
        private RainNoise _noise;
        private PlayerRig _player;
        private Camera _camera;
        private System.Random _rng;

        /// <summary>Is this something hard to drive on (asphalt, concrete, rock), not loose or soft ground? Nothing at all counts as hard.</summary>
        public static bool IsHard(SurfaceConfig surface) => surface == null || (surface.Params.Grip >= 0.8f && surface.Mud < 0.05f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Make();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Make();

        private static void Make()
        {
            Rain = 0f;
            Wetness = 0f;
            if (_instance != null || FindFirstObjectByType<PlayerRig>() == null) return;
            _instance = new GameObject("Weather").AddComponent<Weather>();
        }

        private void Awake()
        {
            _rng = new System.Random(System.Environment.TickCount);
            _until = Time.time + 60f * Mathf.Lerp(DrySpell.x, DrySpell.y, (float)_rng.NextDouble()) * 0.5f;      // the first rain comes sooner
            BuildRain();
            BuildSky();
            var sound = new GameObject("RainSound");
            sound.transform.SetParent(transform, false);
            AudioSource source = sound.AddComponent<AudioSource>();
            source.clip = TyreSqueal.Carrier();
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.playOnAwake = false;
            _noise = sound.AddComponent<RainNoise>();
            source.Play();
        }

        private static Texture2D Streak()
        {
            var t = new Texture2D(8, 64, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[8 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 8; x++)
                {
                    float across = 1f - Mathf.Abs(x - 3.5f) / 3.5f, along = Mathf.Sin(y / 63f * Mathf.PI);
                    px[y * 8 + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(across * across * along));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        private void BuildRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            _fall = go.AddComponent<ParticleSystem>();
            _fall.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _fall.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.5f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
            main.startColor = new Color(0.82f, 0.86f, 0.92f, 0.34f);
            main.maxParticles = 7000;
            main.gravityModifier = 0f;
            ParticleSystem.ShapeModule shape = _fall.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(38f, 0.5f, 38f);
            ParticleSystem.VelocityOverLifetimeModule fall = _fall.velocityOverLifetime;
            fall.enabled = true;
            fall.space = ParticleSystemSimulationSpace.World;
            fall.x = new ParticleSystem.MinMaxCurve(-1.6f, -0.6f);
            fall.y = new ParticleSystem.MinMaxCurve(-13f, -10.5f);
            fall.z = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            // It stops at roofs and at the ground: it does not rain inside the cab.
            ParticleSystem.CollisionModule hit = _fall.collision;
            hit.enabled = true;
            hit.type = ParticleSystemCollisionType.World;
            hit.mode = ParticleSystemCollisionMode.Collision3D;
            hit.quality = ParticleSystemCollisionQuality.Medium;
            hit.lifetimeLoss = 1f;
            hit.bounce = 0f;
            hit.radiusScale = 0.01f;
            hit.collidesWith = ~(1 << 2);
            ParticleSystem.EmissionModule emit = _fall.emission;
            emit.rateOverTime = 0f;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = 0.05f;
            rend.lengthScale = 1f;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            Shader shader = Shader.Find("Breaker/ParticleSmoke");
            if (shader == null) shader = Shader.Find("HDRP/Unlit");
            if (shader != null)
            {
                var m = new Material(shader) { name = "Rain", hideFlags = HideFlags.HideAndDontSave };
                Texture2D streak = Streak();
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", streak);
                if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", streak);
                if (m.HasProperty("_Brightness")) m.SetFloat("_Brightness", 1.9f);
                if (m.HasProperty("_Soft")) m.SetFloat("_Soft", 0.05f);
                rend.sharedMaterial = m;
            }
            _fall.Play();
        }

        /// <summary>What rain does to the light: the far hills go, the colour drains, the day dims. Blended in by how hard it rains.</summary>
        private void BuildSky()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            Fog fog = profile.Add<Fog>();
            fog.enabled.Override(true);
            fog.meanFreePath.Override(170f);
            fog.albedo.Override(new Color(0.62f, 0.66f, 0.70f));
            ColorAdjustments grade = profile.Add<ColorAdjustments>();
            grade.postExposure.Override(-0.75f);
            grade.saturation.Override(-28f);
            grade.colorFilter.Override(new Color(0.86f, 0.92f, 1f));
            _overcast = gameObject.AddComponent<Volume>();
            _overcast.isGlobal = true;
            _overcast.priority = 40f;
            _overcast.weight = 0f;
            _overcast.sharedProfile = profile;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Keyboard.current;
            bool byHand = BreakerBuild.Dev && kb != null && kb.f6Key.wasPressedThisFrame;
            if (byHand || Time.time >= _until)
            {
                _raining = !_raining;
                Vector2 spell = _raining ? Shower : DrySpell;
                _until = Time.time + 60f * Mathf.Lerp(spell.x, spell.y, (float)_rng.NextDouble());
                if (_raining) _strength = byHand ? 1f : 0.35f + 0.65f * (float)_rng.NextDouble();
            }
            // It comes on over half a minute and goes off over a minute.
            Rain = Mathf.MoveTowards(Rain, _raining ? _strength : 0f, dt / (_raining ? 25f : 60f));
            Wetness = Mathf.Clamp01(Wetness + dt * (Rain > 0.02f ? Rain / Mathf.Max(1f, WetAndDry.x) : -1f / Mathf.Max(1f, WetAndDry.y)));

            // The sky closes before the first drops and opens after the last.
            _sky = Mathf.MoveTowards(_sky, _raining ? Mathf.Lerp(0.55f, 1f, _strength) : 0f, dt / 40f);
            _overcast.weight = _sky * _sky * (3f - 2f * _sky);

            if (_camera == null) _camera = Camera.main;
            if (_player == null) _player = FindFirstObjectByType<PlayerRig>();
            ParticleSystem.EmissionModule emit = _fall.emission;
            emit.rateOverTime = Streaks * Rain * Rain;
            bool inside = _player != null && _player.Seated && !_player.Orbit;
            _noise.Level = Rain * Loudness;
            _noise.Inside = inside;
        }

        private void LateUpdate()
        {
            if (_camera == null) return;
            // The rain falls round whoever is looking, a little ahead of them and upwind.
            Transform eye = _camera.transform;
            Vector3 ahead = eye.forward;
            ahead.y = 0f;
            _fall.transform.position = eye.position + ahead.normalized * 9f + new Vector3(1.2f, 13f, -0.9f);
        }

        private void OnDestroy()
        {
            if (_instance == this) { _instance = null; Rain = 0f; Wetness = 0f; }
        }
    }

    /// <summary>
    /// The sound of rain, made as it plays: a broad hiss outside; inside a cab, the same heard dully with the drumming
    /// of it on the roof on top.
    /// </summary>
    public sealed class RainNoise : MonoBehaviour
    {
        [System.NonSerialized] public float Level;
        [System.NonSerialized] public bool Inside;

        private AudioSource _source;
        private uint _seed = 0x9E3779B9u;
        private float _gain, _dull, _low, _high, _drum, _drumEnv;

        private void Awake() => _source = GetComponent<AudioSource>();

        private void Update()
        {
            if (_source == null) return;
            _source.volume = Level > 0.003f || _gain > 0.003f ? 1f : 0f;
        }

        private float White()
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return (_seed & 0xFFFFFF) / 8388608f - 1f;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float level = Level, dull = Inside ? 1f : 0f;
            for (int i = 0; i < data.Length; i += channels)
            {
                _gain += (level - _gain) * 0.0004f;
                _dull += (dull - _dull) * 0.0004f;
                float n = White();
                // Outside: hiss with the lowest and the very highest taken off. Inside: what gets through steel and glass.
                _high += (n - _high) * 0.55f;
                _low += (n - _low) * 0.06f;
                float outside = (_high - _low) * 0.5f;
                float through = _low * 0.9f;
                // Drops on the roof: a great many small knocks, each ringing for a moment.
                if ((_seed & 0x3FF) < 6 + (int)(40f * level)) _drumEnv = 1f;
                _drumEnv *= 0.9965f;
                _drum += (n * _drumEnv - _drum) * 0.12f;
                float s = _gain * (outside * (1f - 0.85f * _dull) + (through + _drum * 0.9f) * _dull);
                for (int c = 0; c < channels; c++) data[i + c] *= s;
            }
        }
    }
}
