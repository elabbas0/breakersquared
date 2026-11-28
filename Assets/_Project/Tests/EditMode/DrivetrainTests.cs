using System;
using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    public class DrivetrainTests
    {
        private static FlatGroundHarness Scout(TransmissionType type = TransmissionType.Manual, bool assist = false)
        {
            var h = new FlatGroundHarness(TestVehicles.Scout(type, assist), TestVehicles.TotalMass);
            h.Run(2f); // settle on the springs
            return h;
        }

        [Test]
        public void Vehicle_SettlesOnSuspension_SupportingItsWeight()
        {
            var h = Scout();
            h.Run(3f);
            Assert.That(h.VZ, Is.EqualTo(0f).Within(0.005f));
            float support = 0f;
            foreach (var w in h.Sim.Wheels)
            {
                support += w.AvgNormalForce;
                Assert.Greater(w.Compression, 0.01f);
                Assert.Less(w.Compression, w.Suspension.Travel - 0.01f);
            }
            Assert.That(support, Is.EqualTo(h.TotalMass * 9.81f).Within(h.TotalMass * 9.81f * 0.01f));
        }

        [Test]
        public void Brakes_HoldVehicleOnSlope_WithoutCreep()
        {
            var h = Scout();
            h.Slope = 15f * (float)Math.PI / 180f;
            h.Controls.Brake = 1f;
            h.Run(3f);
            float x0 = h.X;
            h.Run(3f);
            Assert.That(h.X - x0, Is.EqualTo(0f).Within(0.01f), "creep over 3 s");
            Assert.That(h.VX, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void ClutchDump_InFirstGear_StallsEngine()
        {
            var h = Scout();
            h.Controls.Brake = 1f;
            h.StartEngine();
            h.Controls.Clutch = 1f;
            Assert.IsTrue(h.Sim.RequestShift(+1, h.Controls.Clutch, 0f));
            h.Run(0.2f);
            h.Controls.Clutch = 0f;
            h.Run(2f);
            Assert.IsFalse(h.Sim.Engine.Running);
            Assert.AreEqual(1, h.Sim.Engine.StallCount);
        }

        [Test]
        public void ShiftWithoutClutch_Grinds()
        {
            var h = Scout();
            h.StartEngine();
            h.Controls.Clutch = 0f;
            Assert.IsFalse(h.Sim.RequestShift(+1, 0f, 0f));
            Assert.AreEqual(0, h.Sim.Transmission.Gear);
            Assert.AreEqual(1, h.Sim.Transmission.GrindCount);
        }

        [Test]
        public void ManualLaunch_WithProgressiveClutch_PullsAway()
        {
            var h = Scout();
            h.StartEngine();
            h.Controls.Clutch = 1f;
            h.Sim.RequestShift(+1, 1f, 0f);
            h.Controls.Throttle = 0.4f;
            for (int i = 0; i <= 150; i++)
            {
                h.Controls.Clutch = 1f - i / 150f;
                h.Step();
            }
            h.Run(2f);
            Assert.IsTrue(h.Sim.Engine.Running, "should not stall");
            Assert.Greater(h.VX, 4f);
            // Clutch fully engaged: crank speed = ratio × shaft speed.
            Assert.That(h.Sim.Engine.AngularVelocity,
                Is.EqualTo(h.Sim.TotalRatio * h.Sim.ShaftAngularVelocity).Within(2f));
        }

        [Test]
        public void ClutchAssist_StoppingInGear_DoesNotStall()
        {
            var h = Scout(TransmissionType.Manual, assist: true);
            h.StartEngine();
            h.Sim.RequestShift(+1, 0f, 0f);
            h.Controls.Throttle = 0.5f;
            h.Run(4f);
            Assert.Greater(h.VX, 3f);
            h.Controls.Throttle = 0f;
            h.Controls.Brake = 1f;
            h.Run(4f);
            Assert.That(h.VX, Is.EqualTo(0f).Within(0.05f));
            Assert.IsTrue(h.Sim.Engine.Running);
        }

        [Test]
        public void Automatic_DrivesAndUpshifts()
        {
            var h = Scout(TransmissionType.Automatic);
            h.Controls.Brake = 1f;
            h.StartEngine();
            for (int i = 0; i < 3; i++) h.Sim.RequestShift(+1, 0f, 0f); // P → R → N → D
            Assert.AreEqual(AutoSelector.Drive, h.Sim.Transmission.Selector);
            h.Controls.Brake = 0f;
            h.Controls.Throttle = 0.7f;
            h.Run(15f);
            Assert.IsTrue(h.Sim.Engine.Running);
            Assert.GreaterOrEqual(h.Sim.Transmission.Gear, 3);
            Assert.Greater(h.VX, 15f);
        }

        [Test]
        public void Automatic_CreepsAtIdleInDrive()
        {
            var h = Scout(TransmissionType.Automatic);
            h.StartEngine();
            for (int i = 0; i < 3; i++) h.Sim.RequestShift(+1, 0f, 0f);
            h.Run(6f);
            Assert.Greater(h.VX, 0.3f);
            Assert.IsTrue(h.Sim.Engine.Running);
        }

        [Test]
        public void Park_HoldsVehicleOnSlope()
        {
            var h = Scout(TransmissionType.Automatic);
            h.Slope = 12f * (float)Math.PI / 180f;
            h.Controls.Brake = 1f;
            h.Run(1f);
            h.Controls.Brake = 0f;
            h.Run(2f);
            float x0 = h.X;
            h.Run(3f);
            Assert.That(h.X - x0, Is.EqualTo(0f).Within(0.02f));
        }

        [Test]
        public void OpenDiff_WheelInAirSpins_LockerPulls()
        {
            float SpeedAfterLaunch(bool locked)
            {
                var h = Scout(TransmissionType.Manual, assist: true);
                h.WheelOnGround[3] = false; // rear right in the air, 2H = rear drive only
                h.Controls.DiffLock = locked;
                h.StartEngine();
                h.Sim.RequestShift(+1, 0f, 0f);
                h.Controls.Throttle = 0.6f;
                h.Run(3f);
                return h.VX;
            }

            float open = SpeedAfterLaunch(false);
            float locked = SpeedAfterLaunch(true);
            Assert.Less(open, 1.0f, "open diff sends torque to the airborne wheel");
            Assert.Greater(locked, 3f, "locker drives the grounded wheel");
        }

        [Test]
        public void FourLow_MultipliesWheelTorque()
        {
            var p = TestVehicles.Scout(TransmissionType.Manual, true);
            var h = new FlatGroundHarness(p, TestVehicles.TotalMass);
            h.Run(2f);
            h.Controls.Transfer = TransferMode.FourLow;
            h.StartEngine();
            h.Sim.RequestShift(+1, 0f, 0f);
            h.Controls.Throttle = 0.6f;
            h.Run(2f);
            float expected = p.Transmission.ForwardRatios[0] * p.Transmission.FinalDrive * p.Drivetrain.LowRangeRatio;
            Assert.That(h.Sim.TotalRatio, Is.EqualTo(expected).Within(1e-3f));
            Assert.Greater(h.VX, 0.5f);
        }

        [Test]
        public void RandomContacts_NeverProduceNaN()
        {
            var sim = new VehicleSim(TestVehicles.Scout(TransmissionType.Automatic));
            var contacts = new WheelContact[4];
            var rng = new Random(1234);
            var ctl = new VehicleControls { Ignition = true, Starter = true, Throttle = 1f };
            for (int step = 0; step < 3000; step++)
            {
                for (int i = 0; i < 4; i++)
                {
                    contacts[i] = new WheelContact
                    {
                        Grounded = rng.NextDouble() > 0.2,
                        Penetration = (float)(rng.NextDouble() * 0.3 - 0.05),
                        NormalDotStrut = (float)rng.NextDouble(),
                        ForwardDotStrut = (float)(rng.NextDouble() - 0.5),
                        LateralDotStrut = (float)(rng.NextDouble() - 0.5) * 0.2f,
                        NormalSpeed = (float)(rng.NextDouble() - 0.5) * 10f,
                        LongSpeed = (float)(rng.NextDouble() - 0.5) * 60f,
                        LatSpeed = (float)(rng.NextDouble() - 0.5) * 20f,
                        GravityAlongStrut = -9.81f,
                        ChassisAccelAlongStrut = (float)(rng.NextDouble() - 0.5) * 50f,
                        Surface = SurfaceParams.Default,
                    };
                }
                ctl.Brake = (float)rng.NextDouble();
                ctl.Starter = step < 200;
                if (step % 500 == 0) sim.RequestShift(+1, 1f, 0f);
                sim.Step(0.01f, ctl, contacts);

                Assert.IsFalse(float.IsNaN(sim.EngineRpm) || float.IsInfinity(sim.EngineRpm), $"rpm at {step}");
                foreach (var w in sim.Wheels)
                {
                    Assert.IsFalse(float.IsNaN(w.AvgNormalForce) || float.IsNaN(w.AvgLongForce) ||
                                   float.IsNaN(w.AvgLatForce) || float.IsNaN(w.AvgStrutForce) ||
                                   float.IsNaN(w.AngularVelocity) || float.IsNaN(w.Compression), $"wheel at {step}");
                }
            }
        }
    }
}
