using System.Linq;
using Outbreak.Core;
using static Outbreak.Tests.U;

namespace Outbreak.Tests
{
    public class InfectionAndOutcomeTests
    {
        private static readonly int NYC = C("New York"), Toronto = C("Toronto"), Chicago = C("Chicago"), Sydney = C("Sydney"),
            Jakarta = C("Jakarta"), Tokyo = C("Tokyo"), BuenosAires = C("Buenos Aires"), Lima = C("Lima"), SaoPaulo = C("Sao Paulo");

        /// <summary>End the turn: no surge on top of the deck, the given infection cards next.</summary>
        private static void EndTurnInfecting(OutbreakGame g, params int[] infectTopLast)
        {
            StackPlayerDeck(g, C("Rome"), C("Athens"));   // two harmless city cards on top
            StackInfection(g, infectTopLast);
            Do(g, Act(ActionType.Pass));
        }

        [Test]
        public void Spread_adds_one_cube_per_card_at_the_current_rate()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            Assert.That(g.SpreadRate, Is.EqualTo(2));
            EndTurnInfecting(g, Sydney, Lima);   // Lima drawn first
            Assert.That(g.Cubes[Lima, 0], Is.EqualTo(1));
            Assert.That(g.Cubes[Sydney, 3], Is.EqualTo(1));
            Assert.That(g.InfectionDiscard.Skip(g.InfectionDiscard.Count - 2), Is.EqualTo(new[] { Lima, Sydney }));
        }

