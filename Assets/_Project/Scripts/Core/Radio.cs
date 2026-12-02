using System;

namespace Breaker.Core
{
    /// <summary>
    /// How well a radio signal gets from one place to another: weaker with distance, and much weaker with land in
    /// the way. One model for the mobile mast, the walkie-talkies and phone calls between players. No engine in it:
    /// the caller says how far apart the two ends are and whether the line between them is blocked.
    /// </summary>
    public static class SignalModel
    {
        /// <summary>
        /// Strength 0..1 at <paramref name="distance"/> from a transmitter that reaches <paramref name="reach"/>
        /// metres over open ground. Land in the way leaves <paramref name="throughLand"/> of it (0.4 = hills take
        /// more than half).
        /// </summary>
        public static float Strength(float distance, float reach, bool blocked, float throughLand = 0.4f)
        {
            if (reach <= 0f) return 0f;
            float s = 1f - Math.Max(0f, distance) / reach;
            if (blocked) s *= Math.Max(0f, Math.Min(1f, throughLand));
            return s < 0f ? 0f : s > 1f ? 1f : s;
        }

        /// <summary>The bars a phone shows for a strength: none below 4 %, then one to four.</summary>
        public static int Bars(float strength)
        {
            if (strength <= 0.04f) return 0;
            int bars = (int)Math.Ceiling(strength * 4.6f);
            return bars < 1 ? 1 : bars > 4 ? 4 : bars;
        }
    }

    /// <summary>
    /// What a voice sounds like through a small radio or a mobile phone: only the middle of it gets through
    /// (300–3400 Hz), it is coarsened a little, and as the signal fails, pieces of it go missing and hiss comes up.
    /// Voices are kept clean and this is applied as they are played, so the same words can come over a phone, a
    /// walkie-talkie or the cab radio.
    /// <para>One of these per voice being played: it remembers its filters from one block to the next.</para>
    /// </summary>
    public sealed class RadioDsp
    {
        private readonly float _hpA, _lpA;
        private float _hpX, _hpY, _hp2X, _hp2Y, _lp1, _lp2;
        private uint _seed;
        private int _gapLeft, _holdLeft;
        private float _fade = 1f;
        private readonly int _rate;

        public RadioDsp(int sampleRate, int seed = 1)
        {
            _rate = Math.Max(4000, sampleRate);
            // One-pole coefficients, used twice each for a steeper skirt.
            float dt = 1f / _rate;
            float rcHigh = 1f / (MathX.TwoPi * 300f), rcLow = 1f / (MathX.TwoPi * 3400f);
            _hpA = rcHigh / (rcHigh + dt);
            _lpA = dt / (rcLow + dt);
            _seed = (uint)(seed * 2654435761u) | 1u;
        }

        private float Random01()
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return (_seed & 0xFFFFFF) / 16777216f;
        }

        /// <summary>
        /// Put <paramref name="count"/> samples through the radio, in place. <paramref name="quality"/> is the
        /// signal, 0..1: at 1 the voice is narrow but whole; below about 0.5 it starts to drop out and hiss; at 0
        /// there is nothing but hiss.
        /// </summary>
        public void Process(float[] samples, int count, float quality)
        {
            quality = quality < 0f ? 0f : quality > 1f ? 1f : quality;
            float loss = quality >= 0.55f ? 0f : (0.55f - quality) / 0.55f;       // 0 good .. 1 gone
            float hiss = 0.004f + 0.05f * loss * loss;
            for (int i = 0; i < count; i++)
            {
                float x = samples[i];
                // High-pass twice, low-pass twice.
                float h1 = _hpA * (_hpY + x - _hpX); _hpX = x; _hpY = h1;
                float h2 = _hpA * (_hp2Y + h1 - _hp2X); _hp2X = h1; _hp2Y = h2;
                _lp1 += _lpA * (h2 - _lp1);
                _lp2 += _lpA * (_lp1 - _lp2);
                float y = _lp2 * 1.9f;
                // The codec: a little coarse.
                y = (float)Math.Round(y * 96f) / 96f;

                // Dropouts: the worse the signal, the more often a piece goes and the longer it stays gone.
                if (_gapLeft > 0) _gapLeft--;
                else if (_holdLeft > 0) _holdLeft--;
                else
                {
                    _holdLeft = (int)(_rate * (0.05f + 0.25f * Random01()));
                    if (Random01() < loss * 0.75f) _gapLeft = (int)(_rate * (0.03f + 0.35f * loss * Random01()));
                }
                float want = _gapLeft > 0 ? 0f : 1f;
                _fade += (want - _fade) * 0.02f;
                y = y * _fade + (Random01() * 2f - 1f) * hiss;
                samples[i] = y > 1f ? 1f : y < -1f ? -1f : y;
            }
        }

        /// <summary>Speech squeezed to a byte a sample (μ-law), as telephones have always done.</summary>
        public static byte Encode(float sample)
        {
            float s = sample > 1f ? 1f : sample < -1f ? -1f : sample;
            float mag = (float)(Math.Log(1.0 + 255.0 * Math.Abs(s)) / Math.Log(256.0));
            int v = (int)(mag * 127f + 0.5f);
            return (byte)(s < 0f ? 128 + v : v);
        }

        public static float Decode(byte coded)
        {
            bool negative = coded >= 128;
            float mag = (negative ? coded - 128 : coded) / 127f;
            float s = (float)((Math.Pow(256.0, mag) - 1.0) / 255.0);
            return negative ? -s : s;
        }
    }
}
