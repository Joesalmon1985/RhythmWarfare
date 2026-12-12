using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Trio;

namespace World.Tests
{
    /// <summary>The director and the public / revealed view (WORLD_V2_DESIGN.md, P7).</summary>
    public class WorldDirectorTests
    {
        private static TrioRunner Runner(int players, ulong seed) =>
            TrioRunner.Create(new TrioConfig { Players = players, Seed = seed }.WithMatchRules(3), Enumerable.Range(0, players).Select(_ => "pragmatic"));

        private static WorldPlan Plan(TrioGame g) => new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);

        [Test]
        public void Shots_hold_unless_something_more_important_happens_then_return_to_the_island()
        {
            var g = Runner(4, 101).Game; var d = new WorldDirector(Plan(g));
            var road = new Moment { Kind = MomentKind.Construct, Text = "Road", Player = 0, At = new P2(10, 10) };
            var city = new Moment { Kind = MomentKind.Construct, Text = "CityHall", Player = 1, At = new P2(50, 50) };
            var burst = new Moment { Kind = MomentKind.OutbreakBurst, At = new P2(0, 0), Lines = new List<List<P2>> { new List<P2> { new P2(0, 0), new P2(200, 0) } } };
            Assert.That(d.Direct(new[] { road }, 0).Caption, Does.Contain("road"));
            Assert.That(d.Direct(new[] { city }, 1).Caption, Does.Contain("cityhall"), "more important: cuts in");
            Assert.That(d.Direct(new[] { road }, 2).Caption, Does.Contain("cityhall"), "less important: the shot holds");
            Assert.That(d.Direct(new[] { burst }, 2.5).Caption, Is.EqualTo("an outbreak"));
            Assert.That(d.Direct(new Moment[0], 6).Caption, Is.EqualTo("an outbreak"), "held, then idle");
            Assert.That(d.Direct(new Moment[0], 20).Caption, Is.EqualTo("the island"), "quiet: back to the overview");
        }

        [Test]
        public void A_whole_match_gives_shots_that_stay_on_the_island()
        {
            var r = Runner(5, 102); var plan = Plan(r.Game); var geo = plan.Geo;
            var story = new WorldStory(plan); story.Reset(r.Game);
            var d = new WorldDirector(plan);
            double t = 0; var captions = new HashSet<string>();
            double minX = geo.X0, maxX = geo.X0 + geo.W * geo.Cell, minZ = geo.Z0, maxZ = geo.Z0 + geo.H * geo.Cell;
            while (r.Step())
            {
                t += 0.5;
                var shot = d.Direct(story.Step(r.Game), t);
                Assert.That(shot.Target.X, Is.InRange(minX, maxX)); Assert.That(shot.Target.Z, Is.InRange(minZ, maxZ));
                Assert.That(shot.Distance, Is.InRange(30, 5000));
                captions.Add(shot.Caption.Split(' ').Last());
            }
            TestContext.Out.WriteLine(string.Join(" | ", captions.Take(30)));
            Assert.That(captions.Count, Is.GreaterThan(5));
        }

        [Test]
        public void The_public_view_never_names_hidden_cards_and_the_reveal_does()
        {
            var r = Runner(4, 103);
            for (int i = 0; i < 1500 && r.Step(); i++) { }
            var g = r.Game;
            for (int p = 0; p < 4; p++)
            {
                var pub = string.Join("\n", WorldHud.Lines(g, p, false));
                var rev = string.Join("\n", WorldHud.Lines(g, p, true));
                foreach (var name in Enum.GetNames(typeof(Resource))) Assert.That(pub, Does.Not.Contain(" " + name), $"P{p + 1}: {pub}");
                foreach (var card in g.Cradle.Hands[p]) Assert.That(pub, Does.Not.Contain(g.Cradle.Cat[card].Name + ","));
                Assert.That(pub, Does.Contain(g.Catan.Hand[p].Sum() + " cards"));
                if (g.Catan.Hand[p].Sum() > 0) Assert.That(rev, Does.Contain("("));
            }
            Assert.That(WorldHud.GoodsKindVisible(new Moment { Kind = MomentKind.Caravan, Text = "stolen" }, false), Is.False);
            Assert.That(WorldHud.GoodsKindVisible(new Moment { Kind = MomentKind.Caravan, Text = "trade" }, false), Is.True);
            Assert.That(WorldHud.GoodsKindVisible(new Moment { Kind = MomentKind.Caravan, Text = "stolen" }, true), Is.True);
        }
    }
}