        [Test]
        public void An_outbreak_spreads_to_every_neighbour_and_chains_without_looping()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            g.DebugSetCubes(BuenosAires, 0, 3);
            g.DebugSetCubes(Lima, 0, 3);          // Buenos Aires -> Lima chains; Lima links back to Buenos Aires
            EndTurnInfecting(g, Sydney, BuenosAires);
            Assert.That(g.Outbreaks, Is.EqualTo(2));
            Assert.That(g.Cubes[BuenosAires, 0], Is.EqualTo(3));
            Assert.That(g.Cubes[Lima, 0], Is.EqualTo(3));
            // Sao Paulo receives one from Buenos Aires (and one from Lima if linked); every Lima neighbour gets 1.
            foreach (int nb in Net.Neighbours[Lima].Where(c => c != BuenosAires))
                Assert.That(g.Cubes[nb, 0], Is.GreaterThanOrEqualTo(1), Net.Names[nb]);
            Assert.That(g.Cubes[SaoPaulo, 0], Is.EqualTo(Net.Linked(Lima, SaoPaulo) ? 2 : 1));
            Assert.That(g.Log.Count(e => e.Type == OEventType.Outbreak), Is.EqualTo(2));
        }

        [Test]
        public void A_city_stays_in_outbreak_until_treated_below_three_cubes_of_that_strain()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            g.DebugSetCubes(BuenosAires, 0, 3);
            Assert.That(g.InOutbreak(BuenosAires), Is.False, "three cubes without an outbreak");
            EndTurnInfecting(g, Sydney, BuenosAires);
            Assert.That(g.InOutbreak(BuenosAires), Is.True);
            Assert.That(g.OutbreakStrain[BuenosAires], Is.EqualTo(0));
            Assert.That(g.InOutbreak(Sydney), Is.False);
            g.DebugSetLocation(g.Active, BuenosAires);
            Do(g, Act(ActionType.Treat, 0));
            Assert.That(g.Cubes[BuenosAires, 0], Is.LessThan(3));
            Assert.That(g.InOutbreak(BuenosAires), Is.False, "treated below 3");
            var copy = g.Sandbox(5);
            Assert.That(copy.InOutbreak(BuenosAires), Is.False);
        }

        [Test]
        public void Reaching_the_outbreak_limit_loses()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            g.DebugSetOutbreaks(7);
            g.DebugSetCubes(Sydney, 3, 3);
            EndTurnInfecting(g, Tokyo, Sydney);
            Assert.That(g.Defeat, Is.EqualTo(Defeat.Outbreaks));
            Assert.That(g.IsOver, Is.True);
            Assert.That(g.Cubes[Tokyo, 3], Is.EqualTo(0), "the game stops at the defeat");
        }

        [Test]
        public void Running_out_of_cubes_loses()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            var teal = RegionCities(3).Where(c => c != Sydney).ToArray();
            int placed = 0;
            foreach (int c in teal) { int n = System.Math.Min(3, 24 - placed); g.DebugSetCubes(c, 3, n); placed += n; if (placed == 24) break; }
            Assert.That(g.Supply[3], Is.EqualTo(0));
            EndTurnInfecting(g, Lima, Sydney);
            Assert.That(g.Defeat, Is.EqualTo(Defeat.Cubes));
        }

        [Test]
        public void An_empty_player_deck_loses_when_cards_must_be_drawn()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            g.PlayerDiscard.AddRange(g.PlayerDeck.Where(c => c != Cards.Surge));
            int surges = g.PlayerDeck.Count(c => c == Cards.Surge);
            g.PlayerDeck.Clear();
            g.PlayerDeck.Add(C("Rome"));
            g.PlayerDiscard.Remove(C("Rome"));
            // Keep the card count consistent for the invariants: surges remaining are treated as drawn.
            Do(g, Act(ActionType.Pass));
            Assert.That(g.Defeat, Is.EqualTo(Defeat.PlayerDeck));
            Assert.That(surges, Is.GreaterThan(0));
        }

        [Test]
        public void A_surge_raises_the_rate_strikes_the_bottom_card_with_three_cubes_and_recycles_the_discard_on_top()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int bottom = g.InfectionDeck[0];
            var discardBefore = g.InfectionDiscard.ToList();
            StackPlayerDeck(g, C("Rome"));
            g.PlayerDeck.Remove(Cards.Surge);
            g.PlayerDeck.Add(Cards.Surge);        // the surge is drawn first
            int before = g.SpreadIndex;
            Do(g, Act(ActionType.Pass));
            Assert.That(g.SpreadIndex, Is.EqualTo(before + 1));
            Assert.That(g.SurgesDrawn, Is.EqualTo(1));
            Assert.That(g.Log.Single(e => e.Type == OEventType.Surge).A, Is.EqualTo(bottom));
            int at = g.Log.FindIndex(e => e.Type == OEventType.Surge);
            var strike = g.Log.Skip(at).First(e => e.Type == OEventType.Infected);
            Assert.That((strike.A, strike.B, strike.C), Is.EqualTo((bottom, Net.Region[bottom], 3)), "three cubes on the bottom city");
            // The recycled pile (old discard + the struck city) went on top, so the rate-2 spread step drew from it.
            var recycled = discardBefore.Concat(new[] { bottom }).ToHashSet();
            var spreadCards = g.InfectionDiscard;
            Assert.That(spreadCards.Count, Is.EqualTo(2), "after the recycle the discard holds only this turn's spread cards");
            foreach (int c in spreadCards) Assert.That(recycled, Does.Contain(c), Net.Names[c]);
            Assert.That(g.InfectionDeck.Count, Is.EqualTo(48 - 2));
        }

        [Test]
        public void A_surge_on_a_city_with_cubes_outbreaks_once()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            int bottom = g.InfectionDeck[0];
            g.DebugSetCubes(bottom, Net.Region[bottom], 1);
            g.PlayerDeck.Remove(Cards.Surge);
            g.PlayerDeck.Add(Cards.Surge);
            Do(g, Act(ActionType.Pass));
            Assert.That(g.Cubes[bottom, Net.Region[bottom]], Is.EqualTo(3));
            Assert.That(g.Log.Count(e => e.Type == OEventType.Outbreak && e.A == bottom), Is.EqualTo(1));
        }

        [Test]
        public void Sentinel_blocks_cubes_in_its_city_even_from_outbreaks()
        {
            var g = Quiet(Role.Sentinel, Role.Builder);
            int sentinel = g.Role[0] == (int)Role.Sentinel ? 0 : 1;
            g.DebugSetLocation(sentinel, Toronto);
            g.DebugSetCubes(Chicago, 0, 3);
            EndTurnInfecting(g, Toronto, Chicago);
            Assert.That(g.Outbreaks, Is.EqualTo(1));
            Assert.That(g.Cubes[Toronto, 0], Is.EqualTo(0));
            Assert.That(g.CubesPrevented, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void An_eradicated_strain_is_never_placed()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            g.DebugSetCured(3);
            Assert.That(g.Eradicated[3], Is.True);
            EndTurnInfecting(g, Tokyo, Sydney);
            Assert.That(g.Cubes[Sydney, 3] + g.Cubes[Tokyo, 3], Is.EqualTo(0));
        }

        [Test]
        public void The_safety_limit_truncates_without_a_winner()
        {
            var g = Quiet(Role.Builder, Role.Coordinator);
            Assert.That(g.Config.MaxTurns, Is.EqualTo(400));
            var h = new OutbreakGame(new OutbreakConfig { Players = 2, Seed = 11, MaxTurns = 1,
                Roles = new[] { (int)Role.Builder, (int)Role.Coordinator } });
            for (int c = 0; c < 48; c++) for (int s = 0; s < 4; s++) h.DebugSetCubes(c, s, 0);
            for (int p = 0; p < 2; p++) h.DebugSetHand(p);
            EndTurnInfecting(h, C("Lima"), C("Rome"));
            Assert.That(h.Truncated, Is.True);
            Assert.That(h.Won, Is.False);
            Assert.That(h.Defeat, Is.EqualTo(Defeat.None));
            Assert.That(h.Phase, Is.EqualTo(Phase.GameOver));
        }
    }
}
