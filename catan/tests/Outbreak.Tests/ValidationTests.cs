using Rng = Catan.Core.Rng;
using Outbreak.Core;
using Outbreak.Runner;

namespace Outbreak.Tests
{
    public class ValidationTests
    {
        [Test]
        public void Random_play_keeps_every_invariant_refuses_illegal_actions_and_replays_exactly()
        {
            var cov = new Coverage();
            for (int i = 0; i < 300; i++)
            {
                var cfg = new OutbreakConfig { Players = 2 + i % 5, Surges = 4 + (i / 5) % 3, Seed = Rng.Mix(777, (ulong)i) };
                if (i % 3 == 2) cfg = OutbreakValidator.Endurance(cfg);
                string fail = OutbreakValidator.PlayOne(cfg, eager: i % 2 == 1, cov, probeEvery: 3);
                Assert.That(fail, Is.Null, $"game {i}");
            }
            TestContext.Out.WriteLine(cov);
            Assert.That(cov.Games, Is.EqualTo(300));
            Assert.That(cov.Defeats[(int)Defeat.Outbreaks] + cov.Defeats[(int)Defeat.Cubes] + cov.Defeats[(int)Defeat.PlayerDeck] + cov.Won + cov.Truncated,
                Is.EqualTo(300), "every game ended one way");
            Assert.That(cov.Surges, Is.GreaterThan(0));
            Assert.That(cov.EventsPlayed, Is.GreaterThan(0));
            Assert.That(cov.Discards, Is.GreaterThan(0));
            Assert.That(cov.Cures, Is.GreaterThan(0));
            Assert.That(cov.Defeats[(int)Defeat.PlayerDeck], Is.GreaterThan(0));
            Assert.That(cov.Defeats[(int)Defeat.Outbreaks], Is.GreaterThan(0));
            Assert.That(cov.Defeats[(int)Defeat.Cubes], Is.GreaterThan(0));
        }
    }
}
