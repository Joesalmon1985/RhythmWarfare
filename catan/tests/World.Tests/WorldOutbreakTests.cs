using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using Trio;

namespace World.Tests
{
    /// <summary>Shamans, demons, sanctuaries and their moments (WORLD_V2_DESIGN.md, P5).</summary>
    public class WorldOutbreakTests
    {
        private static TrioRunner Runner(int players, ulong seed) =>
            TrioRunner.Create(new TrioConfig { Players = players, Seed = seed }.WithMatchRules(3), Enumerable.Range(0, players).Select(_ => "pragmatic"));

        private static WorldPlan Plan(TrioGame g) => new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);

        [TestCase(3, 81UL)]
        [TestCase(5, 82UL)]
        public void Every_cube_is_one_demon_every_player_one_shaman_and_sanctuaries_match_the_hospitals(int players, ulong seed)
        {
            var r = Runner(players, seed); var plan = Plan(r.Game);
            int checks = 0;
            for (int i = 0; r.Step(); i++)
            {
                if (i % 50 != 0) continue;
                var g = r.Game; var ob = g.Outbreak;
                var objs = TrioPieces.From(g, plan);
                Assert.That(objs.Select(o => o.Key).Distinct().Count(), Is.EqualTo(objs.Count));
                for (int c = 0; c < 48; c++)
                {
                    for (int s = 0; s < Strain.Count; s++)
                        Assert.That(objs.Count(o => o.Kind == ObjectKind.Demon && o.Key.StartsWith($"demon c{c} s{s} ")), Is.EqualTo(ob.Cubes[c, s]), $"step {i} city {c} strain {s}");
                    Assert.That(objs.Any(o => o.Kind == ObjectKind.Sanctuary && o.Key == "sanctuary c" + c), Is.EqualTo(ob.Hospital[c] && !ob.CityHospital[c]));
                    Assert.That(objs.Any(o => o.Kind == ObjectKind.CitySanctuary && o.Key == "citysanctuary c" + c), Is.EqualTo(ob.CityHospital[c]), $"step {i}: city hospital {c}");
                    bool corrupt = ob.CubesOn(c) > 0 || ob.InOutbreak(c);
                    Assert.That(objs.Any(o => o.Kind == ObjectKind.Corruption && o.Key == "corruption c" + c), Is.EqualTo(corrupt));
                }
                Assert.That(objs.Count(o => o.Kind == ObjectKind.Demon), Is.EqualTo(Enumerable.Range(0, Strain.Count).Sum(ob.CubesOnBoard)));
                for (int p = 0; p < players; p++)
                {
                    var sh = objs.Single(o => o.Kind == ObjectKind.Shaman && o.Owner == p);
                    Assert.That(sh.Variant, Is.EqualTo(ob.Role[p]));
                    Assert.That(sh.At, Is.EqualTo(plan.ShamanSpot(ob.Location[p], p, players)));
                }
                checks++;
            }
            Assert.That(checks, Is.GreaterThan(3));
        }

        [TestCase(4)]
        [TestCase(6)]
        public void A_full_clearing_has_room_for_everything(int players)
        {
            // every district at once: both sites as cities with a city sanctuary, the standalone sanctuary place,
            // every shaman, three demons of every strain; nothing too close, everything in the clearing
            var g = Runner(players, 83).Game; var plan = Plan(g); var geo = plan.Geo;
            for (int c = 0; c < geo.N; c++)
            {
                var spots = new List<(string what, P2 at, double r)>();
                foreach (int v in g.Combined.Map.Vertices[c]) { spots.Add(("city v" + v, plan.Site[v], 3.5)); spots.Add(("city sanctuary v" + v, plan.CitySanctuarySpot(v), 1.5)); }
                spots.Add(("sanctuary", plan.SanctuarySpot(c), 2.5));
                for (int p = 0; p < players; p++) spots.Add(("shaman " + p, plan.ShamanSpot(c, p, players), 0.8));
                for (int s = 0; s < Strain.Count; s++) for (int k = 0; k < 3; k++) spots.Add(($"demon {s}/{k}", plan.DemonSpot(c, s, k), 0.8));
                for (int i = 0; i < spots.Count; i++)
                {
                    Assert.That(P2.Distance(spots[i].at, geo.Centre[c]), Is.LessThan(geo.Options.ClearingRadius), $"district {c}: {spots[i].what} outside the clearing");
                    for (int j = i + 1; j < spots.Count; j++)
                        Assert.That(P2.Distance(spots[i].at, spots[j].at), Is.GreaterThanOrEqualTo(spots[i].r + spots[j].r), $"district {c}: {spots[i].what} / {spots[j].what}");
                }
            }
        }

        [TestCase(4, 84UL)]
        [TestCase(6, 85UL)]
        public void Outbreak_events_have_their_moments_and_shamans_walk_only_along_trails(int players, ulong seed)
        {
            var r = Runner(players, seed); var plan = Plan(r.Game);
            var story = new WorldStory(plan); story.Reset(r.Game);
            var kinds = new Dictionary<MomentKind, int>();
            int obStart = r.Game.Outbreak.Log.Count;
            while (r.Step())
                foreach (var m in story.Step(r.Game))
                {
                    kinds[m.Kind] = kinds.GetValueOrDefault(m.Kind) + 1;
                    if (m.Kind == MomentKind.ShamanWalk)
                        for (int k = 0; k + 1 < m.Line.Count; k++) Assert.That(P2.Distance(m.Line[k], m.Line[k + 1]), Is.LessThan(60), $"{m} jumps");
                    if (m.Kind == MomentKind.OutbreakBurst) Assert.That(m.Lines.Count, Is.GreaterThan(0));
                }
            var log = r.Game.Outbreak.Log.Skip(obStart).ToList();
            TestContext.Out.WriteLine($"{players}p: " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            Assert.That(kinds.GetValueOrDefault(MomentKind.Invasion), Is.EqualTo(log.Count(e => e.Type == OEventType.Infected)));
            Assert.That(kinds.GetValueOrDefault(MomentKind.Banish), Is.EqualTo(log.Count(e => e.Type == OEventType.Treated)));
            Assert.That(kinds.GetValueOrDefault(MomentKind.ShamanWalk) + kinds.GetValueOrDefault(MomentKind.Teleport), Is.EqualTo(log.Count(e => e.Type == OEventType.Moved)));
            Assert.That(kinds.GetValueOrDefault(MomentKind.OutbreakBurst), Is.EqualTo(log.Count(e => e.Type == OEventType.Outbreak)));
        }
    }
}
