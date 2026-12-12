using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Trio;

namespace World.Tests
{
    /// <summary>The CATAN board laid over the geography and the settlements built from it (WORLD_V2_DESIGN.md, P3).</summary>
    public class WorldPlanTests
    {
        private static TrioRunner Played(int players, ulong seed, int steps)
        {
            var cfg = new TrioConfig { Players = players, Seed = seed };
            var r = TrioRunner.Create(cfg, Enumerable.Range(0, players).Select(_ => "pragmatic"));
            for (int i = 0; i < steps && r.Step(); i++) { }
            return r;
        }

        private static WorldPlan Plan(TrioGame g) => new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);

        [Test]
        public void Pips_follow_the_brief()
        {
            Assert.That(new[] { 2, 3, 4, 5, 6, 8, 9, 10, 11, 12 }.Select(WorldPlan.Pips), Is.EqualTo(new[] { 1, 2, 3, 4, 5, 5, 4, 3, 2, 1 }));
            Assert.That(WorldPlan.Pips(0), Is.Zero, "desert");
            Assert.That(WorldPlan.ProductionBuildings(6, false), Is.EqualTo(5));
            Assert.That(WorldPlan.ProductionBuildings(6, true), Is.EqualTo(10));
            Assert.That(WorldPlan.ProductionBuildings(12, true), Is.EqualTo(2));
        }

        [TestCase(4, 11UL)]
        [TestCase(6, 12UL)]
        public void Every_hex_appears_in_each_of_its_districts_inside_district_ground_and_off_the_paths(int players, ulong seed)
        {
            var g = Played(players, seed, 0).Game;
            var plan = Plan(g); var geo = plan.Geo; var map = g.Combined.Map;
            for (int c = 0; c < geo.N; c++)
            {
                var hexes = map.Vertices[c].SelectMany(v => g.Catan.Topo.VertexHexes[v]).Distinct().OrderBy(h => h);
                Assert.That(plan.PatchesOfDistrict[c].Select(i => plan.Patches[i].Hex).OrderBy(h => h), Is.EqualTo(hexes), $"district {c}");
            }
            foreach (var p in plan.Patches)
            {
                Assert.That(p.A1, Is.GreaterThan(p.A0));
                for (double s = 0.05; s < 1; s += 0.15)
                    for (double t = 0.05; t < 1; t += 0.3)
                    {
                        var at = plan.PatchPoint(p, s, t);
                        int k = geo.CellAt(at);
                        // district ground of this district, or one of its own trails crossing the field
                        bool own = geo.Map[k] == GeoGround.District && geo.Owner[k] == p.District
                                   || geo.Map[k] == GeoGround.Path && (geo.LinkA[geo.Owner[k]] == p.District || geo.LinkB[geo.Owner[k]] == p.District);
                        Assert.That(own, Is.True, $"patch of hex {p.Hex} in district {p.District} at {at} is on {geo.Map[k]} of {geo.Owner[k]}");
                    }
            }
            // patches of one district do not overlap
            for (int c = 0; c < geo.N; c++)
            {
                var ps = plan.PatchesOfDistrict[c].Select(i => plan.Patches[i]).OrderBy(p => p.A0).ToArray();
                for (int i = 0; i + 1 < ps.Length; i++) Assert.That(ps[i + 1].A0, Is.GreaterThanOrEqualTo(ps[i].A1 - 1e-9), $"district {c}");
                if (ps.Length > 1) Assert.That(ps[0].A0 + 2 * Math.PI, Is.GreaterThanOrEqualTo(ps[^1].A1 - 1e-9), $"district {c} wraps");
            }
        }

        [Test]
        public void Settlement_sites_stand_in_their_district_clearing_and_apart()
        {
            var g = Played(4, 21, 0).Game;
            var plan = Plan(g); var geo = plan.Geo;
            for (int v = 0; v < g.Catan.Topo.VertexCount; v++)
            {
                int c = g.Combined.Map.DistrictOfVertex[v];
                Assert.That(P2.Distance(plan.Site[v], geo.Centre[c]), Is.LessThan(geo.Options.ClearingRadius), $"vertex {v}");
            }
            for (int c = 0; c < geo.N; c++)
            {
                var vs = g.Combined.Map.Vertices[c];
                if (vs.Length == 2) Assert.That(P2.Distance(plan.Site[vs[0]], plan.Site[vs[1]]), Is.GreaterThan(10));
            }
        }

