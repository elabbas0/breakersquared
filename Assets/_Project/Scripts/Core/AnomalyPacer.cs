using System;

namespace Breaker.Core
{
    /// <summary>
    /// When the unexplained things happen. Often enough that every session has some, never so often that they are
    /// routine: a <b>whisper</b> (small, easy to miss) every six to ten minutes, an <b>event</b> (you will talk
    /// about it) every twenty to thirty; never in the first twenty minutes, never within four minutes of each
    /// other, and only when the moment suits (dark, alone, no signal: the game says how well it suits, 0..1).
    /// Something that is due waits for its moment rather than being thrown away.
    /// <para>Seeded, with no engine in it: the same seed gives the same evening.</para>
    /// </summary>
    public sealed class AnomalyPacer
    {
        public enum Level { Off, Subtle, Normal, Unsettling }
        public enum Kind { None, Whisper, Event }

        public const float QuietStart = 20f * 60f, Gap = 4f * 60f;

        public readonly Level Setting;
        /// <summary>Seconds of play so far.</summary>
        public float Elapsed { get; private set; }
        public int Whispers { get; private set; }
        public int Events { get; private set; }

        private readonly Random _rng;
        private float _whisperAt, _eventAt, _last = -1e9f;

        public AnomalyPacer(int seed, Level setting, float alreadyPlayed = 0f)
        {
            Setting = setting;
            _rng = new Random(seed);
            Elapsed = Math.Max(0f, alreadyPlayed);
            float start = Math.Max(QuietStart, Elapsed);
            _whisperAt = start + Between(1f, 5f) * 60f;
            _eventAt = start + Between(8f, 16f) * 60f;
        }

        private float Between(float a, float b) => a + (b - a) * (float)_rng.NextDouble();
        private float Pace => Setting == Level.Unsettling ? 0.7f : 1f;

        /// <summary>
        /// A step of play. <paramref name="suits"/> is how well this moment suits (0 broad daylight in company ..
        /// 1 alone at night in the rain with no signal). Returns what should happen now, if anything.
        /// </summary>
        public Kind Step(float dt, float suits)
        {
            if (Setting == Level.Off || dt <= 0f) return Kind.None;
            Elapsed += dt;
            if (Elapsed < QuietStart || Elapsed - _last < Gap) return Kind.None;
            if (Setting != Level.Subtle && Elapsed >= _eventAt && suits >= 0.5f)
            {
                _last = Elapsed;
                _eventAt = Elapsed + Between(20f, 30f) * 60f * Pace;
                // An event stands in for the whisper that was coming.
                _whisperAt = Math.Max(_whisperAt, Elapsed + Between(6f, 10f) * 60f * Pace);
                Events++;
                return Kind.Event;
            }
            if (Elapsed >= _whisperAt && suits >= 0.2f)
            {
                _last = Elapsed;
                _whisperAt = Elapsed + Between(6f, 10f) * 60f * Pace;
                Whispers++;
                return Kind.Whisper;
            }
            return Kind.None;
        }

        /// <summary>A whole number below <paramref name="count"/>, from the same seed (which thing happens).</summary>
        public int Pick(int count) => count <= 0 ? 0 : _rng.Next(count);
    }
}
