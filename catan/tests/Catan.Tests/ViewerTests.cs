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

        [Test]
        public void Human_seat_waits_and_plays_through_the_engine([Values(3, 6)] int players)
        {
            var pols = new string[players];
            pols[0] = "human";
            for (int p = 1; p < players; p++) pols[p] = Pool[1 + p % 3];
            var s = PlaybackSession.Live(new GameConfig { Players = players, Seed = 31 }, pols);
            Assert.That(s.HumanSeat, Is.EqualTo(0));
            var legal = new System.Collections.Generic.List<GameAction>();
            var rng = new Rng(5);
            int humanMoves = 0, guard = 0;
            while (!s.IsOver && guard++ < 200000)
            {
                if (!s.IsHumanTurn) { Assert.That(s.Step(), Is.True); continue; }
                Assert.That(s.Step(), Is.False, "the session never plays for the person");
                // An illegal action is refused and changes nothing.
                ulong h = s.Game.StateHash();
                if (s.Game.Phase != Phase.TradeConfirm)
                {
                    Assert.That(s.ApplyHuman(new GameAction(ActionType.ConfirmTrade, 1)), Is.False);
                    Assert.That(s.Game.StateHash(), Is.EqualTo(h));
                }
                s.HumanLegalActions(legal);
                // Prefer building, sometimes offer a trade, otherwise any legal action.
                GameAction pick = legal[rng.Next(legal.Count)];
                foreach (var a in legal) if (a.Type == ActionType.PlaceSettlement || a.Type == ActionType.BuildCity) pick = a;
                if (s.Game.CanProposeTrade(0) && rng.Next(10) == 0)
                {
                    var offer = GameAction.Propose(new[] { 1, 0, 0, 0, 0 }, new[] { 0, 0, 0, 0, 1 });
                    if (s.Game.IsLegal(offer)) pick = offer;
                }
                Assert.That(s.ApplyHuman(pick), Is.True, pick.ToString());
                humanMoves++;
            }
            Assert.That(s.IsOver, Is.True);
            Assert.That(humanMoves, Is.GreaterThan(20));
            Assert.That(Invariants.Check(s.Game), Is.Null.Or.Empty);
        }

        [Test]
        public void Human_view_of_events_hides_other_players_cards()
        {
            var s = PlaybackSession.Live(new GameConfig { Players = 4, Seed = 3 }, new[] { "human", "development", "development", "development" });
            var legal = new System.Collections.Generic.List<GameAction>();
            for (int guard = 0; guard < 100000 && !s.IsOver; guard++)
            {
                if (!s.IsHumanTurn) { s.Step(); continue; }
                s.HumanLegalActions(legal);
                int end = legal.FindIndex(a => a.Type == ActionType.EndTurn);
                Assert.That(s.ApplyHuman(legal[end >= 0 ? end : 0]), Is.True);
            }
            int bought = 0;
            foreach (var e in s.Game.Log) if (e.Type == EventType.DevCardBought && e.Player != 0) bought++;
            Assert.That(bought, Is.GreaterThan(0));
            foreach (var line in s.RecentEvents(s.Game.Log.Count))
                if (line.Contains("buys a development card") && !line.StartsWith("Red"))
                    Assert.That(line.Contains("("), Is.False, line);
        }
    }
}
