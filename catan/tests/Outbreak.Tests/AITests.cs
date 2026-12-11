using System.Collections.Generic;
using System.Linq;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;
using static Outbreak.Tests.U;

namespace Outbreak.Tests
{
    public class AITests
    {
        /// <summary>Same game, but the hidden orders (player deck, unknown infection cards) permuted.</summary>
        private static OutbreakGame WithOtherHiddenOrder(OutbreakGame g, ulong seed)
        {
            var b = g.Clone();
            var r = new Catan.Core.Rng(seed);
            r.Shuffle(b.PlayerDeck);
            int known = b.InfectionKnownTop, n = b.InfectionDeck.Count;
            var unknown = b.InfectionDeck.GetRange(0, n - known);
            r.Shuffle(unknown);
            for (int i = 0; i < unknown.Count; i++) b.InfectionDeck[i] = unknown[i];
            return b;
        }

        [Test]
        public void Observations_do_not_depend_on_hidden_deck_order()
        {
            var runner = OutbreakRunner.Create(new OutbreakConfig { Players = 4, Seed = 21 }, Enumerable.Repeat("balanced", 4));
            int checkedStates = 0;
            while (!runner.Game.IsOver && checkedStates < 60)
            {
                var g = runner.Game;
                var other = WithOtherHiddenOrder(g, (ulong)checkedStates + 5);
                Assert.That(other.StateHash(), Is.Not.EqualTo(g.StateHash()), "the hidden order really differs");
                var a = new OutbreakObservation(g, g.CurrentPlayer);
                var b = new OutbreakObservation(other, other.CurrentPlayer);
                Assert.That(b.Game.StateHash(), Is.EqualTo(a.Game.StateHash()), "an observation must not reveal the hidden order");
                Assert.That(b.Planning().StateHash(), Is.EqualTo(a.Planning().StateHash()));
                runner.Step();
                checkedStates++;
            }
        }

        [Test]
        public void Heuristic_decisions_are_the_same_whatever_the_hidden_order()
        {
            var runner = OutbreakRunner.Create(new OutbreakConfig { Players = 3, Seed = 8 }, Enumerable.Repeat("balanced", 3));
            var legal = new List<OAction>();
            for (int i = 0; i < 40 && !runner.Game.IsOver; i++)
            {
                var g = runner.Game;
                var other = WithOtherHiddenOrder(g, (ulong)i + 99);
                g.GetLegalActions(legal);
                var p1 = new OutbreakHeuristic(OWeights.Preset("balanced")) { ReplanEveryAction = true };
                var p2 = new OutbreakHeuristic(OWeights.Preset("balanced")) { ReplanEveryAction = true };
                p1.Reset(g.CurrentPlayer, g.N, 1); p2.Reset(g.CurrentPlayer, g.N, 1);
                var a1 = p1.Choose(new OutbreakObservation(g, g.CurrentPlayer), legal, out _);
                var a2 = p2.Choose(new OutbreakObservation(other, other.CurrentPlayer), legal, out _);
                Assert.That(a2, Is.EqualTo(a1));
                runner.Step();
            }
        }

        [Test]
        public void The_planning_copy_hides_the_real_order_and_stops_after_the_action_step()
        {
            var g = new OutbreakGame(new OutbreakConfig { Players = 2, Seed = 4 });
            var obs = new OutbreakObservation(g, g.CurrentPlayer);
            Assert.That(obs.Game.PlayerDeck.OrderBy(c => c), Is.EqualTo(g.PlayerDeck.OrderBy(c => c)), "same cards");
            Assert.That(obs.Game.PlayerDeck, Is.Not.EqualTo(g.PlayerDeck), "different order");
            var plan = obs.Planning();
            while (plan.Phase == Phase.Actions) plan.ApplyTrusted(new OAction(ActionType.Pass));
            Assert.That(plan.Phase, Is.EqualTo(Phase.GameOver));
            Assert.That(plan.IsOver, Is.False);
            Assert.That(plan.Hand[g.Active].Count, Is.EqualTo(g.Hand[g.Active].Count), "nothing was drawn");
        }

        [Test]
        public void Surge_chance_follows_the_public_pile_structure()
        {
            var g = new OutbreakGame(new OutbreakConfig { Players = 4, Seed = 2, Surges = 5 });
            var obs = new OutbreakObservation(g, g.CurrentPlayer);
            // 45 cards after dealing: piles of 9 + 1 surge; first draw: 1 in 10.
            Assert.That(obs.SurgeChanceNextDraw(), Is.EqualTo(0.1).Within(1e-9));
        }

        [TestCase("random")] [TestCase("balanced")] [TestCase("containment")] [TestCase("research")]
        public void Every_policy_finishes_games_for_every_player_count_with_legal_actions_and_exact_replays(string policy)
        {
            for (int players = 2; players <= 6; players++)
            {
                var r = OutbreakRunner.Create(new OutbreakConfig { Players = players, Seed = (ulong)(players * 13) }, Enumerable.Repeat(policy, players));
                while (r.Step()) Assert.That(OutbreakInvariants.Check(r.Game), Is.Null);
                Assert.That(r.Game.IsOver, Is.True);
                var rep = OutbreakReplay.Parse(OutbreakReplay.From(r).ToText());
                Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()));
                Assert.That(rep.FinalHash, Is.EqualTo(r.Game.StateHash()));
            }
        }

        [Test]
        public void Same_seed_and_policies_give_the_same_game()
        {
            ulong H() { var r = OutbreakRunner.Create(new OutbreakConfig { Players = 4, Seed = 31 }, new[] { "balanced", "research", "containment", "balanced" }); r.RunToEnd(); return r.Game.StateHash(); }
            Assert.That(H(), Is.EqualTo(H()));
        }

        [Test]
        public void Heuristic_cures_when_it_can()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active;
            g.DebugSetHand(p, RegionCities(2).Take(5).ToArray());
            var legal = Legal(g);
            var pol = new OutbreakHeuristic(OWeights.Preset("balanced"));
            pol.Reset(p, 2, 1);
            var a = pol.Choose(new OutbreakObservation(g, p), legal, out var why);
            Assert.That(a.Type, Is.EqualTo(ActionType.Cure), why);
        }

        [Test]
        public void Heuristic_treats_a_threatened_city_next_to_it()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active;
            int toronto = C("Toronto");
            g.DebugSetCubes(toronto, 0, 3);
            StackInfection(g, toronto);   // known only to the engine: the AI must not rely on it
            var pol = new OutbreakHeuristic(OWeights.Preset("containment"));
            pol.Reset(p, 2, 1);
            var a = pol.Choose(new OutbreakObservation(g, p), Legal(g), out var why);
            Assert.That(a, Is.EqualTo(Act(ActionType.Move, toronto)), why);
        }

        [Test]
        public void Heuristic_team_beats_random_play()
        {
            int Wins(string pol, out double cures)
            {
                int w = 0; double c = 0;
                for (int i = 0; i < 40; i++)
                {
                    var cfg = new OutbreakConfig { Players = 4, Seed = (ulong)(500 + i), RecordEvents = false };
                    var r = OutbreakRunner.Create(cfg, Enumerable.Repeat(pol, 4));
                    r.RunToEnd();
                    if (r.Game.Won) w++;
                    c += r.Game.CuredCount;
                }
                cures = c / 40;
                return w;
            }
            Wins("random", out double rc);
            Wins("balanced", out double bc);
            TestContext.Out.WriteLine($"mean cures: random {rc:0.00}, balanced {bc:0.00}");
            Assert.That(bc, Is.GreaterThan(rc + 0.3));
        }
    }
}
