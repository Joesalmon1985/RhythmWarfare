using System.Linq;
using Catan.Core;

namespace Catan.Tests
{
    public class BoardTests
    {
        [TestCase(false, 19, 54, 72, 30, 9)]
        [TestCase(true, 30, 80, 109, 38, 11)]
        public void Topology_has_expected_counts(bool ext, int hexes, int vertices, int edges, int coast, int harbours)
        {
            var t = BoardTopology.Get(ext);
            Assert.That(t.HexCount, Is.EqualTo(hexes));
            Assert.That(t.VertexCount, Is.EqualTo(vertices));
            Assert.That(t.EdgeCount, Is.EqualTo(edges));
            Assert.That(t.CoastEdges.Length, Is.EqualTo(coast));
            Assert.That(t.HarbourEdges.Length, Is.EqualTo(harbours));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Topology_is_a_consistent_graph(bool ext)
        {
            var t = BoardTopology.Get(ext);
            for (int h = 0; h < t.HexCount; h++)
            {
                Assert.That(t.HexVertices[h].Distinct().Count(), Is.EqualTo(6));
                Assert.That(t.HexEdges[h].Distinct().Count(), Is.EqualTo(6));
                Assert.That(t.HexNeighbors[h].Length, Is.InRange(2, 6));
                foreach (int v in t.HexVertices[h]) Assert.That(t.VertexHexes[v], Does.Contain(h));
            }
            for (int v = 0; v < t.VertexCount; v++)
            {
                Assert.That(t.VertexHexes[v].Length, Is.InRange(1, 3));
                Assert.That(t.VertexEdges[v].Length, Is.InRange(2, 3));
                Assert.That(t.VertexNeighbors[v].Length, Is.EqualTo(t.VertexEdges[v].Length));
                foreach (int n in t.VertexNeighbors[v]) Assert.That(t.VertexNeighbors[n], Does.Contain(v));
            }
            for (int e = 0; e < t.EdgeCount; e++)
            {
                Assert.That(t.EdgeA[e], Is.Not.EqualTo(t.EdgeB[e]));
                Assert.That(t.EdgeBetween(t.EdgeA[e], t.EdgeB[e]), Is.EqualTo(e));
                Assert.That(t.EdgeHexes[e].Length, Is.InRange(1, 2));
            }
            // Euler characteristic for a planar map of hexes: V - E + F = 1 (F = hexes, outer face excluded).
            Assert.That(t.VertexCount - t.EdgeCount + t.HexCount, Is.EqualTo(1));
            // Coast is one closed cycle of single-hex edges.
            Assert.That(t.CoastEdges.Distinct().Count(), Is.EqualTo(t.CoastEdges.Length));
            Assert.That(t.CoastEdges.All(e => t.EdgeHexes[e].Length == 1));
            Assert.That(Enumerable.Range(0, t.EdgeCount).Count(e => t.EdgeHexes[e].Length == 1), Is.EqualTo(t.CoastEdges.Length));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Harbours_are_coastal_and_never_share_an_intersection(bool ext)
        {
            var t = BoardTopology.Get(ext);
            var verts = t.HarbourEdges.SelectMany(e => new[] { t.EdgeA[e], t.EdgeB[e] }).ToList();
            Assert.That(verts.Distinct().Count(), Is.EqualTo(verts.Count));
            Assert.That(t.HarbourEdges.All(e => t.EdgeHexes[e].Length == 1));
        }

        [Test]
        public void Base_board_components_match_the_rules()
        {
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var b = Board.Generate(false, new Rng(seed));
                var counts = Enumerable.Range(0, 6).Select(t => b.HexTerrain.Count(x => (int)x == t)).ToArray();
                Assert.That(counts, Is.EqualTo(new[] { 3, 4, 4, 4, 3, 1 }));
                var nums = b.HexNumber.Where(n => n != 0).OrderBy(n => n).ToArray();
                Assert.That(nums, Is.EqualTo(new[] { 2, 3, 3, 4, 4, 5, 5, 6, 6, 8, 8, 9, 9, 10, 10, 11, 11, 12 }));
                for (int h = 0; h < b.HexNumber.Length; h++) Assert.That(b.HexNumber[h] == 0, Is.EqualTo(b.HexTerrain[h] == Terrain.Desert));
                Assert.That(b.HarbourType.OrderBy(x => x).ToArray(), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 5, 5, 5 }));
                Assert.That(b.HexTerrain[b.InitialRobberHex], Is.EqualTo(Terrain.Desert));
            }
        }

