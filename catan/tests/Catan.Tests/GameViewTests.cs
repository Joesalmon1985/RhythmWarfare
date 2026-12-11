using System.Linq;
using System.Reflection;
using System.Text;
using Catan.Core;
using Catan.Runner;
using static Catan.Tests.TestUtil;

namespace Catan.Tests
{
    /// <summary>
    /// GameView is what the Unity viewer draws. Table mode uses GameView.ForSeat, which must show only what that
    /// seat may know, with opponents' hands as card counts only; Lab mode uses GameView.Spectator, which shows all.
    /// </summary>
    public class GameViewTests
    {
        private static readonly string[] Pool = { "balanced", "expansionist", "development", "random" };

        [Test]
        public void Seat_view_shows_own_cards_and_only_counts_for_opponents([Values(3, 4, 6)] int players)
        {
            var pols = Enumerable.Range(0, players).Select(p => Pool[p % Pool.Length]).ToArray();
            var s = PlaybackSession.Live(new GameConfig { Players = players, Seed = 40 + (ulong)players }, pols);
            int checks = 0;
            for (int step = 0; s.Step(); step++)
            {
                if (step % 7 != 0) continue;
                var g = s.Game;
                for (int seat = 0; seat < players; seat++)
                {
                    var v = GameView.ForSeat(g, seat);
                    Assert.That(v.Viewer, Is.EqualTo(seat));
                    Assert.That(v.Hand[seat], Is.EqualTo(g.Hand[seat]));
                    Assert.That(v.ShownVictoryPoints(seat), Is.EqualTo(g.TotalVictoryPoints(seat)));
                    Assert.That(v.DevCards[seat].Sum(), Is.EqualTo(g.DevHand[seat].Count));
                    for (int r = 0; r < Res.Count; r++) Assert.That(v.MyMaritimeRate[r], Is.EqualTo(g.MaritimeRate(seat, r)));
                    for (int p = 0; p < players; p++)
                    {
                        Assert.That(v.HandSize[p], Is.EqualTo(g.HandSize(p)));
                        Assert.That(v.DevCardCount[p], Is.EqualTo(g.DevHand[p].Count));
                        Assert.That(v.PublicVictoryPoints[p], Is.EqualTo(g.PublicVictoryPoints(p)));
                        if (p == seat) continue;
                        Assert.That(v.Hand[p], Is.Null, "opponent hand breakdown");
                        Assert.That(v.KnowsHand(p), Is.False);
                        Assert.That(v.DevCards[p], Is.Null, "opponent card identities");
                        Assert.That(v.HiddenVictoryPoints[p], Is.EqualTo(-1), "opponent hidden VP");
                        Assert.That(v.ShownVictoryPoints(p), Is.EqualTo(g.PublicVictoryPoints(p)));
                    }
                    checks++;
                }
            }
            Assert.That(s.IsOver, Is.True);
            Assert.That(checks, Is.GreaterThan(100));
        }

        [Test]
        public void Seat_view_is_identical_when_only_opponents_hidden_cards_differ()
        {
            // Same public state (including the bank); two opponents hold swapped hands of the same size, and
            // opponents hold different development cards (including a hidden VP). Seat 0's view must not change.
            var a = Scenario.CleanMain();
            var b = Scenario.CleanMain();
            a.DebugSetHand(0, Hand(brick: 1, wool: 2));
            b.DebugSetHand(0, Hand(brick: 1, wool: 2));
            a.DebugSetHand(1, Hand(brick: 3, ore: 1));
            b.DebugSetHand(1, Hand(wheat: 2, wood: 2));
            a.DebugSetHand(2, Hand(wheat: 2, wood: 2));
            b.DebugSetHand(2, Hand(brick: 3, ore: 1));
            a.DebugGiveDevCard(1, DevCard.VictoryPoint, 0);
            b.DebugGiveDevCard(1, DevCard.Knight, 0);
            a.DebugGiveDevCard(3, DevCard.Monopoly, 0);
            b.DebugGiveDevCard(3, DevCard.YearOfPlenty, 0);
            Assert.That(a.StateHash(), Is.Not.EqualTo(b.StateHash()));

            Assert.That(Dump(GameView.ForSeat(a, 0)), Is.EqualTo(Dump(GameView.ForSeat(b, 0))));
            Assert.That(Dump(GameView.Spectator(a)), Is.Not.EqualTo(Dump(GameView.Spectator(b))), "the spectator does see the difference");
        }

