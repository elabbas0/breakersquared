using System;

namespace Breaker.Core
{
    /// <summary>
    /// Whether a body is conscious, and what becomes of one that is not. A faint is light, serious or critical.
    /// Left alone it gets worse or better depending on where the body lies: in the warm a light case comes round by
    /// itself in a few minutes; outside in the cold it goes from light to serious to critical to dead in about a
    /// quarter of an hour, sooner in the wet; in water there is about a minute. None of these times is ever shown
    /// to anyone. No engine in it: the game says each step where the body is.
    /// </summary>
    public sealed class Condition
    {
        public enum State { Fine, Unconscious, Dead }
        public enum Severity { Light, Serious, Critical }
        public enum Place { Warm, Cold, Water }
        public enum Mercy { Forgiving, Normal, Harsh }

        public State Now { get; private set; } = State.Fine;
        public Severity How { get; private set; }
        public Mercy Rules = Mercy.Normal;
        /// <summary>Seconds unconscious so far.</summary>
        public float Out { get; private set; }

        private float _worse, _better;
        private readonly Random _rng;
        private float _wakeAfter;

        public Condition(int seed = 1) { _rng = new Random(seed); }

        public bool Conscious => Now == State.Fine;

        /// <summary>The body goes down.</summary>
        public void Faint(Severity severity)
        {
            if (Now == State.Dead) return;
            if (Now == State.Unconscious && severity <= How) return;
            Now = State.Unconscious;
            How = severity;
            if (Out <= 0f) _wakeAfter = 240f + 120f * (float)_rng.NextDouble();       // four to six minutes for a light case in the warm
            _worse = 0f;
            _better = 0f;
        }

        /// <summary>A step of <paramref name="dt"/> seconds lying in <paramref name="place"/>. <paramref name="harsh"/>: wet, night or rain make the cold work faster (0..1).</summary>
        public void Step(float dt, Place place, float harsh = 0f)
        {
            if (Now != State.Unconscious || dt <= 0f) return;
            Out += dt;
            float speed = Rules == Mercy.Harsh ? 1.4f : 1f;
            if (place == Place.Water)
            {
                _worse += dt * speed;
                if (_worse >= 60f) Die();
                return;
            }
            if (place == Place.Cold)
            {
                _better = 0f;
                _worse += dt * speed * (1f + 0.45f * Math.Max(0f, Math.Min(1f, harsh)));
                // Light for three minutes, serious for five more, critical for five more.
                if (How == Severity.Light && _worse >= 180f) { How = Severity.Serious; _worse = 0f; }
                else if (How == Severity.Serious && _worse >= 300f) { How = Severity.Critical; _worse = 0f; }
                else if (How == Severity.Critical && _worse >= 300f) Die();
                return;
            }
            // In the warm nothing gets worse, and what is not critical mends.
            _worse = 0f;
            _better += dt * (Rules == Mercy.Forgiving ? 2f : 1f);
            if (How == Severity.Light && _better >= _wakeAfter) Wake();
            else if (How == Severity.Serious && _better >= _wakeAfter * 1.8f) Wake();
        }

        /// <summary>Hot sweet tea, a bandage, a doctor: one step better, and a light case comes round.</summary>
        public void Treat()
        {
            if (Now != State.Unconscious) return;
            if (How == Severity.Light) Wake();
            else { How = How - 1; _worse = 0f; }
        }

        public void Wake()
        {
            if (Now != State.Unconscious) return;
            Now = State.Fine;
            Out = 0f;
            _worse = _better = 0f;
        }

        private void Die()
        {
            if (Rules == Mercy.Forgiving) { How = Severity.Critical; _worse = 0f; return; }       // nobody dies on Forgiving
            Now = State.Dead;
        }

        /// <summary>Back from the dead: the replacement driver, the next morning.</summary>
        public void Replace()
        {
            Now = State.Fine;
            Out = 0f;
            _worse = _better = 0f;
        }

        /// <summary>What someone kneeling by the body can tell, and no more.</summary>
        public string Check(bool cold, bool bleeding)
        {
            if (Now == State.Dead) return "NOT BREATHING";
            if (Now == State.Fine) return "AWAKE";
            return "BREATHING" + (cold ? " · COLD" : " · WARM") + (bleeding ? " · BLEEDING" : "");
        }
    }
}
