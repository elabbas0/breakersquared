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

        public SurfaceParams(float grip, float rollingResistance)
        {
            Grip = grip;
            RollingResistance = rollingResistance;
        }

        public static SurfaceParams Default => new SurfaceParams(1f, 1f);
    }
}
