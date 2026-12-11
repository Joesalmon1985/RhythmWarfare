using System.Collections.Generic;
using System.Linq;
using CatanOutbreak;
using CatanOutbreak.World;

namespace World.Tests
{
    /// <summary>W2 (docs/world/WORLD_DESIGN.md): the pieces in the world match the game state at every step.</summary>
    public class WorldPiecesTests
    {
        static readonly string[] Seats = { "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic", "opportunistic" };

        [TestCase(4, 11UL)]
        [TestCase(3, 12UL)]
        [TestCase(5, 13UL)]
        [TestCase(6, 14UL)]
        public void Pieces_match_the_game_after_every_action_of_a_full_game_and_stand_on_dry_land(int players, ulong seed)
        {
            var s = new CombinedSession(new CombinedConfig { Players = players, Seed = seed }, Seats.Take(players).ToArray());
            var w = WorldLayout.For(players >= 5);
            var t = new WorldTerrain(w, s.Game.Catan.Board.HexTerrain);
            var seenOnLand = new HashSet<string>();
            int steps = 0, most = 0;
            var kinds = new Dictionary<PieceKind, int>();
            Assert.That(t.Land(WorldPieces.SacredSite(w)), Is.GreaterThan(2), "sacred site on land");
            while (true)
            {
                ulong before = s.Game.StateHash();
                var pieces = WorldPieces.From(s.Game, w);
                Assert.That(s.Game.StateHash(), Is.EqualTo(before), "reading the pieces changed the game");
                var problems = WorldPieces.Check(s.Game, w, pieces.Select(p => p.Key));
                Assert.That(problems, Is.Empty, $"action {steps}: " + string.Join("; ", problems));
                Assert.That(pieces.Select(p => p.Key).Distinct().Count(), Is.EqualTo(pieces.Count), "keys are unique");
                most = System.Math.Max(most, pieces.Count);
                foreach (var p in pieces)
                {
                    kinds[p.Kind] = kinds.TryGetValue(p.Kind, out var n) ? n + 1 : 1;
                    if (!seenOnLand.Add(p.Key)) continue;
                    if (p.Kind == PieceKind.Camp || p.Kind == PieceKind.Village) Assert.That(p.At, Is.EqualTo(w.Spot[p.Index]));
                    if (p.Kind == PieceKind.Trail) continue;
                    Assert.That(t.Land(p.At), Is.GreaterThan(1), $"{p.Key} at {p.At} is not on dry land");
                    if (p.Kind == PieceKind.Shaman || p.Kind == PieceKind.Spirit || p.Kind == PieceKind.StoneCircle || p.Kind == PieceKind.Totems)
                        Assert.That(w.WrappedDistance(p.At, w.City[p.Index]), Is.LessThan(w.ClusterRadius[p.Index] + 12), $"{p.Key} strays from its city");
                }
                // Shamans in the same city never stand on each other or on a camp.
                foreach (var g in pieces.Where(p => p.Kind == PieceKind.Shaman).GroupBy(p => p.Index))
                {
                    var at = g.Select(p => p.At).ToList();
                    for (int i = 0; i < at.Count; i++)
                    {
                        for (int j = i + 1; j < at.Count; j++) Assert.That(P2.Distance(at[i], at[j]), Is.GreaterThanOrEqualTo(3.2 - 1e-9));
                        foreach (int v in w.Map.Vertices[g.Key]) Assert.That(P2.Distance(at[i], w.Spot[v]), Is.GreaterThanOrEqualTo(3.2 - 1e-9));
                    }
                }
                if (s.IsOver) break;
                Assert.That(s.Step(), Is.True);
                steps++;
            }
            TestContext.Out.WriteLine($"{players} players, seed {seed}: {steps} actions, {s.Game.ResultText}; at most {most} pieces; " +
                                      "piece-steps by kind: " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            // A full game shows every kind of piece at some point except perhaps shrines, stone circles and totems.
            foreach (var k in new[] { PieceKind.Camp, PieceKind.Village, PieceKind.Trail, PieceKind.Bear, PieceKind.Shaman, PieceKind.Spirit, PieceKind.CureStone })
                Assert.That(kinds.ContainsKey(k), Is.True, $"no {k} in a whole game");
        }

        [Test]
        public void The_check_catches_a_missing_or_wrong_piece()
        {
            var s = new CombinedSession(new CombinedConfig { Players = 4, Seed = 21 }, Seats.Take(4).ToArray());
            for (int i = 0; i < 400 && !s.IsOver; i++) s.Step();
            var w = WorldLayout.For(false);
            var keys = WorldPieces.From(s.Game, w).Select(p => p.Key).ToList();
            Assert.That(WorldPieces.Check(s.Game, w, keys), Is.Empty);
            var camp = keys.First(k => k.StartsWith("camp ") || k.StartsWith("village "));
            Assert.That(WorldPieces.Check(s.Game, w, keys.Where(k => k != camp)), Is.Not.Empty, "a missing camp");
            var spirit = keys.First(k => k.StartsWith("spirit "));
            Assert.That(WorldPieces.Check(s.Game, w, keys.Append(spirit + "x")), Is.Not.Empty, "an extra spirit");
            var shaman = keys.First(k => k.StartsWith("shaman "));
            Assert.That(WorldPieces.Check(s.Game, w, keys.Select(k => k == shaman ? shaman + "0" : k)), Is.Not.Empty, "a shaman in the wrong city");
        }
    }
}
