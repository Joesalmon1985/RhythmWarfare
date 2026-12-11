using System.Linq;
using CatanOutbreak;
using CAT = Catan.Core;

namespace Combined.Tests
{
    public class CombinedSessionTests
    {
        [Test]
        public void An_all_ai_session_plays_the_same_game_as_the_runner()
        {
            var cfg = new CombinedConfig { Players = 4, Seed = 31 };
            var names = new[] { "pragmatic", "altruistic", "self-interested", "opportunistic" };
            var r = CombinedRunner.Create(cfg, names);
            r.RunToEnd();
            var s = new CombinedSession(cfg, names);
            while (s.Step()) { }
            Assert.That(s.Game.StateHash(), Is.EqualTo(r.Game.StateHash()));
            Assert.That(s.Actions.Count, Is.EqualTo(r.Actions.Count));
            Assert.That(s.Feed.Count, Is.GreaterThan(100));
            Assert.That(s.Feed.Any(f => f.StartsWith("CATAN: ")) && s.Feed.Any(f => f.StartsWith("Outbreak: ")), Is.True);
        }

        [Test]
        public void A_human_seat_plays_through_both_games_and_illegal_moves_are_refused()
        {
            var s = new CombinedSession(new CombinedConfig { Players = 3, Seed = 32, MaxTurns = 60 }, new[] { "human", "pragmatic", "random" });
            Assert.That(s.ViewSeat, Is.EqualTo(0));
            int human = 0, guard = 0; bool sawOutbreak = false, refused = false;
            while (!s.IsOver && guard++ < 200000)
            {
                if (s.WaitingForHuman)
                {
                    if (!refused)
                    {
                        var illegal = s.Game.Stage == CStage.Catan ? CAction.Outbreak(default) : CAction.Catan(CAT.GameAction.Simple(CAT.ActionType.BuyDevCard));
                        long h = (long)s.Game.StateHash();
                        Assert.That(s.ApplyHuman(illegal), Is.False);
                        Assert.That((long)s.Game.StateHash(), Is.EqualTo(h));
                        refused = true;
                    }
                    if (s.Game.Stage == CStage.Outbreak) sawOutbreak = true;
                    // The AI's choice, or (when it would propose a trade, which the legal list never holds) end the turn.
                    var legal = s.Legal();
                    var a = s.Suggest("pragmatic", out _)
                            ?? legal.FirstOrDefault(x => x.Kind == CKind.Catan && x.C.Type == CAT.ActionType.EndTurn);
                    if (!legal.Contains(a)) a = legal[0];
                    Assert.That(s.ApplyHuman(a), Is.True, s.ActionText(a));
                    Assert.That(s.ActionText(a), Is.Not.Empty);
                    human++;
                }
                else Assert.That(s.Step(), Is.True);
            }
            Assert.That(s.IsOver, Is.True);
            Assert.That(human, Is.GreaterThan(20));
            Assert.That(sawOutbreak && refused, Is.True);
            Assert.That(s.Explanations.Count(e => e == "you"), Is.EqualTo(human));

            // Replay and rewind reproduce the game exactly.
            var rep = CombinedReplay.Parse(s.ToReplay().ToText());
            Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(s.Game.StateHash()));
            var play = CombinedSession.FromReplay(rep);
            while (play.Step()) { }
            Assert.That(play.Game.StateHash(), Is.EqualTo(s.Game.StateHash()));
            ulong end = s.Game.StateHash(); int n = s.Actions.Count, feed = s.Feed.Count;
            s.Rewind(n / 2);
            Assert.That(s.Actions.Count, Is.EqualTo(n / 2));
            s.Rewind(n / 2);
            Assert.That(s.Feed.Count, Is.LessThan(feed));
        }
    }
}
