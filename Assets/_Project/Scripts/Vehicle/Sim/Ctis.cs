using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Central tyre inflation presets, like the driver's selector on a KamAZ.</summary>
    public enum CtisMode { Road = 0, Dirt = 1, Mud = 2, Sand = 3 }

    /// <summary>
    /// Central tyre inflation system: every wheel's air pressure, the mode targets, how fast the valves move air,
    /// what that costs the brake reservoir, and what the pressure does to each tyre. Pure C#, so it is tested.
    /// Pressures are gauge bar.
    /// </summary>
    public sealed class CtisSystem
    {
        public readonly int WheelCount;
        public readonly float Nominal;
        /// <summary>Gauge pressure per wheel (bar).</summary>
        public readonly float[] Pressure;
        /// <summary>Pressure each mode aims for, as a fraction of nominal.</summary>
        public readonly float[] ModeFraction = { 1.00f, 0.65f, 0.42f, 0.21f };
        public CtisMode Mode { get; private set; } = CtisMode.Road;
        /// <summary>Wheels that have lost their air (set by <see cref="Puncture"/>).</summary>
        public readonly bool[] Punctured;

        /// <summary>Deflation through the wheel valves (bar/s per wheel).</summary>
        public float DeflateRate = 0.10f;
        /// <summary>Inflation (bar/s per wheel). Slow: the supply is the brake compressor.</summary>
        public float InflateRate = 0.04f;
        /// <summary>Reservoir pressure below which inflation stops, so the brakes keep their air (bar).</summary>
        public float ReservoirFloor = 6.0f;
        /// <summary>Reservoir bar spent per bar of tyre pressure added, summed over wheels.</summary>
        public float ReservoirCost = 0.06f;
        /// <summary>Leak from a punctured tyre (bar/s).</summary>
        public float PunctureLeak = 0.18f;
        public float MinPressure = 0.15f;

        public CtisSystem(int wheelCount, float nominalBar)
        {
            WheelCount = wheelCount;
            Nominal = Math.Max(0.5f, nominalBar);
            Pressure = new float[wheelCount];
            Punctured = new bool[wheelCount];
            for (int i = 0; i < wheelCount; i++) Pressure[i] = Nominal;
        }

        public float Target => Nominal * ModeFraction[(int)Mode];

        public void SelectMode(CtisMode mode) => Mode = mode;

        /// <summary>Step one mode toward lower pressure (−1) or higher pressure (+1). Returns the new mode.</summary>
        public CtisMode Step(int direction)
        {
            int m = MathX.Clamp((int)Mode - direction, 0, ModeFraction.Length - 1);   // higher index = lower pressure
            Mode = (CtisMode)m;
            return Mode;
        }

        public void Puncture(int wheel) { if (wheel >= 0 && wheel < WheelCount) Punctured[wheel] = true; }
        public void Repair() { Array.Clear(Punctured, 0, WheelCount); }

        /// <summary>Move the air. <paramref name="reservoir"/> is the brake reservoir pressure and is reduced by what the tyres take.</summary>
        public void Update(float dt, ref float reservoir)
        {
            float target = Target;
            float added = 0f;
            for (int i = 0; i < WheelCount; i++)
            {
                float p = Pressure[i];
                if (Punctured[i])
                {
                    p -= PunctureLeak * dt * (0.35f + 0.65f * p / Nominal);
                }
                else if (p > target)
                {
                    p = Math.Max(target, p - DeflateRate * dt);
                }
                else if (p < target && reservoir > ReservoirFloor)
                {
                    float dp = Math.Min(target - p, InflateRate * dt);
                    p += dp;
                    added += dp;
                }
                Pressure[i] = MathX.Clamp(p, MinPressure, Nominal * 1.2f);
            }
            reservoir = Math.Max(0f, reservoir - added * ReservoirCost);
        }

        /// <summary>True while any wheel is still moving toward the target or leaking.</summary>
        public bool Active
        {
            get
            {
                float t = Target;
                for (int i = 0; i < WheelCount; i++)
                    if (Punctured[i] || Math.Abs(Pressure[i] - t) > 0.02f) return true;
                return false;
            }
        }

        // ---- What the pressure does to one tyre ----

        public float Ratio(int wheel) => MathX.Clamp(Pressure[wheel] / Nominal, 0.1f, 1.25f);

        /// <summary>Radial and carcass stiffness multiplier: part carcass, part air.</summary>
        public static float StiffnessScale(float ratio) => 0.26f + 0.74f * ratio;

        /// <summary>
        /// μ multiplier. A flatter tyre has a longer patch: on soft or loose ground it bites much harder; on hard
        /// ground it gains a little then squirms and loses some.
        /// </summary>
        public static float GripScale(float ratio, float softness)
        {
            float soft = MathF.Min(1.65f, MathF.Pow(ratio, -0.30f));
            float hard = MathF.Min(1.05f, 0.82f + 0.18f * ratio) * (ratio < 0.3f ? 0.9f + ratio / 3f : 1f);
            return MathX.Lerp(hard, soft, softness);
        }

        /// <summary>Rolling resistance multiplier: flexing costs energy on hard ground, floating saves sinkage on soft ground.</summary>
        public static float RollingScale(float ratio, float softness)
        {
            float hard = MathF.Pow(ratio, -0.45f);
            float soft = MathF.Pow(ratio, 0.5f);
            return MathX.Lerp(hard, soft, softness);
        }

        /// <summary>Slip relaxation length multiplier: low pressure makes steering and traction responses lag.</summary>
        public static float RelaxationScale(float ratio) => MathX.Clamp(MathF.Pow(ratio, -0.5f), 1f, 2.3f);

        /// <summary>How soft the ground is, 0 (hard pack) .. 1 (mud), from the surface's rolling-resistance multiplier.</summary>
        public static float Softness(float surfaceRollingResistance) => MathX.Clamp01((surfaceRollingResistance - 1.6f) / 6f);
    }
}
