using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Trio;
using CR = Cradle.Core;

namespace Trio.Tests
{
    /// <summary>The trio network (docs/trio/NETWORK.md): layout, information rules, the policy and its names.</summary>
    public class TrioNetworkTests
    {
        static readonly string[] Seats = { "altruistic", "self-interested", "pragmatic", "opportunistic", "pragmatic", "altruistic" };

        static TrioConfig Match(int players, ulong seed) => new TrioConfig { Players = players, Seed = seed }.WithMatchRules();

        static (int[] idx, float[] val, int[] legal, float[] phi) Inputs(TrioGame g, int seat)
        {
            var d = new TrioDecision { TendencyIndex = 1 };
            d.Reset(seat, g.N, 12345);
            d.Build(new TrioObservation(g, seat), TestUtil.Legal(g), true);
            return (d.Idx.Take(d.Nnz).ToArray(), d.Val.Take(d.Nnz).ToArray(), d.Legal.Take(d.LegalCount).ToArray(), d.Phi.Take(d.LegalCount * TrioDecision.K).ToArray());
        }

        static void AssertSame((int[] idx, float[] val, int[] legal, float[] phi) a, (int[] idx, float[] val, int[] legal, float[] phi) b, string where)
        {
            Assert.That(b.idx, Is.EqualTo(a.idx), where + ": input indices");
            Assert.That(b.val, Is.EqualTo(a.val), where + ": input values");
            Assert.That(b.legal, Is.EqualTo(a.legal), where + ": action ids");
            Assert.That(b.phi, Is.EqualTo(a.phi), where + ": action features");
        }

        /// <summary>Changes hidden state of seats other than <paramref name="me"/> that have not committed a Cradle choice:
        /// their Cradle hands and leader hands/reserves (swapped between two such seats), development cards (swapped when the
        /// counts are equal) and the Outbreak deck orders (reversed).</summary>
        static void Scramble(TrioGame g, int me)
        {
            var others = Enumerable.Range(0, g.N).Where(p => p != me && !g.Cradle.HasPending[p]).ToList();
            Assert.That(others.Count, Is.GreaterThanOrEqualTo(2), "two other seats without a committed choice");
            int x = others[0], y = others[1];
            var cr = g.Cradle;
            void Swap(List<int>[] lists)
            {
                if (lists[x].Count != lists[y].Count) return;
                var t = lists[x].ToList(); lists[x].Clear(); lists[x].AddRange(lists[y]); lists[y].Clear(); lists[y].AddRange(t);
            }
            bool differs = !cr.Hands[x].SequenceEqual(cr.Hands[y]) || !cr.LeaderReserve[x].SequenceEqual(cr.LeaderReserve[y]) || !cr.LeaderHands[x].SequenceEqual(cr.LeaderHands[y]);
            Assert.That(differs, Is.True, "the scramble must change something");
            Swap(cr.Hands); Swap(cr.LeaderHands); Swap(cr.LeaderReserve);
            var dev = g.Catan.DevHand;
            if (dev[x].Count == dev[y].Count) { var t = dev[x].ToList(); dev[x].Clear(); dev[x].AddRange(dev[y]); dev[y].Clear(); dev[y].AddRange(t); }
            g.Outbreak.PlayerDeck.Reverse();
            g.Outbreak.InfectionDeck.Reverse();
        }

        static TrioGame Replay(TrioConfig cfg, List<TAction> actions)
        {
            var g = new TrioGame(cfg);
            foreach (var a in actions) Assert.That(g.Apply(a), Is.True);
            return g;
        }

