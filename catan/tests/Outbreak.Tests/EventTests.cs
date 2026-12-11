using System.Linq;
using Outbreak.Core;
using static Outbreak.Tests.U;

namespace Outbreak.Tests
{
    public class EventTests
    {
        private static readonly int NYC = C("New York"), Toronto = C("Toronto"), Chicago = C("Chicago"), Sydney = C("Sydney"),
            Lima = C("Lima"), Rome = C("Rome"), Athens = C("Athens");

        private static OAction Play(int card, int a = -1, int b = -1, int c = -1) => Act(ActionType.PlayEvent, card, a, b, c);

        [Test]
        public void Events_cost_no_action_and_go_to_the_discard_pile()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active;
            g.DebugSetHand(p, Cards.RapidResponse);
            g.DebugSetCubes(NYC, 0, 2);
            g.DebugSetCubes(NYC, 1, 1);
            Do(g, Play(Cards.RapidResponse, NYC, 0, 1));
            Assert.That(g.Cubes[NYC, 0], Is.EqualTo(1));
            Assert.That(g.Cubes[NYC, 1], Is.EqualTo(0));
            Assert.That(g.ActionsLeft, Is.EqualTo(4));
            Assert.That(g.PlayerDiscard.Last(), Is.EqualTo(Cards.RapidResponse));
            Assert.That(g.Hand[p], Is.Empty);
        }

