using System;
using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    public class TireModelTests
    {
        private static TireModel Model() => new TireModel(TireParams.ScoutAllTerrain);

        [Test]
        public void MagicFormula_PeaksAtConfiguredSlip()
        {
            var mf = new MagicFormula(new MagicFormulaParams(0.12f, 1.55f, 0.1f, 1f));
            float peak = mf.Evaluate(0.12f);
            Assert.That(peak, Is.EqualTo(1f).Within(1e-3f));
            Assert.Less(mf.Evaluate(0.10f), peak);
            Assert.Less(mf.Evaluate(0.14f), peak);
        }

        [TestCase(1.2f, 0.5f)]
        [TestCase(1.9f, -1.0f)]
        [TestCase(1.4f, 0.9f)]
        public void MagicFormula_PeakSolverWorksAcrossShapes(float c, float e)
        {
            var mf = new MagicFormula(new MagicFormulaParams(0.2f, c, e, 1f));
            Assert.That(mf.Evaluate(0.2f), Is.EqualTo(1f).Within(2e-3f));
        }

        [Test]
        public void MagicFormula_IsOdd()
        {
            var mf = new MagicFormula(new MagicFormulaParams(0.15f, 1.4f, 0.2f, 1f));
            Assert.That(mf.Evaluate(-0.07f), Is.EqualTo(-mf.Evaluate(0.07f)).Within(1e-6f));
        }

        [Test]
        public void ZeroSlip_ProducesNoForce()
        {
            Model().Evaluate(0f, 0f, 4000f, 1f, out float fx, out float fy, out float mz);
            Assert.AreEqual(0f, fx);
            Assert.AreEqual(0f, fy);
            Assert.AreEqual(0f, mz);
        }

        [Test]
        public void PureLongitudinal_PeakIsMuTimesLoad()
        {
            var p = TireParams.ScoutAllTerrain;
            Model().Evaluate(p.Longitudinal.PeakSlip, 0f, p.NominalLoad, 1f, out float fx, out float fy, out _);
            Assert.That(fx, Is.EqualTo(p.Longitudinal.PeakMu * p.NominalLoad).Within(5f));
            Assert.That(fy, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void SignConventions()
        {
            var m = Model();
            m.Evaluate(0.05f, 0f, 4000f, 1f, out float fxDrive, out _, out _);
            m.Evaluate(-0.05f, 0f, 4000f, 1f, out float fxBrake, out _, out _);
            m.Evaluate(0f, 0.05f, 4000f, 1f, out _, out float fyPos, out float mzPos);
            Assert.Greater(fxDrive, 0f);
            Assert.Less(fxBrake, 0f);
            Assert.Greater(fyPos, 0f);
            Assert.Less(mzPos, 0f, "self-aligning torque opposes lateral force about the normal");
        }

        [Test]
        public void CombinedSlip_StaysInsideFrictionEllipse()
        {
            var p = TireParams.ScoutAllTerrain;
            var m = Model();
            for (float k = -1f; k <= 1f; k += 0.05f)
            for (float a = -0.8f; a <= 0.8f; a += 0.05f)
            {
                m.Evaluate(k, a, p.NominalLoad, 1f, out float fx, out float fy, out _);
                float ex = fx / (p.Longitudinal.PeakMu * p.NominalLoad);
                float ey = fy / (p.Lateral.PeakMu * p.NominalLoad);
                Assert.LessOrEqual(ex * ex + ey * ey, 1.0001f, $"k={k} a={a}");
            }
        }

        [Test]
        public void CombinedSlip_LateralSlipReducesLongitudinalForce()
        {
            var m = Model();
            m.Evaluate(0.1f, 0f, 4000f, 1f, out float fxPure, out _, out _);
            m.Evaluate(0.1f, 0.15f, 4000f, 1f, out float fxCombined, out _, out _);
            Assert.Less(fxCombined, fxPure);
        }

        [Test]
        public void LoadSensitivity_MuDropsWithLoad()
        {
            var p = TireParams.ScoutAllTerrain;
            var m = Model();
            m.Evaluate(p.Longitudinal.PeakSlip, 0f, p.NominalLoad, 1f, out float f1, out _, out _);
            m.Evaluate(p.Longitudinal.PeakSlip, 0f, p.NominalLoad * 2f, 1f, out float f2, out _, out _);
            Assert.Greater(f2, f1, "more load = more force");
            Assert.Less(f2 / (2f * p.NominalLoad), f1 / p.NominalLoad, "but lower μ");
        }

        [Test]
        public void SurfaceGrip_ScalesForce()
        {
            var m = Model();
            m.Evaluate(0.1f, 0f, 4000f, 1f, out float dry, out _, out _);
            m.Evaluate(0.1f, 0f, 4000f, 0.5f, out float wet, out _, out _);
            Assert.That(wet, Is.EqualTo(dry * 0.5f).Within(1f));
        }
    }
}
