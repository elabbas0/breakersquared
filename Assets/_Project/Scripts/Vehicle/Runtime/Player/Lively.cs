using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// How things move when they are meant to look alive (<c>design/quick-specs/demo-polish-stand-up-motion-vitals-2026-12-03.md</c>):
    /// reaches on a minimum-jerk curve, the way a human arm goes; followers on a second-order spring that can lag,
    /// overshoot and settle, or start with a small counter-move, instead of an even blend that arrives dead.
    /// </summary>
    public static class Lively
    {
        /// <summary>Minimum-jerk: how a reach goes, slow out, quick through the middle, slow in.</summary>
        public static float MinJerk(float t) { t = Mathf.Clamp01(t); return t * t * t * (10f + t * (-15f + 6f * t)); }
        /// <summary>Minimum-jerk over a part of the run.</summary>
        public static float Span(float a, float b, float t) => MinJerk(Mathf.InverseLerp(a, b, t));
        /// <summary>Back a little first, then on: a run with anticipation (about 6 % back).</summary>
        public static float Anticipate(float t) { t = Mathf.Clamp01(t); const float s = 1.2f; return t * t * ((s + 1f) * t - s); }
        /// <summary>Past it a little, then back: a run that arrives with overshoot.</summary>
        public static float Overshoot(float t) { t = Mathf.Clamp01(t) - 1f; const float s = 1.4f; return t * t * ((s + 1f) * t + s) + 1f; }
        /// <summary>0 → 1 → 0 in the span, smooth at both ends.</summary>
        public static float Bump(float a, float b, float t) { float u = Mathf.InverseLerp(a, b, t); return u <= 0f || u >= 1f ? 0f : 0.5f - 0.5f * Mathf.Cos(u * 2f * Mathf.PI); }

        /// <summary>The constants of a second-order follower: frequency (Hz), damping (1 = no overshoot, below it overshoots) and response (above 1 overshoots at once, below 0 starts the wrong way).</summary>
        public readonly struct Feel
        {
            public readonly float K1, K2, K3;
            public Feel(float hz, float damping, float response)
            {
                float w = 2f * Mathf.PI * Mathf.Max(0.01f, hz);
                K1 = damping / (Mathf.PI * Mathf.Max(0.01f, hz));
                K2 = 1f / (w * w);
                K3 = response * damping / w;
            }
            /// <summary>K2 made safe for this step (the follower must not blow up on a long frame).</summary>
            public float K2For(float dt) => Mathf.Max(K2, Mathf.Max(dt * dt / 2f + dt * K1 / 2f, dt * K1));
        }

        /// <summary>A number following a target with a body's lag, overshoot and settle.</summary>
        public struct Spring
        {
            public float Value, Speed;
            private float _was;
            private bool _set;

            public void Snap(float to) { Value = to; Speed = 0f; _was = to; _set = true; }

            public float Step(float target, float dt, in Feel f)
            {
                if (!_set) Snap(target);
                if (dt <= 0f) return Value;
                float targetSpeed = (target - _was) / dt;
                _was = target;
                Value += dt * Speed;
                Speed += dt * (target + f.K3 * targetSpeed - Value - f.K1 * Speed) / f.K2For(dt);
                return Value;
            }
        }

        /// <summary>A point following a target the same way.</summary>
        public struct Spring3
        {
            public Vector3 Value, Speed;
            private Vector3 _was;
            private bool _set;

            public bool Ready => _set;
            public void Snap(Vector3 to) { Value = to; Speed = Vector3.zero; _was = to; _set = true; }

            public Vector3 Step(Vector3 target, float dt, in Feel f)
            {
                if (!_set) Snap(target);
                if (dt <= 0f) return Value;
                Vector3 targetSpeed = (target - _was) / dt;
                _was = target;
                Value += dt * Speed;
                Speed += dt * (target + f.K3 * targetSpeed - Value - f.K1 * Speed) / f.K2For(dt);
                return Value;
            }
        }
    }
}
