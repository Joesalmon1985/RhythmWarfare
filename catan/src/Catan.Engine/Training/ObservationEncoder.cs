using System;
using Catan.Core;

namespace Catan.Training
{
    /// <summary>
    /// Turns an <see cref="Observation"/> (never the game itself) into a fixed-length float vector.
    /// Players are ordered relative to the observer (slot 0 = me, slot 1 = next clockwise ...), so one network can
    /// play any seat. Sizes are fixed for the 30-hex board; absent hexes/vertices/edges/players have present = 0.
    /// Board topology (adjacency) is constant per board size and is exported separately (see TrainServer "spec").
    /// </summary>
    public static class ObservationEncoder
    {
        public const int PhaseCount = 12;
        public const int GlobalSize = PhaseCount + 1 + 4 + 11 + 5 + 1 + 4 + 1 + 1 + 2 + 10 + 1 + 1;
        public const int PlayerSize = 1 + 5 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 5;
        public const int OwnSize = 5 + 5 + 1;
        public const int HexSize = 1 + 6 + 1 + 1 + 1;
        public const int VertexSize = 1 + 6 + 6 + 6;
        public const int EdgeSize = 1 + 6;
        public static readonly int Size = GlobalSize + ActionCodec.MaxPlayers * PlayerSize + OwnSize +
                                          ActionCodec.MaxHexes * HexSize + ActionCodec.MaxVertices * VertexSize + ActionCodec.MaxEdges * EdgeSize;

        public static float[] Encode(Observation o, float[] x = null)
        {
            if (x == null || x.Length != Size) x = new float[Size];
            else Array.Clear(x, 0, x.Length);
            int me = o.Me, n = o.N, i = 0;
            int Rel(int p) => p < 0 ? -1 : (p - me + n) % n;

            // Global
            x[i + (int)o.Phase] = 1; i += PhaseCount;
            x[i++] = Math.Min(o.Turn, 300) / 300f;
            x[i + (n - 3)] = 1; i += 4;
            int roll = o.Die1 + o.Die2;
            if (roll >= 2) x[i + roll - 2] = 1;
            i += 11;
            for (int r = 0; r < 5; r++) x[i++] = o.Bank[r] / (float)o.ResourcesPerType;
            x[i++] = o.DevDeckRemaining / 34f;
            x[i++] = o.InPairedPhase ? 1 : 0;
            x[i++] = o.HasRolled ? 1 : 0;
            x[i++] = o.DevCardPlayedThisPhase ? 1 : 0;
            x[i++] = o.CanProposeTrade ? 1 : 0;
            x[i++] = o.Topo.Extended ? 1 : 0;
            x[i++] = o.FreeRoadsLeft / 2f;
            x[i++] = o.FreeResourcesLeft / 2f;
            x[i++] = o.FreeRoadsLeft > 0 ? 1 : 0;
            for (int r = 0; r < 5; r++) x[i++] = Bundle.Count(o.TradeGive, r) / 4f;
            for (int r = 0; r < 5; r++) x[i++] = Bundle.Count(o.TradeGet, r) / 4f;
            x[i++] = o.TradeProposer == me ? 1 : 0;
            x[i++] = o.DecisionPlayer == me ? 1 : 0;

            // Players, relative order
            for (int s = 0; s < ActionCodec.MaxPlayers; s++)
            {
                if (s >= n) { i += PlayerSize; continue; }
                int p = (me + s) % n;
                x[i++] = 1;
                for (int r = 0; r < 5; r++) x[i++] = o.Hand[p][r] / 10f;
                x[i++] = o.HandSize(p) / 20f;
                x[i++] = o.DevCardCount[p] / 10f;
                x[i++] = o.PublicVictoryPoints[p] / 10f;
                x[i++] = o.RoadsLeft[p] / 15f;
                x[i++] = o.SettlementsLeft[p] / 5f;
                x[i++] = o.CitiesLeft[p] / 4f;
                x[i++] = o.RoadLength[p] / 15f;
                x[i++] = o.DevPlayed[p][(int)DevCard.Knight] / 10f;
                x[i++] = o.LongestRoadHolder == p ? 1 : 0;
                x[i++] = o.LargestArmyHolder == p ? 1 : 0;
                x[i++] = o.Player1 == p ? 1 : 0;
                x[i++] = o.Player2 == p ? 1 : 0;
                x[i++] = o.TurnOwner == p ? 1 : 0;
                x[i++] = o.PendingDiscard[p] / 10f;
                x[i++] = o.TradeAccepted[p] ? 1 : 0;
                for (int t = 0; t < 5; t++) x[i++] = o.DevPlayed[p][t] / 5f;
            }

            // Own hidden information
            for (int t = 0; t < 5; t++) x[i++] = o.MyDevCards[t] / 5f;
            for (int t = 0; t < 5; t++) x[i++] = o.MyPlayableDevCards[t] / 5f;
            x[i++] = o.MyVictoryPoints / 10f;

            // Hexes
            var b = o.Board;
            for (int h = 0; h < ActionCodec.MaxHexes; h++)
            {
                if (h >= o.Topo.HexCount) { i += HexSize; continue; }
                x[i++] = 1;
                x[i + (int)b.HexTerrain[h]] = 1; i += 6;
                x[i++] = b.HexNumber[h] / 12f;
                x[i++] = Board.Pips(b.HexNumber[h]) / 5f;
                x[i++] = o.RobberHex == h ? 1 : 0;
            }
            // Vertices
            for (int v = 0; v < ActionCodec.MaxVertices; v++)
            {
                if (v >= o.Topo.VertexCount) { i += VertexSize; continue; }
                x[i] = 1;
                int owner = Rel(o.VertexOwner[v]);
                if (owner >= 0) x[i + 1 + (o.VertexCity[v] ? 6 : 0) + owner] = 1;
                int hb = b.VertexHarbour[v];
                if (hb >= 0) x[i + 13 + hb] = 1;
                i += VertexSize;
            }
            // Edges
            for (int e = 0; e < ActionCodec.MaxEdges; e++)
            {
                if (e >= o.Topo.EdgeCount) { i += EdgeSize; continue; }
                x[i] = 1;
                int owner = Rel(o.EdgeOwner[e]);
                if (owner >= 0) x[i + 1 + owner] = 1;
                i += EdgeSize;
            }
            if (i != Size) throw new InvalidOperationException($"encoder size mismatch {i} != {Size}");
            return x;
        }
    }
}
