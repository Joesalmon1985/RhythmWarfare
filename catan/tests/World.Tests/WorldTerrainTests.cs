using System.Linq;
using CatanOutbreak;
using CatanOutbreak.World;

namespace World.Tests
{
    public class WorldTerrainTests
    {
        static WorldTerrain Make(bool extended, ulong seed = 7)
        {
            var g = new CombinedGame(new CombinedConfig { Players = extended ? 5 : 4, Seed = seed });
            return new WorldTerrain(WorldLayout.For(extended), g.Catan.Board.HexTerrain);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Every_city_and_camp_is_on_dry_level_land(bool extended)
        {
            var t = Make(extended);
            foreach (var c in t.L.City) Assert.That(t.Land(c), Is.GreaterThan(5));
            foreach (var s in t.L.Spot)
            {
                Assert.That(t.Land(s), Is.GreaterThan(2));
                Assert.That(t.GroundAt(s), Is.EqualTo(Ground.Camp));
                Assert.That(t.Height(s), Is.EqualTo(t.CampLevel(s)).Within(0.01));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Each_patch_shows_its_hex_terrain_and_the_open_ocean_is_sea(bool extended)
        {
            var g = new CombinedGame(new CombinedConfig { Players = extended ? 5 : 4, Seed = 7 });
            var t = new WorldTerrain(WorldLayout.For(extended), g.Catan.Board.HexTerrain);
            foreach (var p in t.L.Patches)
                Assert.That(t.GroundAt(p.Centre), Is.EqualTo((Ground)((int)Ground.Hills + (int)g.Catan.Board.HexTerrain[p.Hex])));
            // The open ocean north and south of all the land stays sea.
            double south = t.L.City.Min(c => c.Z) - 130, north = t.L.City.Max(c => c.Z) + 130;
            for (double x = t.L.SeamX; x < t.L.SeamX + t.L.Span; x += 50)
            {
                Assert.That(t.Land(new P2(x, south)), Is.LessThan(0));
                Assert.That(t.Land(new P2(x, north)), Is.LessThan(0));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Every_link_and_trail_can_be_walked_on_dry_land(bool extended)
        {
            var t = Make(extended);
            var net = Outbreak.Core.Network.World;
            Assert.That(t.L.Routes.Count(r => r.Link), Is.EqualTo(net.LinkCount));
            Assert.That(t.L.Routes.Count(r => !r.Link), Is.EqualTo(t.L.Trails.Count(x => !x.InsideDistrict)));
            int samples = 0;
            foreach (var r in t.L.Routes)
            {
                int n = (int)System.Math.Ceiling(r.Length);
                for (int i = 0; i <= n; i++)
                {
                    var p = r.A + (r.B - r.A) * ((double)i / n);
                    Assert.That(t.Land(p), Is.GreaterThanOrEqualTo(WorldTerrain.RouteDry - 1e-9), $"route {(r.Link ? "link" : "trail")} {r.From}-{r.To} at {i} m");
                    Assert.That(t.Height(p), Is.GreaterThan(0.3), "above the sea");
                    samples++;
                }
            }
            TestContext.Out.WriteLine($"{t.L.Routes.Count} routes, {samples} points checked, all on dry land");
        }

        [Test]
        public void The_world_wraps_east_west_without_a_seam()
        {
            var t = Make(false);
            double span = t.L.Span;
            for (double z = -600; z <= 800; z += 37)
                for (double x = t.L.SeamX - 30; x < t.L.SeamX + 30; x += 7)
                {
                    var p = new P2(x, z);
                    Assert.That(t.Land(p), Is.EqualTo(t.Land(new P2(x + span, z))).Within(1e-9));
                    Assert.That(t.Height(p), Is.EqualTo(t.Height(new P2(x - span, z))).Within(1e-9));
                }
            // Continuity across the seam: neighbouring points 0.5 m apart differ little.
            for (double z = -600; z <= 800; z += 13)
            {
                double a = t.Height(new P2(t.L.SeamX - 0.25, z)), b = t.Height(new P2(t.L.SeamX + 0.25, z));
                Assert.That(System.Math.Abs(a - b), Is.LessThan(0.3), $"z {z}");
            }
        }

        /// <summary>WORLD_DUMP=&lt;folder&gt;: writes a ground map (PPM) for each board, for looking at.</summary>
        [Test]
        public void DumpGround()
        {
            var dir = System.Environment.GetEnvironmentVariable("WORLD_DUMP");
            if (string.IsNullOrEmpty(dir)) Assert.Pass("WORLD_DUMP not set");
            var col = new (byte, byte, byte)[] { (40, 70, 120), (220, 205, 150), (180, 95, 60), (35, 100, 45), (150, 205, 100), (230, 200, 80),
                (125, 125, 135), (205, 180, 130), (200, 205, 195), (110, 160, 80), (165, 170, 100), (60, 130, 60), (120, 85, 50), (225, 195, 125) };
            foreach (bool ext in new[] { false, true })
            {
                var t = Make(ext);
                double minX = t.L.City.Min(c => c.X) - 120, maxX = t.L.City.Max(c => c.X) + 120, minZ = t.L.City.Min(c => c.Z) - 120, maxZ = t.L.City.Max(c => c.Z) + 120;
                double px = 1.6; int w = (int)((maxX - minX) / px), h = (int)((maxZ - minZ) / px);
                var bytes = new byte[w * h * 3];
                System.Threading.Tasks.Parallel.For(0, h, y =>
                {
                    for (int x = 0; x < w; x++)
                    {
                        var p = new P2(minX + x * px, maxZ - y * px);
                        var (r, gg, b) = col[(int)t.GroundAt(p)];
                        double sh = 0.75 + 0.05 * t.Height(p);
                        int i = (y * w + x) * 3;
                        bytes[i] = (byte)System.Math.Min(255, r * sh); bytes[i + 1] = (byte)System.Math.Min(255, gg * sh); bytes[i + 2] = (byte)System.Math.Min(255, b * sh);
                    }
                });
                using var f = System.IO.File.Create(System.IO.Path.Combine(dir, ext ? "ground_extended.ppm" : "ground_base.ppm"));
                var head = System.Text.Encoding.ASCII.GetBytes($"P6 {w} {h} 255\n");
                f.Write(head, 0, head.Length); f.Write(bytes, 0, bytes.Length);
            }
        }
    }
}
