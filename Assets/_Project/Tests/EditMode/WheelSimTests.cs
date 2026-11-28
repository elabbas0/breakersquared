using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    public class WheelSimTests
    {
        private static WheelContact Ground(float pen, float vx = 0f, float vy = 0f) => new WheelContact
        {
            Grounded = true,
            Penetration = pen,
            NormalDotStrut = 1f,
            LongSpeed = vx,
            LatSpeed = vy,
            GravityAlongStrut = -9.81f,
            Surface = SurfaceParams.Default,
        };

        [Test]
        public void NormalForce_IsRadialSpring()
        {
            var w = new WheelSim(TireParams.ScoutAllTerrain, SuspensionParams.ScoutFront);
            w.BeginTick(Ground(0.02f));
            w.ComputeNormalForce(0f);
            Assert.That(w.NormalForce, Is.EqualTo(TireParams.ScoutAllTerrain.RadialStiffness * 0.02f).Within(1f));
            Assert.IsFalse(w.RimContact);
        }

        [Test]
        public void DeepDeflection_HitsRim()
        {
            var t = TireParams.ScoutAllTerrain;
            var w = new WheelSim(t, SuspensionParams.ScoutFront);
            w.BeginTick(Ground(t.SidewallHeight + 0.01f));
            w.ComputeNormalForce(0f);
            Assert.IsTrue(w.RimContact);
            Assert.Greater(w.NormalForce, t.RadialStiffness * t.SidewallHeight + t.RimStiffness * 0.009f);
        }

        [Test]
        public void SlipRelaxation_ConvergesToSteadyStateSlipRatio()
        {
            var w = new WheelSim(TireParams.ScoutAllTerrain, SuspensionParams.ScoutFront);
            const float v = 10f;
            w.BeginTick(Ground(0.02f, v));
            w.ComputeNormalForce(0f);
            float r = w.RollingRadius;
            w.AngularVelocity = v * 1.05f / r; // κ = 0.05
            for (int i = 0; i < 2000; i++)
            {
                w.ComputeNormalForce(0f);
                w.ComputeTireForces(0.00125f);
            }
            Assert.That(w.SlipRatio, Is.EqualTo(0.05f).Within(1e-3f));
            Assert.Greater(w.LongForce, 0f);
        }

        [Test]
        public void SlipRelaxation_StableAtHighSpeedAndLargeStep()
        {
            var w = new WheelSim(TireParams.ScoutAllTerrain, SuspensionParams.ScoutFront);
            w.BeginTick(Ground(0.02f, 80f, 5f));
            w.AngularVelocity = 0f; // locked wheel at 80 m/s
            for (int i = 0; i < 200; i++)
            {
                w.ComputeNormalForce(0f);
                w.ComputeTireForces(0.05f);
                Assert.IsFalse(float.IsNaN(w.LongForce));
            }
            Assert.That(w.SlipRatio, Is.EqualTo(-1f).Within(0.01f));
        }

        [Test]
        public void Airborne_HubDropsToFullDroop()
        {
            var w = new WheelSim(TireParams.ScoutAllTerrain, SuspensionParams.ScoutFront);
            w.Reset(0.2f);
            w.BeginTick(new WheelContact { Grounded = false, GravityAlongStrut = -9.81f });
            for (int i = 0; i < 400; i++)
            {
                w.ComputeNormalForce(0f);
                w.ComputeTireForces(0.00125f);
                w.IntegrateHub(0.00125f, 0f);
            }
            Assert.AreEqual(0f, w.Compression);
            // Hanging on the droop stop the chassis carries the hub's weight.
            Assert.That(w.StrutForce, Is.EqualTo(-w.HubMass * 9.81f).Within(1f));
        }

        [Test]
        public void Damper_ReboundStifferThanBump()
        {
            var s = SuspensionParams.ScoutFront;
            var w = new WheelSim(TireParams.ScoutAllTerrain, s);
            w.Compression = 0.1f;
            w.CompressionVelocity = 0f;
            float stat = w.StrutBaseForce();
            w.CompressionVelocity = 0.1f;
            float bump = w.StrutBaseForce() - stat;
            w.CompressionVelocity = -0.1f;
            float rebound = stat - w.StrutBaseForce();
            Assert.Greater(rebound, bump);
            Assert.That(bump, Is.EqualTo(s.BumpDamping * 0.1f).Within(0.5f));
        }
    }
}
