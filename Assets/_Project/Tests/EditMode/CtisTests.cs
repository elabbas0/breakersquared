using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    /// <summary>Central tyre inflation: the air moves at a sane rate, costs brake air, and each effect goes the right way.</summary>
    public class CtisTests
    {
        private static CtisSystem Make() => new CtisSystem(6, TireParams.HaulerOffroad.NominalPressure);

        [Test]
        public void StartsAtNominalInRoadMode()
        {
            CtisSystem c = Make();
            Assert.AreEqual(CtisMode.Road, c.Mode);
            foreach (float p in c.Pressure) Assert.AreEqual(c.Nominal, p, 1e-4f);
            Assert.IsFalse(c.Active);
        }

        [Test]
        public void SteppingDownAndUpWalksTheModes()
        {
            CtisSystem c = Make();
            Assert.AreEqual(CtisMode.Dirt, c.Step(-1));
            Assert.AreEqual(CtisMode.Mud, c.Step(-1));
            Assert.AreEqual(CtisMode.Sand, c.Step(-1));
            Assert.AreEqual(CtisMode.Sand, c.Step(-1));        // clamped at the bottom
            Assert.AreEqual(CtisMode.Mud, c.Step(1));
            c.SelectMode(CtisMode.Road);
            Assert.AreEqual(CtisMode.Road, c.Step(1));          // clamped at the top
        }

        [Test]
        public void DeflatesToTheTargetAndStopsThere()
        {
            CtisSystem c = Make();
            float reservoir = 8f;
            c.SelectMode(CtisMode.Mud);
            for (int i = 0; i < 60 * 120; i++) c.Update(1f / 60f, ref reservoir);
            foreach (float p in c.Pressure) Assert.AreEqual(c.Target, p, 1e-3f);
            Assert.IsFalse(c.Active);
            Assert.AreEqual(8f, reservoir, 1e-4f, "letting air out costs the brake reservoir nothing");
        }

        [Test]
        public void InflatingIsSlowerThanDeflatingAndSpendsReservoirAir()
        {
            CtisSystem c = Make();
            float reservoir = 8f;
            c.SelectMode(CtisMode.Sand);
            float t = 0f;
            while (c.Pressure[0] > c.Target + 1e-3f) { c.Update(1f / 60f, ref reservoir); t += 1f / 60f; }
            float deflate = t;

            c.SelectMode(CtisMode.Road);
            float before = reservoir;
            t = 0f;
            while (c.Pressure[0] < c.Target - 1e-3f && t < 600f) { c.Update(1f / 60f, ref reservoir); t += 1f / 60f; }
            Assert.Greater(t, deflate * 1.5f);
            Assert.Less(reservoir, before);
        }

        [Test]
        public void WontInflateWhenTheBrakeReservoirIsLow()
        {
            CtisSystem c = Make();
            float reservoir = 8f;
            c.SelectMode(CtisMode.Sand);
            for (int i = 0; i < 60 * 120; i++) c.Update(1f / 60f, ref reservoir);
            float low = c.Pressure[0];
            reservoir = 5.0f;
            c.SelectMode(CtisMode.Road);
            for (int i = 0; i < 60 * 30; i++) c.Update(1f / 60f, ref reservoir);
            Assert.AreEqual(low, c.Pressure[0], 1e-4f);
            Assert.AreEqual(5.0f, reservoir, 1e-4f);
        }

        [Test]
        public void PunctureBleedsOneWheelOnly()
        {
            CtisSystem c = Make();
            float reservoir = 8f;
            c.Puncture(3);
            for (int i = 0; i < 60 * 40; i++) c.Update(1f / 60f, ref reservoir);
            Assert.Less(c.Pressure[3], 0.5f);
            Assert.AreEqual(c.Nominal, c.Pressure[0], 1e-4f);
            c.Repair();
            for (int i = 0; i < 60 * 300; i++) c.Update(1f / 60f, ref reservoir);
            Assert.AreEqual(c.Nominal, c.Pressure[3], 1e-2f);
        }

        [Test]
        public void LowerPressureIsSofterAndLaggier()
        {
            Assert.AreEqual(1f, CtisSystem.StiffnessScale(1f), 1e-5f);
            Assert.Less(CtisSystem.StiffnessScale(0.3f), CtisSystem.StiffnessScale(0.8f));
            Assert.Greater(CtisSystem.StiffnessScale(0.2f), 0.3f, "a deflated tyre still has a carcass");
            Assert.Greater(CtisSystem.RelaxationScale(0.25f), CtisSystem.RelaxationScale(1f));
            Assert.AreEqual(1f, CtisSystem.RelaxationScale(1f), 1e-5f);
        }

        [Test]
        public void LowPressureHelpsOnMudAndHurtsOnHardGround()
        {
            float mudLow = CtisSystem.GripScale(0.25f, 1f), mudFull = CtisSystem.GripScale(1f, 1f);
            Assert.Greater(mudLow, mudFull);
            float hardLow = CtisSystem.GripScale(0.25f, 0f), hardFull = CtisSystem.GripScale(1f, 0f);
            Assert.Less(hardLow, hardFull);
            Assert.AreEqual(1f, mudFull, 1e-4f);

            Assert.Less(CtisSystem.RollingScale(0.25f, 1f), 1f, "floats on mud");
            Assert.Greater(CtisSystem.RollingScale(0.25f, 0f), 1f, "drags on tarmac");
        }

        [Test]
        public void SoftnessFollowsTheSurfaceRollingResistance()
        {
            Assert.AreEqual(0f, CtisSystem.Softness(1.6f), 1e-5f);     // hard pack
            Assert.AreEqual(1f, CtisSystem.Softness(9f), 1e-5f);       // deep mud
            Assert.Greater(CtisSystem.Softness(3.5f), 0f);
            Assert.Less(CtisSystem.Softness(3.5f), 1f);
        }

        [Test]
        public void DeflatedTyreSquashesMoreUnderTheSameLoad()
        {
            var tire = TireParams.HaulerOffroad;
            var susp = HaulerPresets.SuspensionBogie;
            float Deflection(float stiffnessScale)
            {
                var w = new WheelSim(tire, susp) { StiffnessScale = stiffnessScale };
                w.BeginTick(new WheelContact { Grounded = true, Penetration = 0.03f, NormalDotStrut = 1f, Surface = SurfaceParams.Default });
                w.ComputeNormalForce(0f);
                return w.NormalForce;
            }
            Assert.Less(Deflection(CtisSystem.StiffnessScale(0.2f)), Deflection(1f), "same squash, less force: softer spring");
        }
    }
}
