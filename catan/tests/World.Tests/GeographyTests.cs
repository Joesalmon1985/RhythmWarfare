using CatanOutbreak.World;
using Outbreak.Core;

namespace World.Tests
{
    /// <summary>The geography of the three-game world (docs/world/WORLD_V2_DESIGN.md, P2), checked on the map raster alone.</summary>
    public class GeographyTests
    {
        private static Geography G => Geography.Default;

        [Test]
        public void Exactly_the_97_Outbreak_links_are_walkable_and_nothing_else_joins()
        {
            var g = G; var rep = g.Topology();
            Assert.That(g.N, Is.EqualTo(48)); Assert.That(g.L, Is.EqualTo(97));
            Assert.That(rep.Found.Select(f => f.Link).OrderBy(x => x), Is.EqualTo(Enumerable.Range(0, 97)), "every link walkable from one district to the other");
            Assert.That(rep.PathTouches, Is.Zero, "two paths touch outside their crossing");
            Assert.That(rep.WrongDistrict, Is.Zero, "a path touches a district it does not serve");
            Assert.That(rep.DistrictTouches, Is.Empty, "two districts' ground touches");
            Assert.That(rep.Stray, Is.Zero, "path ground cut off from its own path");
            Assert.That(rep.Valid(97), Is.True);
        }

        [Test]
        public void Walking_lengths_are_close_and_crossings_stay_few_and_clear_of_districts()
        {
            var g = G; var rep = g.Topology();
            var walk = rep.Found.Select(f => f.Walk + 2 * g.Options.DistrictRadius).ToArray();   // village centre to village centre
            double mean = walk.Average(), spread = Math.Sqrt(walk.Select(x => (x - mean) * (x - mean)).Average()) / mean;
            TestContext.Out.WriteLine($"walk {walk.Min():0}-{walk.Max():0} m, mean {mean:0}, spread {spread:0.00}; arches {g.PathCrossings.Count}; map {g.W * g.Cell:0} x {g.H * g.Cell:0} m");
            Assert.That(spread, Is.LessThan(0.30));
            Assert.That(g.PathCrossings.Count, Is.LessThanOrEqualTo(55));
            foreach (var x in g.PathCrossings)
                for (int c = 0; c < g.N; c++)
                    Assert.That(P2.Distance(x.At, g.Centre[c]), Is.GreaterThan(g.Options.DistrictRadius + g.Options.CrossingRadius), $"arch at {x.At} too near {Network.World.Names[c]}");
        }

        [Test]
        public void Every_region_between_paths_is_a_barrier_and_the_sea_surrounds_the_island()
        {
            var g = G;
            Assert.That(g.Regions[0], Is.EqualTo(RegionKind.Ocean));
            Assert.That(g.Regions.Skip(1).All(r => r != RegionKind.Ocean));
            for (int k = 0; k < g.Map.Length; k++)
                if (!Geography.Walkable(g.Map[k])) Assert.That(g.Owner[k], Is.GreaterThanOrEqualTo(0));
            // the map's border is sea
            for (int x = 0; x < g.W; x++) { Assert.That(g.Map[g.Index(x, 0)], Is.EqualTo(GeoGround.Ocean)); Assert.That(g.Map[g.Index(x, g.H - 1)], Is.EqualTo(GeoGround.Ocean)); }
        }

        [Test]
        public void Baked_district_centres_are_the_default_layout()
        {
            Assert.That(GeographyData.Centres.Length, Is.EqualTo(96), "regenerate with the explicit test Bake");
            var fresh = new Geography(new GeoOptions());
            for (int c = 0; c < 48; c++)
            {
                Assert.That(fresh.Centre[c].X, Is.EqualTo(G.Centre[c].X).Within(1e-9));
                Assert.That(fresh.Centre[c].Z, Is.EqualTo(G.Centre[c].Z).Within(1e-9));
            }
        }

        [Test, Explicit("writes src/World.Layout/GeographyData.cs")]
        public void Bake()
        {
            var g = new Geography(new GeoOptions());
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(dir, "Catan.slnx"))) dir = Path.GetDirectoryName(dir);
            File.WriteAllText(Path.Combine(dir, "src", "World.Layout", "GeographyData.cs"), g.BakedSource());
        }
    }
}
