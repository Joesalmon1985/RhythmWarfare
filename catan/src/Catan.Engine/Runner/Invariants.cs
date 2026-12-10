using System;
using System.Collections.Generic;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>
    /// Whole-state consistency checks run after every action in validation runs and tests.
    /// Returns null when everything holds, otherwise a description of the first violation.
    /// </summary>
    public static class Invariants
    {
        public static string Check(Game g)
        {
            int n = g.N;
            // Resource conservation and non-negative holdings.
            for (int r = 0; r < Res.Count; r++)
            {
                if (g.Bank[r] < 0) return $"bank {Res.Names[r]} negative";
                int total = g.Bank[r];
                for (int p = 0; p < n; p++)
                {
                    if (g.Hand[p][r] < 0) return $"player {p} has negative {Res.Names[r]}";
                    total += g.Hand[p][r];
                }
                if (total != g.ResourcesPerType) return $"{Res.Names[r]} total {total} != {g.ResourcesPerType}";
            }
            // Development cards: deck + hands + played = composition, never duplicated.
            var count = new int[5];
            for (int p = 0; p < n; p++)
            {
                foreach (var d in g.DevHand[p]) count[(int)d.Card]++;
                for (int t = 0; t < 5; t++) count[t] += g.DevPlayed[p][t];
            }
            for (int i = 0; i < g.DevDeckRemaining; i++) count[(int)g.SpectatorPeekDeck(i)]++;
            for (int t = 0; t < 5; t++) if (count[t] != g.DevCardTotals[t]) return $"dev card {(DevCard)t} count {count[t]} != {g.DevCardTotals[t]}";
            for (int p = 0; p < n; p++) if (g.DevPlayed[p][(int)DevCard.VictoryPoint] != 0) return "a VP card was played";

            // Pieces on the board match pieces used, within limits.
            var settlements = new int[n]; var cities = new int[n]; var roads = new int[n];
            for (int v = 0; v < g.Topo.VertexCount; v++)
            {
                int o = g.VertexOwner[v];
                if (o < -1 || o >= n) return "bad vertex owner";
                if (o < 0) { if (g.VertexCity[v]) return "city without owner"; continue; }
                if (g.VertexCity[v]) cities[o]++; else settlements[o]++;
                foreach (int nb in g.Topo.VertexNeighbors[v]) if (g.VertexOwner[nb] != -1) return $"distance rule broken at {v}-{nb}";
            }
            for (int e = 0; e < g.Topo.EdgeCount; e++)
            {
                int o = g.EdgeOwner[e];
                if (o < -1 || o >= n) return "bad edge owner";
                if (o >= 0) roads[o]++;
            }
            for (int p = 0; p < n; p++)
            {
                if (settlements[p] + g.SettlementsLeft[p] != Game.SettlementPieces) return $"player {p} settlement pieces mismatch";
                if (cities[p] + g.CitiesLeft[p] != Game.CityPieces) return $"player {p} city pieces mismatch";
                if (roads[p] + g.RoadsLeft[p] != Game.RoadPieces) return $"player {p} road pieces mismatch";
                if (g.SettlementsLeft[p] < 0 || g.CitiesLeft[p] < 0 || g.RoadsLeft[p] < 0) return $"player {p} exceeded a piece limit";
                if (g.RoadLength[p] != g.ComputeLongestRoad(p)) return $"player {p} cached road length stale";
            }
            // Every road touches its owner's building or another of its own roads (roads are only built connected).
            for (int e = 0; e < g.Topo.EdgeCount; e++)
            {
                int o = g.EdgeOwner[e];
                if (o < 0) continue;
                if (!Touches(g, o, g.Topo.EdgeA[e], e) && !Touches(g, o, g.Topo.EdgeB[e], e)) return $"road {e} of player {o} is isolated";
            }
            // Longest Road holder must have at least 5 and no one strictly longer.
            if (g.LongestRoadHolder >= 0)
            {
                int h = g.LongestRoadHolder;
                if (g.RoadLength[h] < 5) return "Longest Road holder below 5";
                for (int p = 0; p < n; p++) if (g.RoadLength[p] > g.RoadLength[h]) return "someone has a longer road than the holder";
            }
            else
            {
                int max = 0, cnt = 0;
                for (int p = 0; p < n; p++) { if (g.RoadLength[p] > max) { max = g.RoadLength[p]; cnt = 1; } else if (g.RoadLength[p] == max) cnt++; }
                if (max >= 5 && cnt == 1) return "a unique longest road of 5+ has no tile";
            }
            if (g.LargestArmyHolder < 0)
            {
                for (int p = 0; p < n; p++) if (g.KnightsPlayed(p) >= 3) return "3+ knights played but no Largest Army";
            }
            if (g.LargestArmyHolder >= 0)
            {
                int h = g.LargestArmyHolder;
                if (g.KnightsPlayed(h) < 3) return "Largest Army holder below 3";
                for (int p = 0; p < n; p++) if (g.KnightsPlayed(p) > g.KnightsPlayed(h)) return "someone has more knights than the holder";
            }
            if (g.Winner >= 0 && g.TotalVictoryPoints(g.Winner) < GameConfig.VictoryPointsToWin) return "winner below 10 VP";
            if (g.Winner >= 0 && g.Truncated) return "truncated game has a winner";
            if (g.RobberHex < 0 || g.RobberHex >= g.Topo.HexCount) return "robber off board";
            return null;
        }

        private static bool Touches(Game g, int p, int v, int except)
        {
            if (g.VertexOwner[v] == p) return true;
            foreach (int e in g.Topo.VertexEdges[v]) if (e != except && g.EdgeOwner[e] == p) return true;
            return false;
        }

        /// <summary>
        /// Throws a batch of illegal or random actions at the game and checks that every rejected one left the
        /// state hash unchanged. Accepted actions are not applied (the probe works on the original game only via
        /// IsLegal and rejected Apply calls).
        /// </summary>
        public static string ProbeIllegal(Game g, Rng rng, int probes = 8)
        {
            ulong h = g.StateHash();
            int rejectedBefore = g.RejectedActionCount;
            for (int i = 0; i < probes; i++)
            {
                var t = (ActionType)rng.Next(20);
                var a = new GameAction(t, rng.Next(120) - 5, rng.Next(7) - 1, rng.Next(4) == 0 ? rng.Next(1 << 12) : 0, rng.Next(4) == 0 ? rng.Next(1 << 12) : 0);
                if (g.IsLegal(a)) continue;
                if (g.Apply(a)) return $"illegal action accepted: {a}";
                if (g.StateHash() != h) return $"rejected action changed state: {a}";
            }
            // Wrong player.
            int cur = g.CurrentPlayer;
            if (cur >= 0)
            {
                int other = (cur + 1) % g.N;
                var legal = new List<GameAction>();
                g.GetLegalActions(legal);
                if (legal.Count > 0 && g.Apply(other, legal[0])) return "action by the wrong player accepted";
                if (g.StateHash() != h) return "wrong-player action changed state";
            }
            return null;
        }
    }
}
