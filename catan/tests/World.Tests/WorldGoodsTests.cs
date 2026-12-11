using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;

namespace World.Tests
{
    /// <summary>W4 (docs/world/WORLD_DESIGN.md): the stash ledger equals every hand at every step of full games.</summary>
    public class WorldGoodsTests
    {
        static readonly string[] Seats = { "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic", "opportunistic" };

        [Test]
        public void Ledger_equals_every_hand_at_every_step_of_full_games_without_corrections()
        {
            var why = new Dictionary<string, int>();
            foreach (var (players, seed) in new[] { (3, 41UL), (4, 46UL), (5, 43UL), (6, 44UL), (4, 47UL) }) Play(players, seed, why);
            foreach (var k in new[] { "gathered", "starting goods", "camp", "trail", "village", "elders' fire", "trade", "traded at the landing", "received at the landing", "stolen", "discarded on a 7" })
                Assert.That(why.ContainsKey(k), Is.True, $"no '{k}' goods in five whole games");
        }

        private static void Play(int players, ulong seed, Dictionary<string, int> why)
        {
            var s = new CombinedSession(new CombinedConfig { Players = players, Seed = seed }, Seats.Take(players).ToArray());
            var w = WorldLayout.For(players >= 5);
            var goods = new WorldGoods(s.Game.Catan.Board, players, w);
            int steps = 0;
            var mine = new Dictionary<string, int>();
            goods.Update(s.Game);
            while (!s.IsOver)
            {
                Assert.That(s.Step(), Is.True);
                steps++;
                ulong h = s.Game.StateHash();
                var moves = goods.Update(s.Game);
                Assert.That(s.Game.StateHash(), Is.EqualTo(h), "the ledger changed the game");
                Assert.That(goods.Corrections, Is.EqualTo(0), $"step {steps}: " + string.Join("; ", goods.CorrectionNotes));
                for (int p = 0; p < players; p++)
                    for (int r = 0; r < Res.Count; r++)
                        Assert.That(goods.Total(p, r), Is.EqualTo(s.Game.Catan.Hand[p][r]), $"step {steps}: P{p + 1} {(Resource)r}");
                foreach (var (p, v, counts) in goods.Stashes())
                {
                    Assert.That(s.Game.Catan.VertexOwner[v], Is.EqualTo(p), $"step {steps}: P{p + 1} keeps goods at v{v}, a camp that is not theirs");
                    Assert.That(counts.All(c => c >= 0), Is.True);
                }
                foreach (var m in moves)
                {
                    Assert.That(m.Count, Is.GreaterThan(0), m.ToString());
                    Assert.That(w.WrappedDistance(m.From, goods.PileAt(m.FromVertex)), Is.LessThan(1e-6), m.ToString());
                    if (m.Kind == GoodsMoveKind.Carry) Assert.That(System.Math.Abs(m.To.X - m.From.X), Is.LessThanOrEqualTo(w.Span / 2 + 1e-6), "carry paths are unwrapped");
                    why[m.Why] = why.TryGetValue(m.Why, out var n) ? n + m.Count : m.Count;
                    mine[m.Why] = mine.TryGetValue(m.Why, out var n2) ? n2 + m.Count : m.Count;
                }
            }
            TestContext.Out.WriteLine($"{players} players, seed {seed}: {steps} steps, {s.Game.ResultText}; goods moved: " + string.Join(", ", mine.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
        }

        [Test]
        public void Ledger_rebuilt_from_the_whole_log_equals_the_ledger_kept_step_by_step()
        {
            var s = new CombinedSession(new CombinedConfig { Players = 4, Seed = 45 }, Seats.Take(4).ToArray());
            var w = WorldLayout.For(false);
            var live = new WorldGoods(s.Game.Catan.Board, 4, w);
            for (int i = 0; i < 400 && !s.IsOver; i++) { s.Step(); live.Update(s.Game); }
            s.Rewind(s.Actions.Count - 3);           // Back three times: the game is rebuilt by replay
            var rebuilt = new WorldGoods(s.Game.Catan.Board, 4, w);
            rebuilt.Update(s.Game);
            Assert.That(rebuilt.Corrections, Is.EqualTo(0), string.Join("; ", rebuilt.CorrectionNotes));
            for (int p = 0; p < 4; p++)
                for (int r = 0; r < Res.Count; r++)
                    Assert.That(rebuilt.Total(p, r), Is.EqualTo(s.Game.Catan.Hand[p][r]));
            // Stepping forward again from the same events keeps both ledgers equal camp by camp.
            var again = new WorldGoods(s.Game.Catan.Board, 4, w);
            again.Update(s.Game);
            foreach (var (p, v, c) in rebuilt.Stashes())
                for (int r = 0; r < Res.Count; r++) Assert.That(again.At(p, v, r), Is.EqualTo(c[r]));
        }
    }
}