        [TestCase(3, 31UL)]
        [TestCase(4, 32UL)]
        [TestCase(6, 33UL)]
        public void Settlements_and_cities_get_one_production_building_per_pip_doubled_for_a_city(int players, ulong seed)
        {
            var r = Played(players, seed, 2500);
            var g = r.Game; var cat = g.Catan;
            var plan = Plan(g);
            var objs = TrioPieces.From(g, plan);
            Assert.That(objs.Select(o => o.Key).Distinct().Count(), Is.EqualTo(objs.Count), "keys unique");
            int halls = 0, cities = 0;
            for (int v = 0; v < cat.Topo.VertexCount; v++)
            {
                if (cat.VertexOwner[v] < 0) { Assert.That(objs.Any(o => o.Key.EndsWith(" v" + v) || o.Key.StartsWith($"prod v{v} ")), Is.False); continue; }
                bool city = cat.VertexCity[v];
                if (city) cities++; else halls++;
                Assert.That(objs.Count(o => o.Kind == (city ? ObjectKind.CityHall : ObjectKind.Hall) && o.Key.EndsWith(" v" + v)), Is.EqualTo(1));
                foreach (int h in cat.Topo.VertexHexes[v])
                {
                    var prod = objs.Where(o => o.Kind == ObjectKind.Production && o.Key.StartsWith($"prod v{v} h{h} ")).ToList();
                    Assert.That(prod.Count, Is.EqualTo(WorldPlan.ProductionBuildings(cat.Board.HexNumber[h], city)), $"vertex {v} hex {h} number {cat.Board.HexNumber[h]}");
                    Assert.That(prod.All(o => o.Owner == cat.VertexOwner[v] && o.Variant == Res.Produces(cat.Board.HexTerrain[h])));
                    int pi = plan.PatchOf(g.Combined.Map.DistrictOfVertex[v], h);
                    Assert.That(pi, Is.GreaterThanOrEqualTo(0));
                }
            }
            Assert.That(halls + cities, Is.GreaterThan(0));
            TestContext.Out.WriteLine($"{players}p: {halls} settlements, {cities} cities, {objs.Count(o => o.Kind == ObjectKind.Production)} production buildings");
        }

        [Test]
        public void Production_buildings_never_share_a_place()
        {
            var g = Played(6, 41, 4000).Game;
            var objs = TrioPieces.From(g, Plan(g)).Where(o => o.Kind == ObjectKind.Production).ToList();
            for (int i = 0; i < objs.Count; i++)
                for (int j = i + 1; j < objs.Count; j++)
                    Assert.That(P2.Distance(objs[i].At, objs[j].At), Is.GreaterThan(1.55), $"{objs[i]} / {objs[j]}");
        }

        [Test]
        public void Objects_are_a_function_of_the_state()
        {
            var r = Played(4, 51, 1500);
            var a = TrioPieces.From(r.Game, Plan(r.Game)).Select(o => o.ToString()).ToList();
            var r2 = new TrioRunner(r.Game.Config, Enumerable.Range(0, 4).Select(_ => TrioPolicyFactory.Create("random")).ToArray());
            foreach (var act in r.Actions) Assert.That(r2.ApplyExternal(act), Is.True);
            var b = TrioPieces.From(r2.Game, Plan(r2.Game)).Select(o => o.ToString()).ToList();
            Assert.That(b, Is.EqualTo(a));
        }
    }
}