        [Test]
        public void Emergency_flight_moves_any_pawn_to_a_hospital_and_field_clinic_needs_a_pawn()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active, q = 1 - p;
            g.DebugSetHospital(Sydney, true);
            g.DebugSetHand(p, Cards.EmergencyFlight, Cards.FieldClinic);
            Refuse(g, Play(Cards.EmergencyFlight, q, Toronto));      // no hospital in Toronto
            Do(g, Play(Cards.EmergencyFlight, q, Sydney));
            Assert.That(g.Location[q], Is.EqualTo(Sydney));
            Refuse(g, Play(Cards.FieldClinic, Chicago, -1));         // no pawn in Chicago
            g.DebugSetLocation(q, Toronto);
            Do(g, Play(Cards.FieldClinic, Toronto, -1));
            Assert.That(g.Hospital[Toronto], Is.True);
            Assert.That(g.HospitalsPlaced, Is.EqualTo(3));
        }

        [Test]
        public void Another_player_gets_a_window_after_the_action_step_and_lockdown_skips_one_spread_card()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(q, Cards.Lockdown);
            StackPlayerDeck(g, Rome, Athens);
            StackInfection(g, Sydney, Lima);                         // Lima first, then Sydney
            Do(g, Act(ActionType.Pass));
            Assert.That(g.Phase, Is.EqualTo(Phase.EventWindow));
            Assert.That(g.CurrentPlayer, Is.EqualTo(q));
            Assert.That(g.Hand[p], Is.Empty, "the window comes before the first draw");
            Do(g, Play(Cards.Lockdown));
            Assert.That(g.Active, Is.EqualTo(q), "the turn ended");
            Assert.That(g.Cubes[Lima, 0], Is.EqualTo(1));
            Assert.That(g.Cubes[Sydney, 3], Is.EqualTo(0), "rate 2 minus one");
            Assert.That(g.Log.Any(e => e.Type == OEventType.SpreadSkipped), Is.True);
        }

        [Test]
        public void Lockdown_played_before_a_spread_card_reduces_that_step()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(q, Cards.Lockdown);
            StackPlayerDeck(g, Rome, Athens);
            StackInfection(g, Sydney, Lima);
            Do(g, Act(ActionType.Pass));
            Do(g, Act(ActionType.Pass));                             // q: window after the action step
            Assert.That(g.Hand[p].Count, Is.EqualTo(1));
            Do(g, Act(ActionType.Pass));                             // q: window between the draws
            Assert.That(g.Hand[p].Count, Is.EqualTo(2));
            Assert.That(g.SpreadsLeftThisTurn, Is.EqualTo(2));
            Do(g, Play(Cards.Lockdown));                             // q: before the first spread card
            Assert.That(g.Cubes[Lima, 0], Is.EqualTo(1));
            Assert.That(g.Cubes[Sydney, 3], Is.EqualTo(0));
            Assert.That(g.Active, Is.EqualTo(q));
        }

        [Test]
        public void Quarantine_order_blocks_cubes_until_the_next_turn_starts()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(q, Cards.QuarantineOrder);
            StackPlayerDeck(g, Rome, Athens);
            StackInfection(g, Sydney, Lima);
            Do(g, Act(ActionType.Pass));
            Do(g, Play(Cards.QuarantineOrder, Lima));
            Assert.That(g.Cubes[Lima, 0], Is.EqualTo(0));
            Assert.That(g.Cubes[Sydney, 3], Is.EqualTo(1));
            Assert.That(g.Log.Any(e => e.Type == OEventType.PlacementPrevented && e.A == Lima), Is.True);
            Assert.That(g.Quarantined[Lima], Is.False, "cleared when the next turn starts");
        }

        [Test]
        public void A_window_opens_between_strike_and_recycle()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(q, Cards.RapidResponse);
            int bottom = g.InfectionDeck[0];
            StackPlayerDeck(g, Rome);                                // the second draw is a city card
            g.PlayerDeck.Remove(Cards.Surge);
            g.PlayerDeck.Add(Cards.Surge);
            Do(g, Act(ActionType.Pass));
            Do(g, Act(ActionType.Pass));                             // q passes after the action step; the surge is drawn
            Assert.That(g.Phase, Is.EqualTo(Phase.EventWindow));
            Assert.That(g.Cubes[bottom, Net.Region[bottom]], Is.EqualTo(3), "struck");
            Assert.That(g.InfectionDiscard.Last(), Is.EqualTo(bottom), "not yet recycled");
            Do(g, Play(Cards.RapidResponse, bottom, Net.Region[bottom], Net.Region[bottom]));
            Assert.That(g.Cubes[bottom, Net.Region[bottom]], Is.EqualTo(1));
            Assert.That(g.InfectionDiscard.Count, Is.EqualTo(2), "recycled, then this turn's two spread cards");
        }

        [Test]
        public void Drawing_above_the_hand_limit_forces_discards_and_an_event_may_be_played_instead()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int p = g.Active;
            var teal = RegionCities(3).Take(6).ToArray();
            g.DebugSetHand(p, teal.Concat(new[] { Cards.RapidResponse }).ToArray());
            StackPlayerDeck(g, Rome, Athens);
            Do(g, Act(ActionType.Pass));
            Do(g, Act(ActionType.Pass));                             // p's own window after actions (p holds an event)
            Assert.That(g.Phase, Is.EqualTo(Phase.Discard), "over the limit at once after the first draw");
            Assert.That(g.CurrentPlayer, Is.EqualTo(p));
            Assert.That(g.Hand[p].Count, Is.EqualTo(8));
            g.DebugSetCubes(Sydney, 3, 1);
            Do(g, Play(Cards.RapidResponse, Sydney, 3));             // play the event instead of discarding
            Assert.That(g.Cubes[Sydney, 3], Is.EqualTo(0));
            Assert.That(g.Phase, Is.EqualTo(Phase.Discard), "the second draw puts p over the limit again");
            Assert.That(g.Hand[p].Count, Is.EqualTo(8));
            Refuse(g, Act(ActionType.Pass));
            Do(g, Act(ActionType.Discard, Rome));
            Assert.That(g.Hand[p].Count, Is.EqualTo(7));
            Assert.That(g.Active, Is.EqualTo(1 - p), "the turn went on");
        }

        [Test]
        public void An_empty_infection_deck_is_reformed_from_the_discard_pile()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            var all = g.InfectionDeck.Concat(g.InfectionDiscard).Where(c => c != Lima).ToList();
            g.InfectionDeck.Clear(); g.InfectionDiscard.Clear();
            g.InfectionDiscard.AddRange(all);
            g.InfectionDeck.Add(Lima);
            StackPlayerDeck(g, Rome, Athens);
            Do(g, Act(ActionType.Pass));
            Assert.That(g.Cubes[Lima, 0], Is.GreaterThanOrEqualTo(1));
            Assert.That(g.InfectionDeck.Count, Is.EqualTo(47));
            Assert.That(g.InfectionDiscard.Count, Is.EqualTo(1));
            Assert.That(Runner.OutbreakInvariants.Check(g), Is.Null);
        }
    }
}
