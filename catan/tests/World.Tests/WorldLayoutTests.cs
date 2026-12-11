using System.Linq;
using CatanOutbreak;
using CatanOutbreak.World;

namespace World.Tests
{
    /// <summary>The 3D world's geography (docs/world/WORLD_DESIGN.md, section 1): cities first, CATAN laid over them.</summary>
    public class WorldLayoutTests
    {
        static readonly Outbreak.Core.Network Net = Outbreak.Core.Network.World;

        [Test]
        public void Without_evening_links_every_city_stands_exactly_at_its_real_position()
        {
            var w = new WorldLayout(IslandMap.For(false), new LayoutOptions { EvenLinks = false });
            Assert.That(w.Span, Is.EqualTo(360 * WorldLayout.Cos30 * w.MetresPerDegree).Within(1e-9));
            for (int c = 0; c < w.City.Length; c++)
            {
                var real = new P2(Net.Lon[c] * WorldLayout.Cos30 * w.MetresPerDegree, Net.Lat[c] * w.MetresPerDegree);
                Assert.That(w.WrappedDistance(w.City[c], real), Is.LessThan(1e-6), Net.Names[c]);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Links_and_trails_between_cities_are_nearly_equal_in_length_and_cities_keep_apart(bool extended)
        {
            var w = WorldLayout.For(extended);
            var o = new LayoutOptions();
            TestContext.Out.WriteLine(w.Report());
            double m = w.MetresPerDegree, L = o.LinkLength * m;
            var real = new WorldLayout(IslandMap.For(extended), new LayoutOptions { EvenLinks = false });
            var pairs = WorldLayout.Connections(w.Map);
            double Spread(WorldLayout x, out double min, out double max)
            {
                var len = pairs.Select(p => x.WrappedDistance(x.City[p.a], x.City[p.b])).ToArray();
                double mean = len.Average();
                min = len.Min() / mean; max = len.Max() / mean;
                return System.Math.Sqrt(len.Sum(v => (v - mean) * (v - mean)) / len.Length) / mean;
            }
            double before = Spread(real, out double min0, out double max0), after = Spread(w, out double min1, out double max1);
            TestContext.Out.WriteLine($"{pairs.Count} connections; spread (sd / mean) {before:0.000} -> {after:0.000}; " +
                                      $"shortest / longest vs mean {min0:0.00}-{max0:0.00} -> {min1:0.00}-{max1:0.00}; world {real.Span:0} -> {w.Span:0} m round");
            TestContext.Out.WriteLine("longest: " + string.Join(", ", pairs.OrderByDescending(p => w.WrappedDistance(w.City[p.a], w.City[p.b])).Take(6)
                .Select(p => $"{Net.Names[p.a]}-{Net.Names[p.b]} {w.WrappedDistance(w.City[p.a], w.City[p.b]) / L:0.00}")));
            TestContext.Out.WriteLine("shortest: " + string.Join(", ", pairs.OrderBy(p => w.WrappedDistance(w.City[p.a], w.City[p.b])).Take(6)
                .Select(p => $"{Net.Names[p.a]}-{Net.Names[p.b]} {w.WrappedDistance(w.City[p.a], w.City[p.b]) / L:0.00}")));
            Assert.That(after, Is.LessThan(SpreadLimit));
            Assert.That(min1, Is.GreaterThan(MinShare));
            Assert.That(max1, Is.LessThan(MaxShare));
            for (int a = 0; a < w.City.Length; a++)
                for (int b = a + 1; b < w.City.Length; b++)
                    Assert.That(w.WrappedDistance(w.City[a], w.City[b]), Is.GreaterThanOrEqualTo(o.MinCitySpacing * L * 0.9), $"{Net.Names[a]} / {Net.Names[b]}");
        }

        const double SpreadLimit = 0.15, MinShare = 0.55, MaxShare = 1.45;   // measured 0.11, 0.62, 1.34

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
