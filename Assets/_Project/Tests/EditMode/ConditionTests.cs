using Breaker.Core;
using NUnit.Framework;

namespace Breaker.Tests
{
    public sealed class ConditionTests
    {
        private static float Until(Condition c, Condition.Place place, float harsh, System.Func<Condition, bool> done, float limit = 3600f)
        {
            float t = 0f;
            while (t < limit && !done(c)) { c.Step(1f, place, harsh); t += 1f; }
            return t;
        }

        [Test]
        public void A_light_faint_in_the_warm_comes_round_in_four_to_six_minutes()
        {
            for (int seed = 1; seed < 8; seed++)
            {
                var c = new Condition(seed);
                c.Faint(Condition.Severity.Light);
                float t = Until(c, Condition.Place.Warm, 0f, x => x.Conscious);
                Assert.That(t, Is.InRange(240f, 361f));
            }
        }

        [Test]
        public void Out_in_the_cold_it_gets_worse_and_then_it_kills()
        {
            var c = new Condition();
            c.Faint(Condition.Severity.Light);
            Assert.That(Until(c, Condition.Place.Cold, 0f, x => x.How == Condition.Severity.Serious), Is.EqualTo(180f).Within(2f));
            Assert.That(Until(c, Condition.Place.Cold, 0f, x => x.How == Condition.Severity.Critical), Is.EqualTo(300f).Within(2f));
            Assert.That(Until(c, Condition.Place.Cold, 0f, x => x.Now == Condition.State.Dead), Is.EqualTo(300f).Within(2f));
        }

        [Test]
        public void Wet_and_dark_make_the_cold_quicker()
        {
            Condition dry = new Condition(), wet = new Condition();
            dry.Faint(Condition.Severity.Light); wet.Faint(Condition.Severity.Light);
            float a = Until(dry, Condition.Place.Cold, 0f, x => x.Now == Condition.State.Dead);
            float b = Until(wet, Condition.Place.Cold, 1f, x => x.Now == Condition.State.Dead);
            Assert.That(b, Is.LessThan(a * 0.8f));
        }

        [Test]
        public void Water_gives_about_a_minute()
        {
            var c = new Condition();
            c.Faint(Condition.Severity.Light);
            Assert.That(Until(c, Condition.Place.Water, 0f, x => x.Now == Condition.State.Dead), Is.EqualTo(60f).Within(2f));
        }

        [Test]
        public void Brought_into_the_warm_in_time_a_serious_case_lives()
        {
            var c = new Condition();
            c.Faint(Condition.Severity.Light);
            Until(c, Condition.Place.Cold, 0f, x => x.How == Condition.Severity.Serious);
            Until(c, Condition.Place.Warm, 0f, x => x.Conscious, 1200f);
            Assert.That(c.Conscious, Is.True);
        }

        [Test]
        public void Treatment_helps_a_step_at_a_time()
        {
            var c = new Condition();
            c.Faint(Condition.Severity.Critical);
            c.Treat();
            Assert.That(c.How, Is.EqualTo(Condition.Severity.Serious));
            c.Treat(); c.Treat();
            Assert.That(c.Conscious, Is.True);
        }

        [Test]
        public void Nobody_dies_on_forgiving()
        {
            var c = new Condition { Rules = Condition.Mercy.Forgiving };
            c.Faint(Condition.Severity.Critical);
            Until(c, Condition.Place.Cold, 1f, x => false, 3000f);
            Assert.That(c.Now, Is.EqualTo(Condition.State.Unconscious));
            var w = new Condition { Rules = Condition.Mercy.Forgiving };
            w.Faint(Condition.Severity.Light);
            Until(w, Condition.Place.Water, 0f, x => false, 600f);
            Assert.That(w.Now, Is.EqualTo(Condition.State.Unconscious));
        }

        [Test]
        public void A_kneeling_rescuer_learns_only_so_much()
        {
            var c = new Condition();
            Assert.That(c.Check(true, false), Is.EqualTo("AWAKE"));
            c.Faint(Condition.Severity.Serious);
            Assert.That(c.Check(true, true), Is.EqualTo("BREATHING · COLD · BLEEDING"));
            Assert.That(c.Check(false, false), Is.EqualTo("BREATHING · WARM"));
        }
    }
}
