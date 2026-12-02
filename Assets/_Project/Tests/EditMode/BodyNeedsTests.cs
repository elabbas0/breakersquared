using Breaker.Core;
using NUnit.Framework;

namespace Breaker.Tests
{
    public sealed class BodyNeedsTests
    {
        private static void Run(BodyNeeds b, float minutes, float effort, bool sheltered, float wet, float air)
        {
            for (int i = 0; i < minutes * 60; i++) b.Step(1f, effort, sheltered, wet, air);
        }

        [Test]
        public void Thirst_empties_in_about_seventy_minutes_at_rest()
        {
            var b = new BodyNeeds();
            Run(b, 60f, 0f, true, 0f, 20f);
            Assert.That(b.Thirst, Is.GreaterThan(0.05f));
            Run(b, 15f, 0f, true, 0f, 20f);
            Assert.That(b.Thirst, Is.EqualTo(0f));
        }

        [Test]
        public void Work_on_foot_makes_you_thirsty_sooner()
        {
            BodyNeeds sitting = new BodyNeeds(), working = new BodyNeeds();
            Run(sitting, 30f, 0f, true, 0f, 20f);
            Run(working, 30f, 2f, true, 0f, 20f);
            Assert.That(working.Thirst, Is.LessThan(sitting.Thirst));
        }

        [Test]
        public void Cold_only_bites_outside_and_rain_makes_it_worse()
        {
            BodyNeeds inCab = new BodyNeeds(), dry = new BodyNeeds(), wet = new BodyNeeds();
            Run(inCab, 20f, 0f, true, 1f, -4f);
            Run(dry, 20f, 1f, false, 0f, -4f);
            Run(wet, 20f, 1f, false, 1f, -4f);
            Assert.That(inCab.Warmth, Is.EqualTo(1f));
            Assert.That(dry.Warmth, Is.LessThan(1f));
            Assert.That(wet.Warmth, Is.LessThan(dry.Warmth));
        }

        [Test]
        public void A_heated_cab_warms_you_up_again()
        {
            var b = new BodyNeeds { Warmth = 0.2f };
            Run(b, 5f, 0f, true, 0f, -4f);
            Assert.That(b.Warmth, Is.EqualTo(1f));
        }

        [Test]
        public void Tea_and_food_put_it_back()
        {
            var b = new BodyNeeds { Thirst = 0.2f, Hunger = 0.1f, Warmth = 0.5f };
            b.Drink(0.35f, 0.3f);
            b.Eat(0.6f);
            Assert.That(b.Thirst, Is.EqualTo(0.55f).Within(1e-4f));
            Assert.That(b.Hunger, Is.EqualTo(0.7f).Within(1e-4f));
            Assert.That(b.Warmth, Is.EqualTo(0.8f).Within(1e-4f));
        }

        [Test]
        public void Low_needs_slow_and_shake_the_body_and_Off_does_nothing()
        {
            var fine = new BodyNeeds();
            Assert.That(fine.WalkSpeed, Is.EqualTo(1f));
            Assert.That(fine.Tremble, Is.EqualTo(0f));
            Assert.That(fine.Status(), Is.EqualTo(""));
            var spent = new BodyNeeds { Thirst = 0f, Hunger = 0.05f, Warmth = 0.1f };
            Assert.That(spent.WalkSpeed, Is.LessThan(0.85f));
            Assert.That(spent.Tremble, Is.GreaterThan(0.5f));
            Assert.That(spent.Spent, Is.True);
            Assert.That(spent.Status(), Is.EqualTo("HUNGRY · THIRSTY · COLD"));
            var off = new BodyNeeds { Difficulty = BodyNeeds.Level.Off };
            Run(off, 200f, 2f, false, 1f, -10f);
            Assert.That(off.Thirst, Is.EqualTo(1f));
            Assert.That(off.Spent, Is.False);
        }
    }
}
