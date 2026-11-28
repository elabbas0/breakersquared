using System;

namespace Breaker.Core
{
    /// <summary>
    /// Piecewise-linear lookup table sampled at uniform X spacing from 0 to <see cref="XMax"/>.
    /// Serializable plain data so it can live inside ScriptableObject configs and be edited in the inspector.
    /// Evaluation is allocation-free and clamps outside the range.
    /// </summary>
    [Serializable]
    public struct UniformCurve
    {
        /// <summary>X value of the last sample. Samples are at i * XMax / (Values.Length - 1).</summary>
        public float XMax;

        /// <summary>Y values. Needs at least 2 entries.</summary>
        public float[] Values;

        public UniformCurve(float xMax, params float[] values)
        {
            XMax = xMax;
            Values = values;
        }

        public bool IsValid => Values != null && Values.Length >= 2 && XMax > 0f;

        public float Evaluate(float x)
        {
            float[] v = Values;
            if (v == null || v.Length == 0) return 0f;
            if (v.Length == 1 || XMax <= 0f) return v[0];

            float u = x / XMax * (v.Length - 1);
            if (u <= 0f) return v[0];
            int last = v.Length - 1;
            if (u >= last) return v[last];
            int i = (int)u;
            float t = u - i;
            return v[i] + (v[i + 1] - v[i]) * t;
        }

        /// <summary>Largest Y value in the table (used for e.g. torque converter sizing).</summary>
        public float MaxValue()
        {
            if (Values == null || Values.Length == 0) return 0f;
            float m = Values[0];
            for (int i = 1; i < Values.Length; i++) if (Values[i] > m) m = Values[i];
            return m;
        }
    }
}
