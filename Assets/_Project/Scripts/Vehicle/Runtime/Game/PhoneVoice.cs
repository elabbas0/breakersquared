using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A voice on the phone until real voices are recorded: made-up syllables, no words, so that a call is heard as
    /// someone talking while its subtitles say what. Each syllable is a buzz at the speaker's pitch shaped into a vowel
    /// by two resonances, the line falls in pitch towards its end, words are split by short gaps and sentences by
    /// longer ones, all squeezed into a phone's narrow band. The same line always sounds the same.
    /// Spec: design/quick-specs/playtest-fixes-2026-12-06.md.
    /// </summary>
    public static class PhoneVoice
    {
        private const int Rate = 16000;

        // Vowel resonances (Hz): a, e, i, o, u, and a schwa.
        private static readonly Vector2[] Vowels =
        {
            new Vector2(800f, 1200f), new Vector2(500f, 1900f), new Vector2(330f, 2300f),
            new Vector2(520f, 900f), new Vector2(350f, 800f), new Vector2(550f, 1500f),
        };

        /// <summary>The speaker's pitch (Hz) and pace (syllables a second).</summary>
        private static Vector2 Voice(string speaker)
        {
            switch (speaker)
            {
                case "MARTA": return new Vector2(205f, 6.2f);
                case "0000": return new Vector2(92f, 3.6f);         // whatever that is
                default: return new Vector2(140f, 5.4f);
            }
        }

        /// <summary>About <paramref name="seconds"/> of <paramref name="speaker"/> babbling <paramref name="text"/>.</summary>
        public static AudioClip Babble(string speaker, string text, float seconds)
        {
            Vector2 v = Voice(speaker);
            int n = Mathf.Max(1, (int)(Rate * Mathf.Max(0.3f, seconds)));
            var data = new float[n];
            var rng = new System.Random(Hash(speaker + "|" + text));
            float R() => (float)rng.NextDouble();

            // Lay out syllables along the text: letters give syllables, spaces short gaps, stops long ones.
            float pace = v.y, t = 0.04f, end = n / (float)Rate - 0.12f;
            float phase = 0f;
            float lowA = 0f, lowB = 0f, bandA1 = 0f, bandA2 = 0f, bandB1 = 0f, bandB2 = 0f;
            int letters = 0;
            foreach (char c in text)
            {
                if (t >= end) break;
                if (c == ' ') { t += 0.045f + 0.03f * R(); continue; }
                if (c == '.' || c == '?' || c == '!' || c == '…') { t += 0.22f + 0.12f * R(); continue; }
                if (c == ',' || c == ':' || c == ';') { t += 0.12f; continue; }
                if (!char.IsLetterOrDigit(c)) continue;
                if (++letters % 2 != 0) continue;                 // about two letters a syllable
                float len = (0.7f + 0.6f * R()) / pace;
                Vector2 vowel = Vowels[rng.Next(Vowels.Length)];
                float along = Mathf.Clamp01(t / Mathf.Max(0.1f, end));
                float f0 = v.x * (1.08f - 0.2f * along) * (0.92f + 0.16f * R());   // falls towards the end of the line
                float loud = 0.7f + 0.3f * R();
                int from = (int)(t * Rate), to = Mathf.Min(n, (int)((t + len) * Rate));
                for (int i = from; i < to; i++)
                {
                    float u = (i - from) / (float)Mathf.Max(1, to - from);
                    float env = Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.15f)) * loud;
                    phase += f0 / Rate;
                    if (phase >= 1f) phase -= 1f;
                    float buzz = 2f * phase - 1f;                                    // the vocal folds: a sawtooth
                    if (u < 0.12f) buzz += 0.5f * (R() * 2f - 1f) * (1f - u / 0.12f);  // a consonant's breath at the start
                    data[i] = Resonate(buzz, vowel.x, ref bandA1, ref bandA2) * 0.6f + Resonate(buzz, vowel.y, ref bandB1, ref bandB2) * 0.4f;
                    data[i] *= env;
                }
                t += len;
            }

            // A phone's band: no lows, no highs, and a little grit.
            float peak = 1e-4f;
            for (int i = 0; i < n; i++)
            {
                lowA += 0.12f * (data[i] - lowA);            // the low end goes...
                float x = data[i] - lowA;
                lowB += 0.55f * (x - lowB);                  // ...and the top
                data[i] = lowB;
                peak = Mathf.Max(peak, Mathf.Abs(lowB));
            }
            for (int i = 0; i < n; i++) data[i] = (float)System.Math.Tanh(data[i] / peak * 1.6f) * 0.55f;

            AudioClip clip = AudioClip.Create("phone_voice", n, 1, Rate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }

        /// <summary>A two-pole resonance at <paramref name="hz"/> (a formant).</summary>
        private static float Resonate(float x, float hz, ref float y1, ref float y2)
        {
            const float r = 0.94f;
            float c = 2f * r * Mathf.Cos(2f * Mathf.PI * hz / Rate);
            float y = (1f - r) * x + c * y1 - r * r * y2;
            y2 = y1;
            y1 = y;
            return y * 4f;
        }

        private static int Hash(string s)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in s) h = h * 31 + c;
                return h;
            }
        }
    }
}