        [Test]
        public void Extended_board_components_match_the_5_6_rules()
        {
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var b = Board.Generate(true, new Rng(seed));
                var counts = Enumerable.Range(0, 6).Select(t => b.HexTerrain.Count(x => (int)x == t)).ToArray();
                Assert.That(counts, Is.EqualTo(new[] { 5, 6, 6, 6, 5, 2 }));
                var nums = b.HexNumber.Where(n => n != 0).OrderBy(n => n).ToArray();
                Assert.That(nums, Is.EqualTo(Board.ExtNumbers));
                Assert.That(nums.Length, Is.EqualTo(28));
                Assert.That(Board.HasAdjacentRed(b.Topo, b.HexNumber), Is.False);
                Assert.That(b.HarbourType.OrderBy(x => x).ToArray(), Is.EqualTo(new[] { 0, 1, 2, 2, 3, 4, 5, 5, 5, 5, 5 }));
            }
        }

        [Test]
        public void Base_numbers_follow_the_official_spiral_sequence()
        {
            var topo = BoardTopology.Get(false);
            for (int corner = 0; corner < 6; corner++)
            {
                var order = topo.SpiralOrder(corner);
                Assert.That(order.Distinct().Count(), Is.EqualTo(19));
                // Consecutive spiral hexes are always adjacent (it is a spiral, not a jump).
                for (int i = 1; i < order.Length; i++)
                    Assert.That(topo.HexNeighbors[order[i - 1]], Does.Contain(order[i]), $"corner {corner} step {i}");
                Assert.That(order[18], Is.EqualTo(9), "centre hex is last");
            }
        }

        [Test]
        public void Board_generation_is_deterministic_per_seed()
        {
            var a = Board.Generate(true, new Rng(77));
            var b = Board.Generate(true, new Rng(77));
            var c = Board.Generate(true, new Rng(78));
            Assert.That(a.HexTerrain, Is.EqualTo(b.HexTerrain));
            Assert.That(a.HexNumber, Is.EqualTo(b.HexNumber));
            Assert.That(a.HarbourType, Is.EqualTo(b.HarbourType));
            Assert.That(a.HexTerrain.SequenceEqual(c.HexTerrain) && a.HexNumber.SequenceEqual(c.HexNumber), Is.False);
        }

        [Test]
        public void Beginner_layout_has_correct_components()
        {
            var b = Board.Generate(false, new Rng(1), BoardLayout.Beginner);
            var counts = Enumerable.Range(0, 6).Select(t => b.HexTerrain.Count(x => (int)x == t)).ToArray();
            Assert.That(counts, Is.EqualTo(new[] { 3, 4, 4, 4, 3, 1 }));
            Assert.That(b.HexNumber.Where(n => n != 0).OrderBy(n => n).ToArray(),
                Is.EqualTo(new[] { 2, 3, 3, 4, 4, 5, 5, 6, 6, 8, 8, 9, 9, 10, 10, 11, 11, 12 }));
            Assert.That(b.HexNumber[9], Is.EqualTo(0));
        }
    }

    public class InventoryTests
    {
        [TestCase(3, 19, 25, 14, 2)]
        [TestCase(4, 19, 25, 14, 2)]
        [TestCase(5, 24, 34, 20, 3)]
        [TestCase(6, 24, 34, 20, 3)]
        public void Supply_and_pieces_match_the_rules(int players, int perResource, int devCards, int knights, int progressEach)
        {
            var g = TestUtil.NewGame(players);
            Assert.That(g.Bank, Is.EqualTo(Enumerable.Repeat(perResource, 5).ToArray()));
            Assert.That(g.DevDeckRemaining, Is.EqualTo(devCards));
            Assert.That(g.DevCardTotals, Is.EqualTo(new[] { knights, 5, progressEach, progressEach, progressEach }));
            var deck = Enumerable.Range(0, devCards).Select(i => g.SpectatorPeekDeck(i)).ToList();
            Assert.That(deck.Count(c => c == DevCard.Knight), Is.EqualTo(knights));
            Assert.That(deck.Count(c => c == DevCard.VictoryPoint), Is.EqualTo(5));
            Assert.That(deck.Count(c => c == DevCard.RoadBuilding), Is.EqualTo(progressEach));
            Assert.That(deck.Count(c => c == DevCard.YearOfPlenty), Is.EqualTo(progressEach));
            Assert.That(deck.Count(c => c == DevCard.Monopoly), Is.EqualTo(progressEach));
            for (int p = 0; p < players; p++)
            {
                Assert.That(g.RoadsLeft[p], Is.EqualTo(15));
                Assert.That(g.SettlementsLeft[p], Is.EqualTo(5));
                Assert.That(g.CitiesLeft[p], Is.EqualTo(4));
                Assert.That(g.HandSize(p), Is.EqualTo(0));
            }
            Assert.That(g.Board.Topo.Extended, Is.EqualTo(players >= 5));
            Assert.That(g.Board.HexTerrain[g.RobberHex], Is.EqualTo(Terrain.Desert));
        }

        [Test]
        public void Deck_is_shuffled_per_seed()
        {
            var a = TestUtil.NewGame(4, 1);
            var b = TestUtil.NewGame(4, 2);
            var da = Enumerable.Range(0, 25).Select(i => a.SpectatorPeekDeck(i)).ToArray();
            var db = Enumerable.Range(0, 25).Select(i => b.SpectatorPeekDeck(i)).ToArray();
            Assert.That(da, Is.Not.EqualTo(db));
        }
    }
}
