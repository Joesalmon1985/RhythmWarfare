using System.Linq;
using Outbreak.Core;
using static Outbreak.Tests.U;

namespace Outbreak.Tests
{
    public class ActionAndRoleTests
    {
        private static readonly int NYC = C("New York"), Toronto = C("Toronto"), Chicago = C("Chicago"), Dublin = C("Dublin"),
            Lisbon = C("Lisbon"), Sydney = C("Sydney"), Tokyo = C("Tokyo"), Jakarta = C("Jakarta");

        [Test]
        public void Move_only_along_links_and_four_actions_per_turn()
        {
            var g = Quiet(Role.Sentinel, Role.Builder);
            int p = g.Active;
            Refuse(g, Act(ActionType.Move, Chicago));          // not linked to New York
            Do(g, Act(ActionType.Move, Toronto));
            Do(g, Act(ActionType.Move, Chicago));
            Assert.That(g.Location[p], Is.EqualTo(Chicago));
            Assert.That(g.ActionsLeft, Is.EqualTo(2));
            Do(g, Act(ActionType.Move, Toronto));
            Do(g, Act(ActionType.Move, NYC));
            Assert.That(g.Active, Is.Not.EqualTo(p), "after 4 actions the turn passes (draw and spread run automatically)");
        }

        [Test]
        public void Direct_flight_discards_the_destination_card_open_flight_discards_the_current_city()
        {
            var g = Quiet(Role.Sentinel, Role.Builder);
            int p = g.Active;
            g.DebugSetHand(p, Sydney, NYC);
            Refuse(g, Act(ActionType.DirectFlight, Tokyo, Tokyo));
            Do(g, Act(ActionType.DirectFlight, Sydney, Sydney));
            Assert.That(g.Location[p], Is.EqualTo(Sydney));
            Assert.That(g.Hand[p], Is.EqualTo(new[] { NYC }));
            Assert.That(g.PlayerDiscard.Last(), Is.EqualTo(Sydney));
            Refuse(g, Act(ActionType.OpenFlight, Lisbon));      // needs the Sydney card
            g.DebugSetHand(p, Sydney);
            Do(g, Act(ActionType.OpenFlight, Lisbon));
            Assert.That(g.Location[p], Is.EqualTo(Lisbon));
            Assert.That(g.Hand[p], Is.Empty);
        }

        [Test]
        public void Hospital_hop_and_building_hospitals_with_the_six_hospital_limit()
        {
            var g = Quiet(Role.Sentinel, Role.Courier);
            int p = g.Active;
            Refuse(g, Act(ActionType.HospitalHop, Sydney));
            g.DebugSetHospital(Sydney, true);
            Do(g, Act(ActionType.HospitalHop, Sydney));
            Assert.That(g.Location[p], Is.EqualTo(Sydney));
            Refuse(g, Act(ActionType.BuildHospital, Sydney, -1)); // already one here
            Do(g, Act(ActionType.Move, Jakarta));
            g.DebugSetHand(p, Tokyo, Jakarta);
            Refuse(g, Act(ActionType.BuildHospital, Tokyo, -1));  // wrong card
            foreach (var c in new[] { C("Cairo"), C("Lima"), C("Rome"), C("Delhi") }) g.DebugSetHospital(c, true);
            Assert.That(g.HospitalsPlaced, Is.EqualTo(6));
            Refuse(g, Act(ActionType.BuildHospital, Jakarta, -1)); // none left in supply: one must be moved
            Do(g, Act(ActionType.BuildHospital, Jakarta, C("Lima")));
            Assert.That(g.Hospital[Jakarta], Is.True);
            Assert.That(g.Hospital[C("Lima")], Is.False);
            Assert.That(g.HospitalsPlaced, Is.EqualTo(6));
        }

        [Test]
        public void Builder_builds_with_any_card_of_the_city_colour()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            if (g.Role[g.Active] != (int)Role.Builder) g = PassTurn(g);
            int p = g.Active;
            Do(g, Act(ActionType.Move, Toronto));
            g.DebugSetHand(p, C("Lima"), Sydney);   // Lima is Green like Toronto
            Refuse(g, Act(ActionType.BuildHospital, Sydney, -1));
            Do(g, Act(ActionType.BuildHospital, C("Lima"), -1));
            Assert.That(g.Hospital[Toronto], Is.True);
        }

