using System;
using System.Collections.Generic;
using Catan.Core;
using Outbreak.Core;

namespace IslandMapper
{
    /// <summary>Fixed CATAN geometry for one board size, plus the derived facts the optimiser needs.</summary>
    public sealed class Board
    {
        public const int Cities = 48;
        public readonly bool Extended;
        public readonly string Name;
        public readonly BoardTopology T;
        public readonly int V, E, Pairs, Singles;
        public readonly double[] X, Y;
        public readonly int[] EA, EB;
        public readonly int[][] Nb;
        public readonly bool[] Coast;
        public readonly double MinX, MaxX, MinY, MaxY;

        public Board(bool extended)
        {
            Extended = extended;
            Name = extended ? "extended" : "base";
            T = BoardTopology.Get(extended);
            V = T.VertexCount; E = T.EdgeCount;
            Pairs = V - Cities; Singles = Cities - Pairs;
            if (Pairs < 0 || Singles < 0) throw new InvalidOperationException($"{Name}: {V} vertices cannot hold 48 districts of 1-2 vertices.");
            X = T.VertexX; Y = T.VertexY; EA = T.EdgeA; EB = T.EdgeB; Nb = T.VertexNeighbors;
            Coast = new bool[V];
            foreach (int e in T.CoastEdges) { Coast[EA[e]] = true; Coast[EB[e]] = true; }
            MinX = MaxX = X[0]; MinY = MaxY = Y[0];
            for (int v = 1; v < V; v++)
            {
                MinX = Math.Min(MinX, X[v]); MaxX = Math.Max(MaxX, X[v]);
                MinY = Math.Min(MinY, Y[v]); MaxY = Math.Max(MaxY, Y[v]);
            }
        }

        public int CoastVertexCount { get { int n = 0; foreach (bool c in Coast) if (c) n++; return n; } }
    }

    /// <summary>
    /// A layout: district c belongs to city c (so the city-district bijection is built in).
    /// VA[c] is the first vertex, VB[c] the second vertex or -1 for a one-vertex district. Owner[v] = city.
    /// </summary>
    public sealed class Layout
    {
        public readonly Board B;
        public readonly int[] VA, VB, Owner;

        public Layout(Board b)
        {
            B = b; VA = new int[Board.Cities]; VB = new int[Board.Cities]; Owner = new int[b.V];
        }

        public Layout Clone() { var l = new Layout(B); CopyTo(l); return l; }
        public void CopyTo(Layout o)
        {
            Array.Copy(VA, o.VA, VA.Length); Array.Copy(VB, o.VB, VB.Length); Array.Copy(Owner, o.Owner, Owner.Length);
        }

        public void Set(int c, int a, int b)
        {
            VA[c] = a; VB[c] = b; Owner[a] = c; if (b >= 0) Owner[b] = c;
        }

        public double Cx(int c) => VB[c] < 0 ? B.X[VA[c]] : 0.5 * (B.X[VA[c]] + B.X[VB[c]]);
        public double Cy(int c) => VB[c] < 0 ? B.Y[VA[c]] : 0.5 * (B.Y[VA[c]] + B.Y[VB[c]]);
    }

    public sealed class Weights
    {
        public string Name;
        public double Transport = 8, Length = 1.0, Cross = 1.5, Blocked = 3, Region = 40, Geo = 0.5, Outlier = 4, SingleInterior = 1.0, RegionBoundary = 0.4;
        public Weights Copy(string name) { var w = (Weights)MemberwiseClone(); w.Name = name; return w; }
        public override string ToString() =>
            $"T{Transport:0.#} L{Length:0.#} X{Cross:0.#} B{Blocked:0.#} R{Region:0.#} G{Geo:0.##} O{Outlier:0.#} S{SingleInterior:0.#} E{RegionBoundary:0.#}";
    }

