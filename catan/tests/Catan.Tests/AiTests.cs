using System.Linq;
using Catan.AI;
using Catan.Core;
using Catan.Runner;

namespace Catan.Tests
{
    public class AiTests
    {
        [TestCase("random", 3)]
        [TestCase("balanced", 4)]
        [TestCase("expansionist", 5)]
        [TestCase("development", 6)]
        public void Every_policy_plays_complete_legal_games(string policy, int players)
        {
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var r = GameRunner.Play(new GameConfig { Players = players, Seed = seed },
                    Enumerable.Range(0, players).Select(_ => PolicyFactory.Create(policy)).ToArray());
                Assert.That(r.Game.IsOver, Is.True);
                Assert.That(r.InvalidAttempts.Sum(), Is.EqualTo(0), "policy chose an illegal action");
                if (policy != "random") Assert.That(r.Game.Winner, Is.GreaterThanOrEqualTo(0), "heuristic games should finish");
            }
        }

        [Test]
        public void Heuristic_players_beat_random_players()
        {
            int heuristicWins = 0, games = 60;
            for (int i = 0; i < games; i++)
            {
                var seats = new IPolicy[] { PolicyFactory.Create("balanced"), new RandomPolicy(), PolicyFactory.Create("development"), new RandomPolicy() };
                var r = GameRunner.Play(new GameConfig { Players = 4, Seed = (ulong)(100 + i) }, seats);
                if (r.Game.Winner == 0 || r.Game.Winner == 2) heuristicWins++;
            }
            Assert.That(heuristicWins, Is.GreaterThan(games * 0.85));
        }

        [Test]
        public void Ai_decisions_are_deterministic_per_seed()
        {
            string[] pols = { "random", "balanced", "expansionist", "development", "random" };
            var a = GameRunner.Play(new GameConfig { Players = 5, Seed = 42 }, pols.Select(PolicyFactory.Create).ToArray());
            var b = GameRunner.Play(new GameConfig { Players = 5, Seed = 42 }, pols.Select(PolicyFactory.Create).ToArray());
            Assert.That(a.Actions, Is.EqualTo(b.Actions));
            Assert.That(a.Game.StateHash(), Is.EqualTo(b.Game.StateHash()));
            var c = GameRunner.Play(new GameConfig { Players = 5, Seed = 43 }, pols.Select(PolicyFactory.Create).ToArray());
            Assert.That(c.Actions, Is.Not.EqualTo(a.Actions));
        }

        [Test]
        public void Heuristic_explanations_come_with_its_decisions()
        {
            var r = GameRunner.Play(new GameConfig { Players = 4, Seed = 9 },
                new IPolicy[] { PolicyFactory.Create("balanced"), PolicyFactory.Create("balanced"), PolicyFactory.Create("balanced"), PolicyFactory.Create("balanced") });
            var builds = Enumerable.Range(0, r.Actions.Count).Where(i => r.Actions[i].Type == ActionType.PlaceSettlement).ToList();
            Assert.That(builds, Is.Not.Empty);
            foreach (int i in builds) Assert.That(r.Explanations[i], Does.Contain("settlement"));
            var robber = Enumerable.Range(0, r.Actions.Count).Where(i => r.Actions[i].Type == ActionType.MoveRobber).ToList();
            foreach (int i in robber) Assert.That(r.Explanations[i], Does.Contain("robber"));
        }

        [Test]
        public void Domestic_trades_are_proposed_answered_and_completed()
        {
            int proposed = 0, completed = 0;
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var r = GameRunner.Play(new GameConfig { Players = 4, Seed = seed },
                    Enumerable.Range(0, 4).Select(_ => PolicyFactory.Create("balanced")).ToArray());
                proposed += r.Game.Log.Count(e => e.Type == EventType.TradeProposed);
                completed += r.Game.Log.Count(e => e.Type == EventType.TradeCompleted);
            }
            Assert.That(proposed, Is.GreaterThan(0));
            Assert.That(completed, Is.GreaterThan(0));
        }

        [Test]
        public void Weights_round_trip_through_text_and_change_behaviour()
        {
            var w = HeuristicWeights.Expansionist();
            var back = HeuristicWeights.Parse(w.ToText());
            Assert.That(back.ToText(), Is.EqualTo(w.ToText()));
            var custom = HeuristicWeights.Parse("Preset = development\nOre = 3.5\nMaxProposalsPerTurn = 0\n# comment\n");
            Assert.That(custom.Name, Is.EqualTo("Development"));
            Assert.That(custom.Ore, Is.EqualTo(3.5));
            Assert.That(custom.MaxProposalsPerTurn, Is.EqualTo(0));
            Assert.Throws<System.FormatException>(() => HeuristicWeights.Parse("NoSuchWeight = 1"));
            // A policy restricted to zero proposals never proposes; the engine itself still allows it.
            var r = GameRunner.Play(new GameConfig { Players = 3, Seed = 4 },
                new IPolicy[] { new HeuristicPolicy(custom), new HeuristicPolicy(custom), new HeuristicPolicy(custom) });
            Assert.That(r.Game.Log.Count(e => e.Type == EventType.TradeProposed), Is.EqualTo(0));
        }
    }
}
