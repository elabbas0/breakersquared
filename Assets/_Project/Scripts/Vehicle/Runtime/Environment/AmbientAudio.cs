using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The place's own sound, heard everywhere: a bed (trees, birds) and wind that comes and goes in gusts. Both are
    /// 2D loops on the listener. Inside a cab they are quieter and duller.
    /// </summary>
    public sealed class AmbientAudio : MonoBehaviour
    {
        public AudioClip Bed, Wind;
        [Range(0f, 1f)] public float BedLevel = 0.5f, WindLevel = 0.55f;
        [Tooltip("Seconds between gusts, roughly.")]
        public float GustPeriod = 9f;
        [Tooltip("Player whose seat tells whether the listener is inside a cab.")]
        public PlayerRig Player;
        [Range(0f, 1f)] public float InsideLevel = 0.35f;
        public float InsideCutoff = 1400f;

        private AudioSource _bed, _wind;
        private AudioLowPassFilter _bedLp, _windLp;
        private float _inside, _seed;

        private void Start()
        {
            _seed = Random.value * 100f;
            _bed = Make("ambient_bed", Bed, out _bedLp);
            _wind = Make("ambient_wind", Wind, out _windLp);
        }

        private AudioSource Make(string name, AudioClip clip, out AudioLowPassFilter lp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            lp = go.AddComponent<AudioLowPassFilter>();
            src.clip = clip;
            src.loop = true;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            src.volume = 0f;
            src.priority = 200;
            if (clip != null) { src.time = Random.value * clip.length; src.Play(); }
            return src;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _inside = Mathf.MoveTowards(_inside, Player != null && Player.Seated ? 1f : 0f, dt * 3f);
            float level = Mathf.Lerp(1f, InsideLevel, _inside), cutoff = Mathf.Lerp(22000f, InsideCutoff, _inside);
            // Gusts: two slow noises multiplied, so the wind sometimes drops away altogether.
            float t = Time.time / Mathf.Max(1f, GustPeriod);
            float gust = Mathf.Clamp01(Mathf.PerlinNoise(t, _seed) * 1.5f - 0.2f) * (0.45f + 0.55f * Mathf.PerlinNoise(t * 3.1f, _seed + 7f));
            _bed.volume = BedLevel * level;
            _wind.volume = WindLevel * level * (0.15f + 0.85f * gust);
            _wind.pitch = 0.92f + 0.16f * gust;
            _bedLp.cutoffFrequency = _windLp.cutoffFrequency = cutoff;
        }
    }
}
