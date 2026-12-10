using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using static Catan.Tests.TestUtil;

namespace Catan.Tests
{
    public class ProductionTests
    {
        private static (int, int) Dice(int n) => n <= 6 ? (1, n - 1) : (n - 6, 6);

        private static int[] Expected(Game g, int p, int roll)
        {
            var exp = new int[5];
            for (int v = 0; v < g.Topo.VertexCount; v++)
            {
                if (g.VertexOwner[v] != p) continue;
                foreach (int h in g.Topo.VertexHexes[v])
                {
                    if (g.Board.HexNumber[h] != roll || h == g.RobberHex) continue;
                    exp[Res.Produces(g.Board.HexTerrain[h])] += g.VertexCity[v] ? 2 : 1;
                }
            }
            return exp;
        }

        [Test]
        public void Settlements_produce_one_and_cities_two()
        {
            var g = Scenario.Clean();
            int h = Scenario.Hex(g, Terrain.Fields, x => x != g.RobberHex);
            int n = g.Board.HexNumber[h];
            int v0 = g.Topo.HexVertices[h][0], v3 = g.Topo.HexVertices[h][3];
            g.DebugPlaceSettlement(1, v0);
            g.DebugPlaceSettlement(2, v3, city: true);
            var e1 = Expected(g, 1, n); var e2 = Expected(g, 2, n);
            Assert.That(e1[(int)Resource.Wheat], Is.GreaterThanOrEqualTo(1));
            Assert.That(e2[(int)Resource.Wheat], Is.GreaterThanOrEqualTo(2));
            var (a, b) = Dice(n);
            g.DebugForceNextRoll(a, b);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Hand[1], Is.EqualTo(e1));
            Assert.That(g.Hand[2], Is.EqualTo(e2));
            Assert.That(g.Hand[0].Sum(), Is.EqualTo(0));
        }

