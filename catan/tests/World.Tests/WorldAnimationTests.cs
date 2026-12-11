using System.Collections.Generic;
using System.Linq;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;

namespace World.Tests
{
    /// <summary>W3 (docs/world/WORLD_DESIGN.md): animations planned from the action history cover every change exactly once.</summary>
    public class WorldAnimationTests
    {
        static readonly string[] Seats = { "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic", "opportunistic" };

        [TestCase(4, 31UL)]
        [TestCase(5, 32UL)]
        public void Every_change_of_every_step_of_a_full_game_gets_exactly_one_sensible_clip(int players, ulong seed)
        {
            var s = new CombinedSession(new CombinedConfig { Players = players, Seed = seed }, Seats.Take(players).ToArray());
            var w = WorldLayout.For(players >= 5);
            var net = Network.World;
            var before = WorldPieces.From(s.Game, w);
            int logSeen = s.Game.Outbreak.Log.Count, steps = 0;
            var kinds = new Dictionary<ClipKind, int>();
            while (!s.IsOver)
            {
                Assert.That(s.Step(), Is.True);
                steps++;
                var after = WorldPieces.From(s.Game, w);
                var events = s.Game.Outbreak.Log.Skip(logSeen).ToList();
                logSeen = s.Game.Outbreak.Log.Count;
                ulong h = s.Game.StateHash();
                var clips = WorldAnimation.Plan(before, after, events, w);
                Assert.That(s.Game.StateHash(), Is.EqualTo(h), "planning changed the game");

                var was = before.ToDictionary(p => p.Key); var now = after.ToDictionary(p => p.Key);
                var added = now.Keys.Where(k => !was.ContainsKey(k)).ToHashSet();
                var removed = was.Keys.Where(k => !now.ContainsKey(k)).ToHashSet();
                var to = clips.Where(c => c.HasTo && c.Kind != ClipKind.Shift).Select(c => c.To.Key).ToList();
                var from = clips.Where(c => c.HasFrom && c.Kind != ClipKind.Shift).Select(c => c.From.Key).ToList();
                Assert.That(to, Is.EquivalentTo(added), $"step {steps}: every new piece is the end of exactly one clip");
                Assert.That(from, Is.EquivalentTo(removed), $"step {steps}: every removed piece is the start of exactly one clip");
                foreach (var c in clips)
                {
                    kinds[c.Kind] = kinds.TryGetValue(c.Kind, out var n) ? n + 1 : 1;
                    Assert.That(c.Duration, Is.InRange(0.0, WorldAnimation.WalkMax), c.ToString());
                    switch (c.Kind)
                    {
                        case ClipKind.Shift:
                            Assert.That(was.ContainsKey(c.To.Key) && now.ContainsKey(c.To.Key), Is.True);
                            Assert.That(w.WrappedDistance(c.Path[0], c.Path[1]), Is.LessThan(20), "a shift is a small move");
                            break;
                        case ClipKind.Walk:
                        {
                            Assert.That(c.From.Owner, Is.EqualTo(c.To.Owner));
                            Assert.That(w.WrappedDistance(c.Path[0], c.From.At), Is.LessThan(1e-6));
                            Assert.That(w.WrappedDistance(c.Path[c.Path.Length - 1], c.To.At), Is.LessThan(1e-6));
                            var cities = WorldAnimation.CityPath(c.From.Index, c.To.Index);
                            for (int i = 1; i < cities.Count; i++) Assert.That(net.Neighbours[cities[i - 1]], Does.Contain(cities[i]), "walks follow spirit routes");
                            for (int i = 1; i < c.Path.Length; i++) Assert.That(P2.Distance(c.Path[i - 1], c.Path[i]), Is.LessThan(w.Span / 2), "path is unwrapped");
                            break;
                        }
                        case ClipKind.Burst:
                            Assert.That(events.Any(e => e.Type == OEventType.Outbreak && e.A == c.Source && e.B == c.To.Variant), Is.True, "burst from a city that broke out");
                            Assert.That(net.Neighbours[c.Source], Does.Contain(c.To.Index));
                            break;
                        case ClipKind.Swap:
                            Assert.That(c.From.Kind, Is.EqualTo(c.To.Kind)); Assert.That(c.From.Index, Is.EqualTo(c.To.Index));
                            break;
                        case ClipKind.Dissolve: Assert.That(c.From.Kind, Is.EqualTo(PieceKind.Spirit)); break;
                        case ClipKind.Descend: Assert.That(c.To.Kind, Is.EqualTo(PieceKind.Spirit)); break;
                    }
                }
                before = after;
            }
            TestContext.Out.WriteLine($"{players} players, seed {seed}: {steps} steps; clips: " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            foreach (var k in new[] { ClipKind.Walk, ClipKind.Rise, ClipKind.Sink, ClipKind.Descend, ClipKind.Dissolve, ClipKind.Shift })
                Assert.That(kinds.ContainsKey(k), Is.True, $"no {k} clip in a whole game");
        }

        [Test]
        public void Paths_are_measured_by_length_and_city_paths_are_shortest()
        {
            var path = new[] { new P2(0, 0), new P2(10, 0), new P2(10, 30) };
            Assert.That(WorldAnimation.Along(path, 0.25).X, Is.EqualTo(10).Within(1e-9));
            Assert.That(WorldAnimation.Along(path, 0.5).Z, Is.EqualTo(10).Within(1e-9));
            Assert.That(WorldAnimation.Along(path, 1).Z, Is.EqualTo(30).Within(1e-9));
            var net = Network.World;
            int a = net.City("New York");
            foreach (int b in net.Neighbours[a]) Assert.That(WorldAnimation.CityPath(a, b), Has.Count.EqualTo(2));
            Assert.That(WorldAnimation.CityPath(a, a), Has.Count.EqualTo(1));
        }
    }
}
