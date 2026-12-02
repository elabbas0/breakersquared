using System;
using Breaker.Core;
using NUnit.Framework;

namespace Breaker.Tests
{
    public sealed class RadioTests
    {
        private static float Rms(float[] x, int from)
        {
            double sum = 0;
            for (int i = from; i < x.Length; i++) sum += x[i] * x[i];
            return (float)Math.Sqrt(sum / (x.Length - from));
        }

        private static float Through(float hertz, float quality)
        {
            const int rate = 16000;
            var x = new float[rate];
            for (int i = 0; i < x.Length; i++) x[i] = 0.5f * (float)Math.Sin(2.0 * Math.PI * hertz * i / rate);
            new RadioDsp(rate, 7).Process(x, x.Length, quality);
            return Rms(x, rate / 4);
        }

        [Test]
        public void Signal_falls_with_distance_and_with_land_in_the_way()
        {
            Assert.That(SignalModel.Strength(0f, 2000f, false), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(SignalModel.Strength(1000f, 2000f, false), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(SignalModel.Strength(3000f, 2000f, false), Is.EqualTo(0f));
            Assert.That(SignalModel.Strength(1000f, 2000f, true), Is.LessThan(SignalModel.Strength(1000f, 2000f, false)));
            Assert.That(SignalModel.Strength(500f, 0f, false), Is.EqualTo(0f));
        }

        [Test]
        public void Bars_go_from_none_to_four()
        {
            Assert.That(SignalModel.Bars(0f), Is.EqualTo(0));
            Assert.That(SignalModel.Bars(0.03f), Is.EqualTo(0));
            Assert.That(SignalModel.Bars(0.1f), Is.EqualTo(1));
            Assert.That(SignalModel.Bars(1f), Is.EqualTo(4));
            int last = 0;
            for (float s = 0f; s <= 1f; s += 0.01f)
            {
                int bars = SignalModel.Bars(s);
                Assert.That(bars, Is.GreaterThanOrEqualTo(last));
                last = bars;
            }
        }

        [Test]
        public void The_radio_passes_the_voice_band_and_little_else()
        {
            float voice = Through(1000f, 1f), rumble = Through(60f, 1f), top = Through(7000f, 1f);
            Assert.That(voice, Is.GreaterThan(0.2f));
            Assert.That(rumble, Is.LessThan(voice * 0.25f));
            Assert.That(top, Is.LessThan(voice * 0.5f));
        }

        [Test]
        public void A_bad_signal_loses_pieces_of_the_voice()
        {
            float good = Through(1000f, 1f), poor = Through(1000f, 0.15f);
            Assert.That(poor, Is.LessThan(good * 0.9f));
            Assert.That(Through(1000f, 0f), Is.LessThan(good));
        }

        [Test]
        public void Speech_survives_being_squeezed_to_a_byte()
        {
            for (float s = -1f; s <= 1f; s += 0.05f)
                Assert.That(RadioDsp.Decode(RadioDsp.Encode(s)), Is.EqualTo(s).Within(0.03f + 0.03f * Math.Abs(s)));
        }
    }
}
