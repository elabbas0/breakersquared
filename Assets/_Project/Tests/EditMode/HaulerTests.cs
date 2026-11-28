using System;
using Breaker.Core;
using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    /// <summary>6×6 hauler presets and the small systems around it (lamps, air brakes, mud).</summary>
    public class HaulerTests
    {
        public const float Mass = 10700f;

        /// <summary>Wheel order: FL, FR, ML, MR, RL, RR.</summary>
        public static VehicleSimParams Hauler()
        {
            var tire = TireParams.HaulerOffroad;
            var f = HaulerPresets.SuspensionFront;
            var b = HaulerPresets.SuspensionBogie;
            AxleParams Axle(int l, float brake, float hand) => new AxleParams
            {
                LeftWheel = l, RightWheel = l + 1, DriveShare = 1f, PrimaryDrive = true,
                Differential = DiffType.Locker, BrakeTorque = brake, HandbrakeTorque = hand,
            };
            return new VehicleSimParams
            {
                Tires = new[] { tire, tire, tire, tire, tire, tire },
                Suspensions = new[] { f, f, b, b, b, b },
                Axles = new[] { Axle(0, 11000f, 0f), Axle(2, 13000f, 14000f), Axle(4, 13000f, 14000f) },
                Engine = HaulerPresets.Engine,
                Transmission = HaulerPresets.Transmission,
                Drivetrain = HaulerPresets.Drivetrain,
                TransmissionType = TransmissionType.Manual,
                ClutchAssist = true,
            };
        }

        [Test]
        public void Engine_MakesPublishedPowerAndTorque()
        {
            var e = HaulerPresets.Engine;
            Assert.That(e.TorqueCurve.MaxValue(), Is.EqualTo(912f).Within(1f));
            float best = 0f;
            for (float rpm = 800f; rpm <= 2550f; rpm += 50f)
                best = Math.Max(best, e.TorqueCurve.Evaluate(rpm) * rpm * MathX.RpmToRadPerSec / 1000f);
            Assert.That(best, Is.InRange(165f, 185f));        // 176 kW
        }

        [Test]
        public void Stands_AtASensibleRideHeight()
        {
            var h = new FlatGroundHarness(Hauler(), Mass);
            h.Run(4f);
            for (int i = 0; i < 6; i++)
            {
                WheelSim w = h.Sim.Wheels[i];
                Assert.That(w.Compression, Is.InRange(0.03f, w.Suspension.Travel - 0.06f), "wheel " + i);
                Assert.That(w.Deflection, Is.InRange(0.015f, 0.06f), "tyre " + i);
            }
            Assert.That(Math.Abs(h.VZ), Is.LessThan(0.02f));
        }

        [Test]
        public void StartsAndPullsAwayInFirst()
        {
            var h = new FlatGroundHarness(Hauler(), Mass);
            h.Run(2f);
            h.StartEngine();
            Assert.IsTrue(h.Sim.Engine.Running);
            h.Sim.RequestShift(+1, 1f, 0f);
            h.Controls.Throttle = 1f;
            h.Run(6f);
            Assert.That(h.VX, Is.InRange(1.2f, 4.5f));       // first gear tops out near 10 km/h at the governor
            Assert.That(h.Sim.EngineRpm, Is.LessThan(2700f));
        }

        [Test]
        public void LowRange_MultipliesTheRatioOnPermanentDrive()
        {
            var sim = new VehicleSim(Hauler());
            var contacts = new WheelContact[6];
            var c = new VehicleControls { Ignition = true, Transfer = TransferMode.TwoHigh };
            sim.RequestShift(+1, 1f, 0f);
            sim.Step(0.01f, c, contacts);
            float high = sim.TotalRatio;
            c.Transfer = TransferMode.FourLow;
            sim.Step(0.01f, c, contacts);
            Assert.That(sim.TotalRatio / high, Is.EqualTo(1.692f / 0.917f).Within(0.01f));
        }

        [Test]
        public void Filament_HeatsCoolsAndReddens()
        {
            var f = new LampFilament();
            for (int i = 0; i < 5; i++) f.Step(0.01f, true, 1f, 0.12f, 0.25f);
            float early = f.Output;
            Assert.That(early, Is.InRange(0.001f, 0.6f));     // not instant
            for (int i = 0; i < 200; i++) f.Step(0.01f, true, 1f, 0.12f, 0.25f);
            Assert.That(f.Output, Is.EqualTo(1f).Within(0.02f));
            Assert.That(f.Kelvin, Is.EqualTo(2950f).Within(30f));
            for (int i = 0; i < 10; i++) f.Step(0.01f, false, 1f, 0.12f, 0.25f);
            Assert.That(f.Output, Is.InRange(0.02f, 0.9f));   // afterglow
            Assert.Less(f.Kelvin, 2900f);
            for (int i = 0; i < 400; i++) f.Step(0.01f, false, 1f, 0.12f, 0.25f);
            Assert.That(f.Output, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void Filament_DimsWithLowVoltage()
        {
            var f = new LampFilament();
            for (int i = 0; i < 400; i++) f.Step(0.01f, true, 0.75f, 0.12f, 0.25f);   // cranking
            Assert.That(f.Output, Is.InRange(0.3f, 0.45f));   // 0.75^3.4 ≈ 0.38
            LampFilament.KelvinToRgb(f.Kelvin, out float r, out float g, out float b);
            LampFilament.KelvinToRgb(2950f, out _, out float g0, out float b0);
            Assert.That(r, Is.EqualTo(1f));
            Assert.Less(b, b0);
            Assert.Less(g, g0);
        }

        [Test]
        public void Flasher_StartsLitAndBlinks()
        {
            var f = new Flasher();
            f.Step(0.01f, true);
            Assert.IsTrue(f.On);
            int changes = 0; bool last = f.On;
            for (int i = 0; i < 1000; i++) { f.Step(0.01f, true); if (f.On != last) { changes++; last = f.On; } }
            Assert.That(changes, Is.InRange(26, 30));          // 1.4 Hz for 10 s
            f.Step(0.01f, false);
            Assert.IsFalse(f.On);
        }

        [Test]
        public void Air_BuildsUpThenCutsOut_AndBrakingSpendsIt()
        {
            var p = new PneumaticSystem(0f);
            Assert.IsTrue(p.SpringBrakesOn);
            Assert.IsTrue(p.LowPressure);
            float t = 0f;
            while (p.SpringBrakesOn && t < 120f) { p.Step(0.01f, true, 1200f, 0f, true); t += 0.01f; }
            Assert.That(t, Is.InRange(15f, 60f));              // a KamAZ needs the best part of a minute from empty
            for (int i = 0; i < 20000; i++) p.Step(0.01f, true, 1500f, 0f, false);
            Assert.That(p.Pressure, Is.InRange(6.4f, 8.25f));
            Assert.IsFalse(p.Loading && p.Pressure >= p.CutOut);
            float before = p.Pressure;
            for (int k = 0; k < 5; k++)
            {
                p.Step(0.01f, false, 0f, 1f, false);
                p.Step(0.01f, false, 0f, 0f, false);
            }
            Assert.That(before - p.Pressure, Is.EqualTo(5 * 0.28f).Within(0.02f));
            Assert.That(p.ServiceBrakeFactor, Is.EqualTo(1f));
        }

        [Test]
        public void Air_EngineOff_DoesNotRefill()
        {
            var p = new PneumaticSystem(3f);
            for (int i = 0; i < 3000; i++) p.Step(0.01f, false, 0f, 0f, true);
            Assert.Less(p.Pressure, 3f);
            Assert.IsTrue(p.SpringBrakesOn);
            Assert.Less(p.ServiceBrakeFactor, 0.6f);
        }

        [Test]
        public void Mud_PacksInThePit_ShedsWhenSpun_AndCoatsTheBody()
        {
            var m = new MudState(6);
            for (int i = 0; i < 300; i++) m.StepWheel(0, 0.01f, true, 1f, 4f, 0.3f, 0.63f);     // 3 s crawling in deep mud
            float packed = m.Wheel[0];
            Assert.That(packed, Is.InRange(0.5f, 1f));
            Assert.Less(m.GripScale(0, 0f), 0.9f);              // packed tread on firm ground bites less
            Assert.Greater(m.GripScale(0, 1f), m.GripScale(0, 0f));
            float body0 = m.Body;
            for (int i = 0; i < 400; i++) m.StepWheel(0, 0.01f, true, 0f, 30f, 0f, 0.63f);     // 4 s at ~68 km/h on firm ground
            Assert.Less(m.Wheel[0], packed * 0.5f);
            Assert.Greater(m.Body, body0);
            Assert.That(m.Wheel[1], Is.EqualTo(0f));
        }

        [Test]
        public void Mud_SlowWheelKeepsItsMud()
        {
            var m = new MudState(1);
            for (int i = 0; i < 300; i++) m.StepWheel(0, 0.01f, true, 1f, 4f, 0.3f, 0.63f);
            float packed = m.Wheel[0];
            for (int i = 0; i < 1000; i++) m.StepWheel(0, 0.01f, true, 0f, 2f, 0f, 0.63f);     // 10 s at walking pace
            Assert.Greater(m.Wheel[0], packed * 0.8f);
        }
    }
}
