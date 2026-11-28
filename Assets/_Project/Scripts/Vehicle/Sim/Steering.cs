using System;

namespace Breaker.Vehicle.Sim
{
    public static class Steering
    {
        /// <summary>
        /// Splits a bicycle-model steer angle into left/right wheel angles.
        /// </summary>
        /// <param name="angle">Steer angle (rad), positive = turning right.</param>
        /// <param name="wheelbase">Distance from this axle to the turn-centre axle (m).</param>
        /// <param name="track">Track width of the axle (m).</param>
        /// <param name="ackermann">0 = parallel steer, 1 = ideal Ackermann.</param>
        public static void Ackermann(float angle, float wheelbase, float track, float ackermann,
                                     out float left, out float right)
        {
            left = right = angle;
            if (Math.Abs(angle) < 1e-5f || wheelbase <= 0f || ackermann <= 0f) return;

            float radius = wheelbase / MathF.Tan(Math.Abs(angle)); // turn radius at axle centre
            float inner = MathF.Atan(wheelbase / Math.Max(0.01f, radius - track * 0.5f));
            float outer = MathF.Atan(wheelbase / (radius + track * 0.5f));
            float a = Math.Abs(angle);
            inner = a + (inner - a) * ackermann;
            outer = a + (outer - a) * ackermann;

            float sign = Math.Sign(angle);
            if (angle > 0f) { right = inner * sign; left = outer * sign; }
            else { left = inner * sign; right = outer * sign; }
        }
    }
}
