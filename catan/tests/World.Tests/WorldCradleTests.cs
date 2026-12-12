using CatanOutbreak;
using CatanOutbreak.World;
using Trio;

namespace World.Tests
{
    /// <summary>Cradle capitals, ruins and resets (WORLD_V2_DESIGN.md, P6 and P7).</summary>
    public class WorldCradleTests
    {
        private static WorldPlan Plan(TrioGame g) => new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);

        private static string Root()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(dir, "Catan.slnx"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        private static IEnumerable<string> V4Replays()
        {
            var dir = Path.Combine(Root(), "out", "replays", "trio_v4_2026-12-12");
            if (!Directory.Exists(dir)) Assert.Ignore("v4 replays not made (out/replays/trio_v4_2026-12-12/make.sh)");
            return Directory.GetFiles(dir, "*.replay").OrderBy(x => x);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void A_capital_beside_any_settlement_has_all_its_places_off_the_walkable_ground(bool extended)
        {
            var g = new TrioGame(new TrioConfig { Players = extended ? 6 : 4, Seed = 91 });
            var plan = Plan(g); var geo = plan.Geo;
            int fewest = int.MaxValue;
            for (int v = 0; v < g.Catan.Topo.VertexCount; v++)
            {
                var anchors = new[] { v };
                var slots = plan.Capitals(anchors)[0];
                fewest = Math.Min(fewest, slots.Count);
                Assert.That(slots.Count, Is.EqualTo(WorldPlan.CapitalSlots), $"vertex {v}");
                foreach (var q in slots)
                {
                    Assert.That(plan.CapitalGround(q), Is.True);
                    Assert.That(Geography.Walkable(geo.At(q)), Is.False);
                }
                // the palace is near its settlement
                Assert.That(P2.Distance(slots[0], plan.Site[v]), Is.LessThan(geo.Options.DistrictRadius + 40), $"vertex {v}");
            }
        }

        [Test]
        public void Capitals_of_a_match_never_share_ground()
        {
            foreach (var f in V4Replays().Take(6))
            {
                var rep = TrioReplay.Parse(File.ReadAllText(f));
                var h = WorldHistory.Replay(rep.Config, rep.Actions, rep.Actions.Count);
                var g = new TrioGame(rep.Config);
                var caps = Plan(g).Capitals(h.Anchor);
                for (int a = 0; a < caps.Length; a++)
                    for (int b = a + 1; b < caps.Length; b++)
                        foreach (var x in caps[a]) foreach (var y in caps[b])
                            Assert.That(P2.Distance(x, y), Is.GreaterThanOrEqualTo(WorldPlan.CapitalSpacing * 2 - 1e-9), Path.GetFileName(f));
            }
        }

        [Test]
        public void Every_Cradle_card_built_is_a_building_and_monuments_leaders_garrisons_follow_the_cities()
        {
            int checkedSteps = 0, resets = 0;
            foreach (var f in V4Replays().Take(5))
            {
                var rep = TrioReplay.Parse(File.ReadAllText(f));
                var g = new TrioGame(rep.Config); var plan = Plan(g);
                var h = new WorldHistory(g.N); h.Observe(g);
                int games = 1;
                var keptCapital = new Dictionary<string, P2>();
                for (int i = 0; i < rep.Actions.Count; i++)
                {
                    Assert.That(g.Apply(rep.Actions[i]), Is.True);
                    h.Observe(g);
                    bool reset = g.CatanGamesStarted != games;
                    if (i % 97 != 0 && !reset && i != rep.Actions.Count - 1) continue;
                    var objs = TrioPieces.From(g, plan, h);
                    Assert.That(objs.Select(o => o.Key).Distinct().Count(), Is.EqualTo(objs.Count));
                    for (int p = 0; p < g.N; p++)
                    {
                        if (h.Anchor[p] < 0) continue;
                        var city = g.Cradle.Cities[p];
                        var built = objs.Where(o => o.Kind == ObjectKind.CradleBuilding && o.Owner == p).Select(o => o.Extra).OrderBy(x => x).ToList();
                        Assert.That(built, Is.EqualTo(city.Built.OrderBy(x => x).ToList()), $"{Path.GetFileName(f)} step {i} P{p + 1}");
                        Assert.That(objs.Where(o => o.Kind == ObjectKind.LeaderStatue && o.Owner == p).Select(o => o.Variant), Is.EquivalentTo(city.Leaders));
                        var palace = objs.Single(o => o.Kind == ObjectKind.Palace && o.Owner == p);
                        Assert.That(palace.Variant, Is.EqualTo(g.Cradle.IsOver ? 4 : Math.Max(1, g.Cradle.Era)));
                        if (city.Monument >= 0) Assert.That(objs.Single(o => o.Kind == ObjectKind.Monument && o.Owner == p).State, Is.EqualTo(city.Stages));
                        var gar = objs.Single(o => o.Kind == ObjectKind.Garrison && o.Owner == p);
                        Assert.That((gar.State, gar.Variant, gar.Extra), Is.EqualTo((city.Shields, city.Victories, city.Defeats)));
                        Assert.That(objs.Single(o => o.Kind == ObjectKind.Treasury && o.Owner == p).State, Is.EqualTo(city.Coins));
                        // the capital never moves (it persists across CATAN resets)
                        if (keptCapital.TryGetValue("p" + p, out var at)) Assert.That(palace.At, Is.EqualTo(at));
                        keptCapital["p" + p] = palace.At;
                    }
                    if (reset)
                    {
                        resets++; games = g.CatanGamesStarted;
                        // no roads survive a reset; every lost building of the old game is a ruin unless built over
                        Assert.That(objs.Count(o => o.Kind == ObjectKind.Road), Is.Zero);
                        Assert.That(objs.Count(o => o.Kind == ObjectKind.Ruin), Is.GreaterThan(0));
                        foreach (var ru in objs.Where(o => o.Kind == ObjectKind.Ruin)) Assert.That(g.Catan.VertexOwner[ru.Variant], Is.EqualTo(-1));
                    }
                    checkedSteps++;
                }
            }
            TestContext.Out.WriteLine($"checked {checkedSteps} states, {resets} resets");
            Assert.That(resets, Is.GreaterThan(0));
        }

        [Test]
        public void Cradle_events_have_their_moments()
        {
            var f = V4Replays().First(x => x.Contains("02_"));
            var rep = TrioReplay.Parse(File.ReadAllText(f));
            var r = new TrioRunner(rep.Config, Enumerable.Range(0, rep.Config.Players).Select(_ => TrioPolicyFactory.Create("random")).ToArray());
            var story = new WorldStory(Plan(r.Game)); story.Reset(r.Game);
            var kinds = new Dictionary<MomentKind, int>();
            foreach (var a in rep.Actions)
            {
                Assert.That(r.ApplyExternal(a), Is.True);
                foreach (var m in story.Step(r.Game)) kinds[m.Kind] = kinds.GetValueOrDefault(m.Kind) + 1;
                Assert.That(story.Goods.Corrections, Is.Zero);
            }
            var log = r.Game.Cradle.Log;
            TestContext.Out.WriteLine(string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            int clashes = log.Count(e => e.Type == Cradle.Core.CEventType.Conflict && (e.B > 0 || e.B == 0 && e.Player < e.A));
            Assert.That(kinds.GetValueOrDefault(MomentKind.MilitaryClash), Is.EqualTo(clashes));
            Assert.That(kinds.GetValueOrDefault(MomentKind.Breakthrough), Is.EqualTo(log.Count(e => e.Type == Cradle.Core.CEventType.ScienceSet)));
            Assert.That(kinds.GetValueOrDefault(MomentKind.Reset), Is.EqualTo(r.Game.CatanGamesStarted - 1));
            Assert.That(kinds.GetValueOrDefault(MomentKind.IndustryCart), Is.GreaterThan(0));
        }
    }
}
