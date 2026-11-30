using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Steady-state tire force model: simplified Pacejka per axis, load sensitivity, combined slip via the
    /// normalised slip vector (gives a friction ellipse), surface grip scaling and self-aligning torque.
    /// Stateless; the transient (relaxation) state lives in <see cref="WheelSim"/>.
    /// Sign convention (contact frame): +X = rolling direction, +Y = along the axle (vehicle right).
    /// </summary>
    public sealed class TireModel
    {
        public readonly MagicFormula Long;
        public readonly MagicFormula Lat;
        private readonly float _nominalLoad;
        private readonly float _loadSensitivity;
        private readonly float _trail;

        public TireModel(in TireParams p)
        {
            Long = new MagicFormula(p.Longitudinal);
            Lat = new MagicFormula(p.Lateral);
            _nominalLoad = Math.Max(1f, p.NominalLoad);
            _loadSensitivity = Math.Max(0f, p.LoadSensitivity);
            _trail = Math.Max(0f, p.PneumaticTrail);
        }

        /// <summary>Friction coefficient multiplier from load sensitivity (≥ 0.3).</summary>
        public float LoadScale(float fz)
        {
            return Math.Max(0.3f, 1f - _loadSensitivity * (fz / _nominalLoad - 1f));
        }

        /// <summary>
        /// Combined-slip tire forces.
        /// </summary>
        /// <param name="slipRatio">κ = (ωR − Vx)/|Vx|. Positive = driving (force forward).</param>
        /// <param name="slipAngle">α (rad), defined so positive α produces positive Fy (force opposes lateral sliding).</param>
        /// <param name="fz">Normal load (N), ≥ 0.</param>
        /// <param name="grip">Surface μ multiplier (1 = reference surface).</param>
        /// <param name="fx">Longitudinal force along the contact forward axis (N).</param>
        /// <param name="fy">Lateral force along the contact lateral axis (N).</param>
        /// <param name="mz">Self-aligning torque about the contact normal (N·m).</param>
        public void Evaluate(float slipRatio, float slipAngle, float fz, float grip,
                             out float fx, out float fy, out float mz, float loose = 0f)
        {
            fx = 0f; fy = 0f; mz = 0f;
            if (fz <= 0f || grip <= 0f) return;

            // Loose ground gives way under the tread: it takes more slip to reach the most it will give.
            loose = loose < 0f ? 0f : loose > 1f ? 1f : loose;
            float stretch = 1f + 1.6f * loose;
            float sx = slipRatio / (Long.PeakSlip * stretch);
            float sy = slipAngle / (Lat.PeakSlip * stretch);
            float s = MathF.Sqrt(sx * sx + sy * sy);
            if (s < 1e-6f) return;
            // Past that, a tyre on a hard road lets go; one on loose ground goes on pushing a wave of it along.
            float past = s > 1f ? 1f + (s - 1f) * (1f - 0.85f * loose) : s;

            float muScale = LoadScale(fz) * grip;
            float dx = Long.PeakMu * muScale * fz;
            float dy = Lat.PeakMu * muScale * fz;

            // Evaluate each axis' curve at the *combined* slip magnitude, then project back along the slip direction.
            float fxMag = dx * Long.Evaluate(past * Long.PeakSlip);
            float fyMag = dy * Lat.Evaluate(past * Lat.PeakSlip);
            fx = fxMag * (sx / s);
            fy = fyMag * (sy / s);

            // Pneumatic trail collapses as the patch saturates.
            float trail = _trail * Math.Max(0f, 1f - s);
            mz = -trail * fy;
        }

        /// <summary>Maximum friction force magnitude available at this load (largest axis).</summary>
        public float MaxForce(float fz, float grip)
        {
            if (fz <= 0f) return 0f;
            return Math.Max(Long.PeakMu, Lat.PeakMu) * LoadScale(fz) * grip * fz;
        }
    }
}
