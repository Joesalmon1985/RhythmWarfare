using System.Linq;
using Catan.Core;

namespace Catan.Tests
{
    public class SetupTests
    {
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        public void Setup_is_snake_order_from_the_first_player(int players)
        {
            var g = TestUtil.NewGame(players, 9);
            int f = g.FirstPlayer;
            var order = new System.Collections.Generic.List<int>();
            while (g.Phase == Phase.SetupSettlement || g.Phase == Phase.SetupRoad)
            {
                if (g.Phase == Phase.SetupSettlement) order.Add(g.CurrentPlayer);
                g.Apply(TestUtil.Legal(g)[0]);
            }
            var expected = Enumerable.Range(0, players).Select(i => (f + i) % players).ToList();
            expected.AddRange(Enumerable.Range(0, players).Select(i => (f + players - 1 - i) % players));
            Assert.That(order, Is.EqualTo(expected));
            Assert.That(g.Phase, Is.EqualTo(Phase.PreRoll));
            Assert.That(g.Player1, Is.EqualTo(f));
            Assert.That(g.Turn, Is.EqualTo(1));
            for (int p = 0; p < players; p++)
            {
                Assert.That(g.SettlementsOnBoard(p), Is.EqualTo(2));
                Assert.That(g.RoadsOnBoard(p), Is.EqualTo(2));
            }
        }

        [Test]
        public void Setup_settlements_obey_the_distance_rule_and_roads_touch_the_new_settlement()
        {
            var g = TestUtil.NewGame(4, 3);
            int v = TestUtil.Legal(g)[0].Arg;
            Assert.That(g.Apply(new GameAction(ActionType.PlaceSettlement, v)), Is.True);
            // Road must touch v.
            var roads = TestUtil.Legal(g);
            Assert.That(roads.All(a => g.Topo.EdgeA[a.Arg] == v || g.Topo.EdgeB[a.Arg] == v));
            int far = Enumerable.Range(0, g.Topo.EdgeCount).First(e => g.Topo.EdgeA[e] != v && g.Topo.EdgeB[e] != v);
            ulong h = g.StateHash();
            Assert.That(g.Apply(new GameAction(ActionType.PlaceRoad, far)), Is.False);
            Assert.That(g.StateHash(), Is.EqualTo(h));
            g.Apply(roads[0]);
            // Next player may not build on or next to v.
            Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, v)), Is.False);
            foreach (int n in g.Topo.VertexNeighbors[v]) Assert.That(g.IsLegal(new GameAction(ActionType.PlaceSettlement, n)), Is.False);
            Assert.That(TestUtil.Legal(g).Any(a => a.Arg == v || g.Topo.VertexNeighbors[v].Contains(a.Arg)), Is.False);
        }

        [Test]
        public void Only_the_second_settlement_yields_starting_resources()
        {
            var g = TestUtil.NewGame(4, 5);
            int total = 0;
            while (g.Phase == Phase.SetupSettlement || g.Phase == Phase.SetupRoad)
            {
                int p = g.CurrentPlayer;
                bool second = g.SetupIndex >= g.N;
                int before = g.HandSize(p);
                var a = TestUtil.Legal(g)[0];
                g.Apply(a);
                if (a.Type == ActionType.PlaceSettlement)
                {
                    int expected = second ? g.Topo.VertexHexes[a.Arg].Count(h => g.Board.HexTerrain[h] != Terrain.Desert) : 0;
                    Assert.That(g.HandSize(p) - before, Is.EqualTo(expected));
                    total += expected;
                }
            }
            Assert.That(19 * 5 - g.BankTotal(), Is.EqualTo(total));
        }

        [Test]
        public void Paired_player_is_third_to_the_left_and_markers_pass_left()
        {
            foreach (int n in new[] { 5, 6 })
            {
                var g = TestUtil.NewGame(n, 11);
                TestUtil.AutoSetup(g);
                Assert.That(g.Player2, Is.EqualTo((g.Player1 + 3) % n));
                int p1 = g.Player1;
                g.Apply(GameAction.Simple(ActionType.RollDice));
                while (g.Phase != Phase.Main) g.Apply(TestUtil.Legal(g)[0]);
                g.Apply(GameAction.Simple(ActionType.EndTurn));
                Assert.That(g.InPairedPhase, Is.True);
                Assert.That(g.TurnOwner, Is.EqualTo((p1 + 3) % n));
                Assert.That(g.Phase, Is.EqualTo(Phase.Main));
                g.Apply(GameAction.Simple(ActionType.EndTurn));
                Assert.That(g.Player1, Is.EqualTo((p1 + 1) % n));
                Assert.That(g.Player2, Is.EqualTo((p1 + 4) % n));
                Assert.That(g.Phase, Is.EqualTo(Phase.PreRoll));
            }
        }

        [Test]
        public void Four_player_games_have_no_paired_phase()
        {
            var g = TestUtil.NewGame(4, 11);
            TestUtil.AutoSetup(g);
            Assert.That(g.Player2, Is.EqualTo(-1));
            int p1 = g.Player1;
            g.Apply(GameAction.Simple(ActionType.RollDice));
            while (g.Phase != Phase.Main) g.Apply(TestUtil.Legal(g)[0]);
            g.Apply(GameAction.Simple(ActionType.EndTurn));
            Assert.That(g.Player1, Is.EqualTo((p1 + 1) % 4));
            Assert.That(g.Phase, Is.EqualTo(Phase.PreRoll));
        }
    }
}