    public sealed class Metrics
    {
        public int AdjacentPairs, Realised, Transport, Blocked, Crossings, RegionComponents, SinglesOnCoast, SingleSingleEdges, RegionBoundaryEdges;
        public int[] ComponentsPerRegion = new int[4];
        public int GeoMaxCity;
        public double GeoMaxDisplacement;
        public double TransportLength, MeanTransportLength, MaxTransportLength, GeoMeanDisplacement, EwAgreement, NsAgreement, Topology, Objective, SelectionScore;
        public bool PlacementOk;
        public double WorstCityAgreement;
        public int WorstCity;
        public double[] RegionCx = new double[4], RegionCy = new double[4];
        public List<(int, int)> TransportLinks = new List<(int, int)>();
        public List<(int, int)> BlockedPairs = new List<(int, int)>();
        public List<(int, int)> RealisedPairs = new List<(int, int)>();
    }

    /// <summary>Scores a layout. One instance per thread (it owns scratch arrays).</summary>
    public sealed class Evaluator
    {
        public static readonly string[] RegionNames = { "Green", "Violet", "Amber", "Teal" };
        public static readonly string[] RegionLong = { "Americas", "Europe", "Africa+Middle East", "Asia-Pacific" };
        const int N = Board.Cities;
        public const double OutlierRadius = 2.5;
        readonly Board _b;
        readonly Network _net = Network.World;
        readonly Weights _w;
        readonly double[] _tx, _ty;
        readonly int[] _mark = new int[N * N];
        int _stamp;
        readonly double[] _cx = new double[N], _cy = new double[N];
        readonly int[] _uf = new int[N];
        readonly int[] _ta = new int[200], _tb = new int[200];

        public Evaluator(Board b, Weights w, double[] tx, double[] ty) { _b = b; _w = w; _tx = tx; _ty = ty; }

        int Find(int a) { while (_uf[a] != a) { _uf[a] = _uf[_uf[a]]; a = _uf[a]; } return a; }

        public double Score(Layout L) => Evaluate(L, null);

