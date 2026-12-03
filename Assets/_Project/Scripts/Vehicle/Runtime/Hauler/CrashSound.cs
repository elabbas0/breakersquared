using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The crunch of a vehicle hitting something, made once in code (no recording of one is in the game): a burst of
    /// torn, band-limited noise, a body of steel panels ringing at unrelated pitches, a few sharp cracks of plastic and
    /// trim in the first instants, and a low thud under it all. <see cref="VehicleAudio.Crash"/> layers it with the
    /// chassis thump, a hard creak and the cab's rattles, and pitches it down for a big hit.
    /// </summary>
    public static class CrashSound
    {
        private static AudioClip _clip;

        /// <summary>The crunch, made on first use (about a second, mono).</summary>
        public static AudioClip Crunch()
        {
            if (_clip != null) return _clip;
            const int rate = 44100;
            int n = (int)(rate * 1.1f);
            var data = new float[n];
            var rng = new System.Random(7341);
            float Rand() => (float)(rng.NextDouble() * 2.0 - 1.0);

            // Torn metal: noise, high-passed and low-passed into a gritty band, with a fast attack and a ragged decay.
            float lp = 0f, hpIn = 0f, hpOut = 0f, grit = 1f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                if (i % 220 == 0) grit = 0.55f + 0.45f * (float)rng.NextDouble();        // the tearing comes in lumps
                float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t / 0.13f) * grit;
                float x = Rand();
                lp += 0.35f * (x - lp);
                hpOut = 0.92f * (hpOut + lp - hpIn);
                hpIn = lp;
                data[i] += 0.9f * hpOut * env;
            }

            // Panels ringing: inharmonic partials, each its own decay.
            float[] hz = { 287f, 431f, 662f, 893f, 1217f, 1688f, 2311f, 3170f };
            for (int k = 0; k < hz.Length; k++)
            {
                float amp = 0.10f + 0.10f * (float)rng.NextDouble(), tau = 0.12f + 0.35f * (float)rng.NextDouble(), ph = (float)rng.NextDouble() * 6.283f;
                float wob = 1f + 0.004f * Rand();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)rate;
                    data[i] += amp * Mathf.Sin(ph + 6.2831853f * hz[k] * wob * t) * Mathf.Exp(-t / tau) * Mathf.Min(1f, t / 0.002f);
                }
            }

            // Plastic and trim cracking: a dozen short clicks in the first quarter second.
            for (int c = 0; c < 12; c++)
            {
                int at = (int)(rate * (0.004f + 0.24f * (float)rng.NextDouble() * (float)rng.NextDouble()));
                float amp = 0.35f + 0.45f * (float)rng.NextDouble();
                for (int j = 0; j < 260 && at + j < n; j++) data[at + j] += amp * Rand() * Mathf.Exp(-j / 40f);
            }

            // The thud of the mass behind it.
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                data[i] += 0.85f * Mathf.Sin(6.2831853f * (52f + 30f * Mathf.Exp(-t / 0.03f)) * t) * Mathf.Exp(-t / 0.11f);
            }

            // Fade the tail out and bring the peak to just under full scale.
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                if (t > 0.8f) data[i] *= Mathf.Clamp01((1.1f - t) / 0.3f);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            float gain = peak > 0f ? 0.95f / peak : 1f;
            for (int i = 0; i < n; i++) data[i] = (float)System.Math.Tanh(data[i] * gain * 1.3f) * 0.9f;

            _clip = AudioClip.Create("crash_crunch", n, 1, rate, false);
            _clip.SetData(data, 0);
            return _clip;
        }
    }
}
