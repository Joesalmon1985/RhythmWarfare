using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Cradle.AI;
using Trio;
using static Trio.Tests.TestUtil;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio.Tests
{
    /// <summary>M11: the combined heuristic AI and its trio incentives.</summary>
    public class TrioAITests
    {
        [Test]
        public void Names_build_the_trio_heuristic_from_a_tendency_a_cradle_style_and_trio_weights()
        {
            var h = (TrioHeuristic)TrioPolicyFactory.Create("self-interested/expansionist|industrial#Industry=2;Science=0.25");
            Assert.That(h.T.Name, Is.EqualTo("self-interested/expansionist"));
            Assert.That(h.T.CatanStyle, Is.EqualTo("expansionist"));
            Assert.That(h.CradleW.Name, Is.EqualTo("industrial"));
            Assert.That((h.W.Industry, h.W.Science), Is.EqualTo((2.0, 0.25)));
            Assert.That(h.W.RivalIndustry, Is.EqualTo(TrioWeights.Preset("self-interested").RivalIndustry));
            Assert.That(TrioPolicyFactory.Create("altruistic"), Is.TypeOf<TrioHeuristic>());
            Assert.That(TrioWeights.Preset("altruistic").RivalScience, Is.LessThan(0), "cooperative: lets a rival's cure through");
            Assert.That(TrioWeights.Preset("self-interested").RivalScience, Is.GreaterThan(0));
            Assert.That(() => TrioPolicyFactory.Create("pragmatic#Nope=1"), Throws.ArgumentException);
            Assert.That(TrioPolicyFactory.Create("plain:pragmatic|balanced"), Is.TypeOf<PlainTrioPolicy>());
        }

        [Test]
        public void The_standalone_policies_are_unchanged()
        {
            Assert.That(CombinedPolicyFactory.Create("pragmatic"), Is.TypeOf<CombinedHeuristic>());
            Assert.That(CradlePolicyFactory.Create("balanced"), Is.TypeOf<CradleHeuristic>());
        }

        [Test]
        public void Production_is_worth_more_where_dice_income_is_low_with_diminishing_returns_and_diversification()
        {
            var cfg = new TrioConfig();
            var need = new double[] { 1, 1, 1, 1, 1 };
            var s = new Industry.Symbols();
            double e0 = TrioHeuristic.WeightedExpected(s, need, cfg, out _);
            s.Fixed[1] = 1; double e1 = TrioHeuristic.WeightedExpected(s, need, cfg, out _);
            s.Fixed[1] = 2; double e2 = TrioHeuristic.WeightedExpected(s, need, cfg, out _);
            s.Fixed[1] = 3; double e3 = TrioHeuristic.WeightedExpected(s, need, cfg, out _);
            Assert.That(e1 - e0, Is.EqualTo(0.5)); Assert.That(e2 - e1, Is.EqualTo(0.25)); Assert.That(e3 - e2, Is.EqualTo(0.125));
            var div = new Industry.Symbols(); div.Fixed[1] = 1; div.Fixed[4] = 1;
            Assert.That(TrioHeuristic.WeightedExpected(div, need, cfg, out _), Is.GreaterThan(e2), "two resources beat two symbols of one");
            // Need: a resource I do not produce is worth more.
            var g = AfterSetup(4, 3);
            var obs = new TrioObservation(g, 0);
            var h = (TrioHeuristic)TrioPolicyFactory.Create("pragmatic");
            var n = h.Need(obs, 0);
            var c = obs.Combined.Catan;
            var pips = new double[5];
            for (int v = 0; v < c.Topo.VertexCount; v++)
                if (c.VertexOwner[v] == 0 && !obs.Combined.Infected(v))
                    foreach (int hx in c.Topo.VertexHexes[v]) { int r = Catan.Core.Res.Produces(c.Board.HexTerrain[hx]); if (r >= 0 && hx != c.RobberHex) pips[r] += Board.Pips(c.Board.HexNumber[hx]); }
            for (int a = 0; a < 5; a++) for (int b = 0; b < 5; b++)
                if (pips[a] < pips[b]) Assert.That(n[a], Is.GreaterThan(n[b]), $"{a} vs {b}");
            // The either/or allocation follows need.
            var choice = new Industry.Symbols(); choice.Choice.Add(0b00011);   // brick or wood
            TrioHeuristic.WeightedExpected(choice, new double[] { 1, 3, 1, 1, 1 }, cfg, out int code);
            Assert.That(Industry.AllocationText(code), Is.EqualTo("wood+1"));
        }

        [Test]
        public void Science_is_worth_more_when_a_set_is_close_more_diseases_are_uncured_and_defeat_is_near()
        {
            Assert.That(TrioHeuristic.ScienceProgress(new[] { 1, 1, 0 }, 2, out bool done), Is.EqualTo(1.0)); Assert.That(done, Is.True);
            double oneMissing = TrioHeuristic.ScienceProgress(new[] { 1, 0, 0 }, 1, out _);   // after: 1,1,0 -> one symbol missing
            double twoMissing = TrioHeuristic.ScienceProgress(new[] { 0, 0, 0 }, 0, out _);   // after: 1,0,0 -> two missing
            double surplus = TrioHeuristic.ScienceProgress(new[] { 2, 0, 0 }, 0, out _);
            Assert.That(1.0, Is.GreaterThan(oneMissing)); Assert.That(oneMissing, Is.GreaterThan(twoMissing)); Assert.That(twoMissing, Is.GreaterThan(surplus));
            var w = new TrioWeights();
            Assert.That(TrioHeuristic.ScienceWeight(w, true, 4, 0), Is.GreaterThan(TrioHeuristic.ScienceWeight(w, true, 1, 0)));
            Assert.That(TrioHeuristic.ScienceWeight(w, true, 2, 0.9), Is.GreaterThan(TrioHeuristic.ScienceWeight(w, true, 2, 0.1)));
            Assert.That(TrioHeuristic.ScienceWeight(w, true, 0, 1), Is.EqualTo(0), "nothing left to cure");
            Assert.That(TrioHeuristic.ScienceWeight(w, false, 4, 1), Is.EqualTo(0));
        }

        [Test]
        public void A_science_cure_goes_to_the_most_dangerous_strain()
        {
            var g = AfterSetup(4, 2, new TrioConfig { CombinedSet = Endurance });
            int p = (g.Catan.Player1 + 1) % 4;
            foreach (var n in new[] { "Star Mound", "Herb Plot", "Tinker's Bench" }) g.Cradle.Cities[p].AddCard(Card(g, n));
            int target = Enumerable.Range(0, 4).First(s => !g.Outbreak.Cured[s]);
            int k = 0;
            for (int c = 0; c < OB.Cards.Cities && k < 6; c++)
                if (g.Outbreak.CubesOn(c) == 0) { g.Outbreak.DebugSetCubes(c, target, 3); k++; }
            RunWhile(g, TStage.Combined);
            while (g.Stage == TStage.Cradle) StepSimple(g, SellFirst);
            Assert.That(g.Stage, Is.EqualTo(TStage.Cure));
            var h = TrioPolicyFactory.Create("pragmatic");
            h.Reset(p, 4, 1);
            var a = h.Choose(new TrioObservation(g, p), Legal(g), out string why);
            Assert.That(a.Arg, Is.EqualTo(target), why);
            Assert.That(why, Does.Contain("science cure"));
        }

        [Test]
        public void Every_kind_of_decision_gets_a_short_explanation_and_the_tendencies_show_their_incentives()
        {
            var names = new[] { "self-interested", "altruistic", "pragmatic", "opportunistic" };
            var s = new TrioSession(new TrioConfig { Players = 4, Seed = 12, CombinedSet = Endurance }, names);
            while (s.Step()) { }
            var kinds = new HashSet<TKind>();
            for (int i = 0; i < s.Actions.Count; i++)
            {
                var a = s.Actions[i];
                if (s.Explanations[i] == null) continue;   // forced choices are not shown to the policy
                kinds.Add(a.Kind);
                Assert.That(s.Explanations[i].Length, Is.LessThan(400));
            }
            Assert.That(kinds, Is.SupersetOf(new[] { TKind.Combined, TKind.Cradle }));
            var cradleWhy = Enumerable.Range(0, s.Actions.Count).Where(i => s.Actions[i].Kind == TKind.Cradle && s.Explanations[i] != null).Select(i => s.Explanations[i]).ToList();
            Assert.That(cradleWhy.Any(e => e.Contains("industry +")), Is.True, "industry incentive explained");
            Assert.That(cradleWhy.Any(e => e.Contains("science cure +")), Is.True, "science incentive explained");
            Assert.That(cradleWhy.Any(e => e.Contains("rival P")), Is.True, "rival awareness explained");
        }

        [Test]
        public void The_trio_heuristic_beats_the_same_tendency_without_the_trio_incentives()
        {
            int aware = 0, plain = 0, games = 160;
            for (int i = 0; i < games; i++)
            {
                // Alternate seats so each side plays every position.
                var seats = Enumerable.Range(0, 4).Select(p => (p + i) % 2 == 0 ? "pragmatic" : "plain:pragmatic|balanced").ToArray();
                var r = TrioRunner.Create(new TrioConfig { Players = 4, Seed = (ulong)(5000 + i), RecordEvents = false }, seats);
                r.RunToEnd();
                if (r.Game.Winner < 0) continue;
                if (seats[r.Game.Winner] == "pragmatic") aware++; else plain++;
            }
            Assert.That(aware, Is.GreaterThan(2 * plain), $"aware {aware}, plain {plain}");
        }
    }
}
