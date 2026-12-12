using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using Trio;

namespace World.Tests
{
    /// <summary>Roads over the trails, the goods ledger and the moments of a three-game match (WORLD_V2_DESIGN.md, P4).</summary>
    public class WorldRoadsTests
    {
        private static TrioRunner Runner(int players, ulong seed) =>
            TrioRunner.Create(new TrioConfig { Players = players, Seed = seed }.WithMatchRules(3), Enumerable.Range(0, players).Select(_ => "pragmatic"));

        private static WorldPlan Plan(TrioGame g) => new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);

        [TestCase(4, 61UL)]
        [TestCase(6, 62UL)]
        public void Every_road_follows_existing_trails_from_its_district_to_the_other(int players, ulong seed)
        {
            var g = Runner(players, seed).Game; var plan = Plan(g); var geo = plan.Geo; var map = g.Combined.Map; var topo = g.Catan.Topo;
            var net = Network.World;
            int maxHops = 0;
            for (int e = 0; e < topo.EdgeCount; e++)
            {
                int a = map.DistrictOfVertex[topo.EdgeA[e]], b = map.DistrictOfVertex[topo.EdgeB[e]];
                var links = plan.EdgeLinks[e];
                if (a == b) { Assert.That(links, Is.Empty); continue; }
                if (net.Linked(a, b)) Assert.That(links.Length, Is.EqualTo(1), $"edge {e}: linked districts use their own trail");
                int at = a;
                foreach (int li in links)
                {
                    Assert.That(geo.LinkA[li] == at || geo.LinkB[li] == at, Is.True, $"edge {e}: link {li} does not continue from district {at}");
                    at = geo.LinkA[li] == at ? geo.LinkB[li] : geo.LinkA[li];
                }
                Assert.That(at, Is.EqualTo(b));
                maxHops = Math.Max(maxHops, links.Length);
                var route = plan.Route(e);
                Assert.That(route[0], Is.EqualTo(plan.Site[topo.EdgeA[e]])); Assert.That(route[^1], Is.EqualTo(plan.Site[topo.EdgeB[e]]));
                // the road stays on walkable ground (its lane is within the trail's width; allow one raster cell)
                for (int k = 1; k + 1 < route.Count; k++)
                {
                    var p = route[k]; bool ok = false;
                    for (int dz = -1; dz <= 1 && !ok; dz++) for (int dx = -1; dx <= 1 && !ok; dx++)
                        ok = Geography.Walkable(geo.At(new P2(p.X + dx * geo.Cell * 1.5, p.Z + dz * geo.Cell * 1.5)));
                    Assert.That(ok, Is.True, $"edge {e} point {k} at {p} is off the trails ({geo.At(p)})");
                }
            }
            TestContext.Out.WriteLine($"{players}p: longest road route {maxHops} trails");
        }

        [Test]
        public void Roads_never_add_a_way_the_walkable_ground_is_the_geography_alone()
        {
            // the world's walkable network is fixed by the geography: building roads changes no raster cell, and every
            // road's route uses only the 97 links, so the set of district pairs one step apart stays the Outbreak network
            var r = Runner(4, 63);
            for (int i = 0; i < 3000 && r.Step(); i++) { }
            var plan = Plan(r.Game); var geo = plan.Geo;
            var pairs = new HashSet<(int, int)>();
            for (int e = 0; e < r.Game.Catan.Topo.EdgeCount; e++)
                if (r.Game.Catan.EdgeOwner[e] >= 0)
                    foreach (int li in plan.EdgeLinks[e]) pairs.Add((Math.Min(geo.LinkA[li], geo.LinkB[li]), Math.Max(geo.LinkA[li], geo.LinkB[li])));
            foreach (var (a, b) in pairs) Assert.That(Network.World.Linked(a, b), Is.True);
            Assert.That(geo.Topology().Valid(97), Is.True);
        }

        [Test]
        public void A_road_is_roadworks_until_both_ends_join_the_owners_network()
        {
            var r = Runner(4, 64);
            int works = 0, done = 0;
            for (int i = 0; i < 4000 && r.Step(); i++)
            {
                if (i % 200 != 0) continue;
                var cat = r.Game.Catan;
                for (int e = 0; e < cat.Topo.EdgeCount; e++)
                {
                    int p = cat.EdgeOwner[e]; if (p < 0) continue;
                    bool Joined(int v) => cat.VertexOwner[v] == p || cat.Topo.VertexEdges[v].Any(f => f != e && cat.EdgeOwner[f] == p);
                    bool expect = Joined(cat.Topo.EdgeA[e]) && Joined(cat.Topo.EdgeB[e]);
                    Assert.That(TrioPieces.RoadComplete(cat, e), Is.EqualTo(expect));
                    if (expect) done++; else works++;
                }
            }
            Assert.That(done, Is.GreaterThan(0)); Assert.That(works, Is.GreaterThan(0));
        }