        /// <summary>Weighted objective (lower is better). If m != null also fills the full metric set.</summary>
        public double Evaluate(Layout L, Metrics m)
        {
            _stamp++;
            var reg = _net.Region;
            for (int c = 0; c < N; c++) { _cx[c] = L.Cx(c); _cy[c] = L.Cy(c); _uf[c] = c; }

            int adjPairs = 0, blocked = 0, regionBoundary = 0;
            for (int e = 0; e < _b.E; e++)
            {
                int a = L.Owner[_b.EA[e]], b = L.Owner[_b.EB[e]];
                if (a == b) continue;
                bool sameRegion = reg[a] == reg[b];
                if (!sameRegion) regionBoundary++;
                int k = a * N + b;
                if (_mark[k] == _stamp) continue;
                _mark[k] = _mark[b * N + a] = _stamp;
                adjPairs++;
                bool linked = _net.Linked(a, b);
                if (!linked) { blocked++; m?.BlockedPairs.Add((Math.Min(a, b), Math.Max(a, b))); }
                else m?.RealisedPairs.Add((Math.Min(a, b), Math.Max(a, b)));
                if (sameRegion) { int ra = Find(a), rb = Find(b); if (ra != rb) _uf[ra] = rb; }
            }

            int nT = 0; double len = 0, maxLen = 0;
            for (int i = 0; i < _net.LinkCount; i++)
            {
                int a = _net.LinkA[i], b = _net.LinkB[i];
                if (_mark[a * N + b] == _stamp) continue;
                _ta[nT] = a; _tb[nT] = b; nT++;
                double d = Math.Sqrt((_cx[a] - _cx[b]) * (_cx[a] - _cx[b]) + (_cy[a] - _cy[b]) * (_cy[a] - _cy[b]));
                len += d; if (d > maxLen) maxLen = d;
                m?.TransportLinks.Add((Math.Min(a, b), Math.Max(a, b)));
            }

            int cross = 0;
            for (int i = 0; i < nT; i++)
                for (int j = i + 1; j < nT; j++)
                {
                    int a = _ta[i], b = _tb[i], c = _ta[j], d = _tb[j];
                    if (a == c || a == d || b == c || b == d) continue;
                    if (SegmentsCross(_cx[a], _cy[a], _cx[b], _cy[b], _cx[c], _cy[c], _cx[d], _cy[d])) cross++;
                }

            int comps = 0;
            for (int c = 0; c < N; c++) if (Find(c) == c) comps++;
            int extraComps = comps - 4;

            // Squared distance from the projected target: small local shuffles are cheap, a city dragged far from its
            // real-world position (e.g. Tokyo pulled towards the Americas by its Pacific links) is expensive.
            double geo = 0;
            double outlier = 0;
            for (int c = 0; c < N; c++)
            {
                double d2 = (_cx[c] - _tx[c]) * (_cx[c] - _tx[c]) + (_cy[c] - _ty[c]) * (_cy[c] - _ty[c]);
                geo += d2;
                // Extra hinge penalty beyond OutlierRadius board units: no single city may wander far from home.
                if (d2 > OutlierRadius * OutlierRadius) { double over = Math.Sqrt(d2) - OutlierRadius; outlier += over * over; }
            }

            int singleInterior = 0;
            for (int c = 0; c < N; c++) if (L.VB[c] < 0 && !_b.Coast[L.VA[c]]) singleInterior++;

            double obj = _w.Transport * nT + _w.Length * len + _w.Cross * cross + _w.Blocked * blocked + _w.Region * extraComps
                       + _w.Geo * geo + _w.Outlier * outlier + _w.SingleInterior * singleInterior + _w.RegionBoundary * regionBoundary;

            if (m != null)
            {
                m.AdjacentPairs = adjPairs; m.Blocked = blocked; m.Transport = nT; m.Realised = _net.LinkCount - nT;
                m.TransportLength = len; m.MeanTransportLength = nT > 0 ? len / nT : 0; m.MaxTransportLength = maxLen;
                m.Crossings = cross; m.RegionComponents = comps; m.RegionBoundaryEdges = regionBoundary;
                for (int c = 0; c < N; c++) if (Find(c) == c) m.ComponentsPerRegion[reg[c]]++;
                double sumD = 0;
                for (int c = 0; c < N; c++)
                {
                    double d = Math.Sqrt((_cx[c] - _tx[c]) * (_cx[c] - _tx[c]) + (_cy[c] - _ty[c]) * (_cy[c] - _ty[c]));
                    sumD += d;
                    if (d > m.GeoMaxDisplacement) { m.GeoMaxDisplacement = d; m.GeoMaxCity = c; }
                }
                m.GeoMeanDisplacement = sumD / N;
                m.Topology = (double)m.Realised / _net.LinkCount;
                m.Objective = obj;
                int sc = 0, ss = 0;
                for (int c = 0; c < N; c++) if (L.VB[c] < 0 && _b.Coast[L.VA[c]]) sc++;
                for (int e = 0; e < _b.E; e++)
                {
                    int a = L.Owner[_b.EA[e]], b = L.Owner[_b.EB[e]];
                    if (a != b && L.VB[a] < 0 && L.VB[b] < 0) ss++;
                }
                m.SinglesOnCoast = sc; m.SingleSingleEdges = ss;
                // Projection-free geography: fraction of city pairs whose east-west (north-south) order on the island
                // matches the real-world longitude (latitude) order.
                int ewOk = 0, nsOk = 0, ewN = 0, nsN = 0;
                for (int a = 0; a < N; a++)
                    for (int b = a + 1; b < N; b++)
                    {
                        double dl = _net.Lon[a] - _net.Lon[b], dx = _cx[a] - _cx[b];
                        if (Math.Abs(dl) > 1e-9 && Math.Abs(dx) > 1e-6) { ewN++; if (Math.Sign(dl) == Math.Sign(dx)) ewOk++; }
                        double dp = _net.Lat[a] - _net.Lat[b], dy = _cy[a] - _cy[b];   // north = smaller board y
                        if (Math.Abs(dp) > 1e-9 && Math.Abs(dy) > 1e-6) { nsN++; if (Math.Sign(dp) == -Math.Sign(dy)) nsOk++; }
                    }
                m.EwAgreement = ewN > 0 ? (double)ewOk / ewN : 0; m.NsAgreement = nsN > 0 ? (double)nsOk / nsN : 0;
                // Worst single city: share of its east-west and north-south relations to the other 47 that are right.
                m.WorstCityAgreement = 1.0;
                for (int a = 0; a < N; a++)
                {
                    int ok = 0, tot = 0;
                    for (int b = 0; b < N; b++)
                    {
                        if (b == a) continue;
                        double dl = _net.Lon[a] - _net.Lon[b], dx = _cx[a] - _cx[b];
                        if (Math.Abs(dl) > 1e-9 && Math.Abs(dx) > 1e-6) { tot++; if (Math.Sign(dl) == Math.Sign(dx)) ok++; }
                        double dp = _net.Lat[a] - _net.Lat[b], dy = _cy[a] - _cy[b];
                        if (Math.Abs(dp) > 1e-9 && Math.Abs(dy) > 1e-6) { tot++; if (Math.Sign(dp) == -Math.Sign(dy)) ok++; }
                    }
                    double f = tot > 0 ? (double)ok / tot : 1.0;
                    if (f < m.WorstCityAgreement) { m.WorstCityAgreement = f; m.WorstCity = a; }
                }
                var cnt = new int[4];
                for (int c = 0; c < N; c++) { m.RegionCx[reg[c]] += _cx[c]; m.RegionCy[reg[c]] += _cy[c]; cnt[reg[c]]++; }
                for (int r = 0; r < 4; r++) { m.RegionCx[r] /= cnt[r]; m.RegionCy[r] /= cnt[r]; }
                // Americas west of Europe and Africa; Asia-Pacific east of both; Europe north of Africa.
                m.PlacementOk = m.RegionCx[0] < Math.Min(m.RegionCx[1], m.RegionCx[2])
                             && m.RegionCx[3] > Math.Max(m.RegionCx[1], m.RegionCx[2])
                             && m.RegionCy[1] < m.RegionCy[2];
                m.SelectionScore = SelectionScore(m, _b);
                m.TransportLinks.Sort(); m.BlockedPairs.Sort(); m.RealisedPairs.Sort();
            }
            return obj;
        }

