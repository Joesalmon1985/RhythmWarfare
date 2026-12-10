using System.Collections.Generic;
using System.Linq;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Catan.Training;
using static Catan.Tests.TestUtil;

namespace Catan.Tests
{
    public class TrainingTests
    {
        [Test]
        public void Action_ids_are_unique_and_round_trip()
        {
            Assert.That(ActionCodec.Count, Is.EqualTo(ActionCodec.ProposeBase + ActionCodec.ProposalGive.Length));
            for (int n = 3; n <= 6; n++)
                for (int me = 0; me < n; me++)
                    for (int id = 0; id < ActionCodec.Count; id++)
                    {
                        var a = ActionCodec.Decode(id, me, n);
                        if ((a.Type == ActionType.ConfirmTrade || a.Type == ActionType.StealFrom) && id - (a.Type == ActionType.StealFrom ? ActionCodec.StealBase : ActionCodec.ConfirmTradeBase) + 1 >= n) continue;
                        Assert.That(ActionCodec.Encode(a, me, n), Is.EqualTo(id), $"{a}");
                    }
        }

        [Test]
        public void Legal_mask_matches_the_engine_in_real_games()
        {
            var ids = new List<int>(); var scratch = new List<GameAction>(); var legal = new List<GameAction>();
            for (ulong seed = 1; seed <= 12; seed++)
            {
                int n = 3 + (int)(seed % 4);
                var runner = new GameRunner(new GameConfig { Players = n, Seed = seed },
                    Enumerable.Range(0, n).Select(i => PolicyFactory.Create(i % 2 == 0 ? "balanced" : "random")).ToArray());
                while (!runner.Game.IsOver)
                {
                    var g = runner.Game;
                    int me = g.CurrentPlayer;
                    ActionCodec.LegalIds(g, ids, scratch);
                    Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count));
                    g.GetLegalActions(legal);
                    Assert.That(ids.Count(i => i < ActionCodec.ProposeBase), Is.EqualTo(legal.Count));
                    foreach (int id in ids) Assert.That(g.IsLegal(ActionCodec.Decode(id, me, n)), Is.True);
                    runner.Step();
                }
            }
        }

        [Test]
        public void Encoded_observation_hides_opponent_card_identities()
        {
            Game Make(DevCard opponentCard)
            {
                var g = Scenario.CleanMain();
                g.DebugGiveDevCard(1, opponentCard, 0);
                return g;
            }
            var a = ObservationEncoder.Encode(Observation.For(Make(DevCard.Knight), 0));
            var b = ObservationEncoder.Encode(Observation.For(Make(DevCard.VictoryPoint), 0));
            Assert.That(a, Is.EqualTo(b), "player 0 cannot tell a Knight from a VP card in player 1's hand");
            var own1 = ObservationEncoder.Encode(Observation.For(Make(DevCard.Knight), 1));
            var own2 = ObservationEncoder.Encode(Observation.For(Make(DevCard.VictoryPoint), 1));
            Assert.That(own1, Is.Not.EqualTo(own2), "the owner does see its own card");
        }

        [Test]
        public void Observation_vector_has_fixed_size_for_every_player_count()
        {
            for (int n = 3; n <= 6; n++)
            {
                var g = NewGame(n, 5);
                var x = ObservationEncoder.Encode(Observation.For(g, 0));
                Assert.That(x.Length, Is.EqualTo(ObservationEncoder.Size));
                Assert.That(x.All(v => !float.IsNaN(v) && v >= -1 && v <= 1.5f));
            }
        }

        [TestCase(4, 1)]
        [TestCase(6, 2)]
        [TestCase(5, 5)]
        public void Environment_runs_complete_episodes_with_random_agents(int players, int agents)
        {
            var env = new CatanEnv(new EnvConfig { Players = players, Agents = agents, Opponents = new[] { "balanced", "development" } });
            var rng = new Rng(9);
            for (ulong ep = 1; ep <= 4; ep++)
            {
                var r = env.Reset(ep);
                Assert.That(env.AgentSeats.Length, Is.EqualTo(agents));
                int steps = 0;
                while (!r.Done)
                {
                    Assert.That(env.IsAgent[r.Seat], Is.True);
                    Assert.That(r.Legal, Is.Not.Empty);
                    // Prefer non-trade actions so random agents finish reasonably fast.
                    var choices = r.Legal.Where(i => i < ActionCodec.ProposeBase).ToArray();
                    r = env.Step(choices[rng.Next(choices.Length)]);
                    Assert.That(r.Invalid, Is.False);
                    Assert.That(++steps, Is.LessThan(100000));
                }
                Assert.That(r.FinalRewards.Length, Is.EqualTo(players));
                if (!r.Truncated)
                {
                    Assert.That(r.FinalRewards.Count(x => x == 1f), Is.EqualTo(1));
                    Assert.That(r.FinalRewards[r.Winner], Is.EqualTo(1f));
                }
            }
        }

        [Test]
        public void Environment_is_deterministic_and_rejects_illegal_ids_without_changes()
        {
            var env = new CatanEnv(new EnvConfig { Players = 4, Agents = 1 });
            var r1 = env.Reset(77);
            var seats1 = env.AgentSeats.ToArray();
            ulong h = env.Game.StateHash();
            int illegal = Enumerable.Range(0, ActionCodec.Count).First(i => !r1.Legal.Contains(i));
            var bad = env.Step(illegal);
            Assert.That(bad.Invalid, Is.True);
            Assert.That(env.Game.StateHash(), Is.EqualTo(h));
            var env2 = new CatanEnv(new EnvConfig { Players = 4, Agents = 1 });
            env2.Reset(77);
            Assert.That(env2.AgentSeats, Is.EqualTo(seats1));
            Assert.That(env2.Game.StateHash(), Is.EqualTo(h));
        }

        [Test]
        public void Seats_are_randomised_across_episodes()
        {
            var env = new CatanEnv(new EnvConfig { Players = 4, Agents = 1, RandomizeSeats = true });
            var seen = new HashSet<int>();
            for (ulong s = 1; s <= 30; s++) { env.Reset(s); seen.Add(env.AgentSeats[0]); }
            Assert.That(seen.Count, Is.EqualTo(4));
        }

        [Test]
        public void Vp_shaping_is_optional()
        {
            var env = new CatanEnv(new EnvConfig { Players = 3, Agents = 1, Reward = new RewardConfig { VictoryPointShaping = 0.1f } });
            var r = env.Reset(3);
            var rng = new Rng(1);
            float shaped = 0;
            while (!r.Done) { shaped += r.Reward; var c = r.Legal.Where(i => i < ActionCodec.ProposeBase).ToArray(); r = env.Step(c[rng.Next(c.Length)]); }
            Assert.That(shaped, Is.GreaterThan(0f), "setup settlements earn shaping reward");
        }
    }
}
