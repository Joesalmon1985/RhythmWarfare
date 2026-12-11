using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Outbreak.Core;
using static Outbreak.Tests.U;

namespace Outbreak.Tests
{
    public class BoardAndSetupTests
    {
        [Test]
        public void Network_has_48_cities_in_four_regions_of_12_and_97_links()
        {
            Assert.That(Net.CityCount, Is.EqualTo(48));
            for (int r = 0; r < 4; r++) Assert.That(RegionCities(r).Length, Is.EqualTo(12));
            Assert.That(Net.LinkCount, Is.EqualTo(97));
            for (int a = 0; a < 48; a++)
            {
                Assert.That(Net.Linked(a, a), Is.False);
                foreach (int b in Net.Neighbours[a]) Assert.That(Net.Linked(b, a), Is.True);
            }
            // Connected.
            var seen = new bool[48]; var q = new System.Collections.Generic.Queue<int>(); q.Enqueue(0); seen[0] = true;
            while (q.Count > 0) foreach (int b in Net.Neighbours[q.Dequeue()]) if (!seen[b]) { seen[b] = true; q.Enqueue(b); }
            Assert.That(seen.All(x => x), Is.True);
        }

        [Test]
        public void Engine_network_matches_the_generated_data_file_exactly()
        {
            string json = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../outbreak/world_network.json"));
            var links = Regex.Matches(json, @"\[\s*(\d+),\s*(\d+)\s*\]").Select(m => (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))).ToList();
            Assert.That(links.Count, Is.EqualTo(97));
            var expected = new bool[48, 48];
            foreach (var (a, b) in links) expected[a, b] = expected[b, a] = true;
            for (int a = 0; a < 48; a++) for (int b = 0; b < 48; b++) Assert.That(Net.Linked(a, b), Is.EqualTo(expected[a, b]), $"{a}-{b}");
            Assert.That(Net.Names[C("New York")], Is.EqualTo("New York"));
            Assert.That(Net.Neighbours[C("New York")].Length, Is.EqualTo(7));
        }

        [TestCase(2, 4)] [TestCase(3, 3)] [TestCase(4, 2)] [TestCase(5, 2)] [TestCase(6, 2)]
        public void Setup_deals_hands_infects_nine_cities_and_places_pawns(int players, int hand)
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var g = new OutbreakGame(new OutbreakConfig { Players = players, Seed = seed });
                int nyc = C("New York");
                Assert.That(g.Location.All(l => l == nyc), Is.True);
                Assert.That(g.Hospital[nyc], Is.True);
                Assert.That(g.HospitalsPlaced, Is.EqualTo(1));
                Assert.That(g.Role.Distinct().Count(), Is.EqualTo(players));
                // 3 cities x 3, 3 x 2, 3 x 1 unless the Sentinel stood in a drawn city (only New York is possible).
                var perCity = Enumerable.Range(0, 48).Select(c => g.CubesOn(c)).Where(n => n > 0).OrderBy(n => n).ToArray();
                bool sentinel = g.Role.Contains((int)Role.Sentinel) && g.InfectionDiscard.Contains(nyc);
                if (!sentinel) Assert.That(perCity, Is.EqualTo(new[] { 1, 1, 1, 2, 2, 2, 3, 3, 3 }));
                Assert.That(g.InfectionDiscard.Count, Is.EqualTo(9));
                Assert.That(g.Outbreaks, Is.EqualTo(0));
                for (int p = 0; p < players; p++)
                    Assert.That(g.Hand[p].Count, Is.EqualTo(hand), "hands are dealt before anything else; nobody has drawn yet");
                Assert.That(g.PlayerDeck.Count, Is.EqualTo(53 - players * hand + 5));
                Assert.That(Runner.OutbreakInvariants.Check(g), Is.Null);
            }
        }

        [TestCase(4)] [TestCase(5)] [TestCase(6)]
        public void Each_part_of_the_player_deck_holds_exactly_one_surge(int surges)
        {
            var g = new OutbreakGame(new OutbreakConfig { Players = 4, Seed = 3, Surges = surges });
            int rest = g.PlayerDeck.Count - surges;
            // Walk from the top (end of the list): pile i has rest/surges (+1 for the first rest%surges piles) cards plus its surge.
            int pos = g.PlayerDeck.Count;
            for (int i = 0; i < surges; i++)
            {
                int size = rest / surges + (i < rest % surges ? 1 : 0) + 1;
                var pile = g.PlayerDeck.GetRange(pos - size, size);
                Assert.That(pile.Count(c => c == Cards.Surge), Is.EqualTo(1), $"pile {i}");
                pos -= size;
            }
            Assert.That(pos, Is.EqualTo(0));
        }

        [Test]
        public void Same_seed_same_game_and_fixed_roles_are_respected()
        {
            var a = new OutbreakGame(new OutbreakConfig { Players = 3, Seed = 99 });
            var b = new OutbreakGame(new OutbreakConfig { Players = 3, Seed = 99 });
            Assert.That(a.StateHash(), Is.EqualTo(b.StateHash()));
            Assert.That(new OutbreakGame(new OutbreakConfig { Players = 3, Seed = 100 }).StateHash(), Is.Not.EqualTo(a.StateHash()));
            var c = new OutbreakGame(new OutbreakConfig { Players = 2, Seed = 1, Roles = new[] { (int)Role.Navigator, (int)Role.Builder } });
            Assert.That(c.Role, Is.EqualTo(new[] { (int)Role.Navigator, (int)Role.Builder }));
            Assert.Throws<System.ArgumentException>(() => new OutbreakGame(new OutbreakConfig { Players = 2, Roles = new[] { 1, 1 } }));
            Assert.Throws<System.ArgumentException>(() => new OutbreakGame(new OutbreakConfig { Players = 7 }));
        }
    }
}
