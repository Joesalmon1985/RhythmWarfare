using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catan.Core;
using Catan.Training;
using CatanOutbreak;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace Combined.Tests
{
    /// <summary>The combined network (M13): inputs from the observation only, every player count and tendency.</summary>
    public class CombinedNetworkTests
    {
        static readonly List<CAction> L = new();
        static List<CAction> Legal(CombinedGame g) { g.GetLegalActions(L); return L.ToList(); }
        static readonly PolicyNetwork Small = NeuralCombinedPolicy.NewNetwork(3, 32);

        static CombinedGame AfterSetup(int players, ulong seed)
        {
            var g = new CombinedGame(new CombinedConfig { Players = players, Seed = seed });
            while (g.Catan.Turn == 0) Assert.That(g.Apply(Legal(g)[0]), Is.True);
            return g;
        }

        static void AssertSameInputs(CDecision a, CDecision b, string where)
        {
            Assert.That(b.Nnz, Is.EqualTo(a.Nnz), where);
            Assert.That(b.Idx.Take(b.Nnz), Is.EqualTo(a.Idx.Take(a.Nnz)), where);
            Assert.That(b.Val.Take(b.Nnz), Is.EqualTo(a.Val.Take(a.Nnz)), where);
            Assert.That(b.Legal.Take(b.LegalCount), Is.EqualTo(a.Legal.Take(a.LegalCount)), where);
            int k = a.LegalCount * CDecision.K;
            Assert.That(b.Phi.Take(k), Is.EqualTo(a.Phi.Take(k)), where + " (action features and advisor votes)");
        }

        // Deck orders differ: compared until the first Outbreak draw (the games diverge there).
        // Same decks: a long stretch over many CATAN and Outbreak turns with the hidden development cards differing.
        [TestCase(true, 3)]
        [TestCase(false, 50)]
        public void Network_inputs_and_choices_do_not_depend_on_hidden_information(bool reverseDecks, int minCompared)
        {
            var g1 = AfterSetup(4, 25);
            var g2 = AfterSetup(4, 25);
            int p = g1.Catan.Player1, q = (p + 1) % 4;
            // Hidden: an opponent's development cards and the order of both Outbreak decks.
            g1.Catan.DebugGiveDevCard(q, DevCard.YearOfPlenty, 0);
            g2.Catan.DebugGiveDevCard(q, DevCard.Monopoly, 0);
            if (reverseDecks) { g2.Outbreak.PlayerDeck.Reverse(); g2.Outbreak.InfectionDeck.Reverse(); }
            var d1 = new CDecision(); var d2 = new CDecision();
            var n1 = new NeuralCombinedPolicy(Small, "opportunistic"); var n2 = new NeuralCombinedPolicy(Small, "opportunistic");
            bool sawOutbreak = false;
            int compared = 0;
            var drive = new CombinedHeuristic(Tendency.Preset("pragmatic"));
            drive.Reset(0, 4, 3);
            for (int step = 0; step < 1500 && !g1.IsOver; step++)
            {
                int me = g1.CurrentPlayer;
                if (me == q)
                {
                    // q may see its own (different) cards: no comparison; play a move that is the same in both games.
                    bool Ok(CAction x) => g2.IsLegal(x) && !(x.Kind == CKind.Catan && x.C.Type.ToString().StartsWith("Play"));
                    var same = drive.Choose(new CombinedObservation(g1, me), Legal(g1), out _);
                    if (!Ok(same) || !g1.IsLegal(same))
                        same = Legal(g1).Where(Ok).OrderBy(x => x.Kind == CKind.Catan && (x.C.Type == CAT.ActionType.EndTurn || x.C.Type == CAT.ActionType.RollDice) ? 0 : 1).First();
                    Assert.That(g1.Apply(same), Is.True);
                    Assert.That(g2.Apply(same), Is.True);
                    continue;
                }
                compared++;
                foreach (var d in new[] { d1, d2 }) d.Reset(me, 4, 9);
                d1.Build(new CombinedObservation(g1, me), Legal(g1), true);
                d2.Build(new CombinedObservation(g2, me), Legal(g2), true);
                AssertSameInputs(d1, d2, $"step {step} ({g1.Stage})");
                n1.Reset(me, 4, 9); n2.Reset(me, 4, 9);
                var a1 = n1.Choose(new CombinedObservation(g1, me), Legal(g1), out _);
                var a2 = n2.Choose(new CombinedObservation(g2, me), Legal(g2), out _);
                Assert.That(a2, Is.EqualTo(a1), $"step {step}");
                // An untrained network wanders; the pragmatic AI moves both games on (the same move: it sees the same).
                var play = drive.Choose(new CombinedObservation(g1, me), Legal(g1), out _);
                Assert.That(g1.Apply(play), Is.True);
                Assert.That(g2.Apply(play), Is.True);
                if (g1.Stage == CStage.Outbreak) sawOutbreak = true;
                if (reverseDecks && g1.Stage == CStage.Outbreak && g1.Outbreak.Phase != OB.Phase.Actions) break;   // the draws differ from here
            }
            Assert.That(sawOutbreak, Is.True, "the comparison reached an Outbreak turn");
            Assert.That(compared, Is.GreaterThanOrEqualTo(minCompared), $"over {g1.IsOver} turn {g1.Catan.Turn} stage {g1.Stage} last {g1.Catan.Phase}");
        }

        [Test]
        public void Network_plays_every_player_count_and_tendency_cleanly()
        {
            foreach (int n in new[] { 3, 4, 5, 6 })
            {
                var seats = Enumerable.Range(0, n).Select(p => (ICombinedPolicy)new NeuralCombinedPolicy(Small, Tendency.Names[(p + n) % 4])).ToArray();
                var r = new CombinedRunner(new CombinedConfig { Players = n, Seed = (ulong)(40 + n), MaxTurns = 30 }, seats);
                var kinds = new HashSet<CKind>();
                while (r.Step())
                {
                    kinds.Add(r.LastAction.Kind);
                    if (r.Actions.Count % 11 == 0) Assert.That(CombinedInvariants.Check(r.Game), Is.Empty);
                }
                Assert.That(kinds, Does.Contain(CKind.Catan).And.Contain(CKind.Outbreak), $"{n} players");
                Assert.That(CombinedReplay.From(r).Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()), $"{n} players replay");
            }
        }

        [Test]
        public void Every_offered_action_is_legal_or_a_catalogue_trade_proposal_and_ids_are_in_range()
        {
            var r = new CombinedRunner(new CombinedConfig { Players = 5, Seed = 61, MaxTurns = 25 },
                Enumerable.Range(0, 5).Select(p => (ICombinedPolicy)new CombinedHeuristic(Tendency.Preset(Tendency.Names[p % 4]))).ToArray());
            var d = new CDecision();
            int checkedDecisions = 0, knights = 0;
            while (!r.Game.IsOver && checkedDecisions < 400)
            {
                var g = r.Game; int me = g.CurrentPlayer;
                d.Reset(me, 5, 1);
                d.Build(new CombinedObservation(g, me), Legal(g), true);
                for (int k = 0; k < d.LegalCount; k++)
                {
                    var a = d.LegalActions[k];
                    Assert.That(d.Legal[k], Is.InRange(0, CDecision.Count - 1));
                    bool proposal = a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.ProposeTrade;
                    Assert.That(proposal || g.IsLegal(a), Is.True, a.ToString());
                    if (a.Kind == CKind.MedicalKnight) knights++;
                }
                for (int i = 0; i < d.Nnz; i++) Assert.That(d.Idx[i], Is.InRange(0, CDecision.Size - 1));
                checkedDecisions++;
                r.Step();
            }
            Assert.That(checkedDecisions, Is.GreaterThan(100));
        }

        [Test]
        public void Saved_network_loads_by_name_with_a_tendency_and_plays_the_same()
        {
            string path = Path.Combine(Path.GetTempPath(), "combined_nn_test.bin");
            Small.Save(path);
            var p1 = CombinedPolicyFactory.Create("nn:" + path + "@altruistic");
            Assert.That(p1, Is.InstanceOf<NeuralCombinedPolicy>());
            Assert.That(((NeuralCombinedPolicy)p1).TendencyIndex, Is.EqualTo(0));
            Assert.That(((NeuralCombinedPolicy)CombinedPolicyFactory.Create("nn:" + path)).TendencyIndex, Is.EqualTo(2), "pragmatic by default");
            Assert.Throws<System.ArgumentException>(() => CombinedPolicyFactory.Create("nn:" + path + "@greedy"));
            var cfg = new CombinedConfig { Players = 3, Seed = 8, MaxTurns = 20 };
            var a = new CombinedRunner(cfg, new ICombinedPolicy[] { p1, new NeuralCombinedPolicy(Small, "pragmatic"), new NeuralCombinedPolicy(Small, "opportunistic") });
            var b = new CombinedRunner(cfg, new ICombinedPolicy[] { new NeuralCombinedPolicy(Small, "altruistic"), CombinedPolicyFactory.Create("nn:" + path + "@pragmatic"), new NeuralCombinedPolicy(Small, "opportunistic") });
            a.RunToEnd(); b.RunToEnd();
            Assert.That(b.Game.StateHash(), Is.EqualTo(a.Game.StateHash()));
            File.Delete(path);
        }
    }
}
