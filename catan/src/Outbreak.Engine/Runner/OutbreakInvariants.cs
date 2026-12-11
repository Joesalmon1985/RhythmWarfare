using System.Collections.Generic;
using System.Text;
using Outbreak.Core;

namespace Outbreak.Runner
{
    /// <summary>Consistency checks that must hold after every action. Returns null when all hold, else a description.</summary>
    public static class OutbreakInvariants
    {
        public static string Check(OutbreakGame g)
        {
            var sb = new StringBuilder();
            var cfg = g.Config;
            int cities = g.Net.CityCount;

            // Cubes: 0..3 per city and strain; supply + board = total; eradicated => cured and none on the board.
            for (int s = 0; s < Strain.Count; s++)
            {
                int board = 0;
                for (int c = 0; c < cities; c++)
                {
                    int n = g.Cubes[c, s];
                    if (n < 0 || n > 3) sb.Append($"city {c} has {n} cubes of strain {s}; ");
                    board += n;
                }
                if (board + g.Supply[s] != cfg.CubesPerStrain) sb.Append($"strain {s}: {board} on board + {g.Supply[s]} supply != {cfg.CubesPerStrain}; ");
                if (g.Supply[s] < 0) sb.Append($"strain {s} supply negative; ");
                if (g.Eradicated[s] && (!g.Cured[s] || board > 0)) sb.Append($"strain {s} eradicated while uncured or on board; ");
            }

            // Player cards: every card exactly once across hands, deck and discard; surges in deck + drawn = configured.
            var seen = new int[Cards.Count];
            int surgesInDeck = 0;
            foreach (int c in g.PlayerDeck) { if (c == Cards.Surge) surgesInDeck++; else seen[c]++; }
            foreach (int c in g.PlayerDiscard) seen[c]++;
            for (int p = 0; p < g.N; p++) foreach (int c in g.Hand[p]) seen[c]++;
            for (int c = 0; c < Cards.Count; c++) if (seen[c] != 1) sb.Append($"card {c} appears {seen[c]} times; ");
            if (surgesInDeck + g.SurgesDrawn != cfg.Surges) sb.Append($"surges: {surgesInDeck} in deck + {g.SurgesDrawn} drawn != {cfg.Surges}; ");
            foreach (int c in g.PlayerDiscard) if (c == Cards.Surge) sb.Append("a surge in the discard pile; ");

            // Infection cards: each city exactly once across deck and discard.
            var inf = new int[cities];
            foreach (int c in g.InfectionDeck) inf[c]++;
            foreach (int c in g.InfectionDiscard) inf[c]++;
            for (int c = 0; c < cities; c++) if (inf[c] != 1) sb.Append($"infection card {c} appears {inf[c]} times; ");

            // Hospitals.
            int hosp = 0, any = 0;
            for (int c = 0; c < cities; c++)
            {
                if (g.Hospital[c] && !g.CityHospital[c]) hosp++;
                if (g.Hospital[c]) any++;
                if (g.CityHospital[c] && !g.Hospital[c]) sb.Append($"city hospital in {c} not counted as a hospital; ");
            }
            if (hosp != g.HospitalsPlaced) sb.Append($"{hosp} standalone hospitals on the board but {g.HospitalsPlaced} placed; ");
            if (hosp > cfg.Hospitals || any < 1) sb.Append($"{hosp} standalone hospitals, {any} in all; ");

            // Players, roles, hand limit at decisions other than discarding.
            var roles = new HashSet<int>();
            for (int p = 0; p < g.N; p++)
            {
                if (!roles.Add(g.Role[p])) sb.Append($"role {g.Role[p]} used twice; ");
                if (g.Location[p] < 0 || g.Location[p] >= cities) sb.Append($"player {p} off the board; ");
                if (!g.IsOver && g.Phase != Phase.Discard && g.Hand[p].Count > cfg.HandLimit) sb.Append($"player {p} holds {g.Hand[p].Count} cards outside a discard; ");
            }

            // Tracks and outcome.
            if (g.Outbreaks < 0 || (g.Outbreaks >= cfg.OutbreakLimit && g.Defeat != Defeat.Outbreaks)) sb.Append($"outbreaks {g.Outbreaks} without defeat; ");
            if (g.Won && (g.CuredCount != Strain.Count || g.Defeat != Defeat.None)) sb.Append("won without all cures or also lost; ");
            if (!g.IsOver && (g.CurrentPlayer < 0 || g.CurrentPlayer >= g.N)) sb.Append("no decider while the game runs; ");
            if (!g.IsOver && g.Phase == Phase.Actions && g.CurrentPlayer != g.Active) sb.Append("an action decision by a non-active player; ");
            if (!g.IsOver)
            {
                var legal = new List<OAction>();
                g.GetLegalActions(legal);
                if (legal.Count == 0) sb.Append("no legal action while the game runs; ");
            }
            return sb.Length == 0 ? null : sb.ToString();
        }
    }
}
