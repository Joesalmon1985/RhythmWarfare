using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Catan.Training;

namespace Catan.Tests
{
    public class NeuralTests
    {
        private static PolicyNetwork Small(ulong seed)
        {
            var n = new PolicyNetwork(20, 8, 7, 10, 3);
            var rng = new Rng(seed);
            foreach (var a in n.Arrays)
                for (int i = 0; i < a.Length; i++) a[i] = (float)(rng.NextDouble() - 0.5);
            n.Bv = 0.1f;
            return n;
        }

        private static readonly int[] Idx = { 1, 4, 9, 15 };
        private static readonly float[] Val = { 1f, 0.5f, 2f, 1f };
        private static readonly int[] Legal = { 0, 3, 7, 9 };
        private const int Chosen = 2;
        // 3 action features for each of the 4 legal actions
        private static readonly float[] Phi = { 1, 0, 0.5f, 0, 0.3f, 0, 1, 1, 0, 0, 0, 0.7f };

        // Loss = cross-entropy(chosen) + 0.5 * (v - 1)^2
        private static double Loss(PolicyNetwork n)
        {
            var probs = new float[4];
            float v = n.Forward(Idx, Val, Idx.Length, Legal, 4, Phi, probs, new PolicyNetwork.Activations(n));
            return -Math.Log(probs[Chosen]) + 0.5 * (v - 1) * (v - 1);
        }

        [Test]
        public void Backward_matches_finite_differences()
        {
            var n = Small(3);
            var act = new PolicyNetwork.Activations(n);
            var probs = new float[4];
            float v = n.Forward(Idx, Val, Idx.Length, Legal, 4, Phi, probs, act);
            var d = new float[4];
            for (int k = 0; k < 4; k++) d[k] = probs[k] - (k == Chosen ? 1 : 0);
            var g = new PolicyNetwork.Gradients(n);
            n.Backward(Idx, Val, Idx.Length, Legal, 4, Phi, d, v - 1, act, g);

            void Check(float[] w, float[] gw, int i, string name)
            {
                float old = w[i];
                const float eps = 1e-3f;
                w[i] = old + eps; double up = Loss(n);
                w[i] = old - eps; double down = Loss(n);
                w[i] = old;
                double num = (up - down) / (2 * eps);
                Assert.That(gw[i], Is.EqualTo(num).Within(2e-3 + 0.02 * Math.Abs(num)), $"{name}[{i}]");
            }
            foreach (int i in new[] { 4 * 8 + 0, 4 * 8 + 5, 9 * 8 + 3, 15 * 8 + 7 }) Check(n.W1, g.W1, i, "W1");
            for (int i = 0; i < 8; i++) Check(n.B1, g.B1, i, "B1");
            for (int i = 0; i < n.W2.Length; i += 5) Check(n.W2, g.W2, i, "W2");
            foreach (int a in Legal) for (int j = 0; j < 7; j += 2) Check(n.Wp, g.Wp, a * 7 + j, "Wp");
            for (int j = 0; j < 7; j++) Check(n.Wv, g.Wv, j, "Wv");
            for (int i = 0; i < n.Wq.Length; i += 2) Check(n.Wq, g.Wq, i, "Wq");
            for (int f = 0; f < 3; f++) Check(n.Bq, g.Bq, f, "Bq");
        }

        [Test]
        public void Save_and_load_round_trip_gives_identical_decisions()
        {
            var net = PolicyNetwork.CreateDefault(5, 16, 16);
            string path = Path.Combine(Path.GetTempPath(), "catan_nn_test.bin");
            net.Save(path);
            var back = PolicyNetwork.Load(path);
            var cfg = new GameConfig { Players = 4, Seed = 11 };
            var a = GameRunner.Play(cfg.Clone(), new IPolicy[] { new NeuralPolicy(net), new HeuristicPolicy(HeuristicWeights.Preset("balanced")), new RandomPolicy(), new HeuristicPolicy(HeuristicWeights.Preset("development")) });
            var b = GameRunner.Play(cfg.Clone(), new IPolicy[] { new NeuralPolicy(back), new HeuristicPolicy(HeuristicWeights.Preset("balanced")), new RandomPolicy(), new HeuristicPolicy(HeuristicWeights.Preset("development")) });
            Assert.That(b.Game.StateHash(), Is.EqualTo(a.Game.StateHash()));
            File.Delete(path);
        }

        [Test]
        public void Untrained_network_plays_only_legal_moves_in_every_player_count()
        {
            var net = PolicyNetwork.CreateDefault(9, 32, 32);
            for (int players = 3; players <= 6; players++)
            {
                var seats = Enumerable.Range(0, players).Select(p => (IPolicy)new NeuralPolicy(net, sample: p % 2 == 0)).ToArray();
                var r = new GameRunner(new GameConfig { Players = players, Seed = (ulong)players, MaxTurns = 150 }, seats);
                r.RunToEnd();
                Assert.That(r.InvalidAttempts.Sum(), Is.EqualTo(0), $"{players} players");
                Assert.That(r.Game.IsOver, Is.True);
            }
        }

        [Test]
        public void Network_sees_only_the_observation()
        {
            // Two games that differ only in which hidden card two opponents hold must give the network
            // identical inputs: card counts are public, card identities are not.
            var g1 = new Game(new GameConfig { Players = 4, Seed = 1 });
            var g2 = new Game(new GameConfig { Players = 4, Seed = 1 });
            int me = g1.CurrentPlayer, x = (me + 1) % 4, y = (me + 2) % 4;
            g1.DebugGiveDevCard(x, DevCard.VictoryPoint, 0); g1.DebugGiveDevCard(y, DevCard.Knight, 0);
            g2.DebugGiveDevCard(x, DevCard.Knight, 0); g2.DebugGiveDevCard(y, DevCard.VictoryPoint, 0);
            var legal = new List<GameAction>(); g1.GetLegalActions(legal);
            var a = new DecisionFeatures(); a.Build(Observation.For(g1, me), legal, true);
            var b = new DecisionFeatures(); b.Build(Observation.For(g2, me), legal, true);
            Assert.That(a.Nnz, Is.EqualTo(b.Nnz));
            Assert.That(a.Idx.Take(a.Nnz), Is.EqualTo(b.Idx.Take(b.Nnz)));
            Assert.That(a.Val.Take(a.Nnz), Is.EqualTo(b.Val.Take(b.Nnz)));
            Assert.That(a.Legal.Take(a.LegalCount), Is.EqualTo(b.Legal.Take(b.LegalCount)));
            int k = a.LegalCount * ActionFeatures.Count;
            Assert.That(a.Phi.Take(k), Is.EqualTo(b.Phi.Take(k)), "action features and advisor votes");
            Assert.That(Enumerable.Range(0, a.LegalCount).Count(i => a.Phi[i * ActionFeatures.Count] == 1), Is.EqualTo(1),
                        "exactly one legal action carries the balanced advisor's vote");
        }
    }
}
