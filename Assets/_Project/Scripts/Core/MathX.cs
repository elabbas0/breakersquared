using System;
using System.Runtime.CompilerServices;

namespace Breaker.Core
{
    /// <summary>Engine-free float math helpers (UnityEngine.Mathf is not available in pure assemblies).</summary>
    public static class MathX
    {
        public const float Pi = 3.14159265358979f;
        public const float TwoPi = 2f * Pi;
        public const float Deg2Rad = Pi / 180f;
        public const float Rad2Deg = 180f / Pi;
        public const float RpmToRadPerSec = TwoPi / 60f;
        public const float RadPerSecToRpm = 60f / TwoPi;
        public const float Gravity = 9.81f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float InverseLerp(float a, float b, float v) =>
            Math.Abs(b - a) < 1e-12f ? 0f : Clamp01((v - a) / (b - a));

        /// <summary>Hermite smoothstep of t in [0,1].</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float SmoothStep01(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sign(float v) => v > 0f ? 1f : (v < 0f ? -1f : 0f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Sqr(float v) => v * v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            float d = target - current;
            if (Math.Abs(d) <= maxDelta) return target;
            return current + Sign(d) * maxDelta;
        }

        /// <summary>True when the value is a finite number (not NaN / infinity).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
