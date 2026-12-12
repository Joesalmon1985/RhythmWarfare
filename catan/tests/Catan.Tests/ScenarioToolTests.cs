using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Catan.Core;
using Catan.Training;
using NUnit.Framework;
using Scen = Catan.Training.Scenario;

namespace Catan.Tests
{
    /// <summary>Stage 2 tests of docs/training/RUN_PLAN.md: restore by replay, future independence, deciding seat's inputs.</summary>
    public class ScenarioToolTests
    {
        static List<Scen> Mine(int games, ulong seed)
        {
            var all = new List<Scen>();
            string[] pool = { "balanced", "development", "expansionist", "random" };
            for (int i = 0; i < games; i++)
            {
                var pols = Enumerable.Range(0, 4).Select(p => pool[(i + p) % pool.Length]).ToArray();
                all.AddRange(CatanScen.MineGame(4, Rng.Mix(seed, (ulong)i), pols, i % 3 == 2 ? 0.2 : 0, 25, seed));
            }
            return all;
        }

        static List<Scen> Sample(List<Scen> all, int n, ulong seed)
        {
            var rng = new Rng(seed); var pick = new List<Scen>();
            for (int i = 0; i < n; i++) pick.Add(all[rng.Next(all.Count)]);
            return pick;
        }

        [Test]
        public void Restoring_200_random_scenarios_gives_the_recorded_state_hash()
        {
            var all = Mine(12, 2026121399);
            Assert.That(all.Select(s => s.Tags.Split('|')[0]).Distinct().Count(), Is.GreaterThanOrEqualTo(6), "detectors fire for most skills");
            foreach (var s in Sample(all, 200, 1))
            {
                var line = Scen.Parse(s.ToLine());          // also round-trips the text format
                var g = CatanScen.Restore(line, check: false);
                Assert.That(g.StateHash(), Is.EqualTo(s.Hash), s.Tags);
                Assert.That(g.CurrentPlayer, Is.EqualTo(s.Decider));
            }
        }

        /// <summary>Scrambles what the original game would have done next: its generator state and the undrawn deck order.</summary>
        static void ScrambleOriginalFuture(Game g, ulong salt)
        {
            var rng = (Rng)typeof(Game).GetField("_rng", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(g);
            rng.Reseed(Rng.Mix(salt, 77));
            var deck = (List<DevCard>)typeof(Game).GetField("_deck", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(g);
            int pos = (int)typeof(Game).GetField("_deckPos", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(g);
            deck.Reverse(pos, deck.Count - pos);
        }

        [Test]
        public void Rollouts_from_a_restored_position_do_not_depend_on_the_original_remaining_random_stream()
        {
            var all = Mine(4, 2026121398);
            foreach (var s in Sample(all, 25, 2))
                for (ulong r = 1; r <= 2; r++)
                {
                    var a = CatanScen.Restore(s);
                    CatanScen.PlayOut(a, "balanced", r);
                    var b = CatanScen.Restore(s);
                    ScrambleOriginalFuture(b, r * 31 + s.Hash);
                    CatanScen.PlayOut(b, "balanced", r);
                    Assert.That(b.StateHash(), Is.EqualTo(a.StateHash()));
                    Assert.That(b.Winner, Is.EqualTo(a.Winner));
                }
        }

        [Test]
        public void Re_randomising_the_future_leaves_the_deciding_seats_inputs_unchanged()
        {
            var all = Mine(4, 2026121397);
            var f1 = new DecisionFeatures(); var f2 = new DecisionFeatures();
            var legal = new List<GameAction>(); var legal2 = new List<GameAction>();
            foreach (var s in Sample(all, 100, 3))
            {
                var g = CatanScen.Restore(s);
                g.GetLegalActions(legal);
                f1.Reset(s.Decider, s.Players, 5); f1.Build(Observation.For(g, s.Decider), legal, true);
                g.RerandomiseFuture(Rng.Mix(s.Hash, 9));
                g.GetLegalActions(legal2);
                f2.Reset(s.Decider, s.Players, 5); f2.Build(Observation.For(g, s.Decider), legal2, true);
                Assert.That(legal2, Is.EqualTo(legal));
                Assert.That(f2.Nnz, Is.EqualTo(f1.Nnz));
                Assert.That(f2.Idx.Take(f2.Nnz), Is.EqualTo(f1.Idx.Take(f1.Nnz)));
                Assert.That(f2.Val.Take(f2.Nnz), Is.EqualTo(f1.Val.Take(f1.Nnz)));
                Assert.That(f2.Phi, Is.EqualTo(f1.Phi));
            }
        }

        [Test]
        public void Rollout_values_use_common_random_numbers_and_are_deterministic()
        {
            var s = Mine(2, 2026121396).First(x => x.Has("CAT-08"));
            var g = CatanScen.Restore(s);
            var (acts, src) = CatanScen.Candidates(g, null, 4, 11);
            Assert.That(acts.Count, Is.GreaterThanOrEqualTo(2));
            var q1 = CatanScen.Evaluate(s, acts, src, 6, 123, "balanced", 1);
            var q2 = CatanScen.Evaluate(s, acts, src, 6, 123, "balanced", 4);
            for (int c = 0; c < acts.Count; c++) Assert.That(q2.Wins[c], Is.EqualTo(q1.Wins[c]));
        }
    }
}
