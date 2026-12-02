using System.Collections.Generic;
using Breaker.Core;
using NUnit.Framework;

namespace Breaker.Tests
{
    public sealed class AnomalyPacerTests
    {
        private static List<(float at, AnomalyPacer.Kind kind)> Evening(AnomalyPacer p, float hours, float suits)
        {
            var log = new List<(float, AnomalyPacer.Kind)>();
            for (int s = 0; s < hours * 3600; s++)
            {
                AnomalyPacer.Kind k = p.Step(1f, suits);
                if (k != AnomalyPacer.Kind.None) log.Add((p.Elapsed, k));
            }
            return log;
        }

        [Test]
        public void A_story_has_some_whispers_and_a_few_events()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var p = new AnomalyPacer(seed, AnomalyPacer.Level.Normal);
                Evening(p, 2.5f, 0.8f);
                Assert.That(p.Whispers, Is.InRange(8, 22), "whispers, seed " + seed);
                Assert.That(p.Events, Is.InRange(3, 8), "events, seed " + seed);
            }
        }

        [Test]
        public void Nothing_in_the_first_twenty_minutes_and_never_two_close_together()
        {
            var p = new AnomalyPacer(5, AnomalyPacer.Level.Unsettling);
            List<(float at, AnomalyPacer.Kind kind)> log = Evening(p, 3f, 1f);
            Assert.That(log.Count, Is.GreaterThan(5));
            Assert.That(log[0].at, Is.GreaterThanOrEqualTo(AnomalyPacer.QuietStart));
            for (int i = 1; i < log.Count; i++) Assert.That(log[i].at - log[i - 1].at, Is.GreaterThanOrEqualTo(AnomalyPacer.Gap - 1f));
        }

        [Test]
        public void Off_is_off_and_subtle_only_whispers()
        {
            var off = new AnomalyPacer(3, AnomalyPacer.Level.Off);
            Assert.That(Evening(off, 3f, 1f), Is.Empty);
            var subtle = new AnomalyPacer(3, AnomalyPacer.Level.Subtle);
            Evening(subtle, 3f, 1f);
            Assert.That(subtle.Events, Is.EqualTo(0));
            Assert.That(subtle.Whispers, Is.GreaterThan(5));
        }

        [Test]
        public void Broad_daylight_in_company_gets_nothing_and_what_was_due_waits()
        {
            var p = new AnomalyPacer(9, AnomalyPacer.Level.Normal);
            Assert.That(Evening(p, 1.5f, 0.05f), Is.Empty);
            // The moment comes: what was due happens at once, not after another wait.
            List<(float at, AnomalyPacer.Kind kind)> after = Evening(p, 0.05f, 1f);
            Assert.That(after.Count, Is.EqualTo(1));
        }

        [Test]
        public void The_same_seed_gives_the_same_evening()
        {
            var a = Evening(new AnomalyPacer(77, AnomalyPacer.Level.Normal), 2f, 0.7f);
            var b = Evening(new AnomalyPacer(77, AnomalyPacer.Level.Normal), 2f, 0.7f);
            Assert.That(a, Is.EqualTo(b));
        }
    }
}
