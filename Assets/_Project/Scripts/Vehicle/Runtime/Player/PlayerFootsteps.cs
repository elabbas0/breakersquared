using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The sound of the player's boots. Each time the body puts a foot down (<see cref="PlayerBody.Stepped"/>) one
    /// step is played from where the foot landed, chosen by what it landed on: rock for asphalt, concrete and stone,
    /// gravel for tracks and yards, grass for grass and the forest floor, mud for mud and for soft ground in the rain.
    /// <para>The steps come from four recordings of one pair of boots (Resources/Audio/steps_*, see CREDITS.md there),
    /// each a run of footfalls. They are cut into single steps when the game starts: a step begins where the sound
    /// jumps up out of the quiet and ends before the next one.</para>
    /// </summary>
    public sealed class PlayerFootsteps : MonoBehaviour
    {
        [Range(0f, 1f)] public float Loudness = 0.55f;

        private enum Ground { Rock, Gravel, Grass, Mud, Count }
        private static readonly string[] Files = { "steps_rock", "steps_gravel", "steps_grass", "steps_mud" };
        // The recordings open with their walking steps (then runs, jumps and scuffs): this many of each are walking.
        private static readonly int[] Walking = { 18, 10, 17, 5 };
        private static AudioClip[][] _steps;

        private AudioSource _source;
        private readonly int[] _last = { -1, -1, -1, -1 };
        private static readonly RaycastHit[] Hits = new RaycastHit[6];

        public void Bind(PlayerBody body)
        {
            if (_steps == null) Cut();
            var go = new GameObject("Footsteps");
            go.transform.SetParent(transform, false);
            _source = go.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.minDistance = 1.5f;
            _source.maxDistance = 40f;
            _source.rolloffMode = AudioRolloffMode.Logarithmic;
            _source.dopplerLevel = 0f;
            body.Stepped += Step;
        }

        /// <summary>Cut each recording into its steps.</summary>
        private static void Cut()
        {
            _steps = new AudioClip[(int)Ground.Count][];
            for (int g = 0; g < Files.Length; g++)
            {
                _steps[g] = new AudioClip[0];
                AudioClip source = Resources.Load<AudioClip>("Audio/" + Files[g]);
                if (source == null) continue;
                int ch = source.channels, rate = source.frequency, n = source.samples;
                var raw = new float[n * ch];
                if (!source.GetData(raw, 0)) continue;
                var mono = new float[n];
                for (int i = 0; i < n; i++) { float v = 0f; for (int c = 0; c < ch; c++) v += raw[i * ch + c]; mono[i] = v / ch; }
                // Loudness every five milliseconds, and the level the recording never falls below (its room).
                int hop = rate / 200, frames = n / hop;
                var loud = new float[frames];
                float peak = 0f;
                for (int f = 0; f < frames; f++)
                {
                    float sq = 0f;
                    for (int i = 0; i < hop; i++) { float v = mono[f * hop + i]; sq += v * v; }
                    loud[f] = Mathf.Sqrt(sq / hop);
                    peak = Mathf.Max(peak, loud[f]);
                }
                float gate = peak * 0.14f;
                var starts = new List<int>();
                int quiet = 100;
                for (int f = 1; f < frames; f++)
                {
                    bool up = loud[f] > gate;
                    // A step starts when the sound comes up after at least a tenth of a second of quiet.
                    if (up && quiet >= 20) starts.Add(Mathf.Max(0, f - 3));
                    quiet = up ? 0 : quiet + 1;
                }
                var clips = new List<AudioClip>();
                for (int k = 0; k < starts.Count && clips.Count < Walking[g]; k++)
                {
                    int from = starts[k] * hop, until = k + 1 < starts.Count ? starts[k + 1] * hop : n;
                    int length = Mathf.Min(until - from, (int)(rate * 0.55f));
                    if (length < rate / 12) continue;
                    var step = new float[length];
                    float top = 0f;
                    for (int i = 0; i < length; i++) top = Mathf.Max(top, Mathf.Abs(mono[from + i]));
                    float gain = top > 1e-4f ? 0.8f / top : 1f;
                    int fadeIn = rate / 400, fadeOut = rate / 12;
                    for (int i = 0; i < length; i++)
                    {
                        float w = i < fadeIn ? i / (float)fadeIn : 1f;
                        if (length - 1 - i < fadeOut) w *= (length - 1 - i) / (float)fadeOut;
                        step[i] = mono[from + i] * gain * w;
                    }
                    AudioClip clip = AudioClip.Create($"{Files[g]}_{clips.Count}", length, 1, rate, false);
                    clip.SetData(step, 0);
                    clip.hideFlags = HideFlags.HideAndDontSave;
                    clips.Add(clip);
                }
                _steps[g] = clips.ToArray();
                Resources.UnloadAsset(source);
            }
        }

        private Ground Under(Vector3 at)
        {
            if (MudField.SurfaceAt(at + Vector3.up * 0.3f, out float mudY) && at.y < mudY + 0.12f) return Ground.Mud;
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.5f, Vector3.down, Hits, 1.2f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            Collider best = null;
            float nearest = float.MaxValue;
            Vector3 point = at;
            for (int i = 0; i < n; i++)
            {
                if (Hits[i].collider.transform.IsChildOf(transform) || Hits[i].collider.attachedRigidbody != null && Hits[i].collider.GetComponentInParent<PlayerBody>() != null) continue;
                if (Hits[i].distance < nearest) { nearest = Hits[i].distance; best = Hits[i].collider; point = Hits[i].point; }
            }
            if (best == null) return Ground.Gravel;
            if (!TerrainSurfaces.TryResolve(best, point, out SurfaceConfig surface) || surface == null) return Ground.Rock;       // a bridge, a floor, a truck bed
            if (surface.Mud > 0.5f) return Ground.Mud;
            if (Weather.IsHard(surface)) return Ground.Rock;
            if (Weather.Wetness > 0.7f && surface.Mud > 0.2f) return Ground.Mud;
            string name = surface.name;
            return name.Contains("Grass") || name.Contains("Forest") ? Ground.Grass : Ground.Gravel;
        }

        private void Step(Vector3 at, float strength)
        {
            if (_source == null || _steps == null) return;
            int g = (int)Under(at);
            AudioClip[] set = _steps[g];
            if (set.Length == 0) { set = _steps[(int)Ground.Gravel]; g = (int)Ground.Gravel; }
            if (set.Length == 0) return;
            int take = Random.Range(0, set.Length);
            if (take == _last[g] && set.Length > 1) take = (take + 1) % set.Length;
            _last[g] = take;
            _source.transform.position = at;
            _source.pitch = Random.Range(0.94f, 1.06f);
            _source.PlayOneShot(set[take], Loudness * Mathf.Lerp(0.55f, 1f, strength));
        }
    }
}
