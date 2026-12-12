#nullable enable
using Cradle.Core;

namespace Cradle.Tests;

/// <summary>Builds positions for rule tests by editing a fresh game's hands and cities directly.</summary>
public static class U
{
    public static Catalogue Cat => Catalogue.Standard;

    /// <summary>Monuments by id: 0 Kiln Terraces (Clay), 1 Cedar Ark (Timber), 2 Ember Forge (Ore), 3 Great Granary
    /// (Grain), 4 Bronze Gate (Bronze), 5 Star Archive (Ink), 6 Saffron Pavilion (Dye).</summary>
    public static CradleGame New(int players = 3, ulong seed = 1, int side = 0, int[]? monuments = null, int startCoins = 4)
    {
        int seats = players == 2 ? 3 : players;
        return new CradleGame(new CradleConfig
        {
            Players = players, Seed = seed, Sides = side, StartCoins = startCoins, Leaders = false,   // base-rule tests (leaders: LeaderTests)
            Monuments = monuments ?? Enumerable.Range(0, seats).ToArray(),
        });
    }

    public static int Id(string name) => Cat.Cards.First(c => c.Name == name).Id;
    public static int Id(string name, int copy) => Cat.Cards.Where(c => c.Name == name).OrderBy(c => c.MinPlayers).ElementAt(copy).Id;

    /// <summary>Puts these cards first in the seat's hand, keeping the hand size (fillers: other era-III civic cards).</summary>
    public static void Hand(CradleGame g, int seat, params string[] names)
    {
        var h = g.Hands[seat];
        int size = h.Count;
        h.Clear();
        foreach (var n in names) h.Add(Id(n));
        foreach (var c in Cat.Cards.Where(c => c.Colour == Colour.Civic && c.Era == 3))
            if (h.Count < size && !h.Contains(c.Id)) h.Add(c.Id);
    }

    /// <summary>Adds built cards to a city (their lasting effects apply; no coins are paid or gained).</summary>
    public static void Built(CradleGame g, int seat, params string[] names)
    {
        foreach (var n in names) g.Cities[seat].AddCard(Cat[Id(n)]);
    }

    public static CAction Sell(CradleGame g, int seat) => new CAction(ActionType.Sell, g.Hands[seat].Last());

    /// <summary>Every choosing seat commits: the given action for listed seats, otherwise it sells its last card.</summary>
    public static void Round(CradleGame g, Dictionary<int, CAction>? acts = null)
    {
        int round = g.Round, era = g.Era;
        while (!g.IsOver && g.Phase == Phase.Choose && g.Round == round && g.Era == era)
        {
            int s = g.CurrentPlayer;
            var a = acts != null && acts.TryGetValue(s, out var x) ? x : Sell(g, s);
            Assert.That(g.Apply(a), Is.True, $"seat {s} action {a} refused");
        }
    }

    public static List<CAction> Legal(CradleGame g)
    {
        var l = new List<CAction>();
        g.GetLegalActions(l);
        return l;
    }

    /// <summary>Plays sells (or skips) until the era changes.</summary>
    public static void FinishEra(CradleGame g)
    {
        int era = g.Era;
        while (!g.IsOver && g.Era == era)
        {
            if (g.Phase == Phase.DiscardBuild) { Assert.That(g.Apply(new CAction(ActionType.Skip, -1))); continue; }
            Assert.That(g.Apply(Sell(g, g.CurrentPlayer)));
        }
    }
}