        [TestCase(3, 71UL)]
        [TestCase(4, 74UL)]
        [TestCase(5, 72UL)]
        [TestCase(6, 75UL)]
        public void Over_a_whole_match_the_ledger_matches_every_hand_and_every_build_has_its_moment(int players, ulong seed)
        {
            var r = Runner(players, seed);
            var story = new WorldStory(Plan(r.Game));
            story.Reset(r.Game);
            int builds = 0, constructs = 0, caravans = 0, porters = 0, catanGames = r.Game.CatanGamesStarted;
            var kinds = new Dictionary<MomentKind, int>();
            int lastSettle = CountBuildings(r.Game);
            while (r.Step())
            {
                var ms = story.Step(r.Game);
                foreach (var m in ms) kinds[m.Kind] = kinds.GetValueOrDefault(m.Kind) + 1;
                constructs += ms.Count(m => m.Kind == MomentKind.Construct && !m.Key.StartsWith("road"));
                caravans += ms.Count(m => m.Kind == MomentKind.Caravan);
                porters += ms.Count(m => m.Kind == MomentKind.Porter);
                foreach (var m in ms.Where(m => m.Line != null && m.Kind != MomentKind.Teleport))   // a teleport rite is the one moment that jumps
                    for (int k = 0; k + 1 < m.Line.Count; k++) Assert.That(P2.Distance(m.Line[k], m.Line[k + 1]), Is.LessThan(geoStep), $"{m} jumps");
                if (r.Game.CatanGamesStarted != catanGames) { catanGames = r.Game.CatanGamesStarted; lastSettle = CountBuildings(r.Game); continue; }
                int now = CountBuildings(r.Game);
                if (now > lastSettle) builds += now - lastSettle;
                lastSettle = now;
                Assert.That(story.Goods.Corrections, Is.Zero, string.Join("; ", story.Goods.CorrectionNotes));
            }
            TestContext.Out.WriteLine($"{players}p: {r.Game.CatanGamesStarted} CATAN games, " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            Assert.That(constructs, Is.GreaterThanOrEqualTo(builds), "every new settlement or city has a construction moment");
            Assert.That(porters, Is.GreaterThan(0));
        }

        /// <summary>The v4 replay set (out/replays/trio_v4_2026-12-12, git-ignored: made by its make.sh), matches with
        /// several CATAN games: the ledger stays equal to every hand across the resets.</summary>
        [Test]
        public void Ledger_holds_across_CATAN_resets_in_the_v4_replays()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(dir, "Catan.slnx"))) dir = Path.GetDirectoryName(dir);
            dir = Path.Combine(dir, "out", "replays", "trio_v4_2026-12-12");
            if (!Directory.Exists(dir)) Assert.Ignore("v4 replays not made (out/replays/trio_v4_2026-12-12/make.sh)");
            int resets = 0;
            var only = Environment.GetEnvironmentVariable("LEDGER_FILE");
            foreach (var f in Directory.GetFiles(dir, "*.replay").OrderBy(x => x).Where(x => only == null || x.Contains(only)).Take(only == null ? 8 : 99))
            {
                var rep = TrioReplay.Parse(File.ReadAllText(f));
                var r = new TrioRunner(rep.Config, Enumerable.Range(0, rep.Config.Players).Select(_ => TrioPolicyFactory.Create("random")).ToArray());
                var story = new WorldStory(Plan(r.Game)); story.Reset(r.Game);
                int games = r.Game.CatanGamesStarted;
                foreach (var a in rep.Actions)
                {
                    int t0 = r.Game.Log.Count, c0 = r.Game.Catan.Log.Count; var cat0 = r.Game.Catan;
                    Assert.That(r.ApplyExternal(a), Is.True);
                    story.Step(r.Game);
                    string what() => $" after {a}: trio " + string.Join(", ", r.Game.Log.Skip(t0)) + " | catan " + string.Join(", ", ReferenceEquals(cat0, r.Game.Catan) ? r.Game.Catan.Log.Skip(c0) : r.Game.Catan.Log);
                    Assert.That(story.Goods.Corrections, Is.Zero, () => Path.GetFileName(f) + ": " + string.Join("; ", story.Goods.CorrectionNotes) + what());
                }
                resets += r.Game.CatanGamesStarted - games;
            }
            TestContext.Out.WriteLine($"CATAN resets crossed: {resets}");
            Assert.That(resets, Is.GreaterThan(0));
        }

        private const double geoStep = 60;   // no straight piece of a walking line is longer than this (trails are drawn in short pieces)

        private static int CountBuildings(TrioGame g)
        {
            int n = 0; var c = g.Catan;
            for (int v = 0; v < c.Topo.VertexCount; v++) if (c.VertexOwner[v] >= 0) n += c.VertexCity[v] ? 2 : 1;
            return n;
        }

        [Test]
        public void Reset_after_a_rewind_catches_up_silently_and_agrees_with_a_story_kept_step_by_step()
        {
            var r = Runner(4, 73);
            var plan = Plan(r.Game);
            var kept = new WorldStory(plan); kept.Reset(r.Game);
            for (int i = 0; i < 2000 && r.Step(); i++) kept.Step(r.Game);
            var fresh = new WorldStory(plan);
            fresh.Reset(r.Game);
            Assert.That(fresh.Objects.Keys.OrderBy(k => k), Is.EqualTo(kept.Objects.Keys.OrderBy(k => k)));
            Assert.That(fresh.Step(r.Game), Is.Empty, "nothing happened since");
            for (int p = 0; p < 4; p++)
                for (int res = 0; res < Res.Count; res++)
                    Assert.That(fresh.Goods.Total(p, res), Is.EqualTo(kept.Goods.Total(p, res)));
        }
    }
}
