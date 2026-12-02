using System;

namespace Breaker.Core
{
    /// <summary>
    /// What a long cold working day does to a body: thirst, hunger and warmth, each from 1 (fine) down to 0
    /// (empty). They run down with time, faster on foot and in the cold and wet, and come back with a drink, a
    /// meal, a heated cab or a stove. Low ones make the body slower and shakier; nothing here kills by itself.
    /// No engine in it: the game says each step what the body is doing and where it is.
    /// </summary>
    public sealed class BodyNeeds
    {
        public enum Level { Off, Relaxed, Normal, Hardy }

        /// <summary>1 = fine, 0 = empty.</summary>
        public float Thirst = 1f, Hunger = 1f, Warmth = 1f;
        public Level Difficulty = Level.Normal;

        // Seconds from full to empty at rest, on Normal.
        private const float ThirstTime = 70f * 60f, HungerTime = 110f * 60f, ColdDryTime = 45f * 60f, ColdWetTime = 25f * 60f, WarmUpTime = 4f * 60f;

        private float Rate => Difficulty == Level.Off ? 0f : Difficulty == Level.Relaxed ? 0.5f : Difficulty == Level.Hardy ? 1.35f : 1f;

        /// <summary>
        /// A step of <paramref name="dt"/> seconds. <paramref name="effort"/>: 0 sitting, 1 walking, 2 running or
        /// working. <paramref name="sheltered"/>: in a heated cab or by a stove. <paramref name="wet"/>: 0 dry .. 1
        /// in heavy rain. <paramref name="airCelsius"/>: the air outside.
        /// </summary>
        public void Step(float dt, float effort, bool sheltered, float wet, float airCelsius)
        {
            float rate = Rate;
            if (rate <= 0f || dt <= 0f) return;
            effort = effort < 0f ? 0f : effort > 2f ? 2f : effort;
            wet = wet < 0f ? 0f : wet > 1f ? 1f : wet;
            float cold = airCelsius >= 12f ? 0f : airCelsius <= -10f ? 1.5f : (12f - airCelsius) / 14.7f;      // 0 mild .. 1 about freezing .. 1.5 bitter
            Thirst -= dt * rate / ThirstTime * (1f + 0.3f * effort);
            Hunger -= dt * rate / HungerTime * (1f + 0.15f * effort) * (sheltered ? 1f : 1f + 0.2f * cold);
            if (sheltered) Warmth += dt / WarmUpTime;
            else
            {
                float time = ColdDryTime + (ColdWetTime - ColdDryTime) * wet;
                // Moving keeps a body warmer; an empty stomach makes the cold bite sooner.
                Warmth -= dt * rate * cold / time * (1f - 0.2f * effort) * (Hunger < 0.2f ? 1.3f : 1f);
            }
            Thirst = Clamp01(Thirst); Hunger = Clamp01(Hunger); Warmth = Clamp01(Warmth);
        }

        public void Drink(float thirst, float warmth = 0f) { Thirst = Clamp01(Thirst + thirst); Warmth = Clamp01(Warmth + warmth); }
        public void Eat(float hunger, float warmth = 0f) { Hunger = Clamp01(Hunger + hunger); Warmth = Clamp01(Warmth + warmth); }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Low(float need, float from) => need >= from ? 0f : (from - need) / from;      // 0 until it falls below "from", 1 at empty
        private bool Felt => Difficulty == Level.Normal || Difficulty == Level.Hardy;

        /// <summary>How fast the body walks, as a share of its usual pace.</summary>
        public float WalkSpeed => Felt ? 1f - 0.22f * Math.Max(Low(Thirst, 0.12f), Low(Hunger, 0.1f)) - 0.12f * Low(Warmth, 0.2f) : 1f;
        /// <summary>How much the hands shake, 0..1 (hunger and cold).</summary>
        public float Tremble => Felt ? Math.Min(1f, 0.7f * Low(Hunger, 0.3f) + 0.8f * Low(Warmth, 0.35f)) : 0f;
        /// <summary>How hard the body shivers, 0..1.</summary>
        public float Shiver => Low(Warmth, 0.4f);
        /// <summary>How much longer anything done with the hands takes (1 = as usual).</summary>
        public float Fumble => Felt ? 1f + 0.2f * Low(Hunger, 0.3f) + 0.35f * Low(Warmth, 0.3f) : 1f;
        /// <summary>Any need at empty.</summary>
        public bool Spent => Difficulty != Level.Off && (Thirst <= 0f || Hunger <= 0f || Warmth <= 0f);

        /// <summary>Beats a minute, for the vitals panel: up with effort, up as the body struggles.</summary>
        public float HeartRate(float effort) => 64f + 26f * Math.Min(2f, Math.Max(0f, effort)) + 18f * Low(Thirst, 0.3f) + 14f * Low(Warmth, 0.3f) + 8f * Low(Hunger, 0.2f);
        /// <summary>Body temperature in °C: 36.8 warm, falling toward 34 as warmth runs out.</summary>
        public float BodyCelsius => 34f + 2.8f * (float)Math.Sqrt(Warmth);

        /// <summary>"HUNGRY · THIRSTY · COLD", or "" when nothing is low.</summary>
        public string Status()
        {
            string s = "";
            if (Hunger < 0.3f) s = "HUNGRY";
            if (Thirst < 0.3f) s += (s.Length > 0 ? " · " : "") + "THIRSTY";
            if (Warmth < 0.4f) s += (s.Length > 0 ? " · " : "") + "COLD";
            return s;
        }
    }
}
