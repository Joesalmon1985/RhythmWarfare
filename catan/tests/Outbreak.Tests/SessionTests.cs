using System.Linq;
using NUnit.Framework;
using Outbreak.Core;
using Outbreak.Runner;

namespace Outbreak.Tests
{
    public class SessionTests
    {
        [Test]
        public void A_person_can_play_a_seat_and_the_game_replays_exactly_and_rewinds()
        {
            var s = new OutbreakSession(new OutbreakConfig { Players = 3, Seed = 77 }, new[] { "balanced", OutbreakSession.Human, "containment" });
            var rng = new Catan.Core.Rng(5);
            int human = 0, guard = 0;
            while (!s.IsOver && guard++ < 20000)
            {
                if (s.WaitingForHuman)
                {
                    var legal = s.Legal().ToList();
                    Assert.That(s.ApplyHuman(new OAction(ActionType.Cure, 9)), Is.False, "illegal action refused");
                    Assert.That(s.ApplyHuman(legal[rng.Next(legal.Count)]), Is.True);
                    human++;
                }
                else Assert.That(s.Step(), Is.True);
            }
            Assert.That(s.IsOver && human > 0, Is.True);
            var replay = OutbreakReplay.Parse(s.ToReplay().ToText());
            Assert.That(replay.Rebuild().StateHash(), Is.EqualTo(s.Game.StateHash()));
            var view = OutbreakSession.FromReplay(replay);
            Assert.That(view.HasHuman, Is.False);
            while (view.Step()) { }
            Assert.That(view.Game.StateHash(), Is.EqualTo(s.Game.StateHash()));
            int half = s.Actions.Count / 2;
            var mid = replay.Actions.Take(half).Aggregate(new OutbreakGame(replay.Config), (g, a) => { g.Apply(a); return g; });
            view.Rewind(half);
            Assert.That(view.Game.StateHash(), Is.EqualTo(mid.StateHash()));
            Assert.That(view.Actions.Count, Is.EqualTo(half));
        }

        [Test]
        public void Ai_only_sessions_do_not_wait_and_finish()
        {
            var s = new OutbreakSession(new OutbreakConfig { Players = 2, Seed = 3 }, new[] { "containment", "research" });
            Assert.That(s.HasHuman, Is.False);
            while (s.Step()) { }
            Assert.That(s.Game.IsOver, Is.True);
            Assert.That(s.Suggest("balanced", out _), Is.Null);
        }
    }
}
