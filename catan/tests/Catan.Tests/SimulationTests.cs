using System.Linq;
using Catan.AI;
using Catan.Core;
using Catan.Runner;

namespace Catan.Tests
{
    public class ReplayTests
    {
        [TestCase(3, "random,balanced,development")]
        [TestCase(4, "balanced,expansionist,development,random")]
        [TestCase(5, "development,balanced,random,expansionist,balanced")]
        [TestCase(6, "expansionist,expansionist,balanced,development,random,balanced")]
        public void Replay_reproduces_the_final_state(int players, string policies)
        {
            var pols = policies.Split(',');
            var r = GameRunner.Play(new GameConfig { Players = players, Seed = 1234 }, pols.Select(PolicyFactory.Create).ToArray());
            var text = Replay.From(r, pols).ToText();
            var back = Replay.Parse(text);
            Assert.That(back.Policies, Is.EqualTo(pols));
            Assert.That(back.Actions, Is.EqualTo(r.Actions));
            var g = back.Rebuild();
            Assert.That(g.StateHash(), Is.EqualTo(r.Game.StateHash()));
            Assert.That(g.Winner, Is.EqualTo(r.Game.Winner));
            Assert.That(g.Log.Count, Is.EqualTo(r.Game.Log.Count));
            Assert.That(back.Explanations.Count(e => e != null), Is.GreaterThan(0));
        }

        [Test]
        public void Partial_rebuild_stops_at_any_action()
        {
            var pols = new[] { "balanced", "balanced", "balanced", "balanced" };
            var r = GameRunner.Play(new GameConfig { Players = 4, Seed = 77 }, pols.Select(PolicyFactory.Create).ToArray());
            var rep = Replay.From(r, pols);
            var half = rep.Rebuild(rep.Actions.Count / 2);
            Assert.That(half.ActionCount, Is.EqualTo(rep.Actions.Count / 2));
            Assert.That(half.IsOver, Is.False);
        }

        [Test]
        public void Tampered_replay_is_detected()
        {
            var pols = new[] { "balanced", "random", "balanced" };
            var r = GameRunner.Play(new GameConfig { Players = 3, Seed = 5 }, pols.Select(PolicyFactory.Create).ToArray());
            var rep = Replay.From(r, pols);
            rep.Config.Seed = 6;  // different dice and board: the recorded actions no longer fit
            Assert.That(() => { var g = rep.Rebuild(); Assert.That(g.StateHash(), Is.EqualTo(rep.FinalHash)); }, Throws.Exception);
        }
    }

    public class InvariantTests
    {
        [Test]
        public void Invariants_hold_after_every_action_in_many_games()
        {
            string[] pool = { "random", "balanced", "expansionist", "development" };
            int games = 0;
            for (ulong seed = 1; seed <= 120; seed++)
            {
                int players = 3 + (int)(seed % 4);
                var rng = new Rng(seed * 7);
                var seats = Enumerable.Range(0, players).Select(_ => PolicyFactory.Create(pool[rng.Next(4)])).ToArray();
                var runner = new GameRunner(new GameConfig { Players = players, Seed = seed }, seats);
                Assert.That(Invariants.Check(runner.Game), Is.Null);
                int step = 0;
                while (runner.Step())
                {
                    var fail = Invariants.Check(runner.Game);
                    Assert.That(fail, Is.Null, $"seed {seed} action {runner.Game.ActionCount}");
                    if (++step % 3 == 0 && !runner.Game.IsOver)
                        Assert.That(Invariants.ProbeIllegal(runner.Game, rng), Is.Null, $"seed {seed} action {runner.Game.ActionCount}");
                }
                games++;
            }
            Assert.That(games, Is.EqualTo(120));
        }

