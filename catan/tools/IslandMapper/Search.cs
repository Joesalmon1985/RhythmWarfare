using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Outbreak.Core;

namespace IslandMapper
{
    public enum Projection { Equirect, Rank, Blend }

    public static class Search
    {
        /// <summary>
        /// Target board position of every city. Equirect: longitude/latitude scaled linearly into the board's bounding
        /// box (north = top = smaller y). Rank: the city's rank in longitude / latitude instead (spreads the dense
        /// Europe/Middle East cluster and closes the oceans). Blend: the average of the two.
        /// </summary>
        public static (double[] x, double[] y) Targets(Board b, Projection p)
        {
            var net = Network.World; int n = Board.Cities;
            double minLon = net.Lon.Min(), maxLon = net.Lon.Max(), minLat = net.Lat.Min(), maxLat = net.Lat.Max();
            var lonE = new double[n]; var latE = new double[n];
            for (int c = 0; c < n; c++) { lonE[c] = (net.Lon[c] - minLon) / (maxLon - minLon); latE[c] = (maxLat - net.Lat[c]) / (maxLat - minLat); }
            var lonR = Ranks(net.Lon); var latR = Ranks(net.Lat.Select(v => -v).ToArray());
            const double margin = 0.6;
            double x0 = b.MinX + margin, w = b.MaxX - b.MinX - 2 * margin, y0 = b.MinY + margin, h = b.MaxY - b.MinY - 2 * margin;
            var tx = new double[n]; var ty = new double[n];
            for (int c = 0; c < n; c++)
            {
                double u, v;
                switch (p)
                {
                    case Projection.Equirect: u = lonE[c]; v = latE[c]; break;
                    case Projection.Rank: u = lonR[c]; v = latR[c]; break;
                    default: u = 0.5 * (lonE[c] + lonR[c]); v = 0.5 * (latE[c] + latR[c]); break;
                }
                tx[c] = x0 + u * w; ty[c] = y0 + v * h;
            }
            return (tx, ty);
        }

        static double[] Ranks(double[] vals)
        {
            int n = vals.Length; var idx = Enumerable.Range(0, n).OrderBy(i => vals[i]).ThenBy(i => i).ToArray();
            var r = new double[n];
            for (int k = 0; k < n; k++) r[idx[k]] = (double)k / (n - 1);
            return r;
        }

        /// <summary>Random greedy matching with exactly b.Pairs edges, preferring to leave coastal vertices single.</summary>
        public static List<(int, int)> InitialPairs(Board b, Rng rng)
        {
            for (int attempt = 0; attempt < 10000; attempt++)
            {
                var edges = Enumerable.Range(0, b.E).ToList();
                rng.Shuffle(edges);
                // Interior edges first (both ends inland) so the leftover singles tend to be on the coast.
                edges = edges.OrderBy(e => (b.Coast[b.EA[e]] ? 1 : 0) + (b.Coast[b.EB[e]] ? 1 : 0)).ToList();
                var used = new bool[b.V]; var pairs = new List<(int, int)>();
                foreach (int e in edges)
                {
                    if (pairs.Count == b.Pairs) break;
                    int a = b.EA[e], c = b.EB[e];
                    if (used[a] || used[c]) continue;
                    used[a] = used[c] = true; pairs.Add((a, c));
                }
                if (pairs.Count == b.Pairs) return pairs;
            }
            throw new InvalidOperationException("Could not build an initial matching.");
        }

        /// <summary>Hungarian assignment (rows = cities, cols = districts), minimum total cost.</summary>
        public static int[] Hungarian(double[,] a)
        {
            int n = a.GetLength(0);
            var u = new double[n + 1]; var v = new double[n + 1]; var p = new int[n + 1]; var way = new int[n + 1];
            for (int i = 1; i <= n; i++)
            {
                p[0] = i; int j0 = 0;
                var minv = Enumerable.Repeat(double.PositiveInfinity, n + 1).ToArray(); var used = new bool[n + 1];
                do
                {
                    used[j0] = true; int i0 = p[j0], j1 = 0; double delta = double.PositiveInfinity;
                    for (int j = 1; j <= n; j++)
                        if (!used[j])
                        {
                            double cur = a[i0 - 1, j - 1] - u[i0] - v[j];
                            if (cur < minv[j]) { minv[j] = cur; way[j] = j0; }
                            if (minv[j] < delta) { delta = minv[j]; j1 = j; }
                        }
                    for (int j = 0; j <= n; j++)
                        if (used[j]) { u[p[j]] += delta; v[j] -= delta; } else minv[j] -= delta;
                    j0 = j1;
                } while (p[j0] != 0);
                do { int j1 = way[j0]; p[j0] = p[j1]; j0 = j1; } while (j0 != 0);
            }
            var ans = new int[n];
            for (int j = 1; j <= n; j++) ans[p[j] - 1] = j - 1;
            return ans;
        }

        /// <summary>Initial layout: compact random matching, then cities assigned to districts by projected distance.</summary>
        public static Layout Initial(Board b, double[] tx, double[] ty, Rng rng)
        {
            var pairs = InitialPairs(b, rng);
            var inPair = new bool[b.V];
            var districts = new List<(int, int)>();
            foreach (var (a, c) in pairs) { districts.Add((a, c)); inPair[a] = inPair[c] = true; }
            for (int v = 0; v < b.V; v++) if (!inPair[v]) districts.Add((v, -1));
            int n = Board.Cities;
            var cost = new double[n, n];
            for (int c = 0; c < n; c++)
                for (int d = 0; d < n; d++)
                {
                    var (va, vb) = districts[d];
                    double x = vb < 0 ? b.X[va] : 0.5 * (b.X[va] + b.X[vb]), y = vb < 0 ? b.Y[va] : 0.5 * (b.Y[va] + b.Y[vb]);
                    cost[c, d] = (x - tx[c]) * (x - tx[c]) + (y - ty[c]) * (y - ty[c]);
                }
            var asg = Hungarian(cost);
            var L = new Layout(b);
            for (int c = 0; c < n; c++) L.Set(c, districts[asg[c]].Item1, districts[asg[c]].Item2);
            return L;
        }

