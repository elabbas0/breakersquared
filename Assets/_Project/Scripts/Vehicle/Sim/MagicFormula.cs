using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Authoring parameters for one axis of the simplified Pacejka "Magic Formula".
    /// Instead of the raw stiffness factor B, designers set the slip at which the force peaks; B is derived.
    /// </summary>
    [Serializable]
    public struct MagicFormulaParams
    {
        /// <summary>Slip at peak force. Longitudinal: slip ratio (≈0.08–0.15). Lateral: slip angle in radians (≈0.10–0.20).</summary>
        public float PeakSlip;

        /// <summary>Shape factor C in (1, 2). Lower = force stays high after the peak (sliding μ ≈ sin(C·π/2)·peak μ).</summary>
        public float Shape;

        /// <summary>Curvature factor E (≤ 0.95). Positive sharpens the peak, negative rounds it.</summary>
        public float Curvature;

        /// <summary>Peak friction coefficient at nominal load on the reference surface.</summary>
        public float PeakMu;

        public MagicFormulaParams(float peakSlip, float shape, float curvature, float peakMu)
        {
            PeakSlip = peakSlip;
            Shape = shape;
            Curvature = curvature;
            PeakMu = peakMu;
        }
    }

    /// <summary>
    /// Normalised Magic Formula curve y(x) = sin(C·atan(Bx − E(Bx − atan Bx))), peak value 1 at x = PeakSlip.
    /// </summary>
    public readonly struct MagicFormula
    {
        public readonly float B;
        public readonly float C;
        public readonly float E;
        public readonly float PeakSlip;
        public readonly float PeakMu;

        public MagicFormula(in MagicFormulaParams p)
        {
            PeakSlip = Math.Max(1e-4f, p.PeakSlip);
            C = MathX.Clamp(p.Shape, 1.01f, 1.99f);
            E = Math.Min(p.Curvature, 0.95f);
            PeakMu = Math.Max(0f, p.PeakMu);
            B = SolveStiffness(PeakSlip, C, E);
        }

        /// <summary>Normalised force in [-1, 1] for a signed slip.</summary>
        public float Evaluate(float slip)
        {
            float bx = B * slip;
            float phi = bx - E * (bx - MathF.Atan(bx));
            return MathF.Sin(C * MathF.Atan(phi));
        }

        /// <summary>Normalised force at very large slip (the sliding plateau).</summary>
        public float SlidingRatio => MathF.Sin(C * MathX.Pi * 0.5f);

        /// <summary>
        /// The peak of sin(C·atan(φ)) is at φ* = tan(π / 2C). Solve z(1−E) + E·atan(z) = φ* for z = B·PeakSlip.
        /// The left side is strictly increasing in z for E &lt; 1, so Newton converges from z = φ*.
        /// </summary>
        public static float SolveStiffness(float peakSlip, float c, float e)
        {
            double phiStar = Math.Tan(Math.PI / (2.0 * c));
            double z = phiStar;
            for (int i = 0; i < 30; i++)
            {
                double f = z * (1.0 - e) + e * Math.Atan(z) - phiStar;
                double df = (1.0 - e) + e / (1.0 + z * z);
                double step = f / df;
                z -= step;
                if (z < 1e-6) z = 1e-6;
                if (Math.Abs(step) < 1e-9) break;
            }
            return (float)(z / peakSlip);
        }
    }
}
