using System;
using Catan.Core;

namespace Catan.Training
{
    /// <summary>
    /// A few numbers describing one legal action, computed only from the Observation (public board, own hand).
    /// The network weights these with state-dependent weights, so what it learns about "a 10-pip corner" or
    /// "robbing the leader" applies to every corner and both board sizes, instead of one output per board slot.
    /// The first three entries are advisor votes: 1 if that heuristic style would choose this action here.
    /// </summary>
    public static class ActionFeatures
    {
        public const int Count = 24;
        public const int Advisors = 3;
        public static readonly string[] AdvisorNames = { "balanced", "development", "expansionist" };

        /// <summary>Per-decision scratch derived from the observation.</summary>
        public sealed class Context
        {
            public Observation O;
            public readonly double[] MyProd = new double[5];
            public bool[] Open = new bool[0];

            public void Set(Observation o)
            {
                O = o;
                var topo = o.Topo;
                if (Open.Length != topo.VertexCount) Open = new bool[topo.VertexCount];
                for (int v = 0; v < topo.VertexCount; v++)
                {
                    bool open = o.VertexOwner[v] == -1;
                    if (open) foreach (int n in topo.VertexNeighbors[v]) if (o.VertexOwner[n] != -1) { open = false; break; }
                    Open[v] = open;
                }
                Array.Clear(MyProd, 0, 5);
                for (int v = 0; v < topo.VertexCount; v++)
                {
                    if (o.VertexOwner[v] != o.Me) continue;
                    int mult = o.VertexCity[v] ? 2 : 1;
                    foreach (int h in topo.VertexHexes[v])
                    {
                        int r = Res.Produces(o.Board.HexTerrain[h]);
                        if (r >= 0 && h != o.RobberHex) MyProd[r] += Board.Pips(o.Board.HexNumber[h]) * mult;
                    }
                }
            }

            public int VertexPips(int v)
            {
                int t = 0;
                foreach (int h in O.Topo.VertexHexes[v]) if (h != O.RobberHex) t += Board.Pips(O.Board.HexNumber[h]);
                return t;
            }
        }

        /// <summary>Writes the features of <paramref name="a"/> into phi[offset .. offset+Count) (advisor votes excluded).</summary>
        public static void Compute(Context c, GameAction a, float[] phi, int offset)
        {
            var o = c.O; var topo = o.Topo; var b = o.Board;
            int me = o.Me;
            switch (a.Type)
            {
                case ActionType.PlaceSettlement:
                case ActionType.BuildCity:
                {
                    int v = a.Arg, seen = 0, fresh = 0;
                    foreach (int h in topo.VertexHexes[v])
                    {
                        int r = Res.Produces(b.HexTerrain[h]);
                        if (r < 0 || h == o.RobberHex) continue;
                        int pips = Board.Pips(b.HexNumber[h]);
                        phi[offset + 4 + r] += pips / 6f;
                        if ((seen & (1 << r)) == 0) { seen |= 1 << r; if (c.MyProd[r] == 0) fresh++; }
                    }
                    phi[offset + 3] = c.VertexPips(v) / 15f;
                    phi[offset + 9] = fresh / 3f;
                    int hb = b.VertexHarbour[v];
                    if (hb == Harbour.Generic) phi[offset + 10] = 1;
                    else if (hb >= 0) phi[offset + 11] = (float)Math.Min(1.0, c.MyProd[hb] / 6.0);
                    break;
                }
                case ActionType.PlaceRoad:
                {
                    int e = a.Arg;
                    float best1 = 0, best2 = 0;
                    foreach (int v in new[] { topo.EdgeA[e], topo.EdgeB[e] })
                    {
                        if (c.Open[v]) best1 = Math.Max(best1, c.VertexPips(v) / 15f);
                        foreach (int w in topo.VertexNeighbors[v])
                            if (c.Open[w]) best2 = Math.Max(best2, c.VertexPips(w) / 15f);
                    }
                    phi[offset + 12] = best1;
                    phi[offset + 13] = best2;
                    break;
                }
                case ActionType.MoveRobber:
                {
                    int h = a.Arg, theirs = 0, mine = 0, topVp = 0;
                    foreach (int v in topo.HexVertices[h])
                    {
                        int p = o.VertexOwner[v];
                        if (p < 0) continue;
                        int w = o.VertexCity[v] ? 2 : 1;
                        if (p == me) mine += w;
                        else { theirs += w; topVp = Math.Max(topVp, o.PublicVictoryPoints[p]); }
                    }
                    phi[offset + 14] = theirs / 6f;
                    phi[offset + 15] = mine / 3f;
                    phi[offset + 16] = Board.Pips(b.HexNumber[h]) / 5f;
                    phi[offset + 17] = topVp / 10f;
                    break;
                }
                case ActionType.StealFrom:
                case ActionType.ConfirmTrade:
                    phi[offset + 18] = o.HandSize(a.Arg) / 10f;
                    phi[offset + 19] = o.PublicVictoryPoints[a.Arg] / 10f;
                    break;
                case ActionType.Discard:
                    Trade(c, 1 << (6 * a.Arg), 0, phi, offset);
                    break;
                case ActionType.MaritimeTrade:
                    Trade(c, 1 << (6 * a.Arg), 1 << (6 * a.Arg2), phi, offset);
                    break;
                case ActionType.ProposeTrade:
                    Trade(c, a.Give, a.Get, phi, offset);
                    break;
                case ActionType.AcceptTrade:
                    Trade(c, o.TradeGet, o.TradeGive, phi, offset);   // I give what the proposer wants
                    phi[offset + 19] = o.TradeProposer >= 0 ? o.PublicVictoryPoints[o.TradeProposer] / 10f : 0;
                    break;
                case ActionType.TakeResource:
                case ActionType.PlayMonopoly:
                    Trade(c, 0, 1 << (6 * a.Arg), phi, offset);
                    break;
            }
        }

        private static void Trade(Context c, int give, int get, float[] phi, int offset)
        {
            var hand = c.O.Hand[c.O.Me];
            for (int r = 0; r < Res.Count; r++)
            {
                int g = Bundle.Count(give, r), t = Bundle.Count(get, r);
                phi[offset + 20] += (float)(g * c.MyProd[r] / 15.0);
                phi[offset + 21] += g * hand[r] / 10f;
                phi[offset + 22] += (float)(t * c.MyProd[r] / 15.0);
                phi[offset + 23] += t * hand[r] / 10f;
            }
        }
    }
}