        /// <summary>
        /// Deterministic first-improvement descent over every swap and every vertex transfer, repeated until no single
        /// move improves the objective (so each result is a true local optimum of the move set).
        /// </summary>
        public static double Polish(Layout L, Evaluator ev)
        {
            var b = L.B; int n = Board.Cities;
            double cur = ev.Score(L);
            bool improved = true;
            while (improved)
            {
                improved = false;
                for (int a = 0; a < n; a++)
                    for (int c = a + 1; c < n; c++)
                    {
                        int sa0 = L.VA[a], sa1 = L.VB[a], sc0 = L.VA[c], sc1 = L.VB[c];
                        L.Set(a, sc0, sc1); L.Set(c, sa0, sa1);
                        double s = ev.Score(L);
                        if (s < cur - 1e-9) { cur = s; improved = true; }
                        else { L.Set(a, sa0, sa1); L.Set(c, sc0, sc1); }
                    }
                for (int a = 0; a < n; a++)
                {
                    if (L.VB[a] < 0) continue;
                    for (int k = 0; k < 2 && L.VB[a] >= 0; k++)
                    {
                        int v = k == 0 ? L.VA[a] : L.VB[a], u = k == 0 ? L.VB[a] : L.VA[a];
                        foreach (int w in b.Nb[v])
                        {
                            int c = L.Owner[w];
                            if (c == a || L.VB[c] >= 0) continue;
                            int sa0 = L.VA[a], sa1 = L.VB[a], sc0 = L.VA[c], sc1 = L.VB[c];
                            bool done = false;
                            for (int variant = 0; variant < 2 && !done; variant++)
                            {
                                if (variant == 0) { L.Set(a, u, -1); L.Set(c, v, w); } else { L.Set(a, v, w); L.Set(c, u, -1); }
                                double s = ev.Score(L);
                                if (s < cur - 1e-9) { cur = s; improved = true; done = true; }
                                else { L.Set(a, sa0, sa1); L.Set(c, sc0, sc1); }
                            }
                            if (done) break;
                        }
                    }
                }
            }
            return cur;
        }

        /// <summary>
        /// Simulated annealing. Moves: swap two cities' districts (local or global), or move one vertex of a two-vertex
        /// district onto a neighbouring one-vertex district (district sizes and pair adjacency are preserved by every move).
        /// </summary>
        public static Layout Anneal(Layout start, Evaluator ev, Rng rng, long iters, double t0, double t1)
        {
            var b = start.B; int n = Board.Cities;
            var cur = start.Clone(); double curS = ev.Score(cur);
            var best = cur.Clone(); double bestS = curS;
            double logRatio = Math.Log(t1 / t0);
            for (long it = 0; it < iters; it++)
            {
                double temp = t0 * Math.Exp(logRatio * it / iters);
                double r = rng.NextDouble();
                int a, c;
                int sa0, sa1, sc0, sc1;
                if (r < 0.75 || b.Pairs == 0)
                {
                    a = rng.Next(n);
                    if (r < 0.5)
                    {
                        int va = cur.VB[a] >= 0 && rng.Next(2) == 1 ? cur.VB[a] : cur.VA[a];
                        int[] nb = b.Nb[va]; int w = nb[rng.Next(nb.Length)];
                        if (rng.Next(3) == 0) { int[] nb2 = b.Nb[w]; w = nb2[rng.Next(nb2.Length)]; }
                        c = cur.Owner[w];
                    }
                    else c = rng.Next(n);
                    if (c == a) continue;
                    sa0 = cur.VA[a]; sa1 = cur.VB[a]; sc0 = cur.VA[c]; sc1 = cur.VB[c];
                    cur.Set(a, sc0, sc1); cur.Set(c, sa0, sa1);
                }
                else
                {
                    // Pick a two-vertex district via a random vertex.
                    int v = rng.Next(b.V); a = cur.Owner[v];
                    if (cur.VB[a] < 0) continue;
                    int u = cur.VA[a] == v ? cur.VB[a] : cur.VA[a];
                    int[] nb = b.Nb[v]; int w = nb[rng.Next(nb.Length)];
                    c = cur.Owner[w];
                    if (c == a || cur.VB[c] >= 0) continue;
                    sa0 = cur.VA[a]; sa1 = cur.VB[a]; sc0 = cur.VA[c]; sc1 = cur.VB[c];
                    if (rng.Next(2) == 0) { cur.Set(a, u, -1); cur.Set(c, v, w); }
                    else { cur.Set(a, v, w); cur.Set(c, u, -1); }
                }
                double s = ev.Score(cur);
                if (s <= curS || rng.NextDouble() < Math.Exp((curS - s) / temp))
                {
                    curS = s;
                    if (s < bestS - 1e-9) { bestS = s; cur.CopyTo(best); }
                }
                else
                {
                    // Undo: restore both cities (owners of every touched vertex are rewritten by Set).
                    cur.Set(a, sa0, sa1); cur.Set(c, sc0, sc1);
                }
            }
            return best;
        }
    }
}
