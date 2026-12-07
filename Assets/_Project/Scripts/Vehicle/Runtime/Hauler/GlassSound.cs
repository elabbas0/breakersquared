using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A pane of glass breaking, made once in code like <see cref="CrashSound"/>: a hard bright crack, a short crunch
    /// of the sheet giving way, and then the shards: dozens of tiny high rings, thick at first and thinning out as
    /// they fall and skitter. <see cref="VehicleAudio.Glass"/> plays it where the glass broke.
    /// </summary>
    public static class GlassSound
    {
        private static AudioClip _clip;

        /// <summary>The shatter, made on first use (about a second, mono).</summary>
        public static AudioClip Shatter()
        {
            if (_clip != null) return _clip;
            const int rate = 44100;
            int n = (int)(rate * 1.2f);
            var data = new float[n];
            var rng = new System.Random(5113);
            float Rand() => (float)(rng.NextDouble() * 2.0 - 1.0);

            // The crack and the sheet giving way: bright noise, very fast attack, a short ragged decay.
            float hpIn = 0f, hpOut = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.0008f) * (0.75f * Mathf.Exp(-t / 0.012f) + 0.35f * Mathf.Exp(-t / 0.07f));
                if (env < 1e-4f && t > 0.05f) break;
                float x = Rand();
                hpOut = 0.7f * (hpOut + x - hpIn);
                hpIn = x;
                data[i] += hpOut * env;
            }

            // The shards: each a few inharmonic high partials ringing for a few milliseconds. Most land early.
            for (int s = 0; s < 140; s++)
            {
                float u = (float)rng.NextDouble();
                float start = 0.004f + 0.75f * u * u * u;                          // thick at first, thinning
                float amp = (0.18f + 0.32f * (float)rng.NextDouble()) * Mathf.Lerp(1f, 0.35f, start / 0.75f);
                float f0 = 2400f + 6800f * (float)rng.NextDouble();
                float tau = 0.004f + 0.022f * (float)rng.NextDouble();
                int at = (int)(start * rate), len = Mathf.Min(n - at, (int)(tau * 6f * rate));
                for (int p = 0; p < 3; p++)
                {
                    float f = f0 * (1f + p * (0.53f + 0.4f * (float)rng.NextDouble()));
                    if (f > rate * 0.45f) break;
                    float pa = amp / (1f + p), ph = (float)rng.NextDouble() * 6.283f;
                    for (int j = 0; j < len; j++)
                    {
                        float t = j / (float)rate;
                        data[at + j] += pa * Mathf.Sin(ph + 6.2831853f * f * t) * Mathf.Exp(-t / tau) * Mathf.Min(1f, t / 0.0004f);
                    }
                }
            }

            // A low knock of the frame under it.
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                if (t > 0.2f) break;
                data[i] += 0.3f * Mathf.Sin(6.2831853f * 140f * t) * Mathf.Exp(-t / 0.025f);
            }

            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                if (t > 0.95f) data[i] *= Mathf.Clamp01((1.2f - t) / 0.25f);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            float gain = peak > 0f ? 0.95f / peak : 1f;
            for (int i = 0; i < n; i++) data[i] = (float)System.Math.Tanh(data[i] * gain * 1.2f) * 0.9f;

            _clip = AudioClip.Create("glass_shatter", n, 1, rate, false);
            _clip.SetData(data, 0);
            return _clip;
        }
    }
}
