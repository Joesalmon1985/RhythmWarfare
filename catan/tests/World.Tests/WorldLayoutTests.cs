using System.Linq;
using CatanOutbreak;
using CatanOutbreak.World;

namespace World.Tests
{
    /// <summary>The 3D world's geography (docs/world/WORLD_DESIGN.md, section 1): cities first, CATAN laid over them.</summary>
    public class WorldLayoutTests
    {
        static readonly Outbreak.Core.Network Net = Outbreak.Core.Network.World;

        [TestCase(false)]
        [TestCase(true)]
        public void Every_city_stands_exactly_at_its_real_position(bool extended)
        {
            var w = WorldLayout.For(extended);
            TestContext.Out.WriteLine(w.Report());
            for (int c = 0; c < w.City.Length; c++)
            {
                Assert.That(w.City[c].X, Is.EqualTo(Net.Lon[c] * WorldLayout.Cos30 * w.MetresPerDegree).Within(1e-9), Net.Names[c]);
                Assert.That(w.City[c].Z, Is.EqualTo(Net.Lat[c] * w.MetresPerDegree).Within(1e-9), Net.Names[c]);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Each_camp_sits_in_its_own_city_cluster_and_clusters_never_overlap(bool extended)
        {
            var w = WorldLayout.For(extended);
            for (int v = 0; v < w.Topo.VertexCount; v++)
            {
                int c = w.Map.DistrictOfVertex[v];
                Assert.That(P2.Distance(w.Spot[v], w.City[c]), Is.LessThanOrEqualTo(w.ClusterRadius[c]), $"camp {v}");
            }
            for (int a = 0; a < w.City.Length; a++)
                for (int b = a + 1; b < w.City.Length; b++)
                    Assert.That(w.ClusterRadius[a] + w.ClusterRadius[b], Is.LessThan(P2.Distance(w.City[a], w.City[b])), $"{Net.Names[a]} / {Net.Names[b]}");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Every_hex_appears_beside_each_of_its_corner_cities_and_nowhere_else(bool extended)
        {
            var w = WorldLayout.For(extended);
            for (int h = 0; h < w.Topo.HexCount; h++)
            {
                var corners = w.Topo.HexVertices[h].Select(v => w.Map.DistrictOfVertex[v]).Distinct().OrderBy(c => c);
                var patched = w.PatchesOfHex[h].Select(i => w.Patches[i].City).OrderBy(c => c);
                Assert.That(patched, Is.EqualTo(corners), $"hex {h}");
            }
            // Every camp gathers from patches in its own cluster.
            for (int v = 0; v < w.Topo.VertexCount; v++)
                foreach (int h in w.Topo.VertexHexes[v])
                    Assert.That(w.PatchesOf(w.Map.DistrictOfVertex[v]).Any(p => p.Hex == h), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Every_CATAN_edge_is_a_trail_and_district_edges_are_short(bool extended)
        {
            var w = WorldLayout.For(extended);
            Assert.That(w.Trails.Count, Is.EqualTo(w.Topo.EdgeCount));
            foreach (var t in w.Trails.Where(t => t.InsideDistrict))
                Assert.That(P2.Distance(w.Spot[t.SpotA], w.Spot[t.SpotB]), Is.LessThanOrEqualTo(12.0 + 1e-9));
        }

        [Test]
        public void Building_twice_gives_identical_positions()
        {
            var a = new WorldLayout(IslandMap.For(false), new LayoutOptions());
            var b = new WorldLayout(IslandMap.For(false), new LayoutOptions());
            Assert.That(a.Spot.Select(p => (p.X, p.Z)), Is.EqualTo(b.Spot.Select(p => (p.X, p.Z))));
            Assert.That(a.Patches.Select(p => (p.Centre.X, p.Centre.Z, p.Radius)), Is.EqualTo(b.Patches.Select(p => (p.Centre.X, p.Centre.Z, p.Radius))));
        }
    }
}