        [Test]
        public void Uniformly_random_play_never_breaks_the_engine()
        {
            // No policy at all: uniformly random legal actions, plus random trade proposals.
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var g = new Game(new GameConfig { Players = 3 + (int)(seed % 4), Seed = seed, MaxActions = 6000 });
                var rng = new Rng(seed);
                var legal = new System.Collections.Generic.List<GameAction>();
                while (!g.IsOver)
                {
                    g.GetLegalActions(legal);
                    if (g.CanProposeTrade(g.CurrentPlayer) && rng.Next(10) == 0)
                    {
                        var give = new int[5]; var get = new int[5];
                        give[rng.Next(5)] = 1 + rng.Next(2); get[rng.Next(5)] = 1 + rng.Next(2);
                        g.Apply(GameAction.Propose(give, get)); // may be illegal; must be rejected cleanly
                    }
                    else Assert.That(g.Apply(legal[rng.Next(legal.Count)]), Is.True);
                    Assert.That(Invariants.Check(g), Is.Null, $"seed {seed} action {g.ActionCount}");
                }
            }
        }

        [Test]
        public void Safety_limits_truncate_without_a_winner()
        {
            var r = GameRunner.Play(new GameConfig { Players = 4, Seed = 3, MaxTurns = 5 },
                Enumerable.Range(0, 4).Select(_ => PolicyFactory.Create("balanced")).ToArray());
            Assert.That(r.Game.Truncated, Is.True);
            Assert.That(r.Game.Winner, Is.EqualTo(-1));
            var r2 = GameRunner.Play(new GameConfig { Players = 4, Seed = 3, MaxActions = 50 },
                Enumerable.Range(0, 4).Select(_ => PolicyFactory.Create("balanced")).ToArray());
            Assert.That(r2.Game.Truncated, Is.True);
            Assert.That(r2.Game.Winner, Is.EqualTo(-1));
            Assert.That(r2.Game.ActionCount, Is.EqualTo(50));
        }

        [Test]
        public void A_looping_policy_is_truncated_by_the_per_turn_limit()
        {
            var looper = new LoopingPolicy();
            var seats = new IPolicy[] { looper, looper, looper };
            var runner = new GameRunner(new GameConfig { Players = 3, Seed = 1 }, seats) { MaxActionsPerTurn = 100 };
            runner.RunToEnd();
            Assert.That(runner.Game.Truncated, Is.True);
            Assert.That(runner.Game.Winner, Is.EqualTo(-1));
            Assert.That(runner.InvalidAttempts.Sum(), Is.GreaterThan(0), "its illegal choices were counted");
            Assert.That(runner.Game.Log.Last().Type, Is.EqualTo(EventType.GameTruncated));
            Assert.That(runner.Game.Log.Last().A, Is.EqualTo(2), "stopped by the per-turn limit");
            var rep = Replay.Parse(Replay.From(runner, new[] { "loop", "loop", "loop" }).ToText());
            Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(runner.Game.StateHash()));
        }

        /// <summary>Once holding cards, proposes trades forever and rejects every offer; first tries one impossible trade.</summary>
        private sealed class LoopingPolicy : IPolicy
        {
            private bool _triedIllegal;
            public string Name => "loop";
            public void Reset(int seat, int players, ulong seed) { }
            public GameAction Choose(Observation obs, System.Collections.Generic.IReadOnlyList<GameAction> legal, out string why)
            {
                why = null;
                if (obs.Phase == Phase.TradeResponse) return GameAction.Simple(ActionType.RejectTrade);
                if (obs.Phase == Phase.Main && obs.CanProposeTrade)
                {
                    if (!_triedIllegal) { _triedIllegal = true; return GameAction.Propose(new[] { 19, 0, 0, 0, 0 }, new[] { 0, 1, 0, 0, 0 }); }
                    var hand = obs.Hand[obs.Me];
                    int g = System.Array.FindIndex(hand, c => c > 0);
                    var give = new int[5]; var get = new int[5]; give[g] = 1; get[(g + 1) % 5] = 1;
                    return GameAction.Propose(give, get);
                }
                return legal[0];
            }
        }
    }
}
