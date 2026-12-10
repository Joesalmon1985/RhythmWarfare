using System.Linq;
using Catan.AI;
using Catan.Core;
using Catan.Runner;

namespace Catan.Tests
{
    /// <summary>
    /// The Unity viewer drives a PlaybackSession. These tests show that a session produces exactly
    /// the game the headless runner produces, and that reading state the way the viewer does
    /// (every frame, between steps) cannot change the outcome.
    /// </summary>
    public class ViewerTests
    {
        private static readonly string[] Pool = { "random", "balanced", "expansionist", "development" };

        private static string[] Lineup(int players, ulong seed)
            => Enumerable.Range(0, players).Select(p => Pool[(int)((seed + (ulong)p * 3) % 4)]).ToArray();

        [Test]
        public void Live_session_matches_headless_runner([Values(3, 4, 5, 6)] int players)
        {
            for (ulong seed = 1; seed <= 25; seed++)
            {
                var pols = Lineup(players, seed);
                var cfg = new GameConfig { Players = players, Seed = seed };
                var headless = GameRunner.Play(cfg.Clone(), pols.Select(PolicyFactory.Create).ToArray());

                var s = PlaybackSession.Live(cfg.Clone(), pols);
                s.RunToEnd();
                Assert.That(s.Game.StateHash(), Is.EqualTo(headless.Game.StateHash()), $"seed {seed}");
                Assert.That(s.Game.Winner, Is.EqualTo(headless.Game.Winner));
                Assert.That(s.StepsTaken, Is.EqualTo(headless.Actions.Count));
            }
        }

        [Test]
        public void Viewer_reads_between_steps_do_not_change_the_game()
        {
            var pols = new[] { "balanced", "expansionist", "development", "random", "balanced", "development" };
            var cfg = new GameConfig { Players = 6, Seed = 77 };
            var headless = GameRunner.Play(cfg.Clone(), pols.Select(PolicyFactory.Create).ToArray());

            var s = PlaybackSession.Live(cfg.Clone(), pols);
            var obs = new Observation();
            while (s.Step())
            {
                // Everything the viewer reads each frame.
                s.RecentEvents(12);
                s.Leader();
                for (int p = 0; p < s.Game.N; p++)
                {
                    s.Game.TotalVictoryPoints(p); s.Game.HandSize(p); s.Game.KnightsPlayed(p);
                    obs.Fill(s.Game, p);
                }
                s.Game.DevDeckRemaining.ToString();
            }
            Assert.That(s.Game.StateHash(), Is.EqualTo(headless.Game.StateHash()));
        }

        [Test]
        public void Replay_session_matches_the_recorded_game([Values(3, 6)] int players)
        {
            var pols = Lineup(players, 9);
            var r = GameRunner.Play(new GameConfig { Players = players, Seed = 9 }, pols.Select(PolicyFactory.Create).ToArray());
            var rep = Replay.Parse(Replay.From(r, pols).ToText());
            var s = PlaybackSession.FromReplay(rep);
            Assert.That(s.IsReplay, Is.True);
            s.RunToEnd();
            Assert.That(s.Game.StateHash(), Is.EqualTo(r.Game.StateHash()));
            Assert.That(s.Game.Winner, Is.EqualTo(r.Game.Winner));
            Assert.That(s.SeatExplanation.Count(e => e != null), Is.GreaterThan(0));
            Assert.That(s.SeatExplanation.Where(e => e != null).All(e => !e.Contains("{p")), Is.True, "explanations show player names");
        }

        [Test]
        public void Six_player_live_game_reaches_a_winner_with_paired_turns()
        {
            var s = PlaybackSession.Live(new GameConfig { Players = 6, Seed = 2026 },
                new[] { "balanced", "expansionist", "development", "balanced", "expansionist", "development" });
            bool sawPaired = false;
            while (s.Step()) if (s.Game.InPairedPhase) sawPaired = true;
            Assert.That(sawPaired, Is.True);
            Assert.That(s.Game.Winner, Is.GreaterThanOrEqualTo(0));
            Assert.That(s.Game.TotalVictoryPoints(s.Game.Winner), Is.GreaterThanOrEqualTo(10));
        }
    }
}
