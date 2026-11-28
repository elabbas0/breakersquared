using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    public class EngineTests
    {
        [Test]
        public void Starter_CranksAndEngineCatches_ThenIdles()
        {
            var h = new FlatGroundHarness(TestVehicles.Scout(), TestVehicles.TotalMass);
            h.Controls.Brake = 1f;
            Assert.IsFalse(h.Sim.Engine.Running);
            h.StartEngine();
            Assert.IsTrue(h.Sim.Engine.Running);
            h.Run(3f);
            Assert.That(h.Sim.EngineRpm, Is.EqualTo(EngineParams.ScoutPetrol.IdleRpm).Within(100f));
        }

        [Test]
        public void IgnitionOff_StopsEngine()
        {
            var h = new FlatGroundHarness(TestVehicles.Scout(), TestVehicles.TotalMass);
            h.StartEngine();
            h.Controls.Ignition = false;
            h.Run(3f);
            Assert.IsFalse(h.Sim.Engine.Running);
            Assert.Less(h.Sim.EngineRpm, 5f);
        }

        [Test]
        public void NoIgnition_StarterCranksButNeverCatches()
        {
            var h = new FlatGroundHarness(TestVehicles.Scout(), TestVehicles.TotalMass);
            h.Controls.Ignition = false;
            h.Controls.Starter = true;
            h.Run(1f);
            Assert.IsFalse(h.Sim.Engine.Running);
            Assert.Greater(h.Sim.EngineRpm, 150f, "starter should crank");
            Assert.Less(h.Sim.EngineRpm, 450f);
        }

        [Test]
        public void RevLimiter_HoldsRpmInNeutral()
        {
            var h = new FlatGroundHarness(TestVehicles.Scout(), TestVehicles.TotalMass);
            h.StartEngine();
            h.Controls.Throttle = 1f;
            float max = 0f;
            for (int i = 0; i < 300; i++)
            {
                h.Step();
                if (h.Sim.EngineRpm > max) max = h.Sim.EngineRpm;
            }
            Assert.Greater(max, EngineParams.ScoutPetrol.LimiterRpm - 200f);
            Assert.Less(max, EngineParams.ScoutPetrol.LimiterRpm + 400f);
        }
    }
}
