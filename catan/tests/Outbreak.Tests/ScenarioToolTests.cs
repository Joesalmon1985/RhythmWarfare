using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using NUnit.Framework;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;
using Outbreak.Training;

namespace Outbreak.Tests
{
    /// <summary>Stage 2 tests of docs/training/RUN_PLAN.md for Outbreak: restore by replay, rollouts from a Sandbox
    /// copy do not depend on the real hidden order, and the deciding seat's inputs are unchanged by it.</summary>
    public class ScenarioToolTests
    {
        static readonly string[] Pool = { "containment", "balanced", "research", "random" };

        static (OutbreakConfig cfg, List<OAction> actions) Record(int i, ulong seed)
        {
            var cfg = new OutbreakConfig { Players = 2 + i % 4, Seed = Rng.Mix(seed, (ulong)i), RecordEvents = false };
            var r = OutbreakRunner.Create(cfg.Clone(), Enumerable.Range(0, cfg.Players).Select(p => Pool[(i + p) % Pool.Length]));
            r.RecordExplanations = false;
            r.RunToEnd();
            return (cfg, r.Actions);
        }

        static OutbreakGame Replay(OutbreakConfig cfg, List<OAction> actions, int k)
        {
            var g = new OutbreakGame(cfg.Clone());
            for (int i = 0; i < k; i++) Assert.That(g.Apply(actions[i]), Is.True);
            return g;
        }

        static bool PlayOut(OutbreakGame g, ulong r)
        {
            var seats = Enumerable.Range(0, g.N).Select(p => { var s = OutbreakPolicyFactory.Create("containment"); s.Reset(p, g.N, Rng.Mix(r, (ulong)p + 1)); return s; }).ToArray();
            var legal = new List<OAction>();
            while (!g.IsOver) { g.GetLegalActions(legal); int p = g.CurrentPlayer; g.Apply(seats[p].Choose(new OutbreakObservation(g, p), legal, out _)); }
            return g.Won;
        }

        [Test]
        public void Restoring_200_random_positions_by_replay_gives_the_recorded_state_hash()
        {
            var rng = new Rng(5);
            var games = Enumerable.Range(0, 20).Select(i => Record(i, 2026121395)).ToList();
            // The hash of every prefix of the recorded game, taken while it was played.
            var hashes = games.Select(x => { var g = new OutbreakGame(x.cfg.Clone()); var h = new List<ulong> { g.StateHash() };
                foreach (var a in x.actions) { g.Apply(a); h.Add(g.StateHash()); } return h; }).ToList();
            for (int t = 0; t < 200; t++)
            {
                var (cfg, actions) = games[t % 20];
                int k = rng.Next(actions.Count + 1);
                Assert.That(Replay(cfg, actions, k).StateHash(), Is.EqualTo(hashes[t % 20][k]));
            }
        }

        [Test]
        public void Rollouts_from_a_sandbox_do_not_depend_on_the_real_hidden_order()
        {
            var rng = new Rng(6);
            for (int t = 0; t < 30; t++)
            {
                var (cfg, actions) = Record(t, 2026121394);
                var g = Replay(cfg, actions, rng.Next(actions.Count));
                if (g.IsOver) continue;
                // A second real game, identical except for the hidden orders (player deck and unknown infection cards).
                var h = g.Clone();
                h.PlayerDeck.Reverse();
                int known = h.InfectionKnownTop, n = h.InfectionDeck.Count;
                h.InfectionDeck.Reverse(0, n - known);
                for (ulong r = 1; r <= 2; r++)
                {
                    var a = g.Sandbox(r); var b = h.Sandbox(r);
                    Assert.That(b.StateHash(), Is.EqualTo(a.StateHash()));
                    Assert.That(PlayOut(b, r), Is.EqualTo(PlayOut(a, r)));
                    Assert.That(b.StateHash(), Is.EqualTo(a.StateHash()));
                }
            }
        }

        [Test]
        public void A_sandbox_leaves_the_deciding_seats_inputs_unchanged()
        {
            var rng = new Rng(7);
            var d1 = new ODecision(); var d2 = new ODecision();
            var l1 = new List<OAction>(); var l2 = new List<OAction>();
            for (int t = 0; t < 60; t++)
            {
                var (cfg, actions) = Record(t, 2026121393);
                var g = Replay(cfg, actions, rng.Next(actions.Count));
                if (g.IsOver) continue;
                var s = g.Sandbox((ulong)t + 11);
                int p = g.CurrentPlayer;
                Assert.That(s.CurrentPlayer, Is.EqualTo(p));
                g.GetLegalActions(l1); s.GetLegalActions(l2);
                Assert.That(l2, Is.EqualTo(l1));
                d1.Reset(p, g.N, 3); d2.Reset(p, g.N, 3);
                d1.Build(new OutbreakObservation(g, p), l1); d2.Build(new OutbreakObservation(s, p), l2);
                Assert.That(d2.Nnz, Is.EqualTo(d1.Nnz));
                Assert.That(d2.Idx.Take(d2.Nnz), Is.EqualTo(d1.Idx.Take(d1.Nnz)));
                Assert.That(d2.Val.Take(d2.Nnz), Is.EqualTo(d1.Val.Take(d1.Nnz)));
                Assert.That(d2.Phi.Take(d2.LegalCount * ODecision.K), Is.EqualTo(d1.Phi.Take(d1.LegalCount * ODecision.K)));
            }
        }
    }
}
