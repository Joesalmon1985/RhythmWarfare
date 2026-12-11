using System.Collections.Generic;
using System.Linq;
using Cradle.Core;

namespace Cradle.Runner
{
    /// <summary>State checks that must hold after every action (validation campaign and tests). Null = all hold.</summary>
    public static class CradleInvariants
    {
        public static string Check(CradleGame g)
        {
            var cat = g.Cat;
            // Every card of this game is in exactly one place.
            var where = new Dictionary<int, string>();
            string Put(int id, string place)
            {
                if (where.TryGetValue(id, out var other)) return $"card {id} ({cat[id].Name}) is both in {other} and {place}";
                where[id] = place; return null;
            }
            for (int e = 1; e <= 3; e++) foreach (int id in g.Decks[e]) { var f = Put(id, $"deck {e}"); if (f != null) return f; }
            for (int s = 0; s < g.N; s++)
            {
                foreach (int id in g.Hands[s]) { var f = Put(id, $"hand {s}"); if (f != null) return f; }
                foreach (int id in g.Cities[s].Built) { var f = Put(id, $"city {s}"); if (f != null) return f; }
                foreach (int id in g.StageCards[s]) { var f = Put(id, $"stage {s}"); if (f != null) return f; }
            }
            foreach (int id in g.Discard) { var f = Put(id, "discard"); if (f != null) return f; }
            var all = g.CardsInGame().ToList();
            if (all.Count != 21 * g.N) return $"{all.Count} cards in the game, expected {21 * g.N}";
            if (where.Count != all.Count || all.Any(id => !where.ContainsKey(id))) return $"{where.Count} cards placed, {all.Count} in the game";
            if (g.GuildsInPlay.Count != g.N + 1) return $"{g.GuildsInPlay.Count} guilds in play";
            for (int e = 1; e < g.Era; e++) if (g.Decks[e].Count != 0) return $"era {e} deck not empty";
            if (!g.IsOver && g.Decks[g.Era].Count != 0) return "current era deck not fully dealt";

            for (int s = 0; s < g.N; s++)
            {
                var c = g.Cities[s];
                if (c.Coins < 0) return $"seat {s} has {c.Coins} coins";
                var names = c.Built.Select(id => cat[id].NameId).ToList();
                if (names.Distinct().Count() != names.Count) return $"seat {s} owns two cards of one name";
                for (int n = 0; n < cat.NameCount; n++) if (c.HasName[n] != names.Contains(n)) return $"seat {s} name flag {cat.Names[n]} wrong";
                for (int col = 0; col < Colours.Count; col++)
                    if (c.ColourCount[col] != c.Built.Count(id => (int)cat[id].Colour == col)) return $"seat {s} colour count {col} wrong";
                int shields = c.Built.Sum(id => cat[id].E.Shields) + c.StageDefs.Take(c.Stages).Sum(st => st.E.Shields);
                if (shields != c.Shields) return $"seat {s} shields {c.Shields}, cards give {shields}";
                if (c.Stages > c.StageCount || g.StageCards[s].Count != c.Stages) return $"seat {s} stages {c.Stages}, tucked cards {g.StageCards[s].Count}";
                if (c.Victories + c.Defeats > 2 * (g.IsOver ? 3 : g.Era - 1)) return $"seat {s} has too many conflict tokens";
                if (!g.IsOver && g.Phase == Phase.Choose)
                {
                    int expect = g.Round <= CradleGame.Rounds ? CradleGame.HandSize + 1 - g.Round : (c.HasLastCard ? -1 : 0);
                    if (expect >= 0 && g.Hands[s].Count != expect) return $"seat {s} holds {g.Hands[s].Count} cards in round {g.Round}";
                    if (expect < 0 && g.Hands[s].Count > 1) return $"seat {s} holds {g.Hands[s].Count} cards in round 7";
                }
                for (int r = 0; r < 2 * Res.Count; r++) if (c.Price[r] < 1) return $"seat {s} price below 1";
            }
            if (g.IsOver)
            {
                if (g.Winners.Length == 0) return "game over without a winner";
                if (g.Winners.Any(w => g.IsNeutral(w))) return "the neutral seat won";
                if (g.Hands.Any(h => h.Count > 0)) return "cards left in hands at the end";
                for (int s = 0; s < g.N; s++)
                {
                    int total = g.Final[s].Total;
                    if (g.Winners.Length > 0 && !g.IsNeutral(s) && total > g.Final[g.Winners[0]].Total) return $"seat {s} outscored the winner";
                }
            }
            else
            {
                if (g.CurrentPlayer < 0 || g.CurrentPlayer >= g.N) return $"no deciding seat ({g.CurrentPlayer})";
                if (g.IsNeutral(g.CurrentPlayer) && g.Phase == Phase.Choose) return "the neutral seat is asked to choose";
                if (g.Phase == Phase.Choose && (g.HasPending[g.CurrentPlayer] || !g.IsChooser(g.CurrentPlayer))) return "deciding seat already chose or does not choose";
                for (int s = 0; s < g.CurrentPlayer && g.Phase == Phase.Choose; s++)
                    if (!g.IsNeutral(s) && g.IsChooser(s) && !g.HasPending[s]) return $"seat {s} skipped";
            }
            return null;
        }
    }
}