        [Test]
        public void Spectator_view_shows_everything()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(2, Hand(brick: 2, ore: 1));
            g.DebugGiveDevCard(2, DevCard.VictoryPoint, 0);
            g.DebugGiveDevCard(2, DevCard.Knight, 0);
            var v = GameView.Spectator(g);
            Assert.That(v.IsSpectator, Is.True);
            Assert.That(v.Hand[2], Is.EqualTo(g.Hand[2]));
            Assert.That(v.DevCards[2][(int)DevCard.VictoryPoint], Is.EqualTo(1));
            Assert.That(v.DevCards[2][(int)DevCard.Knight], Is.EqualTo(1));
            Assert.That(v.HiddenVictoryPoints[2], Is.EqualTo(1));
            Assert.That(v.ShownVictoryPoints(2), Is.EqualTo(g.TotalVictoryPoints(2)));
            Assert.That(v.MyMaritimeRate, Is.Null);
        }

        [Test]
        public void Views_are_copies_that_cannot_change_the_game()
        {
            var g = Scenario.CleanMain();
            ulong h = g.StateHash();
            foreach (var v in new[] { GameView.Spectator(g), GameView.ForSeat(g, 1) })
            {
                v.Hand[1][0] = 99; v.Bank[0] = 0; v.VertexOwner[0] = 2; v.EdgeOwner[0] = 2; v.PublicVictoryPoints[0] = 9;
            }
            Assert.That(g.StateHash(), Is.EqualTo(h));
        }

        [Test]
        public void Session_view_is_the_seat_view_until_the_game_ends()
        {
            var s = PlaybackSession.Live(new GameConfig { Players = 4, Seed = 3 }, new[] { "development", "human", "development", "development" });
            var legal = new System.Collections.Generic.List<GameAction>();
            int seen = 0;
            for (int guard = 0; guard < 100000 && !s.IsOver; guard++)
            {
                var v = s.View();
                Assert.That(v.Viewer, Is.EqualTo(1));
                Assert.That(v.Hand[0], Is.Null);
                seen++;
                if (!s.IsHumanTurn) { s.Step(); continue; }
                s.HumanLegalActions(legal);
                int end = legal.FindIndex(a => a.Type == ActionType.EndTurn);
                Assert.That(s.ApplyHuman(legal[end >= 0 ? end : 0]), Is.True);
            }
            Assert.That(s.IsOver, Is.True);
            Assert.That(seen, Is.GreaterThan(100));
            var final = s.View();
            Assert.That(final.IsSpectator, Is.True, "everything is revealed at the end");
            Assert.That(final.Hand[0], Is.EqualTo(s.Game.Hand[0]));

            var lab = PlaybackSession.Live(new GameConfig { Players = 3, Seed = 3 }, new[] { "balanced", "balanced", "balanced" });
            Assert.That(lab.View().IsSpectator, Is.True);
        }

        [Test]
        public void Table_events_hide_the_card_in_steals_between_other_players()
        {
            var steal = new GameEvent(EventType.Stole, 1, 2, 4 /* ore */, 0, 5);
            var board = NewGame().Board;
            var names = PlaybackSession.Colours;
            Assert.That(EventText.Describe(PlaybackSession.MaskForTable(steal, 0), board, names), Is.EqualTo("Blue steals a card from Orange"));
            Assert.That(EventText.Describe(PlaybackSession.MaskForTable(steal, 1), board, names), Does.Contain("ore"), "the thief knows");
            Assert.That(EventText.Describe(PlaybackSession.MaskForTable(steal, 2), board, names), Does.Contain("ore"), "the victim knows");
            Assert.That(EventText.Describe(steal, board, names), Does.Contain("ore"), "the spectator knows");
        }

        /// <summary>Every field of a view as text, for comparing two views.</summary>
        private static string Dump(GameView v)
        {
            var sb = new StringBuilder();
            foreach (var f in typeof(GameView).GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.Name))
            {
                if (f.Name == nameof(GameView.Board)) continue;   // same layout object type; compared via the hash below
                sb.Append(f.Name).Append('=').Append(Text(f.GetValue(v))).Append('\n');
            }
            return sb.ToString();
        }

        private static string Text(object o) => o switch
        {
            null => "null",
            int[][] jag => string.Join("|", jag.Select(Text)),
            System.Array arr => string.Join(",", arr.Cast<object>()),
            _ => o.ToString(),
        };
    }
}
