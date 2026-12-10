using System.Linq;
using System.Reflection;
using Catan.Core;
using static Catan.Tests.TestUtil;

namespace Catan.Tests
{
    public class HiddenInfoTests
    {
        [Test]
        public void Observation_hides_opponent_card_identities_and_hidden_points()
        {
            var g = Scenario.CleanMain();
            g.DebugSetHand(0, Hand(wool: 1, wheat: 1, ore: 1));
            while (g.SpectatorPeekDeck(0) != DevCard.VictoryPoint) g.DebugGiveDevCard(2, g.SpectatorPeekDeck(0), 0);
            g.Apply(GameAction.Simple(ActionType.BuyDevCard));

            var mine = Observation.For(g, 0);
            var theirs = Observation.For(g, 1);
            Assert.That(mine.MyDevCards[(int)DevCard.VictoryPoint], Is.EqualTo(1));
            Assert.That(mine.MyVictoryPoints, Is.EqualTo(1));
            Assert.That(theirs.MyDevCards.Sum(), Is.EqualTo(0));
            Assert.That(theirs.DevCardCount[0], Is.EqualTo(1), "the count is public");
            Assert.That(theirs.PublicVictoryPoints[0], Is.EqualTo(0), "the VP card is hidden");
            Assert.That(theirs.MyVictoryPoints, Is.EqualTo(0));

            var buyMine = mine.History.Last(e => e.Type == EventType.DevCardBought);
            var buyTheirs = theirs.History.Last(e => e.Type == EventType.DevCardBought);
            Assert.That(buyMine.A, Is.EqualTo((int)DevCard.VictoryPoint));
            Assert.That(buyTheirs.A, Is.EqualTo(-1), "public log masks the card type");
        }

        [Test]
        public void Observation_type_exposes_no_deck_rng_or_game_reference()
        {
            var fields = typeof(Observation).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var forbidden = new[] { typeof(Game), typeof(Rng), typeof(System.Collections.Generic.List<GameEvent>),
                typeof(System.Collections.Generic.List<OwnedDevCard>), typeof(System.Collections.Generic.List<DevCard>) };
            foreach (var f in fields) Assert.That(forbidden, Does.Not.Contain(f.FieldType), f.Name);
            var names = fields.Select(f => f.Name).ToList();
            Assert.That(names.Where(n => n.ToLowerInvariant().Contains("deck")), Is.EqualTo(new[] { "DevDeckRemaining" }));
            Assert.That(names.Any(n => n.ToLowerInvariant().Contains("seed") || n.ToLowerInvariant().Contains("rng")), Is.False);
        }

        [Test]
        public void Observation_is_a_copy_that_policies_cannot_use_to_change_the_game()
        {
            var g = Scenario.CleanMain();
            ulong h = g.StateHash();
            var o = Observation.For(g, 1);
            o.Hand[1][0] = 99; o.VertexOwner[0] = 1; o.Bank[2] = 0; o.EdgeOwner[0] = 3;
            Assert.That(g.StateHash(), Is.EqualTo(h));
        }

        [Test]
        public void Opponent_development_card_types_never_leak_through_history_in_full_games()
        {
            var runner = new System.Collections.Generic.List<GameAction>();
            var g = NewGame(4, 123);
            var rng = new Rng(5);
            int steps = 0;
            while (!g.IsOver && steps++ < 20000)
            {
                g.GetLegalActions(runner);
                // Prefer buying cards to exercise the masking.
                var buy = runner.FirstOrDefault(a => a.Type == ActionType.BuyDevCard);
                g.Apply(buy.Type == ActionType.BuyDevCard ? buy : runner[rng.Next(runner.Count)]);
            }
            for (int viewer = 0; viewer < 4; viewer++)
            {
                var o = Observation.For(g, viewer);
                foreach (var e in o.History)
                    if (e.Type == EventType.DevCardBought && e.Player != viewer) Assert.That(e.A, Is.EqualTo(-1));
            }
            Assert.That(g.Log.Count(e => e.Type == EventType.DevCardBought), Is.GreaterThan(0));
        }
    }
}