        [Test]
        public void Treat_removes_one_cube_or_all_once_cured_and_eradication_follows()
        {
            var g = Quiet(Role.Sentinel, Role.Builder);
            int p = g.Active;
            g.DebugSetCubes(NYC, 0, 3);
            g.DebugSetCubes(Toronto, 0, 1);
            Do(g, Act(ActionType.Treat, 0));
            Assert.That(g.Cubes[NYC, 0], Is.EqualTo(2));
            g.DebugSetCured(0);
            Do(g, Act(ActionType.Treat, 0));
            Assert.That(g.Cubes[NYC, 0], Is.EqualTo(0));
            Assert.That(g.Eradicated[0], Is.False, "one cube is still in Toronto");
            Do(g, Act(ActionType.Move, Toronto));
            Do(g, Act(ActionType.Treat, 0));
            Assert.That(g.Eradicated[0], Is.True);
            Assert.That(g.CubesTreated, Is.EqualTo(4));
        }

        [Test]
        public void Field_surgeon_treats_two_cubes()
        {
            var g = Quiet(Role.FieldSurgeon, Role.Builder);
            if (g.Role[g.Active] != (int)Role.FieldSurgeon) g = PassTurn(g);
            g.DebugSetCubes(NYC, 1, 3);
            Do(g, Act(ActionType.Treat, 1));
            Assert.That(g.Cubes[NYC, 1], Is.EqualTo(1));
            Do(g, Act(ActionType.Treat, 1));
            Assert.That(g.Cubes[NYC, 1], Is.EqualTo(0));
        }