        [Test]
        public void Robber_blocks_production_of_its_hex()
        {
            var g = Scenario.Clean();
            int h = Scenario.Hex(g, Terrain.Mountains, x => x != g.RobberHex);
            int n = g.Board.HexNumber[h];
            g.DebugPlaceSettlement(1, g.Topo.HexVertices[h][0]);
            g.DebugSetRobber(h);
            var e1 = Expected(g, 1, n);
            Assert.That(e1[(int)Resource.Ore], Is.EqualTo(0), "robber hex must not count");
            var (a, b) = Dice(n);
            g.DebugForceNextRoll(a, b);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Hand[1], Is.EqualTo(e1));
        }

        [Test]
        public void Shortage_for_several_players_gives_nobody_that_resource()
        {
            var g = Scenario.Clean();
            int h = Scenario.Hex(g, Terrain.Forest, x => x != g.RobberHex);
            int n = g.Board.HexNumber[h];
            g.DebugPlaceSettlement(1, g.Topo.HexVertices[h][0]);
            g.DebugPlaceSettlement(2, g.Topo.HexVertices[h][3]);
            // Leave 1 wood in the bank: player 3 holds the rest.
            g.DebugSetHand(3, Hand(wood: 18));
            int w1 = Expected(g, 1, n)[1], w2 = Expected(g, 2, n)[1];
            Assert.That(w1 + w2, Is.GreaterThan(1));
            var (a, b) = Dice(n);
            g.DebugForceNextRoll(a, b);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Hand[1][1], Is.EqualTo(0));
            Assert.That(g.Hand[2][1], Is.EqualTo(0));
            Assert.That(g.Bank[1], Is.EqualTo(1));
            Assert.That(g.Log.Any(e => e.Type == EventType.ProductionBlocked));
        }

        [Test]
        public void Shortage_for_a_single_player_gives_them_what_remains()
        {
            var g = Scenario.Clean();
            int h = Scenario.Hex(g, Terrain.Hills, x => x != g.RobberHex);
            int n = g.Board.HexNumber[h];
            g.DebugPlaceSettlement(1, g.Topo.HexVertices[h][0], city: true);
            g.DebugSetHand(3, Hand(brick: 18)); // bank keeps 1 brick
            Assert.That(Expected(g, 1, n)[0], Is.GreaterThanOrEqualTo(2));
            var (a, b) = Dice(n);
            g.DebugForceNextRoll(a, b);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Hand[1][0], Is.EqualTo(1));
            Assert.That(g.Bank[0], Is.EqualTo(0));
        }

        [Test]
        public void Rolling_seven_produces_nothing_and_requires_discards_above_seven()
        {
            var g = Scenario.Clean();
            int h = Scenario.Hex(g, Terrain.Pasture, x => x != g.RobberHex);
            g.DebugPlaceSettlement(1, g.Topo.HexVertices[h][0]);
            g.DebugSetHand(1, Hand(wool: 9));     // must discard 4
            g.DebugSetHand(2, Hand(ore: 7));      // exactly 7: keeps everything
            g.DebugSetHand(3, Hand(1, 1, 1, 1, 4)); // 8: discards 4
            g.DebugForceNextRoll(3, 4);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Phase, Is.EqualTo(Phase.Discard));
            Assert.That(g.PendingDiscard, Is.EqualTo(new[] { 0, 4, 0, 4 }));
            Assert.That(g.CurrentPlayer, Is.EqualTo(1));
            Assert.That(g.IsLegal(new GameAction(ActionType.Discard, 0)), Is.False, "cannot discard a card you lack");
            for (int i = 0; i < 4; i++) Assert.That(g.Apply(new GameAction(ActionType.Discard, 2)), Is.True);
            Assert.That(g.CurrentPlayer, Is.EqualTo(3));
            for (int i = 0; i < 4; i++) g.Apply(new GameAction(ActionType.Discard, 4));
            Assert.That(g.Hand[1][2], Is.EqualTo(5));
            Assert.That(g.Hand[2][4], Is.EqualTo(7));
            Assert.That(g.HandSize(3), Is.EqualTo(4));
            Assert.That(g.Phase, Is.EqualTo(Phase.MoveRobber));
            Assert.That(g.CurrentPlayer, Is.EqualTo(0));
        }
    }

    public class RobberTests
    {
        [Test]
        public void Robber_must_move_to_a_different_hex_and_may_return_to_the_desert()
        {
            var g = Scenario.Clean();
            int desert = g.RobberHex;
            g.DebugForceNextRoll(3, 4);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Phase, Is.EqualTo(Phase.MoveRobber));
            Assert.That(g.Apply(new GameAction(ActionType.MoveRobber, desert)), Is.False);
            int other = (desert + 1) % g.Topo.HexCount;
            Assert.That(g.Apply(new GameAction(ActionType.MoveRobber, other)), Is.True);
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            // A knight next turn can bring it back to the desert.
            g.DebugGiveDevCard(0, DevCard.Knight, 0);
            g.Apply(GameAction.Simple(ActionType.PlayKnight));
            Assert.That(g.Apply(new GameAction(ActionType.MoveRobber, desert)), Is.True);
        }

        [Test]
        public void Single_victim_is_robbed_automatically_and_empty_hands_or_own_buildings_are_skipped()
        {
            var g = Scenario.Clean();
            int h = Enumerable.Range(0, g.Topo.HexCount).First(x => x != g.RobberHex);
            var vs = g.Topo.HexVertices[h];
            g.DebugPlaceSettlement(1, vs[0]);  // has cards
            g.DebugPlaceSettlement(2, vs[2]);  // no cards
            g.DebugPlaceSettlement(0, vs[4]);  // the thief's own building
            g.DebugSetHand(1, Hand(ore: 1));
            g.DebugForceNextRoll(3, 4);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            g.Apply(new GameAction(ActionType.MoveRobber, h));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            Assert.That(g.Hand[0][4], Is.EqualTo(1));
            Assert.That(g.HandSize(1), Is.EqualTo(0));
        }

        [Test]
        public void Thief_chooses_among_several_victims_and_takes_a_card_they_hold()
        {
            var g = Scenario.Clean();
            int h = Enumerable.Range(0, g.Topo.HexCount).First(x => x != g.RobberHex);
            var vs = g.Topo.HexVertices[h];
            g.DebugPlaceSettlement(1, vs[0]);
            g.DebugPlaceSettlement(2, vs[3]);
            g.DebugSetHand(1, Hand(brick: 2));
            g.DebugSetHand(2, Hand(wheat: 1, ore: 1));
            g.DebugForceNextRoll(3, 4);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            g.Apply(new GameAction(ActionType.MoveRobber, h));
            Assert.That(g.Phase, Is.EqualTo(Phase.Steal));
            Assert.That(g.StealCandidates, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(g.Apply(new GameAction(ActionType.StealFrom, 3)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.StealFrom, 2)), Is.True);
            Assert.That(g.HandSize(2), Is.EqualTo(1));
            Assert.That(g.Hand[0][3] + g.Hand[0][4], Is.EqualTo(1));
            Assert.That(g.Hand[0][0], Is.EqualTo(0));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
        }

        [Test]
        public void No_trading_or_building_before_the_robber_is_resolved()
        {
            var g = Scenario.Clean();
            g.DebugSetHand(0, Hand(4, 4, 4, 4, 4));
            g.DebugForceNextRoll(3, 4);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.Phase, Is.EqualTo(Phase.Discard));
            Assert.That(g.IsLegal(new GameAction(ActionType.MaritimeTrade, 0, 1)), Is.False);
            Assert.That(g.IsLegal(GameAction.Propose(Hand(brick: 1), Hand(ore: 1))), Is.False);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.BuyDevCard)), Is.False);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.EndTurn)), Is.False);
        }
    }

    public class BuildingTests
    {
        [Test]
        public void Costs_are_paid_to_the_supply()
        {
            var g = Scenario.CleanMain();
            int s = FreeVertex(g);
            g.DebugPlaceSettlement(0, s);
            int e = g.Topo.VertexEdges[s][0];
            int far = g.Topo.OtherEnd(e, s);
            int e2 = g.Topo.VertexEdges[far].First(x => x != e);
            int target = g.Topo.OtherEnd(e2, far);
            g.DebugSetHand(0, Hand(3, 3, 2, 4, 4));
            int bankBefore = g.BankTotal();

            Assert.That(g.Apply(new GameAction(ActionType.PlaceRoad, e)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(2, 2, 2, 4, 4)));
            Assert.That(g.Apply(new GameAction(ActionType.PlaceRoad, e2)), Is.True);
            Assert.That(g.Apply(new GameAction(ActionType.PlaceSettlement, target)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(0, 0, 1, 3, 4)));
            Assert.That(g.Apply(new GameAction(ActionType.BuildCity, s)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(0, 0, 1, 1, 1)));
            Assert.That(g.VertexCity[s], Is.True);
            Assert.That(g.SettlementsLeft[0], Is.EqualTo(4), "city returns the settlement piece");
            Assert.That(g.CitiesLeft[0], Is.EqualTo(3));
            var top = g.SpectatorPeekDeck(0);
            Assert.That(g.Apply(GameAction.Simple(ActionType.BuyDevCard)), Is.True);
            Assert.That(g.Hand[0].Sum(), Is.EqualTo(0));
            Assert.That(g.DevHand[0].Single().Card, Is.EqualTo(top));
            Assert.That(g.BankTotal() - bankBefore, Is.EqualTo(16));
            Assert.That(g.PublicVictoryPoints(0), Is.EqualTo(3));
        }

        [Test]
        public void Cannot_build_without_resources()
        {
            var g = Scenario.CleanMain();
            int s = FreeVertex(g, v => g.Board.VertexHarbour[v] == Harbour.None);
            g.DebugPlaceSettlement(0, s);
            g.DebugSetHand(0, Hand(1, 0, 0, 2, 2));
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceRoad, g.Topo.VertexEdges[s][0])), Is.False);
            Assert.That(g.IsLegal(new GameAction(ActionType.BuildCity, s)), Is.False);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.BuyDevCard)), Is.False);
            Assert.That(Legal(g).Select(a => a.Type).Distinct(), Is.EquivalentTo(new[] { ActionType.EndTurn }));
        }

        [Test]
        public void Roads_must_connect_and_cannot_pass_an_opponent_building()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(5, 5));
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 2);
            g.DebugPlaceSettlement(0, verts[0]);
            g.DebugPlaceRoad(0, edges[0]);
            g.DebugPlaceSettlement(1, verts[2]);
            g.DebugPlaceRoad(1, edges[1]);
            // Unconnected road.
            int lonely = Enumerable.Range(0, g.Topo.EdgeCount).First(e => !g.RoadConnects(0, e) && g.EdgeOwner[e] == -1);
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceRoad, lonely)), Is.False);
            // Taken edge.
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceRoad, edges[1])), Is.False);
            // Beyond the opponent settlement at verts[2] via our road reaching verts[1]? Build a road at verts[1] first.
            int side = g.Topo.VertexEdges[verts[1]].FirstOrDefault(e => g.EdgeOwner[e] == -1);
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceRoad, side)), Is.True);
            foreach (int e in g.Topo.VertexEdges[verts[2]].Where(e => g.EdgeOwner[e] == -1))
                Assert.That(g.RoadConnects(0, e), Is.False, "player 0 has no road touching the far side");

            // Now a player 0 road that ends at an opponent settlement cannot be continued through it.
            var g2 = Scenario.CleanMain();
            g2.DebugSetHand(0, Hand(5, 5));
            var (pe, pv) = Scenario.Path(g2, FreeVertex(g2), 2);
            g2.DebugPlaceSettlement(0, pv[0]);
            g2.DebugPlaceRoad(0, pe[0]);
            g2.DebugPlaceRoad(0, pe[1]);
            g2.DebugPlaceSettlement(1, pv[2]);
            foreach (int e in g2.Topo.VertexEdges[pv[2]].Where(e => g2.EdgeOwner[e] == -1))
                Assert.That(g2.IsLegal(new GameAction(ActionType.PlaceRoad, e)), Is.False);
        }

        [Test]
        public void Settlements_need_a_road_and_the_distance_rule()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(3, 3, 3, 3));
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 3);
            g.DebugPlaceSettlement(0, verts[0]);
            Scenario.Roads(g, 0, edges);
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, verts[1])), Is.False, "adjacent to own settlement");
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, verts[2])), Is.True);
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, verts[3])), Is.True);
            int unconnected = FreeVertex(g);
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, unconnected)), Is.False, "no road");
            g.Apply(new GameAction(ActionType.PlaceSettlement, verts[2]));
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, verts[3])), Is.False, "distance rule");
            Assert.That(g.IsLegal(new GameAction(ActionType.BuildCity, verts[2])), Is.False, "no ore");
        }

        [Test]
        public void Cannot_upgrade_an_opponents_settlement_or_exceed_piece_limits()
        {
            var g = Scenario.CleanMain();
            int v = FreeVertex(g);
            g.DebugPlaceSettlement(1, v);
            g.DebugSetHand(0, Hand(wheat: 4, ore: 6));
            Assert.That(g.IsLegal(new GameAction(ActionType.BuildCity, v)), Is.False);

            // Settlement limit: with all 5 on the board no more may be built.
            var g2 = Scenario.CleanMain();
            var (edges, verts) = Scenario.Path(g2, FreeVertex(g2), 12);
            Scenario.Roads(g2, 0, edges);
            for (int i = 0; i <= 8; i += 2) g2.DebugPlaceSettlement(0, verts[i]);
            Assert.That(g2.SettlementsLeft[0], Is.EqualTo(0));
            g2.DebugSetHand(0, Hand(1, 1, 1, 1));
            Assert.That(Enumerable.Range(0, g2.Topo.VertexCount).Any(v => g2.CanPlaceSettlementAt(0, v)), Is.True, "only the piece limit stops it");
            Assert.That(Legal(g2).Any(a => a.Type == ActionType.PlaceSettlement), Is.False);

            // City limit: 4 (4 cities + 1 settlement = 9 VP, so the game is still running).
            var gc = Scenario.CleanMain();
            for (int i = 0; i < 4; i++) gc.DebugPlaceSettlement(0, FreeVertex(gc), city: true);
            int last = FreeVertex(gc);
            gc.DebugPlaceSettlement(0, last);
            gc.DebugSetHand(0, Hand(wheat: 2, ore: 3));
            Assert.That(gc.CitiesLeft[0], Is.EqualTo(0));
            Assert.That(gc.IsLegal(new GameAction(ActionType.BuildCity, last)), Is.False);

            // Road limit: 15.
            var g3 = Scenario.CleanMain();
            var (e3, v3) = Scenario.Path(g3, FreeVertex(g3), 16);
            g3.DebugPlaceSettlement(0, v3[0]);
            for (int i = 0; i < 15; i++) g3.DebugPlaceRoad(0, e3[i]);
            g3.DebugSetHand(0, Hand(1, 1));
            Assert.That(g3.RoadsLeft[0], Is.EqualTo(0));
            Assert.That(g3.IsLegal(new GameAction(ActionType.PlaceRoad, e3[15])), Is.False);
        }

        [Test]
        public void Development_cards_cannot_be_bought_from_an_empty_deck()
        {
            var g = Scenario.CleanMain();
            while (g.DevDeckRemaining > 0) g.DebugGiveDevCard(1, g.SpectatorPeekDeck(0), 0);
            g.DebugSetHand(0, Hand(wool: 1, wheat: 1, ore: 1));
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.BuyDevCard)), Is.False);
        }
    }

    public class TradeTests
    {
        [Test]
        public void Domestic_trade_exchanges_cards_with_the_chosen_partner()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(brick: 2));
            g.DebugSetHand(1, Hand(ore: 1));
            g.DebugSetHand(2, Hand(wool: 3));      // lacks ore: cannot accept, is skipped
            g.DebugSetHand(3, Hand(ore: 2));
            Assert.That(g.Apply(GameAction.Propose(Hand(brick: 2), Hand(ore: 1))), Is.True);
            Assert.That(g.Phase, Is.EqualTo(Phase.TradeResponse));
            Assert.That(g.TradeResponders, Is.EqualTo(new[] { 1, 3 }));
            Assert.That(g.CurrentPlayer, Is.EqualTo(1));
            g.Apply(GameAction.Simple(ActionType.AcceptTrade));
            Assert.That(g.CurrentPlayer, Is.EqualTo(3));
            g.Apply(GameAction.Simple(ActionType.AcceptTrade));
            Assert.That(g.Phase, Is.EqualTo(Phase.TradeConfirm));
            Assert.That(g.CurrentPlayer, Is.EqualTo(0));
            Assert.That(g.IsLegal(new GameAction(ActionType.ConfirmTrade, 2)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.ConfirmTrade, 3)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(ore: 1)));
            Assert.That(g.Hand[3], Is.EqualTo(Hand(brick: 2, ore: 1)));
            Assert.That(g.Hand[1], Is.EqualTo(Hand(ore: 1)));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
        }

        [Test]
        public void Rejected_or_cancelled_trades_change_nothing()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(wood: 1));
            g.DebugSetHand(1, Hand(wheat: 1));
            g.Apply(GameAction.Propose(Hand(wood: 1), Hand(wheat: 1)));
            g.Apply(GameAction.Simple(ActionType.RejectTrade));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            g.Apply(GameAction.Propose(Hand(wood: 1), Hand(wheat: 1)));
            g.Apply(GameAction.Simple(ActionType.AcceptTrade));
            g.Apply(GameAction.Simple(ActionType.CancelTrade));
            Assert.That(g.Hand[0], Is.EqualTo(Hand(wood: 1)));
            Assert.That(g.Hand[1], Is.EqualTo(Hand(wheat: 1)));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
        }

        [Test]
        public void Gifts_like_for_like_and_unowned_cards_are_illegal()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(ore: 3, wool: 1));
            Assert.That(g.IsLegal(GameAction.Propose(Hand(ore: 1), Hand())), Is.False, "gift");
            Assert.That(g.IsLegal(GameAction.Propose(Hand(), Hand(ore: 1))), Is.False, "asking for a gift");
            Assert.That(g.IsLegal(GameAction.Propose(Hand(ore: 3), Hand(ore: 1))), Is.False, "like for like");
            Assert.That(g.IsLegal(GameAction.Propose(Hand(brick: 1), Hand(ore: 1))), Is.False, "not held");
            Assert.That(g.IsLegal(GameAction.Propose(Hand(ore: 2, wool: 1), Hand(brick: 1, wheat: 2))), Is.True);
        }

        [Test]
        public void Only_the_turn_player_trades_and_not_before_rolling()
        {
            var g = Scenario.Clean();
            g.DebugSetHand(0, Hand(ore: 4));
            Assert.That(g.IsLegal(GameAction.Propose(Hand(ore: 1), Hand(wool: 1))), Is.False, "before rolling");
            Assert.That(g.IsLegal(new GameAction(ActionType.MaritimeTrade, 4, 0)), Is.False, "before rolling");
            Assert.That(g.CanProposeTrade(1), Is.False);
        }

        [Test]
        public void Maritime_rates_are_four_three_and_two()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(ore: 4, wheat: 3, wool: 2));
            Assert.That(g.MaritimeRate(0, 4), Is.EqualTo(4));
            Assert.That(g.IsLegal(new GameAction(ActionType.MaritimeTrade, 3, 0)), Is.False, "3 wheat without a harbour");
            Assert.That(g.Apply(new GameAction(ActionType.MaritimeTrade, 4, 0)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(brick: 1, wheat: 3, wool: 2)));

            int gi = System.Array.IndexOf(g.Board.HarbourType, Harbour.Generic);
            g.DebugPlaceSettlement(0, g.Topo.EdgeA[g.Topo.HarbourEdges[gi]]);
            Assert.That(g.MaritimeRate(0, 3), Is.EqualTo(3));
            Assert.That(g.Apply(new GameAction(ActionType.MaritimeTrade, 3, 1)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(brick: 1, wood: 1, wool: 2)));

            int wi = System.Array.IndexOf(g.Board.HarbourType, (int)Resource.Wool);
            g.DebugPlaceSettlement(0, g.Topo.EdgeB[g.Topo.HarbourEdges[wi]]);
            Assert.That(g.MaritimeRate(0, 2), Is.EqualTo(2));
            Assert.That(g.MaritimeRate(0, 0), Is.EqualTo(3), "a 2:1 harbour only applies to its own resource");
            Assert.That(g.Apply(new GameAction(ActionType.MaritimeTrade, 2, 4)), Is.True);
            Assert.That(g.Hand[0], Is.EqualTo(Hand(brick: 1, wood: 1, ore: 1)));
        }

        [Test]
        public void Opponents_harbours_do_not_help()
        {
            var g = Scenario.CleanMain();
            int wi = System.Array.IndexOf(g.Board.HarbourType, (int)Resource.Wool);
            g.DebugPlaceSettlement(1, g.Topo.EdgeA[g.Topo.HarbourEdges[wi]]);
            Assert.That(g.MaritimeRate(0, 2), Is.EqualTo(4));
        }

        [Test]
        public void Maritime_trade_needs_the_supply_to_have_the_card()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(ore: 4));
            g.DebugSetHand(1, Hand(brick: 19));
            Assert.That(g.IsLegal(new GameAction(ActionType.MaritimeTrade, 4, 0)), Is.False);
            Assert.That(g.IsLegal(new GameAction(ActionType.MaritimeTrade, 4, 1)), Is.True);
        }
    }

    public class DevCardTests
    {
        [Test]
        public void Bought_cards_cannot_be_played_the_same_turn()
        {
            var g = Scenario.CleanMain();
            while (g.SpectatorPeekDeck(0) != DevCard.Knight) g.DebugGiveDevCard(2, g.SpectatorPeekDeck(0), 0);
            g.DebugSetHand(0, Hand(wool: 1, wheat: 1, ore: 1));
            g.Apply(GameAction.Simple(ActionType.BuyDevCard));
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.PlayKnight)), Is.False);
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.PlayKnight)), Is.False, "not your turn");
            g.DebugStartTurn(0);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.PlayKnight)), Is.True, "playable before rolling on a later turn");
        }

        [Test]
        public void Only_one_development_card_per_turn_and_knight_before_rolling()
        {
            var g = Scenario.Clean();
            g.DebugGiveDevCard(0, DevCard.Knight, 0);
            g.DebugGiveDevCard(0, DevCard.Monopoly, 0);
            Assert.That(g.Apply(GameAction.Simple(ActionType.PlayKnight)), Is.True);
            Assert.That(g.Phase, Is.EqualTo(Phase.MoveRobber));
            g.Apply(new GameAction(ActionType.MoveRobber, (g.RobberHex + 1) % g.Topo.HexCount));
            Assert.That(g.Phase, Is.EqualTo(Phase.PreRoll), "back to rolling");
            Assert.That(g.IsLegal(new GameAction(ActionType.PlayMonopoly, 0)), Is.False);
            g.DebugForceNextRoll(2, 3);
            g.Apply(GameAction.Simple(ActionType.RollDice));
            Assert.That(g.IsLegal(new GameAction(ActionType.PlayMonopoly, 0)), Is.False, "still the same turn");
            Assert.That(g.KnightsPlayed(0), Is.EqualTo(1));
            Assert.That(g.DevPlayed[0][(int)DevCard.Knight], Is.EqualTo(1));
        }

        [Test]
        public void Knight_does_not_trigger_discards()
        {
            var g = Scenario.Clean();
            g.DebugSetHand(1, Hand(ore: 10));
            g.DebugGiveDevCard(0, DevCard.Knight, 0);
            g.Apply(GameAction.Simple(ActionType.PlayKnight));
            Assert.That(g.Phase, Is.EqualTo(Phase.MoveRobber));
            Assert.That(g.PendingDiscard.Sum(), Is.EqualTo(0));
        }

        [Test]
        public void Road_building_places_two_free_roads()
        {
            var g = Scenario.CleanMain();
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 2);
            g.DebugPlaceSettlement(0, verts[0]);
            g.DebugGiveDevCard(0, DevCard.RoadBuilding, 0);
            Assert.That(g.Apply(GameAction.Simple(ActionType.PlayRoadBuilding)), Is.True);
            Assert.That(g.Phase, Is.EqualTo(Phase.RoadBuilding));
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.EndTurn)), Is.False);
            g.Apply(new GameAction(ActionType.PlaceRoad, edges[0]));
            Assert.That(g.Phase, Is.EqualTo(Phase.RoadBuilding));
            g.Apply(new GameAction(ActionType.PlaceRoad, edges[1]));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            Assert.That(g.RoadsOnBoard(0), Is.EqualTo(2));
            Assert.That(g.HandSize(0), Is.EqualTo(0));
        }

        [Test]
        public void Road_building_with_one_piece_left_places_one_road()
        {
            var g = Scenario.CleanMain();
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 15);
            g.DebugPlaceSettlement(0, verts[0]);
            for (int i = 0; i < 14; i++) g.DebugPlaceRoad(0, edges[i]);
            g.DebugGiveDevCard(0, DevCard.RoadBuilding, 0);
            g.Apply(GameAction.Simple(ActionType.PlayRoadBuilding));
            g.Apply(new GameAction(ActionType.PlaceRoad, edges[14]));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            Assert.That(g.RoadsLeft[0], Is.EqualTo(0));
        }

        [Test]
        public void Year_of_plenty_takes_two_resources_even_the_same_one()
        {
            var g = Scenario.CleanMain();
            g.DebugGiveDevCard(0, DevCard.YearOfPlenty, 0);
            g.Apply(GameAction.Simple(ActionType.PlayYearOfPlenty));
            g.Apply(new GameAction(ActionType.TakeResource, 4));
            g.Apply(new GameAction(ActionType.TakeResource, 4));
            Assert.That(g.Hand[0], Is.EqualTo(Hand(ore: 2)));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
        }

        [Test]
        public void Year_of_plenty_is_limited_by_the_supply()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(1, Hand(19, 19, 19, 19, 18)); // one ore left in the supply
            g.DebugGiveDevCard(0, DevCard.YearOfPlenty, 0);
            g.Apply(GameAction.Simple(ActionType.PlayYearOfPlenty));
            Assert.That(Legal(g).Select(a => a.Arg), Is.EqualTo(new[] { 4 }));
            g.Apply(new GameAction(ActionType.TakeResource, 4));
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            Assert.That(g.Hand[0], Is.EqualTo(Hand(ore: 1)));
        }

        [Test]
        public void Monopoly_takes_every_card_of_the_type()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(1, Hand(wheat: 3, ore: 1));
            g.DebugSetHand(2, Hand(wheat: 2));
            g.DebugSetHand(3, Hand(wood: 1));
            g.DebugGiveDevCard(0, DevCard.Monopoly, 0);
            g.Apply(new GameAction(ActionType.PlayMonopoly, 3));
            Assert.That(g.Hand[0], Is.EqualTo(Hand(wheat: 5)));
            Assert.That(g.Hand[1], Is.EqualTo(Hand(ore: 1)));
            Assert.That(g.Hand[2].Sum(), Is.EqualTo(0));
            Assert.That(g.Hand[3], Is.EqualTo(Hand(wood: 1)));
        }

        [Test]
        public void Victory_point_cards_are_hidden_but_count_and_are_never_played()
        {
            var g = Scenario.CleanMain();
            g.DebugGiveDevCard(0, DevCard.VictoryPoint, g.Turn); // bought this turn
            Assert.That(g.TotalVictoryPoints(0), Is.EqualTo(1));
            Assert.That(g.PublicVictoryPoints(0), Is.EqualTo(0));
            Assert.That(Legal(g).Any(a => a.Type.ToString().StartsWith("Play")), Is.False);
        }

        [Test]
        public void Largest_army_needs_three_knights_and_strictly_more_to_take_it()
        {
            var g = Scenario.Clean();
            int robber = g.RobberHex;
            void PlayKnight(int p)
            {
                g.DebugStartTurn(p);
                g.DebugGiveDevCard(p, DevCard.Knight, 0);
                Assert.That(g.Apply(GameAction.Simple(ActionType.PlayKnight)), Is.True);
                g.Apply(new GameAction(ActionType.MoveRobber, g.RobberHex == 0 ? 1 : 0));
            }
            PlayKnight(0); PlayKnight(0);
            Assert.That(g.LargestArmyHolder, Is.EqualTo(-1));
            PlayKnight(0);
            Assert.That(g.LargestArmyHolder, Is.EqualTo(0));
            Assert.That(g.PublicVictoryPoints(0), Is.EqualTo(2));
            PlayKnight(1); PlayKnight(1); PlayKnight(1);
            Assert.That(g.LargestArmyHolder, Is.EqualTo(0), "a tie does not take it");
            PlayKnight(1);
            Assert.That(g.LargestArmyHolder, Is.EqualTo(1));
            Assert.That(g.PublicVictoryPoints(0), Is.EqualTo(0));
        }
    }

    public class LongestRoadTests
    {
        [Test]
        public void Needs_five_roads()
        {
            var g = Scenario.Clean();
            var (edges, _) = Scenario.Path(g, 0, 5);
            Scenario.Roads(g, 0, edges.Take(4));
            Assert.That(g.RoadLength[0], Is.EqualTo(4));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(-1));
            g.DebugPlaceRoad(0, edges[4]);
            Assert.That(g.RoadLength[0], Is.EqualTo(5));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
            Assert.That(g.PublicVictoryPoints(0), Is.EqualTo(2));
        }

        [Test]
        public void Branches_count_only_the_longest_single_route()
        {
            var g = Scenario.Clean();
            var (main, mv) = Scenario.Path(g, 0, 6);
            var (branch, _) = Scenario.Path(g, mv[2], 4, new HashSet<int>(mv));
            Scenario.Roads(g, 0, main);
            Scenario.Roads(g, 0, branch);
            // Longest: from main's far end back to mv[2] (4 edges) then out along the branch (4 edges).
            Assert.That(g.RoadLength[0], Is.EqualTo(8));
            Assert.That(g.RoadsOnBoard(0), Is.EqualTo(10));
        }

        [Test]
        public void Loops_count_every_edge_once()
        {
            var g = Scenario.Clean();
            int h = 9;
            Scenario.Roads(g, 0, g.Topo.HexEdges[h]);
            Assert.That(g.RoadLength[0], Is.EqualTo(6));
            int v = g.Topo.HexVertices[h][0];
            var (tail, _) = Scenario.Path(g, v, 2, new HashSet<int>(g.Topo.HexVertices[h]));
            Scenario.Roads(g, 0, tail);
            Assert.That(g.RoadLength[0], Is.EqualTo(8));
        }

        [Test]
        public void Opponent_settlement_interrupts_a_road_but_own_does_not()
        {
            var g = Scenario.Clean();
            var (edges, verts) = Scenario.Path(g, 0, 7);
            Scenario.Roads(g, 0, edges);
            g.DebugPlaceSettlement(0, verts[3]);
            Assert.That(g.RoadLength[0], Is.EqualTo(7));
            var g2 = Scenario.Clean();
            Scenario.Roads(g2, 0, edges);
            Assert.That(g2.LongestRoadHolder, Is.EqualTo(0));
            g2.DebugPlaceSettlement(1, verts[3]);
            Assert.That(g2.RoadLength[0], Is.EqualTo(4));
            Assert.That(g2.LongestRoadHolder, Is.EqualTo(-1), "4 is below 5: tile returns to the supply");
        }

        [Test]
        public void Ties_do_not_take_the_tile_but_more_does()
        {
            var g = Scenario.Clean();
            var (a, av) = Scenario.Path(g, 0, 6);
            int far = Enumerable.Range(0, g.Topo.VertexCount).Last();
            var (b, _) = Scenario.Path(g, far, 6, new HashSet<int>(av.SelectMany(v => g.Topo.VertexNeighbors[v]).Concat(av)));
            Scenario.Roads(g, 0, a.Take(5));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
            Scenario.Roads(g, 1, b.Take(5));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
            g.DebugPlaceRoad(1, b[5]);
            Assert.That(g.LongestRoadHolder, Is.EqualTo(1));
        }

        [Test]
        public void Broken_holder_still_tied_for_longest_keeps_the_tile()
        {
            var g = Scenario.Clean();
            var (a, av) = Scenario.Path(g, 0, 8);
            int far = Enumerable.Range(0, g.Topo.VertexCount).Last();
            var (b, _) = Scenario.Path(g, far, 5, new HashSet<int>(av.SelectMany(v => g.Topo.VertexNeighbors[v]).Concat(av)));
            Scenario.Roads(g, 0, a);
            Scenario.Roads(g, 1, b);
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
            g.DebugPlaceSettlement(2, av[3]); // splits 8 into 3 + 5
            Assert.That(g.RoadLength[0], Is.EqualTo(5));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
        }

        [Test]
        public void Broken_holder_overtaken_by_a_single_player_loses_it_or_tile_returns_on_a_tie()
        {
            var g = Scenario.Clean(6);
            var (a, av) = Scenario.Path(g, 0, 8);
            var block = new HashSet<int>(av.SelectMany(v => g.Topo.VertexNeighbors[v]).Concat(av));
            int far = Enumerable.Range(0, g.Topo.VertexCount).Last();
            var (b, bv) = Scenario.Path(g, far, 6, block);
            foreach (var v in bv.SelectMany(v => g.Topo.VertexNeighbors[v]).Concat(bv)) block.Add(v);
            int mid = Enumerable.Range(0, g.Topo.VertexCount).First(v => !block.Contains(v) && g.Topo.VertexEdges[v].Length == 3 &&
                g.Topo.VertexNeighbors[v].All(n => !block.Contains(n)));
            var (c, _) = Scenario.Path(g, mid, 6, block);
            Scenario.Roads(g, 0, a);
            Scenario.Roads(g, 1, b);
            Assert.That(g.LongestRoadHolder, Is.EqualTo(0));
            g.DebugPlaceSettlement(3, av[4]); // 8 -> 4 + 4
            Assert.That(g.LongestRoadHolder, Is.EqualTo(1), "unique longest takes it");

            var g2 = Scenario.Clean(6);
            Scenario.Roads(g2, 0, a);
            Scenario.Roads(g2, 1, b);
            Scenario.Roads(g2, 2, c);
            Assert.That(g2.LongestRoadHolder, Is.EqualTo(0));
            g2.DebugPlaceSettlement(3, av[4]);
            Assert.That(g2.LongestRoadHolder, Is.EqualTo(-1), "tie between two others: nobody holds it");
            g2.DebugPlaceRoad(2, g2.Topo.VertexEdges.SelectMany(x => x).First(e => g2.EdgeOwner[e] == -1 && g2.RoadConnects(2, e) &&
                g2.RoadLength[2] < 7 && WouldExtend(g2, 2, e)));
            Assert.That(g2.LongestRoadHolder, Is.EqualTo(2));
        }

        private static bool WouldExtend(Game g, int p, int e)
        {
            int before = g.ComputeLongestRoad(p);
            g.EdgeOwner[e] = p;
            int after = g.ComputeLongestRoad(p);
            g.EdgeOwner[e] = -1;
            return after > before;
        }

        [Test]
        public void Building_a_settlement_with_Apply_breaks_an_opponents_road()
        {
            var g = Scenario.CleanMain();
            var (edges, verts) = Scenario.Path(g, 0, 7);
            Scenario.Roads(g, 1, edges);
            Assert.That(g.LongestRoadHolder, Is.EqualTo(1));
            // Find an interior vertex with a free third edge that player 0 can reach.
            int cut = -1, spur = -1;
            for (int i = 2; i <= 5 && cut < 0; i++)
            {
                int v = verts[i];
                if (!g.VertexOpen(v)) continue;
                int e = g.Topo.VertexEdges[v].FirstOrDefault(x => g.EdgeOwner[x] == -1);
                if (g.Topo.VertexEdges[v].Length == 3 && g.EdgeOwner[e] == -1) { cut = v; spur = e; }
            }
            Assert.That(cut, Is.Not.EqualTo(-1));
            g.DebugPlaceRoad(0, spur);
            g.DebugSetHand(0, Hand(1, 1, 1, 1));
            Assert.That(g.Apply(new GameAction(ActionType.PlaceSettlement, cut)), Is.True);
            Assert.That(g.RoadLength[1], Is.LessThan(7));
            Assert.That(g.LongestRoadHolder, Is.EqualTo(g.RoadLength[1] >= 5 ? 1 : -1));
        }
    }

    public class VictoryTests
    {
        [Test]
        public void Reaching_ten_on_your_turn_wins_immediately()
        {
            var g = Scenario.CleanMain();
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 2);
            g.DebugPlaceSettlement(0, verts[0]);
            Scenario.Roads(g, 0, edges);
            for (int i = 0; i < 5; i++) g.DebugGiveDevCard(0, DevCard.VictoryPoint, 0);
            int other = FreeVertex(g); g.DebugPlaceSettlement(0, other, city: true);
            int third = FreeVertex(g); g.DebugPlaceSettlement(0, third);
            Assert.That(g.TotalVictoryPoints(0), Is.EqualTo(9));
            g.DebugSetHand(0, Hand(1, 1, 1, 1));
            g.Apply(new GameAction(ActionType.PlaceSettlement, verts[2]));
            Assert.That(g.IsOver, Is.True);
            Assert.That(g.Winner, Is.EqualTo(0));
            Assert.That(g.Truncated, Is.False);
            Assert.That(g.Apply(GameAction.Simple(ActionType.EndTurn)), Is.False);
        }

        [Test]
        public void A_player_with_ten_points_off_turn_wins_only_when_their_turn_starts()
        {
            var g = Scenario.CleanMain();
            for (int i = 0; i < 5; i++) g.DebugGiveDevCard(1, DevCard.VictoryPoint, 0);
            for (int i = 0; i < 4; i++) g.DebugPlaceSettlement(1, FreeVertex(g), city: i < 1);
            Assert.That(g.TotalVictoryPoints(1), Is.EqualTo(10));
            g.DebugSetHand(0, Hand(ore: 4));
            g.Apply(new GameAction(ActionType.MaritimeTrade, 4, 0));
            Assert.That(g.IsOver, Is.False, "not player 1's turn");
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.IsOver, Is.True);
            Assert.That(g.Winner, Is.EqualTo(1));
            Assert.That(g.Die1, Is.EqualTo(0), "won before rolling");
        }

        [Test]
        public void Paired_player_can_win_during_their_action_phase()
        {
            var g = Scenario.CleanMain(5);
            int p2 = g.Player2;
            Assert.That(p2, Is.EqualTo(3));
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 2);
            g.DebugPlaceSettlement(p2, verts[0]);
            Scenario.Roads(g, p2, edges);
            for (int i = 0; i < 5; i++) g.DebugGiveDevCard(p2, DevCard.VictoryPoint, 0);
            g.DebugPlaceSettlement(p2, FreeVertex(g), city: true);
            g.DebugPlaceSettlement(p2, FreeVertex(g));
            Assert.That(g.TotalVictoryPoints(p2), Is.EqualTo(9));
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.TurnOwner, Is.EqualTo(p2));
            g.DebugSetHand(p2, Hand(1, 1, 1, 1));
            Assert.That(g.Apply(new GameAction(ActionType.PlaceSettlement, verts[2])), Is.True);
            Assert.That(g.Winner, Is.EqualTo(p2));
        }
    }

    public class PairedPlayerTests
    {
        [Test]
        public void Player_two_builds_and_trades_with_the_supply_but_not_with_players()
        {
            var g = Scenario.CleanMain(6);
            int p2 = g.Player2;
            Assert.That(p2, Is.EqualTo(3));
            var (edges, verts) = Scenario.Path(g, FreeVertex(g), 2);
            g.DebugPlaceSettlement(p2, verts[0]);
            g.DebugSetHand(p2, Hand(2, 2, 1, 2, 4));
            g.DebugSetHand(1, Hand(ore: 2));
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.InPairedPhase, Is.True);
            Assert.That(g.CurrentPlayer, Is.EqualTo(p2));
            Assert.That(g.CanProposeTrade(p2), Is.False);
            Assert.That(g.IsLegal(GameAction.Propose(Hand(brick: 1), Hand(ore: 1))), Is.False);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.RollDice)), Is.False, "player 2 does not roll");
            Assert.That(g.Apply(new GameAction(ActionType.MaritimeTrade, 4, 2)), Is.True);
            Assert.That(g.Apply(new GameAction(ActionType.PlaceRoad, edges[0])), Is.True);
            Assert.That(g.Apply(GameAction.Simple(ActionType.BuyDevCard)), Is.True);
        }

        [Test]
        public void Player_two_may_play_one_development_card_and_cards_bought_as_player_two_are_playable_later()
        {
            var g = Scenario.CleanMain(6);
            int p2 = g.Player2;
            g.DebugGiveDevCard(p2, DevCard.Monopoly, 0);
            g.DebugGiveDevCard(p2, DevCard.YearOfPlenty, 0);
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.Apply(new GameAction(ActionType.PlayMonopoly, 0)), Is.True);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.PlayYearOfPlenty)), Is.False, "one per action phase");
            // Buy a card as player 2, then play it when player 1 three turns later.
            while (g.SpectatorPeekDeck(0) != DevCard.Knight) g.DebugGiveDevCard(5, g.SpectatorPeekDeck(0), 0);
            g.DebugSetHand(p2, Hand(wool: 1, wheat: 1, ore: 1));
            g.Apply(GameAction.Simple(ActionType.BuyDevCard));
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            g.DebugStartTurn(p2);
            Assert.That(g.IsLegal(GameAction.Simple(ActionType.PlayKnight)), Is.True);
        }

        [Test]
        public void Player_one_win_ends_the_game_before_player_two_acts()
        {
            var g = Scenario.CleanMain(5);
            for (int i = 0; i < 5; i++) g.DebugGiveDevCard(0, DevCard.VictoryPoint, 0);
            for (int i = 0; i < 4; i++) g.DebugPlaceSettlement(0, FreeVertex(g));
            g.DebugSetHand(0, Hand(wheat: 2, ore: 3));
            int v = Enumerable.Range(0, g.Topo.VertexCount).First(x => g.VertexOwner[x] == 0);
            g.Apply(new GameAction(ActionType.BuildCity, v));
            Assert.That(g.Winner, Is.EqualTo(0));
            Assert.That(g.InPairedPhase, Is.False);
        }
    }

    public class LegalityTests
    {
        [Test]
        public void Wrong_player_and_illegal_actions_are_rejected_without_changing_state()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(1, 1, 1, 1, 1));
            ulong h = g.StateHash();
            Assert.That(g.Apply(1, GameAction.Simple(ActionType.EndTurn)), Is.False);
            Assert.That(g.Apply(GameAction.Simple(ActionType.RollDice)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.MoveRobber, 0)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.PlaceRoad, 9999)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.PlaceSettlement, -1)), Is.False);
            Assert.That(g.Apply(new GameAction(ActionType.MaritimeTrade, 7, 1)), Is.False);
            Assert.That(g.StateHash(), Is.EqualTo(h));
            Assert.That(g.RejectedActionCount, Is.EqualTo(6));
        }

        [Test]
        public void Every_listed_legal_action_is_accepted_by_IsLegal()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var g = TestUtil.NewGame(3 + (int)(seed % 4), seed);
                var rng = new Rng(seed);
                int steps = 0;
                while (!g.IsOver && steps++ < 3000)
                {
                    var legal = Legal(g);
                    foreach (var a in legal) Assert.That(g.IsLegal(a), Is.True, $"{a} in {g.Phase}");
                    g.Apply(legal[rng.Next(legal.Count)]);
                }
            }
        }
    }
}
