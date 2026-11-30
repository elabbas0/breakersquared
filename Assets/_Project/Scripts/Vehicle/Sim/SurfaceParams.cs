using System;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Surface properties as seen by a tire. M4 adds sinkage/deformability.</summary>
    [Serializable]
    public struct SurfaceParams
    {
        /// <summary>Peak μ multiplier relative to the tire's reference surface (dry asphalt = 1).</summary>
        public float Grip;
        /// <summary>Multiplier on the tire's rolling resistance coefficient.</summary>
        public float RollingResistance;
        /// <summary>
        /// 0 = a hard surface the tyre grips and then lets go of; 1 = loose ground that it ploughs. On loose ground
        /// the grip builds over much more slip, and a sliding or spinning tyre loses little of it: the truck drifts
        /// and can be held there, where on asphalt it breaks away.
        /// </summary>
        public float Loose;

        public SurfaceParams(float grip, float rollingResistance)
        {
            Grip = grip;
            RollingResistance = rollingResistance;
            Loose = 0f;
        }

        public static SurfaceParams Default => new SurfaceParams(1f, 1f);
    }
}
