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
    /// <summary>M9: industrial production (docs/trio/RULES.md section 4).</summary>
    public class IndustryTests
    {
        const int Brick = 0, Wood = 1, Wool = 2, Wheat = 3, Ore = 4;

        /// <summary>A match after setup; <paramref name="give"/> changes the NEXT primary player's Cradle city; then the
        /// current primary turn is played out (drafting only sells) so the next turn's industry has happened (or waits
        /// for an allocation). Returns the game and that player.</summary>
        static (TrioGame g, int p) NextTurnWith(Action<TrioGame, CR.City> give, TrioConfig cfg = null, int players = 4, ulong seed = 1)
        {
            cfg ??= new TrioConfig();
            if (cfg.CombinedSet.Length == 0) cfg.CombinedSet = Endurance;
            var g = AfterSetup(players, seed, cfg);
            int p = (g.Catan.Player1 + 1) % g.N;
            give(g, g.Cradle.Cities[p]);
            FinishPrimaryTurn(g, SellFirst);
            Assert.That(g.Catan.Player1, Is.EqualTo(p));
            return (g, p);
        }

        static List<TEvent> Rolls(TrioGame g, int turn) => g.Log.Where(e => e.Type == TEventType.IndustryRoll && e.Turn == turn).ToList();

        static void Add(TrioGame g, CR.City c, params string[] names) { foreach (var n in names) c.AddCard(Card(g, n)); }

        [Test]
        public void The_default_mapping_sends_each_cradle_good_to_its_catan_resource()
        {
            var m = new TrioConfig().ParseMapping();
            Assert.That(m[CR.Res.Timber], Is.EqualTo(Wood));
            Assert.That(m[CR.Res.Clay], Is.EqualTo(Brick));
            Assert.That(m[CR.Res.Bronze], Is.EqualTo(Brick));
            Assert.That(m[CR.Res.Ore], Is.EqualTo(Ore));
            Assert.That(m[CR.Res.Ink], Is.EqualTo(Ore));
            Assert.That(m[CR.Res.Dye], Is.EqualTo(Wool));
            Assert.That(m[CR.Res.Grain], Is.EqualTo(Wheat));
            var custom = new TrioConfig { Mapping = "Ti=ore,Cl=-" }.ParseMapping();
            Assert.That(custom[CR.Res.Timber], Is.EqualTo(Ore));
            Assert.That(custom[CR.Res.Clay], Is.EqualTo(-1));
            Assert.That(custom[CR.Res.Grain], Is.EqualTo(-1), "goods missing from a custom mapping are unmapped");
            Assert.That(() => new TrioConfig { Mapping = "Ti=gold" }.ParseMapping(), Throws.ArgumentException);
        }

        [Test]
        public void Symbols_are_counted_on_built_raw_and_crafted_cards_mapped_to_catan_resources()
        {
            var g = AfterSetup(4, 2);
            var c = g.Cradle.Cities[0];
            Assert.That(g.IndustrySymbols(0).Total, Is.EqualTo(0), "the starting good does not count by default");
            Add(g, c, "Felling Camp", "Smelting Hut", "Reed Mill", "Dyer's Vats", "Barley Field", "Riverbank Diggings", "Copper Seam");
            var s = g.IndustrySymbols(0);
            Assert.That(s.Fixed, Is.EqualTo(new[] { 2, 1, 1, 1, 2 }), "brick = clay + bronze, wood, wool = dye, wheat, ore = ore + ink");
            Assert.That(s.Choice, Is.Empty);
            // A double producer counts 2.
            Add(g, c, "Log Flume");
            Assert.That(g.IndustrySymbols(0).Fixed[Wood], Is.EqualTo(3));
            // Civic, military, science and guild cards produce nothing.
            Add(g, c, "Hearth Shrine", "Palisade");
            Assert.That(g.IndustrySymbols(0).Total, Is.EqualTo(9));
        }

        [Test]
        public void Starting_goods_commerce_and_monument_production_count_only_when_switched_on()
        {
            foreach (var (start, commerce, monument) in new[] { (false, false, false), (true, false, false), (false, true, false), (false, false, true) })
            {
                var cfg = new TrioConfig { IndustryStartGood = start, IndustryCommerce = commerce, IndustryMonument = monument, CradleSet = "Monuments=0/1/2/3;Sides=0" };
                var g = AfterSetup(4, 3, cfg);
                var c = g.Cradle.Cities[0];                 // Kiln Terraces A: starting good clay; stage 2 produces Cl/Ti/Or/Gr
                c.AddCard(Card(g, "Caravan Rest"));         // commerce: Cl/Ti/Or/Gr
                c.AddStage(c.NextStage); c.AddStage(c.NextStage);
                var s = g.IndustrySymbols(0);
                Assert.That(s.Fixed[Brick], Is.EqualTo(start ? 1 : 0), "starting clay");
                Assert.That(s.Choice.Count, Is.EqualTo((commerce ? 1 : 0) + (monument ? 1 : 0)), $"either/or units start {start} commerce {commerce} monument {monument}");
                // Neighbour purchases never count: production is read from built cards only, not from what can be bought.
                Assert.That(c.ProductionSymbols(CR.Res.Clay), Is.GreaterThan(s.Fixed[Brick]), "Cradle's own count includes goods the trio does not");
            }
        }

        [Test]
        public void No_symbol_means_no_roll_and_success_chances_follow_one_minus_half_to_the_n()
        {
            var cfg = new TrioConfig();
            Assert.That(cfg.SuccessChance(0), Is.EqualTo(0));
            Assert.That(cfg.SuccessChance(1), Is.EqualTo(0.5));
            Assert.That(cfg.SuccessChance(2), Is.EqualTo(0.75));
            Assert.That(cfg.SuccessChance(3), Is.EqualTo(0.875));
            Assert.That(new TrioConfig { IndustryBase = 0.6 }.SuccessChance(2), Is.EqualTo(1 - 0.36).Within(1e-12));
            var (g, p) = NextTurnWith((g, c) => { });
            Assert.That(Rolls(g, g.Catan.Turn), Is.Empty);
            Assert.That(g.IndustryRolls[p], Is.EqualTo(0));
        }

        [Test]
        public void One_n_and_double_symbols_give_the_expected_success_rates()
        {
            // 1 wood symbol (50%), 2 brick (75%, a double producer), 3 ore (87.5%).
            int games = 600;
            var hits = new int[5]; var rolls = new int[5];
            for (int i = 0; i < games; i++)
            {
                var (g, p) = NextTurnWith((g, c) => Add(g, c, "Felling Camp", "Brickfield", "Deep Adit", "Copper Seam"), seed: (ulong)(1000 + i));
                foreach (var e in Rolls(g, g.Catan.Turn))
                {
                    Assert.That(e.Player, Is.EqualTo(p));
                    rolls[e.A]++; hits[e.A] += e.C;
                    Assert.That(e.B, Is.EqualTo(e.A == Wood ? 1 : e.A == Brick ? 2 : 3));
                }
            }
            Assert.That(rolls[Wood], Is.EqualTo(games)); Assert.That(rolls[Brick], Is.EqualTo(games)); Assert.That(rolls[Ore], Is.EqualTo(games));
            Assert.That(rolls[Wool] + rolls[Wheat], Is.EqualTo(0));
            Assert.That(hits[Wood] / (double)games, Is.EqualTo(0.5).Within(0.07));
            Assert.That(hits[Brick] / (double)games, Is.EqualTo(0.75).Within(0.06));
            Assert.That(hits[Ore] / (double)games, Is.EqualTo(0.875).Within(0.05));
        }

        [Test]
        public void A_success_gives_exactly_one_card_from_the_bank_and_is_logged()
        {
            var cfg = new TrioConfig { IndustryBase = 0 };   // P = 1: every roll succeeds
            var g0 = AfterSetup(4, 5, cfg);
            int p = (g0.Catan.Player1 + 1) % 4;
            var c = g0.Cradle.Cities[p];
            Add(g0, c, "Log Flume", "Felling Camp", "Smelting Hut");   // wood 3, brick 1
            FinishPrimaryTurn(g0, SellFirst);
            // The hand right before industry is not observable afterwards, so compare with the same match without industry.
            var h0 = AfterSetup(4, 5, new TrioConfig { IndustryBase = 0, Industry = false });
            h0.Cradle.Cities[p].AddCard(Card(h0, "Log Flume")); h0.Cradle.Cities[p].AddCard(Card(h0, "Felling Camp")); h0.Cradle.Cities[p].AddCard(Card(h0, "Smelting Hut"));
            FinishPrimaryTurn(h0, SellFirst);
            for (int r = 0; r < 5; r++)
            {
                int extra = r == Wood || r == Brick ? 1 : 0;
                Assert.That(g0.Catan.Hand[p][r], Is.EqualTo(h0.Catan.Hand[p][r] + extra), CAT.Res.Names[r]);
                Assert.That(g0.Catan.Bank[r], Is.EqualTo(h0.Catan.Bank[r] - extra));
            }
            var rolls = Rolls(g0, g0.Catan.Turn);
            Assert.That(rolls.Select(e => (e.A, e.B, e.C, e.D)), Is.EqualTo(new[] { (Brick, 1, 1, 1), (Wood, 3, 1, 1) }));
            Assert.That(g0.IndustryCards[p], Is.EqualTo(2));
            Assert.That(g0.Catan.Phase, Is.EqualTo(CAT.Phase.PreRoll), "before the roll");
        }

        [Test]
        public void An_empty_bank_gives_nothing_and_the_turn_cap_is_a_setting()
        {
            var g = AfterSetup(4, 6, new TrioConfig { IndustryBase = 0 });
            int p = (g.Catan.Player1 + 1) % 4;
            Add(g, g.Cradle.Cities[p], "Felling Camp", "Smelting Hut");
            // Empty the wood pile into another player's hand (conservation is kept).
            int q = (p + 1) % 4;
            g.Catan.Hand[q][Wood] += g.Catan.Bank[Wood]; g.Catan.Bank[Wood] = 0;
            FinishPrimaryTurn(g, SellFirst);
            var t = g.Catan.Turn;
            Assert.That(g.Log.Any(e => e.Type == TEventType.IndustryNoCard && e.Turn == t && e.A == Wood && e.B == 1), Is.True);
            Assert.That(g.Catan.Bank[Wood], Is.EqualTo(0));
            Assert.That(g.IndustryBankEmpty[p], Is.EqualTo(1));
            Assert.That(g.IndustryCards[p], Is.EqualTo(1), "brick still came");
            Assert.That(Catan.Runner.Invariants.Check(g.Catan), Is.Null.Or.Empty);

            var h = AfterSetup(4, 6, new TrioConfig { IndustryBase = 0, IndustryMaxCards = 1 });
            int hp = (h.Catan.Player1 + 1) % 4;
            Add(h, h.Cradle.Cities[hp], "Felling Camp", "Smelting Hut", "Barley Field");
            FinishPrimaryTurn(h, SellFirst);
            Assert.That(h.IndustryCards[hp], Is.EqualTo(1));
            Assert.That(h.IndustryCapped[hp], Is.EqualTo(2));
        }

        [Test]
        public void An_either_or_card_is_allocated_by_its_owner_before_the_rolls()
        {
            var (g, p) = NextTurnWith((g, c) => Add(g, c, "Wattle Hollow", "Felling Camp"), new TrioConfig { IndustryBase = 0 });   // Cl/Ti + Ti
            Assert.That(g.Stage, Is.EqualTo(TStage.Industry));
            Assert.That(g.CurrentPlayer, Is.EqualTo(p));
            Assert.That(g.Catan.Phase, Is.EqualTo(CAT.Phase.PreRoll));
            var legal = Legal(g);
            Assert.That(legal.Select(a => Industry.AllocationText(a.Arg)), Is.EquivalentTo(new[] { "brick+1", "wood+1" }));
            Assert.That(g.Apply(TAction.Cure(0)), Is.False, "only an allocation is legal now");
            var brick = legal.First(a => Industry.Alloc(a.Arg, Brick) == 1);
            Assert.That(g.Apply(brick), Is.True);
            Assert.That(g.Stage, Is.EqualTo(TStage.Combined));
            var t = g.Catan.Turn;
            Assert.That(g.Log.Any(e => e.Type == TEventType.IndustryAllocation && e.Turn == t && e.A == brick.Arg), Is.True);
            Assert.That(Rolls(g, t).Select(e => (e.A, e.B)), Is.EqualTo(new[] { (Brick, 1), (Wood, 1) }));
            // Goods that map to the same resource leave nothing to choose.
            var (h, hp) = NextTurnWith((g, c) => Add(g, c, "Wattle Hollow"), new TrioConfig { Mapping = "Cl=brick,Ti=brick" });
            Assert.That(h.Stage, Is.EqualTo(TStage.Combined));
            Assert.That(Rolls(h, h.Catan.Turn).Select(e => (e.A, e.B)), Is.EqualTo(new[] { (Brick, 1) }));
            Assert.That(Industry.Allocations(new List<int> { 0b00011, 0b00011 }).Count, Is.EqualTo(3), "two brick/wood units: 2+0, 1+1, 0+2");
        }

        [Test]
        public void Each_resource_is_checked_once_per_primary_turn_and_never_in_the_paired_phase()
        {
            var r = TrioRunner.Create(new TrioConfig { Players = 5, Seed = 9, CombinedSet = Endurance }, Enumerable.Repeat("plain:pragmatic|industrial", 5));
            var rollsAt = new Dictionary<(int turn, int r), int>();
            bool sawPairedWithSymbols = false;
            while (!r.Game.IsOver)
            {
                var g = r.Game;
                int before = g.Log.Count;
                bool paired = g.Catan.InPairedPhase && g.Combined.Stage == CStage.Catan;
                if (paired && g.IndustrySymbols(g.Catan.Player2).Total > 0) sawPairedWithSymbols = true;
                r.Step();
                for (int i = before; i < g.Log.Count; i++)
                {
                    var e = g.Log[i];
                    if (e.Type != TEventType.IndustryRoll) continue;
                    Assert.That(e.Player, Is.EqualTo(g.Catan.Player1), "only the primary player");
                    Assert.That(paired, Is.False, "no industry during the paired phase");
                    Assert.That(g.Catan.HasRolled, Is.False, "before the dice");
                    rollsAt.TryGetValue((e.Turn, e.A), out int k);
                    rollsAt[(e.Turn, e.A)] = k + 1;
                }
            }
            Assert.That(rollsAt.Values.All(k => k == 1), Is.True, "one roll per resource per primary turn");
            Assert.That(rollsAt.Count, Is.GreaterThan(50));
            Assert.That(sawPairedWithSymbols, Is.True, "paired players with industry symbols were seen and got nothing");
        }

        [Test]
        public void Rolls_are_deterministic_and_neither_disease_nor_the_robber_blocks_them()
        {
            string Run(bool infect)
            {
                var g = AfterSetup(4, 8, new TrioConfig { IndustryBase = 0 });
                int p = (g.Catan.Player1 + 1) % 4;
                Add(g, g.Cradle.Cities[p], "Felling Camp", "Copper Seam");
                if (infect)
                {
                    for (int v = 0; v < g.Catan.Topo.VertexCount; v++)
                        if (g.Catan.VertexOwner[v] == p) g.Outbreak.DebugSetCubes(g.Combined.Map.DistrictOfVertex[v], 0, 1);
                    foreach (int h in Enumerable.Range(0, g.Catan.Topo.HexCount))
                        if (g.Catan.Board.HexNumber[h] > 0 && g.Catan.Topo.HexVertices[h].Any(v => g.Catan.VertexOwner[v] == p)) { g.Catan.DebugSetRobber(h); break; }
                    Assert.That(g.Combined.Infected(Enumerable.Range(0, g.Catan.Topo.VertexCount).First(v => g.Catan.VertexOwner[v] == p)), Is.True);
                }
                FinishPrimaryTurn(g, SellFirst);
                return string.Join(";", Rolls(g, g.Catan.Turn)) + "|" + g.IndustryCards[p];
            }
            string a = Run(false), b = Run(false), c = Run(true);
            Assert.That(a, Is.EqualTo(b));
            Assert.That(a, Does.EndWith("|2"));
            Assert.That(c.Split('|')[1], Is.EqualTo("2"), "infection and the robber do not block industry");
            // Same seed, same rolls in whole matches; the industry generator is part of the state hash.
            var r1 = TrioRunner.Create(new TrioConfig { Players = 4, Seed = 77 }, Enumerable.Repeat("plain:pragmatic|industrial", 4)); r1.RunToEnd();
            var r2 = TrioRunner.Create(new TrioConfig { Players = 4, Seed = 77 }, Enumerable.Repeat("plain:pragmatic|industrial", 4)); r2.RunToEnd();
            Assert.That(r1.Game.Log.Where(e => e.Type == TEventType.IndustryRoll).Select(e => e.ToString()),
                        Is.EqualTo(r2.Game.Log.Where(e => e.Type == TEventType.IndustryRoll).Select(e => e.ToString())));
            Assert.That(r1.Game.IndustryRolls.Sum(), Is.GreaterThan(20));
        }

        [Test]
        public void Industry_can_be_switched_off()
        {
            var (g, p) = NextTurnWith((g, c) => Add(g, c, "Felling Camp", "Wattle Hollow"), new TrioConfig { Industry = false });
            Assert.That(g.Stage, Is.EqualTo(TStage.Combined), "no allocation decision either");
            Assert.That(g.Log.Any(e => e.Type is TEventType.IndustryRoll or TEventType.IndustryAllocation), Is.False);
        }
    }
}