        [Test]
        public void Layout_ids_and_features_are_in_range_at_every_decision_kind()
        {
            Assert.That(TrioDecision.Size, Is.EqualTo(TrioDecision.XSize + TrioDecision.DSize + TrioDecision.LSize + TrioDecision.TSize));
            Assert.That(TrioCodec.Leaders, Is.EqualTo(CR.Catalogue.Standard.Leaders.Count));
            var r = TrioRunner.Create(Match(4, 31), Seats.Take(4).ToArray());
            var seen = new HashSet<int>();
            var d = new TrioDecision();
            d.Reset(0, 4, 1);
            int steps = 0;
            while (!r.Game.IsOver && steps++ < 20000)
            {
                var g = r.Game;
                var legal = TestUtil.Legal(g);
                if (legal.Count > 1)
                {
                    var obs = new TrioObservation(g, g.CurrentPlayer);
                    d.Build(obs, legal, true);
                    seen.Add(d.StageIndex);
                    for (int i = 0; i < d.Nnz; i++) Assert.That(d.Idx[i], Is.InRange(0, TrioDecision.Size - 1));
                    for (int k = 0; k < d.LegalCount; k++)
                    {
                        Assert.That(d.Legal[k], Is.InRange(0, TrioDecision.Count - 1));
                        if (d.LegalActions[k].Kind == TKind.Cradle && d.LegalActions[k].D.IsLeader)
                            Assert.That(d.Legal[k], Is.GreaterThanOrEqualTo(TrioCodec.LeaderBase).And.LessThan(TrioCodec.CureBase), "leader actions have their own ids");
                    }
                    if (g.Stage != TStage.Combined) Assert.That(d.LegalCount, Is.EqualTo(legal.Count), "every Cradle, cure and allocation choice is offered");
                }
                r.Step();
                if (seen.Count == 8) break;
            }
            Assert.That(seen, Does.Contain(0).And.Contain(1).And.Contain(2).And.Contain(4).And.Contain(5), "CATAN, Outbreak, Cradle cards, leader draft and leader play were met");
        }

        [Test]
        public void Inputs_of_a_seat_do_not_depend_on_other_seats_hidden_state()
        {
            var cfg = Match(4, 77);
            var r = TrioRunner.Create(cfg, Seats.Take(4).ToArray());
            var g = r.Game;
            int checks = 0;
            bool leaderDraft = false, cards = false, combined = false;
            while (!g.IsOver && checks < 3)
            {
                // A Cradle round where seat 0 chooses: seat 0 commits differently in the copy, then seat 1 decides.
                if (g.Stage == TStage.Cradle && g.CurrentPlayer == 0 && TestUtil.Legal(g).Count >= 2 &&
                    ((!leaderDraft && g.Cradle.Phase == CR.Phase.LeaderDraft) || (!cards && g.Cradle.Phase == CR.Phase.Choose && g.Cradle.Round >= 2)))
                {
                    var legal = TestUtil.Legal(g);
                    var b = Replay(cfg, r.Actions);
                    Assert.That(r.ApplyExternal(legal[0]), Is.True);
                    Assert.That(b.Apply(TestUtil.Legal(b)[1]), Is.True);
                    Assert.That(g.CurrentPlayer, Is.EqualTo(1));
                    Assert.That(b.CurrentPlayer, Is.EqualTo(1));
                    Scramble(b, 1);
                    AssertSame(Inputs(g, 1), Inputs(b, 1), g.Cradle.Phase.ToString());
                    if (g.Cradle.Phase == CR.Phase.LeaderDraft) leaderDraft = true; else cards = true;
                    checks++;
                    continue;
                }
                // A CATAN decision of the turn player after the first Cradle round.
                if (!combined && leaderDraft && g.Stage == TStage.Combined && g.Combined.Stage == CStage.Catan && TestUtil.Legal(g).Count >= 2)
                {
                    var b = Replay(cfg, r.Actions);
                    int me = g.CurrentPlayer;
                    Scramble(b, me);
                    AssertSame(Inputs(g, me), Inputs(b, me), "CATAN");
                    combined = true;
                    checks++;
                }
                r.Step();
            }
            Assert.That(leaderDraft && cards && combined, Is.True, "all three checks ran");
        }

        [Test]
        public void An_untrained_network_plays_a_whole_match_legally_and_the_names_work()
        {
            string path = Path.Combine(Path.GetTempPath(), "trio_nn_test_" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                NeuralTrioPolicy.NewNetwork(5, 32).Save(path);
                var p = (NeuralTrioPolicy)TrioPolicyFactory.Create("nn:" + path + "@altruistic#noadv");
                Assert.That(p.TendencyIndex, Is.EqualTo(0));
                Assert.That(p.UseAdvisors, Is.False);
                Assert.That(TrioPolicyFactory.Create("trionn:" + path), Is.InstanceOf<NeuralTrioPolicy>());
                var names = new[] { "nn:" + path + "@altruistic", "nn:" + path + "@self-interested#sample", "pragmatic", "trionn:" + path + "@opportunistic" };
                var r = TestUtil.PlayChecked(Match(4, 9), names);
                Assert.That(r.Game.IsOver, Is.True);
                Assert.That(r.InvalidAttempts.Sum(), Is.EqualTo(0));
                Assert.That(((NeuralTrioPolicy)r.Seats[0]).Decisions, Is.GreaterThan(20));   // an untrained team loses early under the hard match rules (v4)
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
