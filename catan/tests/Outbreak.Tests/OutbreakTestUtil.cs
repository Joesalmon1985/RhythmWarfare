using System.Collections.Generic;
using System.Linq;
using Outbreak.Core;

namespace Outbreak.Tests
{
    public static class U
    {
        public static readonly Network Net = Network.World;
        public static int C(string name) => Net.City(name);

        /// <summary>
        /// A game with the given roles where nobody holds cards and no city has cubes, at the active player's first
        /// action. Seed fixed so the deck is the same every run.
        /// </summary>
        public static OutbreakGame Quiet(params Role[] roles)
        {
            var g = new OutbreakGame(new OutbreakConfig { Players = roles.Length, Seed = 11, Roles = roles.Select(r => (int)r).ToArray() });
            for (int c = 0; c < Net.CityCount; c++) for (int s = 0; s < Strain.Count; s++) g.DebugSetCubes(c, s, 0);
            for (int p = 0; p < g.N; p++) g.DebugSetHand(p);
            Assert.That(g.Phase, Is.EqualTo(Phase.Actions));
            return g;
        }

        public static List<OAction> Legal(OutbreakGame g) { var l = new List<OAction>(); g.GetLegalActions(l); return l; }

        public static void Do(OutbreakGame g, OAction a) => Assert.That(g.Apply(a), Is.True, $"{a} should be legal in {g.Phase} for p{g.CurrentPlayer}");
        public static void Refuse(OutbreakGame g, OAction a)
        {
            ulong h = g.StateHash();
            Assert.That(g.Apply(a), Is.False, $"{a} should be illegal");
            Assert.That(g.StateHash(), Is.EqualTo(h), "a refused action changes nothing");
        }

        /// <summary>Put cards on top of the player deck (the last one listed is drawn first).</summary>
        public static void StackPlayerDeck(OutbreakGame g, params int[] cardsTopLast)
        {
            foreach (int c in cardsTopLast) { g.PlayerDeck.Remove(c); g.PlayerDiscard.Remove(c); }
            g.PlayerDeck.AddRange(cardsTopLast);
        }

        /// <summary>Put cities on top of the infection deck (the last one listed is drawn first).</summary>
        public static void StackInfection(OutbreakGame g, params int[] citiesTopLast)
        {
            foreach (int c in citiesTopLast) { g.InfectionDeck.Remove(c); g.InfectionDiscard.Remove(c); }
            g.InfectionDeck.AddRange(citiesTopLast);
        }

        public static OAction Act(ActionType t, int a = 0, int b = -1, int c = -1, int d = -1, ulong m = 0) => new OAction(t, a, b, c, d, m);
        public static ulong Mask(params int[] cards) { ulong m = 0; foreach (int c in cards) m |= 1UL << c; return m; }
        public static int[] RegionCities(int region) => Enumerable.Range(0, Net.CityCount).Where(c => Net.Region[c] == region).ToArray();
    }
}