        [Test]
        public void Share_gives_or_takes_the_current_city_card_in_the_same_city()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(p, NYC, Sydney);
            Refuse(g, Act(ActionType.Give, Sydney, q));         // only the current city's card
            Do(g, Act(ActionType.Give, NYC, q));
            Assert.That(g.Hand[q], Is.EqualTo(new[] { NYC }));
            Do(g, Act(ActionType.Take, NYC, q));
            Assert.That(g.Hand[p], Does.Contain(NYC));
            g.DebugSetLocation(q, Toronto);
            Refuse(g, Act(ActionType.Give, NYC, q));            // not in the same city (and nobody is the Courier)
            Assert.That(g.Shares, Is.EqualTo(2));
        }

        [Test]
        public void Courier_shares_with_a_neighbouring_city()
        {
            var g = Quiet(Role.Courier, Role.Builder);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(p, NYC);
            g.DebugSetLocation(q, Toronto);                     // linked to New York
            Do(g, Act(ActionType.Give, NYC, q));
            Assert.That(g.Hand[q], Is.EqualTo(new[] { NYC }));
            g.DebugSetLocation(q, Chicago);                     // two links away
            Refuse(g, Act(ActionType.Take, NYC, q));
        }

        [Test]
        public void Receiving_a_card_above_the_hand_limit_makes_the_receiver_discard_at_once()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active, q = 1 - p;
            g.DebugSetHand(p, NYC);
            g.DebugSetHand(q, RegionCities(3).Take(7).ToArray());
            Do(g, Act(ActionType.Give, NYC, q));
            Assert.That(g.Phase, Is.EqualTo(Phase.Discard));
            Assert.That(g.CurrentPlayer, Is.EqualTo(q));
            Refuse(g, Act(ActionType.Move, Toronto));
            Do(g, Act(ActionType.Discard, NYC));
            Assert.That(g.Phase, Is.EqualTo(Phase.Actions));
            Assert.That(g.CurrentPlayer, Is.EqualTo(p));
            Assert.That(g.ActionsLeft, Is.EqualTo(3));
        }

        [Test]
        public void Cure_needs_a_hospital_and_four_cards_of_the_colour_and_four_cures_win()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            Assert.That(g.Config.CureCards, Is.EqualTo(4), "rules version 2");
            int p = g.Active;
            var green = RegionCities(0);
            g.DebugSetHand(p, green.Take(4).ToArray());
            Do(g, Act(ActionType.Move, Toronto));
            Refuse(g, Act(ActionType.Cure, 0, m: Mask(green.Take(4).ToArray())));   // no hospital in Toronto
            Do(g, Act(ActionType.Move, NYC));
            Refuse(g, Act(ActionType.Cure, 0, m: Mask(green.Take(3).ToArray())));   // three cards are not enough
            Do(g, Act(ActionType.Cure, 0, m: Mask(green.Take(4).ToArray())));
            Assert.That(g.Cured[0], Is.True);
            Assert.That(g.Eradicated[0], Is.True, "no Green cubes on the board");
            Assert.That(g.Hand[p], Is.Empty);
            for (int s = 1; s < 3; s++) g.DebugSetCured(s);
            g.DebugSetHand(p, RegionCities(3).Take(4).ToArray());
            Do(g, Act(ActionType.Cure, 3, m: Mask(RegionCities(3).Take(4).ToArray())));
            Assert.That(g.Won, Is.True);
            Assert.That(g.IsOver, Is.True);
            Assert.That(Legal(g), Is.Empty);
        }

        [Test]
        public void The_cure_size_is_a_setting_and_version_1_needed_five()
        {
            var g = new OutbreakGame(new OutbreakConfig { Players = 2, Seed = 11, CureCards = 5, Roles = new[] { (int)Role.Builder, (int)Role.Sentinel } });
            int p = g.Active;
            var green = RegionCities(0);
            g.DebugSetHand(p, green.Take(5).ToArray());
            Refuse(g, Act(ActionType.Cure, 0, m: Mask(green.Take(4).ToArray())));
            Do(g, Act(ActionType.Cure, 0, m: Mask(green.Take(5).ToArray())));
        }

        [Test]
        public void Cure_offers_every_choice_of_cards_and_the_geneticist_may_use_one_other_colour()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active;
            g.DebugSetHand(p, RegionCities(1).Take(6).ToArray());
            Assert.That(Legal(g).Count(a => a.Type == ActionType.Cure), Is.EqualTo(15), "C(6,4)");

            var h = Quiet(Role.Geneticist, Role.Sentinel);
            if (h.Role[h.Active] != (int)Role.Geneticist) h = PassTurn(h);
            int gp = h.Active;
            var three = RegionCities(1).Take(3).ToArray();
            h.DebugSetHand(gp, three.Concat(new[] { Sydney }).ToArray());
            Do(h, Act(ActionType.Cure, 1, m: Mask(three.Concat(new[] { Sydney }).ToArray())));
            Assert.That(h.Cured[1], Is.True);
        }

        [Test]
        public void Coordinator_moves_another_pawn_to_a_neighbour_or_swaps_places()
        {
            var g = Quiet(Role.Coordinator, Role.Builder);
            if (g.Role[g.Active] != (int)Role.Coordinator) g = PassTurn(g);
            int p = g.Active, q = 1 - p;
            Do(g, Act(ActionType.CoordinatorMove, q, Toronto));
            Assert.That(g.Location[q], Is.EqualTo(Toronto));
            Refuse(g, Act(ActionType.CoordinatorMove, q, Sydney));
            Do(g, Act(ActionType.CoordinatorSwap, q));
            Assert.That(g.Location[p], Is.EqualTo(Toronto));
            Assert.That(g.Location[q], Is.EqualTo(NYC));
        }

        [Test]
        public void Navigator_flies_to_any_city_of_a_card_colour()
        {
            var g = Quiet(Role.Navigator, Role.Builder);
            if (g.Role[g.Active] != (int)Role.Navigator) g = PassTurn(g);
            int p = g.Active;
            g.DebugSetHand(p, Jakarta);                          // Teal
            Do(g, Act(ActionType.DirectFlight, Tokyo, Jakarta)); // Tokyo is Teal
            Assert.That(g.Location[p], Is.EqualTo(Tokyo));
            Assert.That(g.Hand[p], Is.Empty);

            var other = Quiet(Role.Builder, Role.Sentinel);
            other.DebugSetHand(other.Active, Jakarta);
            Refuse(other, Act(ActionType.DirectFlight, Tokyo, Jakarta));
        }

        [Test]
        public void Pass_ends_the_action_step()
        {
            var g = Quiet(Role.Builder, Role.Sentinel);
            int p = g.Active;
            Do(g, Act(ActionType.Pass));
            Assert.That(g.Active, Is.EqualTo(1 - p));
        }

        /// <summary>Ends the current turn quietly (nobody holds events, the board is clear except what the turn infects).</summary>
        public static OutbreakGame PassTurn(OutbreakGame g)
        {
            Do(g, Act(ActionType.Pass));
            while (g.Phase == Phase.Discard) Do(g, Act(ActionType.Discard, g.Hand[g.CurrentPlayer][0]));
            for (int c = 0; c < 48; c++) for (int s = 0; s < 4; s++) g.DebugSetCubes(c, s, 0);
            for (int p = 0; p < g.N; p++) g.DebugSetHand(p);
            Assert.That(g.Phase, Is.EqualTo(Phase.Actions));
            return g;
        }
    }
}