        /// <summary>
        /// Common yardstick for picking between candidates (independent of each candidate's own projection and weights):
        /// 10 per transport connection, 1 per unit of transport length, 1.5 per crossing, 3 per blocked pair,
        /// 40 per extra region component, 150 x (2 - EW - NS order agreement), 100 x (1 - worst single city's agreement), 1 per interior singleton (extended only).
        /// </summary>
        public static double SelectionScore(Metrics m, Board b) =>
            10.0 * m.Transport + 1.0 * m.TransportLength + 1.5 * m.Crossings + 3.0 * m.Blocked + 40.0 * (m.RegionComponents - 4)
            + 150.0 * (2.0 - m.EwAgreement - m.NsAgreement) + 100.0 * (1.0 - m.WorstCityAgreement) + (b.Extended ? 1.0 * (b.Singles - m.SinglesOnCoast) : 0.0);

        public static bool SegmentsCross(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = Orient(cx, cy, dx, dy, ax, ay), d2 = Orient(cx, cy, dx, dy, bx, by);
            double d3 = Orient(ax, ay, bx, by, cx, cy), d4 = Orient(ax, ay, bx, by, dx, dy);
            return ((d1 > 1e-12 && d2 < -1e-12) || (d1 < -1e-12 && d2 > 1e-12))
                && ((d3 > 1e-12 && d4 < -1e-12) || (d3 < -1e-12 && d4 > 1e-12));
        }

        static double Orient(double ax, double ay, double bx, double by, double cx, double cy) => (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
    }
}