namespace World.Tests
{
    public class WorldMapPicture
    {
        /// <summary>Writes the geography with terrain patches and settlements as raw RGB (MAP_OUT=folder; 1 pixel = 1 m),
        /// for a PNG made outside the test (docs/world/geography.png).</summary>
        [Test, Explicit("writes a picture")]
        public void Picture()
        {
            string dir = Environment.GetEnvironmentVariable("MAP_OUT") ?? TestContext.CurrentContext.WorkDirectory;
            var r = TrioRunner.Create(new TrioConfig { Players = 4, Seed = 32 }, Enumerable.Range(0, 4).Select(_ => "pragmatic"));
            for (int i = 0; i < 1500 && r.Step(); i++) { }
            var g = r.Game; var plan = new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board); var geo = plan.Geo;
            int w = (int)(geo.W * geo.Cell), h = (int)(geo.H * geo.Cell);
            var px = new byte[w * h * 3];
            void Set(int x, int y, (int r, int g, int b) c) { if (x < 0 || y < 0 || x >= w || y >= h) return; int k = ((h - 1 - y) * w + x) * 3; px[k] = (byte)c.r; px[k + 1] = (byte)c.g; px[k + 2] = (byte)c.b; }
            (int, int, int) Ground(GeoGround gg, int owner) => gg switch
            {
                GeoGround.Ocean => (40, 80, 140), GeoGround.Coast => (220, 205, 160), GeoGround.Path => (150, 110, 70),
                GeoGround.Clearing => (200, 190, 170), GeoGround.District => (120, 160, 90),
                _ => geo.Regions[owner] switch { RegionKind.Lake => (70, 130, 190), RegionKind.Canyon => (170, 90, 60), _ => (110, 105, 100) },
            };
            var terrain = new[] { (190, 90, 60), (40, 110, 50), (150, 210, 110), (230, 200, 80), (130, 130, 140), (225, 210, 160) };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var at = new P2(geo.X0 + x + 0.5, geo.Z0 + y + 0.5);
                    int k = geo.CellAt(at);
                    var col = Ground(geo.Map[k], geo.Owner[k]);
                    if (geo.Map[k] == GeoGround.District)
                    {
                        int c = geo.Owner[k];
                        double a = Math.Atan2(at.Z - geo.Centre[c].Z, at.X - geo.Centre[c].X), rr = P2.Distance(at, geo.Centre[c]);
                        foreach (int pi in plan.PatchesOfDistrict[c])
                        {
                            var p = plan.Patches[pi];
                            double aa = a; while (aa < p.A0) aa += 2 * Math.PI; while (aa > p.A0 + 2 * Math.PI) aa -= 2 * Math.PI;
                            if (aa <= p.A1 && rr >= p.R0 && rr <= p.R1) col = terrain[(int)g.Catan.Board.HexTerrain[p.Hex]];
                        }
                    }
                    Set(x, y, col);
                }
            var players = new[] { (220, 40, 40), (40, 90, 230), (245, 245, 245), (240, 140, 20), (40, 180, 60), (130, 60, 30) };
            var strains = new[] { (60, 140, 240), (240, 215, 40), (20, 20, 20), (230, 40, 40) };
            foreach (var o in TrioPieces.From(g, plan))
            {
                if (o.Kind == ObjectKind.Corruption || o.Kind == ObjectKind.Ward) continue;
                if (o.Kind == ObjectKind.Road)
                {
                    foreach (var q in plan.Route(o.Variant)) Set((int)(q.X - geo.X0), (int)(q.Z - geo.Z0), players[o.Owner]);
                    continue;
                }
                int size = o.Kind == ObjectKind.Production || o.Kind == ObjectKind.Demon || o.Kind == ObjectKind.Shaman ? 1
                         : o.Kind == ObjectKind.Hall || o.Kind == ObjectKind.CradleBuilding || o.Kind == ObjectKind.LeaderStatue ? 2
                         : o.Kind == ObjectKind.Palace || o.Kind == ObjectKind.Monument ? 4 : 3;
                var col = o.Kind == ObjectKind.Demon ? strains[o.Variant % 4] : o.Owner >= 0 ? players[o.Owner] : (240, 240, 240);
                int cx = (int)(o.At.X - geo.X0), cy = (int)(o.At.Z - geo.Z0);
                for (int dy = -size; dy <= size; dy++) for (int dx = -size; dx <= size; dx++) Set(cx + dx, cy + dy, o.Kind == ObjectKind.Production && dx * dx + dy * dy == 0 ? (0, 0, 0) : col);
            }
            File.WriteAllBytes(Path.Combine(dir, "geography.rgb"), px);
            File.WriteAllText(Path.Combine(dir, "geography.size"), $"{w} {h}");
        }
    }
}
