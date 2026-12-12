using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Outbreak.Core;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace Combined.Tests
{
    public class CombinedRulesTests
    {
        static readonly List<CAction> L = new();

        static List<CAction> Legal(CombinedGame g) { g.GetLegalActions(L); return L.ToList(); }

        /// <summary>A combined game with CATAN setup finished (first legal placement each time); first player to roll.</summary>
        static CombinedGame AfterSetup(int players = 4, ulong seed = 1, CombinedConfig cfg = null)
        {
            cfg ??= new CombinedConfig();
            cfg.Players = players; cfg.Seed = seed;
            var g = new CombinedGame(cfg);
            while (g.Catan.Turn == 0) Assert.That(g.Apply(Legal(g)[0]), Is.True);
            Assert.That(g.Catan.Phase, Is.EqualTo(CAT.Phase.PreRoll));
            return g;
        }

        static void Roll(CombinedGame g, int d1 = 2, int d2 = 3)
        {
            g.Catan.DebugForceNextRoll(d1, d2);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.RollDice))), Is.True);
        }

        static void PassOutbreakTurn(CombinedGame g)
        {
            int guard = 0;
            while (g.Stage == CStage.Outbreak && guard++ < 200)
            {
                var legal = Legal(g);
                var pass = legal.FirstOrDefault(a => a.O.Type == OB.ActionType.Pass);
                var discard = legal.FirstOrDefault(a => a.O.Type == OB.ActionType.Discard);
                Assert.That(g.Apply(legal.Contains(pass) && pass.Kind == CKind.Outbreak ? pass : legal.Contains(discard) && discard.Kind == CKind.Outbreak ? discard : legal[0]), Is.True);
            }
        }

        [Test]
        public void Rules_v2_use_three_card_cures_surges_by_player_count_and_disease_after_the_cures()
        {
            foreach (var (n, surges) in new[] { (3, 6), (4, 5), (5, 4), (6, 3) })
            {
                var g = new CombinedGame(new CombinedConfig { Players = n });
                Assert.That(g.Outbreak.Config.Surges, Is.EqualTo(surges), $"{n} players");
                Assert.That(g.Outbreak.Config.CureCards, Is.EqualTo(3));
                Assert.That(g.Outbreak.Config.SpreadAfterAllCures, Is.True);
            }
            var v1 = new CombinedGame(new CombinedConfig { Players = 4, Surges = 6, CureCards = 4 });
            Assert.That((v1.Outbreak.Config.Surges, v1.Outbreak.Config.CureCards), Is.EqualTo((6, 4)));
            var custom = new CombinedGame(new CombinedConfig { Players = 4, OutbreakSet = "CureCards=5" });
            Assert.That(custom.Outbreak.Config.CureCards, Is.EqualTo(5), "OutbreakSet has the last word");
        }

        [Test]
        public void Both_island_mappings_cover_the_board_and_keep_the_97_links()
        {
            foreach (bool ext in new[] { false, true })
            {
                var m = IslandMap.For(ext);
                Assert.That(m.Vertices.Count(v => v.Length == 2), Is.EqualTo(ext ? 32 : 6));
                Assert.That(m.Vertices.Count(v => v.Length == 1), Is.EqualTo(ext ? 16 : 42));
                Assert.That(m.Realised.Count + m.Transport.Count, Is.EqualTo(97), "every network link is adjacency or transport");
                Assert.That(m.Realised.Count + m.Blocked.Count, Is.EqualTo(ext ? 77 : 66), "adjacent district pairs");
                Assert.That(m.DistrictOfVertex.Distinct().Count(), Is.EqualTo(48));
            }
        }

        [Test]
        public void Each_catan_turn_is_followed_by_the_same_players_outbreak_turn()
        {
            var g = AfterSetup(4, 3);
            int p = g.Catan.Player1;
            Assert.That(g.Outbreak.Active, Is.EqualTo(p), "both games start with the same player");
            Roll(g);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            Assert.That(g.Stage, Is.EqualTo(CStage.Outbreak));
            Assert.That(g.CurrentPlayer, Is.EqualTo(p));
            Assert.That(g.Catan.Player1, Is.EqualTo(p), "CATAN turn not passed on yet");
            Assert.That(Legal(g).All(a => a.Kind == CKind.Outbreak), Is.True);
            int deck = g.Outbreak.PlayerDeck.Count;
            PassOutbreakTurn(g);
            Assert.That(g.Stage, Is.EqualTo(CStage.Catan));
            Assert.That(g.Outbreak.PlayerDeck.Count, Is.LessThan(deck), "the Outbreak turn drew cards");
            Assert.That(g.Catan.Player1, Is.EqualTo((p + 1) % 4));
            Assert.That(g.Outbreak.Active, Is.EqualTo((p + 1) % 4));
            Assert.That(CombinedInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void With_five_players_the_paired_phase_comes_before_the_outbreak_turn_and_gets_none()
        {
            var g = AfterSetup(5, 4);
            int p = g.Catan.Player1;
            Roll(g);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            Assert.That(g.Stage, Is.EqualTo(CStage.Catan));
            Assert.That(g.Catan.InPairedPhase, Is.True);
            Assert.That(g.CurrentPlayer, Is.EqualTo(g.Catan.Player2));
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            Assert.That(g.Stage, Is.EqualTo(CStage.Outbreak));
            Assert.That(g.CurrentPlayer, Is.EqualTo(p), "the primary player, not the paired one");
            PassOutbreakTurn(g);
            Assert.That(g.Catan.Player1, Is.EqualTo((p + 1) % 5));
            Assert.That(g.OutbreakTurns, Is.EqualTo(1));
        }

        [Test]
        public void An_infected_district_produces_nothing_and_the_loss_is_recorded()
        {
            var g = AfterSetup(4, 5);
            int p = g.Catan.Player1, q = (p + 1) % 4;
            g.Catan.DebugClearBoard();
            int hex = Enumerable.Range(0, g.Catan.Topo.HexCount).First(h => g.Catan.Board.HexNumber[h] == 6 && h != g.Catan.RobberHex);
            var vs = g.Catan.Topo.HexVertices[hex];
            int v1 = vs[0], v2 = vs[3];
            int d1 = g.Map.District(v1), d2 = g.Map.District(v2);
            if (d1 == d2) { v2 = vs[2]; d2 = g.Map.District(v2); }
            Assert.That(d1, Is.Not.EqualTo(d2));
            for (int s = 0; s < 4; s++) { g.Outbreak.DebugSetCubes(d1, s, 0); g.Outbreak.DebugSetCubes(d2, s, 0); }
            g.Outbreak.DebugSetCubes(d1, 1, 2);
            g.Catan.DebugPlaceSettlement(p, v1);
            g.Catan.DebugPlaceSettlement(q, v2, city: true);
            int r = Res.Produces(g.Catan.Board.HexTerrain[hex]);
            Roll(g, 3, 3);
            Assert.That(g.Catan.Hand[p][r], Is.EqualTo(0), "infected district");
            Assert.That(g.Catan.Hand[q][r], Is.EqualTo(2), "clean city");
            Assert.That(g.Catan.Stats[p].ResourcesLostToInfection, Is.EqualTo(1));
            Assert.That(g.Catan.Log.Any(e => e.Type == EventType.ProductionInfected && e.Player == p), Is.True);
        }

        [Test]
        public void A_city_in_outbreak_stops_every_touching_hex_only_with_the_match_setting()
        {
            foreach (bool on in new[] { false, true })
            {
                var g = AfterSetup(4, 5, new CombinedConfig { OutbreakBlocksHexes = on });
                int p = g.Catan.Player1;
                g.Catan.DebugClearBoard();
                int hex = Enumerable.Range(0, g.Catan.Topo.HexCount).First(h => g.Catan.Board.HexNumber[h] == 6 && h != g.Catan.RobberHex);
                var vs = g.Catan.Topo.HexVertices[hex];
                int v = vs[0], other = vs.First(u => g.Map.District(u) != g.Map.District(v));
                int d = g.Map.District(v), dOther = g.Map.District(other);
                for (int c = 0; c < OB.Cards.Cities; c++) for (int s = 0; s < 4; s++) g.Outbreak.DebugSetCubes(c, s, 0);
                g.Catan.DebugPlaceSettlement(p, other);          // clean district, same hex
                g.Outbreak.DebugSetOutbreak(d, 2);               // the district at v is in outbreak (strain 2, 3 cubes)
                int r = Res.Produces(g.Catan.Board.HexTerrain[hex]);
                Roll(g, 3, 3);
                Assert.That(g.HexInOutbreak(hex), Is.True);
                Assert.That(g.Catan.Hand[p][r], Is.EqualTo(on ? 0 : 1), on ? "hex shut down" : "rule off");
                Assert.That(g.Catan.Stats[p].ResourcesLostToInfection, Is.EqualTo(on ? 1 : 0));
            }
        }

        [Test]
        public void A_game_whose_initial_infections_run_a_strain_out_is_lost_at_setup()
        {
            var g = new CombinedGame(new CombinedConfig { Players = 4, Seed = 3, OutbreakSet = "CubesPerStrain=2" });
            Assert.That(g.Outbreak.Defeat, Is.EqualTo(OB.Defeat.Cubes));
            Assert.That(g.Stage, Is.EqualTo(CStage.Over));
            Assert.That(g.CollectiveDefeat, Is.True);
        }

        [Test]
        public void Production_blocking_can_be_switched_off()
        {
            var g = AfterSetup(4, 5, new CombinedConfig { InfectionBlocksProduction = false });
            int p = g.Catan.Player1;
            g.Catan.DebugClearBoard();
            int hex = Enumerable.Range(0, g.Catan.Topo.HexCount).First(h => g.Catan.Board.HexNumber[h] == 6 && h != g.Catan.RobberHex);
            int v = g.Catan.Topo.HexVertices[hex][0];
            g.Outbreak.DebugSetCubes(g.Map.District(v), 0, 3);
            g.Catan.DebugPlaceSettlement(p, v);
            Roll(g, 3, 3);
            Assert.That(g.Catan.Hand[p][Res.Produces(g.Catan.Board.HexTerrain[hex])], Is.EqualTo(1));
        }

        static (CombinedGame g, int p, int v, int d) ReadyToBuildCity(ulong seed, bool standaloneThere)
        {
            var g = AfterSetup(4, seed);
            int p = g.Catan.Player1;
            g.Catan.DebugClearBoard();
            int ny = Network.World.StartCity;
            int v = Enumerable.Range(0, g.Catan.Topo.VertexCount).First(x => g.Map.District(x) != ny);
            int d = g.Map.District(v);
            if (standaloneThere) g.Outbreak.DebugSetHospital(d, true);
            g.Catan.DebugPlaceSettlement(p, v);
            Roll(g);
            g.Catan.DebugSetHand(p, new[] { 0, 0, 0, 2, 3 });
            return (g, p, v, d);
        }

        [Test]
        public void A_catan_city_is_a_hospital_and_does_not_use_the_hospital_supply()
        {
            var (g, p, v, d) = ReadyToBuildCity(6, standaloneThere: false);
            int placed = g.Outbreak.HospitalsPlaced;
            Assert.That(g.Apply(CAction.Catan(new GameAction(CAT.ActionType.BuildCity, v))), Is.True);
            Assert.That(g.Outbreak.Hospital[d] && g.Outbreak.CityHospital[d], Is.True);
            Assert.That(g.Outbreak.HospitalsPlaced, Is.EqualTo(placed), "only standalone hospitals count against the supply");
            Assert.That(CombinedInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void Building_a_city_returns_a_standalone_hospital_in_that_district_to_the_supply()
        {
            var (g, p, v, d) = ReadyToBuildCity(7, standaloneThere: true);
            Assert.That(g.Outbreak.HospitalsPlaced, Is.EqualTo(2));
            Assert.That(g.Apply(CAction.Catan(new GameAction(CAT.ActionType.BuildCity, v))), Is.True);
            Assert.That(g.Outbreak.HospitalsPlaced, Is.EqualTo(1));
            Assert.That(g.HospitalsReturned, Is.EqualTo(1));
            Assert.That(g.Outbreak.Hospital[d], Is.True);
            Assert.That(g.Outbreak.Hospital[Network.World.StartCity], Is.True, "New York keeps its start hospital");
        }

        [Test]
        public void A_city_hospital_is_never_offered_as_a_hospital_to_move()
        {
            var (g, p, v, d) = ReadyToBuildCity(8, standaloneThere: false);
            Assert.That(g.Apply(CAction.Catan(new GameAction(CAT.ActionType.BuildCity, v))), Is.True);
            for (int c = 0; c < 48 && g.Outbreak.HospitalsPlaced < g.Outbreak.Config.Hospitals; c++)
                if (!g.Outbreak.Hospital[c] && c != g.Outbreak.Location[p]) g.Outbreak.DebugSetHospital(c, true);
            int here = Enumerable.Range(0, 48).First(c => !g.Outbreak.Hospital[c]);
            g.Outbreak.DebugSetLocation(p, here);
            g.Outbreak.DebugSetHand(p, here);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            var builds = Legal(g).Where(a => a.Kind == CKind.Outbreak && a.O.Type == OB.ActionType.BuildHospital).ToList();
            Assert.That(builds, Is.Not.Empty);
            Assert.That(builds.All(a => a.O.Arg2 != d), Is.True);
        }

        [Test]
        public void The_medical_knight_clears_one_strain_from_a_district_counts_as_a_knight_and_leaves_the_robber()
        {
            var g = AfterSetup(4, 9);
            int p = g.Catan.Player1;
            g.Catan.DebugGiveDevCard(p, DevCard.Knight, 0);
            int c = 20, robber = g.Catan.RobberHex;
            g.Outbreak.DebugSetCubes(c, 2, 3);
            g.Outbreak.DebugSetCubes(c, 0, 1);
            g.Outbreak.DebugSetCubes(c, 1, 0);
            int supply = g.Outbreak.Supply[2];
            var k = CAction.Knight(c, 2);
            Assert.That(Legal(g), Does.Contain(k));
            Assert.That(g.Apply(CAction.Knight(c, 1)), Is.False, "only strains present");
            Assert.That(g.Apply(k), Is.True);
            Assert.That(g.Outbreak.Cubes[c, 2], Is.EqualTo(0));
            Assert.That(g.Outbreak.Cubes[c, 0], Is.EqualTo(1), "other strains stay");
            Assert.That(g.Outbreak.Supply[2], Is.EqualTo(supply + 3));
            Assert.That(g.Catan.DevPlayed[p][(int)DevCard.Knight], Is.EqualTo(1));
            Assert.That(g.Catan.RobberHex, Is.EqualTo(robber));
            Assert.That(g.Catan.Phase, Is.EqualTo(CAT.Phase.PreRoll), "no robber move");
            Assert.That(Legal(g).Any(a => a.Kind == CKind.MedicalKnight), Is.False, "one development card per turn");
            Assert.That(CombinedInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void Three_medical_knights_win_largest_army()
        {
            var g = AfterSetup(3, 10);
            int p = g.Catan.Player1;
            for (int i = 0; i < 3; i++)
            {
                while (g.Catan.Player1 != p || g.Stage != CStage.Catan)
                {
                    if (g.Stage == CStage.Outbreak) { PassOutbreakTurn(g); continue; }
                    if (g.Catan.Phase == CAT.Phase.PreRoll) { Roll(g); continue; }
                    var l = Legal(g);
                    var end = l.FirstOrDefault(a => a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.EndTurn);
                    Assert.That(g.Apply(l.Contains(end) ? end : l[0]), Is.True);
                }
                g.Catan.DebugGiveDevCard(p, DevCard.Knight, 0);
                g.Outbreak.DebugSetCubes(30 + i, 0, 1);
                Assert.That(g.Apply(CAction.Knight(30 + i, 0)), Is.True);
                Roll(g);
                Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            }
            Assert.That(g.Catan.LargestArmyHolder, Is.EqualTo(p));
            Assert.That(g.MedicalKnightsBy[p], Is.EqualTo(3));
        }

        static void GiveTenPoints(CombinedGame g, int p)
        {
            g.Catan.DebugClearBoard();
            var taken = new HashSet<int>();
            int placed = 0;
            for (int v = 0; v < g.Catan.Topo.VertexCount && placed < 4; v++)
            {
                if (taken.Contains(v) || g.Catan.Topo.VertexNeighbors[v].Any(taken.Contains)) continue;
                g.Catan.DebugPlaceSettlement(p, v, city: true); taken.Add(v); placed++;
                g.Outbreak.AddCityHospital(g.Map.District(v));   // debug placement skips the combined sync
            }
            g.Catan.DebugGiveDevCard(p, DevCard.VictoryPoint, 0);
            g.Catan.DebugGiveDevCard(p, DevCard.VictoryPoint, 0);
            Assert.That(g.Catan.TotalVictoryPoints(p), Is.EqualTo(10));
        }

        [Test]
        public void Ten_points_do_not_win_until_every_cure_is_found()
        {
            var g = AfterSetup(4, 11);
            int p = g.Catan.Player1;
            GiveTenPoints(g, p);
            Roll(g);
            Assert.That(g.IsOver, Is.False);
            Assert.That(g.Winner, Is.EqualTo(-1));
            for (int s = 0; s < 3; s++) g.Outbreak.DebugSetCured(s);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            Assert.That(g.IsOver, Is.False, "three cures are not enough");
        }

        [Test]
        public void With_every_cure_found_ten_points_win_on_the_players_own_catan_turn()
        {
            var g = AfterSetup(4, 12);
            int p = g.Catan.Player1;
            GiveTenPoints(g, p);
            for (int s = 0; s < 4; s++) g.Outbreak.DebugSetCured(s);
            Roll(g);
            Assert.That(g.IsOver, Is.True);
            Assert.That(g.Winner, Is.EqualTo(p));
            Assert.That(g.CollectiveDefeat, Is.False);
            Assert.That(CombinedInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void Under_the_default_timing_cures_found_in_an_outbreak_turn_count_from_the_next_own_catan_turn()
        {
            foreach (var timing in new[] { VictoryTiming.OwnCatanTurn, VictoryTiming.OwnCatanOrOutbreakTurn })
            {
                var g = AfterSetup(4, 13, new CombinedConfig { Timing = timing });
                int p = g.Catan.Player1;
                GiveTenPoints(g, p);
                Roll(g);
                Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
                for (int s = 0; s < 4; s++) g.Outbreak.DebugSetCured(s);   // as if cured during this Outbreak turn
                PassOutbreakTurn(g);
                if (timing == VictoryTiming.OwnCatanOrOutbreakTurn)
                {
                    Assert.That(g.Winner, Is.EqualTo(p), "alternative timing: wins at the end of the own Outbreak turn");
                    continue;
                }
                Assert.That(g.IsOver, Is.False, "default timing: not during the Outbreak turn");
                Assert.That(g.Catan.Player1, Is.Not.EqualTo(p));
            }
        }

        [Test]
        public void After_every_cure_no_cards_are_drawn_but_disease_keeps_spreading_and_actions_continue()
        {
            foreach (bool spread in new[] { true, false })
            {
                var g = AfterSetup(4, 14, new CombinedConfig { SpreadAfterCures = spread });
                for (int s = 0; s < 4; s++) g.Outbreak.DebugSetCured(s);
                Roll(g);
                int deck = g.Outbreak.PlayerDeck.Count, discard = g.Outbreak.InfectionDiscard.Count, rate = g.Outbreak.SpreadRate;
                int onBoard = Enumerable.Range(0, 4).Sum(g.Outbreak.CubesOnBoard);
                int turn = g.Outbreak.Turn;
                Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
                Assert.That(g.Stage, Is.EqualTo(CStage.Outbreak));
                Assert.That(Legal(g).Any(a => a.O.Type == OB.ActionType.Move), Is.True, "actions continue");
                PassOutbreakTurn(g);
                Assert.That(g.Outbreak.Turn, Is.EqualTo(turn + 1));
                Assert.That(g.Outbreak.PlayerDeck.Count, Is.EqualTo(deck), "no player cards drawn");
                if (spread) Assert.That(g.Outbreak.InfectionDiscard.Count, Is.EqualTo(discard + rate), "rules v2: spread cards still drawn");
                else
                {
                    Assert.That(g.Outbreak.InfectionDiscard.Count, Is.EqualTo(discard));
                    Assert.That(Enumerable.Range(0, 4).Sum(g.Outbreak.CubesOnBoard), Is.EqualTo(onBoard));
                }
                Assert.That(g.Outbreak.Won, Is.False);
                Assert.That(CombinedInvariants.Check(g), Is.Empty);
            }
        }

        [Test]
        public void Games_end_cleanly_replay_exactly_and_an_outbreak_defeat_is_everyones_defeat()
        {
            int defeats = 0;
            for (int i = 0; i < 12; i++)
            {
                var cfg = new CombinedConfig { Players = 3 + i % 4, Seed = (ulong)(100 + i) };
                var names = Enumerable.Range(0, cfg.Players).Select(p => p % 2 == 0 ? "random" : "balanced+containment").ToArray();
                var r = CombinedRunner.Create(cfg, names);
                r.RunToEnd();
                Assert.That(r.Game.IsOver, Is.True);
                Assert.That(CombinedInvariants.Check(r.Game), Is.Empty);
                if (r.Game.CollectiveDefeat) { defeats++; Assert.That(r.Game.Winner, Is.EqualTo(-1)); }
                var rep = CombinedReplay.Parse(CombinedReplay.From(r).ToText());
                Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()));
            }
            Assert.That(defeats, Is.GreaterThan(0));
        }
    }
}
