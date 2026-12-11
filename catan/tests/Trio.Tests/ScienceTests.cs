using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Trio;
using static Trio.Tests.TestUtil;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio.Tests
{
    /// <summary>M10: science cures (docs/trio/RULES.md section 5).</summary>
    public class ScienceTests
    {
        static readonly string[] OneSet = { "Star Mound", "Herb Plot", "Tinker's Bench" };
        static readonly string[] SecondSet = { "Sky Notches", "Infirmary Court", "Tally Stones" };

        static TrioGame Start(int players = 4, ulong seed = 1, TrioConfig cfg = null)
        {
            cfg ??= new TrioConfig();
            if (cfg.CombinedSet.Length == 0) cfg.CombinedSet = Endurance;
            return AfterSetup(players, seed, cfg);
        }

        static void Give(TrioGame g, int p, params string[] names) { foreach (var n in names) g.Cradle.Cities[p].AddCard(Card(g, n)); }

        /// <summary>Plays the CATAN and Outbreak turns, then the drafting round (everyone sells), up to the science step.</summary>
        static void ToScience(TrioGame g)
        {
            RunWhile(g, TStage.Combined);
            Assert.That(g.Stage, Is.EqualTo(TStage.Cradle));
            while (g.Stage == TStage.Cradle) StepSimple(g, SellFirst);
        }

        [Test]
        public void A_completed_set_gives_one_cure_for_an_uncured_disease_the_player_chooses()
        {
            var g = Start(4, 2);
            int p = (g.Catan.Player1 + 2) % 4;
            Give(g, p, OneSet);
            Assert.That(g.EstablishedSets(p), Is.EqualTo(1));
            int conventional = g.Outbreak.CuresDiscovered;
            ToScience(g);
            Assert.That(g.Stage, Is.EqualTo(TStage.Cure));
            Assert.That(g.CurrentPlayer, Is.EqualTo(p));
            var legal = Legal(g);
            Assert.That(legal.Select(a => a.Arg), Is.EqualTo(Enumerable.Range(0, 4).Where(s => !g.Outbreak.Cured[s])));
            int strain = legal.Last().Arg;
            var cubes = Enumerable.Range(0, OB.Cards.Cities).Sum(c => g.Outbreak.Cubes[c, strain]);
            var hand = g.Outbreak.Hand[p].ToList(); int loc = g.Outbreak.Location[p]; int left = g.Outbreak.ActionsLeft;
            Assert.That(g.Apply(legal.Last()), Is.True);
            Assert.That(g.Outbreak.Cured[strain], Is.True);
            Assert.That(g.ScienceCures, Is.EqualTo(1));
            Assert.That(g.ScienceCuresBy[p], Is.EqualTo(1));
            Assert.That(g.Outbreak.CuresDiscovered, Is.EqualTo(conventional), "not a conventional cure");
            // No hospital, action or cards; no cubes removed.
            Assert.That(g.Outbreak.Hand[p], Is.EqualTo(hand));
            Assert.That(g.Outbreak.Location[p], Is.EqualTo(loc));
            Assert.That(g.Outbreak.ActionsLeft, Is.EqualTo(left));
            Assert.That(Enumerable.Range(0, OB.Cards.Cities).Sum(c => g.Outbreak.Cubes[c, strain]), Is.EqualTo(cubes));
            Assert.That(g.Log.Any(e => e.Type == TEventType.ScienceCure && e.Player == p && e.A == strain && e.B == 1), Is.True);
            Assert.That(g.Outbreak.Log.Any(e => e.Type == OB.OEventType.Cured && e.Player == p && e.A == strain), Is.True);
            Assert.That(g.Stage, Is.EqualTo(TStage.Combined));
            Assert.That(ChecksExceptCradleCards(g), Is.Empty);
        }

        [Test]
        public void Two_new_sets_give_two_cures_and_a_set_never_triggers_twice()
        {
            var g = Start(4, 3);
            int p = (g.Catan.Player1 + 1) % 4;
            Give(g, p, OneSet); Give(g, p, SecondSet);
            ToScience(g);
            Assert.That(g.CureQueue, Is.EqualTo(new[] { p, p }));
            StepSimple(g); StepSimple(g);
            Assert.That(g.ScienceCuresBy[p], Is.EqualTo(2));
            Assert.That(g.SetsUsed[p], Is.EqualTo(2));
            // Later rounds bring nothing new for these sets.
            for (int t = 0; t < 3; t++) { FinishPrimaryTurn(g, SellFirst); Assert.That(g.Stage, Is.Not.EqualTo(TStage.Cure)); }
            Assert.That(g.ScienceCuresBy[p], Is.EqualTo(2));
            // A third set (one more of each symbol) gives exactly one more.
            Give(g, p, "Star Platform", "Healing House", "Cogwright Hall");
            ToScience(g);
            Assert.That(g.CureQueue, Is.EqualTo(new[] { p }));
        }

        [Test]
        public void Science_symbols_still_score_normally_in_cradle()
        {
            var g = Start(4, 4);
            int p = (g.Catan.Player1 + 1) % 4;
            Give(g, p, OneSet);
            var before = g.CradleScore(p).Science;
            var symbols = g.Cradle.Cities[p].Science.ToArray();
            ToScience(g);
            StepSimple(g);
            Assert.That(g.ScienceCures, Is.EqualTo(1));
            Assert.That(g.Cradle.Cities[p].Science, Is.EqualTo(symbols), "no symbol is consumed");
            Assert.That(g.CradleScore(p).Science, Is.EqualTo(before));
            Assert.That(before, Is.EqualTo(CR.Scoring.ScienceScore(1, 1, 1)));
        }

        [Test]
        public void Simultaneous_discoveries_start_with_the_primary_player_then_go_in_seat_order_and_skip_cured_diseases()
        {
            var g = Start(4, 5);
            int primary = g.Catan.Player1;
            int a = (primary + 3) % 4, b = primary, c = (primary + 1) % 4;
            Give(g, a, OneSet); Give(g, b, OneSet); Give(g, c, OneSet);
            ToScience(g);
            Assert.That(g.DraftPrimary, Is.EqualTo(primary));
            Assert.That(g.CureQueue, Is.EqualTo(new[] { b, c, a }), "primary player first, then seat order");
            var order = new List<int>();
            var taken = new List<int>();
            while (g.Stage == TStage.Cure)
            {
                order.Add(g.CurrentPlayer);
                var legal = Legal(g);
                Assert.That(legal.Select(x => x.Arg).Intersect(taken), Is.Empty, "an already cured disease cannot be chosen");
                Assert.That(g.Apply(TAction.Cure(taken.Count > 0 ? taken[0] : -1)), Is.False);
                taken.Add(legal[0].Arg);
                Assert.That(g.Apply(legal[0]), Is.True);
            }
            Assert.That(order, Is.EqualTo(new[] { b, c, a }));
        }

        [Test]
        public void Wildcards_allocated_only_at_final_scoring_do_not_trigger()
        {
            var g = Start(4, 6, new TrioConfig { CradleSet = "Monuments=5/0/1/2;Sides=0", IndustryMonument = false });
            int p = (g.Catan.Player1 + 1) % 4;
            var city = g.Cradle.Cities[p];
            // Star Archive side A, stage 2: a wildcard ("any") symbol. Monuments are dealt by seat; find the seat with it.
            int seat = Enumerable.Range(0, 4).First(s => g.Cradle.Cities[s].Monument == 5);
            city = g.Cradle.Cities[seat];
            Give(g, seat, "Star Mound", "Herb Plot");
            city.AddStage(city.NextStage); city.AddStage(city.NextStage);
            Assert.That(city.Science[CR.Sci.Any], Is.EqualTo(1));
            Assert.That(city.ScienceSets, Is.EqualTo(1), "Cradle's final scoring would place the wildcard and count a set");
            Assert.That(g.EstablishedSets(seat), Is.EqualTo(0));
            ToScience(g);
            Assert.That(g.Stage, Is.Not.EqualTo(TStage.Cure));
            Assert.That(g.ScienceCures, Is.EqualTo(0));
            Assert.That(TrioInvariants.Check(g).Replace("Cradle: ", ""), Does.Not.Contain("science"));
        }

        [Test]
        public void A_science_cure_has_the_normal_outbreak_consequences_including_eradication()
        {
            var g = Start(4, 7);
            int p = (g.Catan.Player1 + 1) % 4;
            Give(g, p, OneSet); Give(g, p, SecondSet);
            // Strain 0: no cube on the board (eradicated at once). Strain 1: cubes stay (cured, not eradicated).
            for (int c = 0; c < OB.Cards.Cities; c++) g.Outbreak.DebugSetCubes(c, 0, 0);
            int city1 = Enumerable.Range(0, OB.Cards.Cities).First(c => g.Outbreak.Location.All(l => l != c));
            g.Outbreak.DebugSetCubes(city1, 1, 3);
            ToScience(g);
            Assert.That(g.Apply(TAction.Cure(0)), Is.True);
            Assert.That(g.Outbreak.Eradicated[0], Is.True);
            Assert.That(g.Log.Any(e => e.Type == TEventType.ScienceCure && e.A == 0 && e.C == 1), Is.True);
            Assert.That(g.Apply(TAction.Cure(1)), Is.True);
            Assert.That(g.Outbreak.Cured[1] && !g.Outbreak.Eradicated[1], Is.True);
            Assert.That(g.Outbreak.Cubes[city1, 1], Is.EqualTo(3), "the cure removes no cubes");
            Assert.That(OB.Strain.Count, Is.EqualTo(4));
            Assert.That(ChecksExceptCradleCards(g), Is.Empty);
            // A treat now removes every cube of the cured strain (Outbreak's own rule for cured strains).
            var probe = g.Outbreak.Clone();
            probe.DebugSetLocation(probe.Active, city1);
            var list = new List<OB.OAction>(); probe.GetLegalActions(list);
            var treat = list.First(a => a.Type == OB.ActionType.Treat && a.Arg == 1);
            Assert.That(probe.Apply(treat), Is.True);
            Assert.That(probe.Cubes[city1, 1], Is.EqualTo(0));
        }

        [Test]
        public void Once_every_disease_is_cured_further_sets_do_nothing_and_no_cards_are_drawn()
        {
            var g = Start(4, 8);
            int p = (g.Catan.Player1 + 1) % 4, q = (g.Catan.Player1 + 2) % 4;
            int needed = 4 - g.Outbreak.CuredCount;
            for (int k = 0; k < needed; k++) Give(g, p, OneSet);   // the same three cards again: one more of each symbol
            Give(g, q, OneSet);
            ToScience(g);
            Assert.That(g.CureQueue.Count, Is.EqualTo(needed + 1));
            while (g.Stage == TStage.Cure) StepSimple(g);
            Assert.That(g.Outbreak.AllCured, Is.True);
            Assert.That(g.ScienceCuresBy[p], Is.EqualTo(needed));
            Assert.That(g.ScienceCuresBy[q], Is.EqualTo(0));
            Assert.That(g.ScienceSetsWasted, Is.EqualTo(1), "the later set found every disease cured");
            // More sets now change nothing.
            Give(g, (q + 1) % 4, OneSet);
            FinishPrimaryTurn(g, SellFirst);
            Assert.That(g.Log.Any(e => e.Type == TEventType.ScienceSetWasted), Is.True);
            // Survival resolves normally: Outbreak draws no more player cards.
            int deck = g.Outbreak.PlayerDeck.Count;
            FinishPrimaryTurn(g, SellFirst);
            Assert.That(g.Outbreak.PlayerDeck.Count, Is.EqualTo(deck));
            Assert.That(ChecksExceptCradleCards(g), Is.Empty);
        }

        [Test]
        public void Science_cures_can_be_switched_off()
        {
            var g = Start(4, 9, new TrioConfig { ScienceCures = false });
            int p = (g.Catan.Player1 + 1) % 4;
            Give(g, p, OneSet);
            ToScience(g);
            Assert.That(g.Stage, Is.EqualTo(TStage.Combined));
            Assert.That(g.ScienceCures, Is.EqualTo(0));
            Assert.That(g.SetsUsed[p], Is.EqualTo(1), "the set is still counted, so it can never trigger later");
        }

        [Test]
        public void Infected_districts_still_produce_nothing_after_a_science_cure()
        {
            var g = Start(4, 10);
            int p = g.Catan.Player1;
            int v = Enumerable.Range(0, g.Catan.Topo.VertexCount).First(x => g.Catan.VertexOwner[x] == p
                && g.Catan.Topo.VertexHexes[x].Any(h => g.Catan.Board.HexNumber[h] > 0 && h != g.Catan.RobberHex));
            int hex = g.Catan.Topo.VertexHexes[v].First(h => g.Catan.Board.HexNumber[h] > 0 && h != g.Catan.RobberHex);
            int d = g.Combined.Map.DistrictOfVertex[v];
            g.Outbreak.DebugSetCubes(d, 2, 1);
            g.Outbreak.DebugSetCured(2);   // as a science cure would leave it: cured, cube still there
            int number = g.Catan.Board.HexNumber[hex];
            int lost = g.Catan.Stats[p].ResourcesLostToInfection;
            g.Catan.DebugForceNextRoll(number <= 6 ? 1 : number - 6, number <= 6 ? number - 1 : 6);
            Assert.That(g.Apply(CatanAct(CAT.ActionType.RollDice)), Is.True);
            Assert.That(g.Catan.Stats[p].ResourcesLostToInfection, Is.GreaterThan(lost), "the CATAN + Outbreak blocking rule is unchanged");
        }
    }
}
