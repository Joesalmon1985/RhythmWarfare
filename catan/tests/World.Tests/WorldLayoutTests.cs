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
        public void Without_pulling_together_every_city_stands_exactly_at_its_real_position()
        {
            var w = new WorldLayout(IslandMap.For(false), new LayoutOptions { PullTogether = false });
            Assert.That(w.Span, Is.EqualTo(360 * WorldLayout.Cos30 * w.MetresPerDegree).Within(1e-9));
            for (int c = 0; c < w.City.Length; c++)
            {
                var real = new P2(Net.Lon[c] * WorldLayout.Cos30 * w.MetresPerDegree, Net.Lat[c] * w.MetresPerDegree);
                Assert.That(w.WrappedDistance(w.City[c], real), Is.LessThan(1e-6), Net.Names[c]);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Distant_cities_are_pulled_closer_no_link_stretches_and_compass_order_holds(bool extended)
        {
            var w = WorldLayout.For(extended);
            var o = new LayoutOptions();
            TestContext.Out.WriteLine(w.Report());
            double m = w.MetresPerDegree;
            var real = new WorldLayout(IslandMap.For(extended), new LayoutOptions { PullTogether = false });
            // Connections pulled together: the Outbreak links (CATAN trails between districts are not pulled; see LayoutOptions).
            var pairs = w.Routes.Where(r => r.Link).Select(r => (r.From, r.To)).Distinct().ToList();
            double longestBefore = pairs.Max(p => real.WrappedDistance(real.City[p.Item1], real.City[p.Item2]));
            double longestAfter = pairs.Max(p => w.WrappedDistance(w.City[p.Item1], w.City[p.Item2]));
            TestContext.Out.WriteLine("longest before: " + string.Join(", ", pairs.OrderByDescending(p => real.WrappedDistance(real.City[p.Item1], real.City[p.Item2])).Take(12).Select(p => $"{Net.Names[p.Item1]}-{Net.Names[p.Item2]} {real.WrappedDistance(real.City[p.Item1], real.City[p.Item2]) / m:0}->{w.WrappedDistance(w.City[p.Item1], w.City[p.Item2]) / m:0}")));
            TestContext.Out.WriteLine("longest after: " + string.Join(", ", pairs.OrderByDescending(p => w.WrappedDistance(w.City[p.Item1], w.City[p.Item2])).Take(12).Select(p => $"{Net.Names[p.Item1]}-{Net.Names[p.Item2]} {real.WrappedDistance(real.City[p.Item1], real.City[p.Item2]) / m:0}->{w.WrappedDistance(w.City[p.Item1], w.City[p.Item2]) / m:0}")));
            TestContext.Out.WriteLine($"longest connection {longestBefore / m:0.0} -> {longestAfter / m:0.0} degrees; world circumference {real.Span:0} -> {w.Span:0} m");
            var bad = new System.Collections.Generic.List<string>();
            for (int a = 0; a < w.City.Length; a++)
                for (int b = a + 1; b < w.City.Length; b++)
                {
                    double need = System.Math.Min(o.MinCitySpacing, real.WrappedDistance(real.City[a], real.City[b]) / m) * 0.85 * m;
                    double got = w.WrappedDistance(w.City[a], w.City[b]);
                    if (got < need) bad.Add($"too close {Net.Names[a]} / {Net.Names[b]} {got:0} m < {need:0} m");
                }
            // Compass order between connected cities is kept where it is clear in reality (8 degrees or more).
            foreach (var (a, b) in pairs)
            {
                if (a == b) continue;
                double rz = real.City[b].Z - real.City[a].Z, rx = real.Unwrap(real.City[a], real.City[b]).X - real.City[a].X;
                double z = w.City[b].Z - w.City[a].Z, x = w.Unwrap(w.City[a], w.City[b]).X - w.City[a].X;
                if (System.Math.Abs(rz) >= 8 * m && System.Math.Sign(z) != System.Math.Sign(rz)) bad.Add($"north/south flipped {Net.Names[a]} - {Net.Names[b]}");
                if (System.Math.Abs(rx) >= 8 * m && System.Math.Sign(x) != System.Math.Sign(rx)) bad.Add($"east/west flipped {Net.Names[a]} - {Net.Names[b]}");
            }
            foreach (var (a, b) in pairs)
                if (w.WrappedDistance(w.City[a], w.City[b]) > real.WrappedDistance(real.City[a], real.City[b]) + 2 * m)   // compass margins may add a little
                    bad.Add($"stretched {Net.Names[a]} - {Net.Names[b]} {w.WrappedDistance(w.City[a], w.City[b]) / m:0.00} > {real.WrappedDistance(real.City[a], real.City[b]) / m:0.00} degrees");
            Assert.That(bad, Is.Empty, string.Join("; ", bad));
            // Regions keep their shape and every linked pair keeps its compass order, so not every link can shrink to
            // LongestConnection; the longest settles near 1.5x.
            Assert.That(longestAfter, Is.LessThan(longestBefore * 0.45));
            Assert.That(longestAfter, Is.LessThanOrEqualTo(o.LongestConnection * 1.7 * m));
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
