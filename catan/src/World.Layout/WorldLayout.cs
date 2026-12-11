using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    /// <summary>A point on the flat world map: X east, Z north, in metres.</summary>
    public readonly struct P2
    {
        public readonly double X, Z;
        public P2(double x, double z) { X = x; Z = z; }
        public static P2 operator +(P2 a, P2 b) => new P2(a.X + b.X, a.Z + b.Z);
        public static P2 operator -(P2 a, P2 b) => new P2(a.X - b.X, a.Z - b.Z);
        public static P2 operator *(P2 a, double k) => new P2(a.X * k, a.Z * k);
        public double Length => Math.Sqrt(X * X + Z * Z);
        public static double Distance(P2 a, P2 b) => (a - b).Length;
        public override string ToString() => $"({X:0.0}, {Z:0.0})";
    }

    /// <summary>One resource hex as it appears beside one city: a patch of that terrain next to the city's camps.</summary>
    public readonly struct Patch
    {
        public readonly int City, Hex;
        public readonly P2 Centre;
        public readonly double Radius;
        public Patch(int city, int hex, P2 centre, double radius) { City = city; Hex = hex; Centre = centre; Radius = radius; }
    }

    /// <summary>A CATAN edge in the world: a trail between two camps (short inside a district, long between cities).</summary>
    public readonly struct Trail
    {
        public readonly int Edge, SpotA, SpotB;
        public readonly bool InsideDistrict;
        public Trail(int edge, int a, int b, bool inside) { Edge = edge; SpotA = a; SpotB = b; InsideDistrict = inside; }
    }

    /// <summary>
    /// A walkable route between two places: an Outbreak link (city to city) or a CATAN trail between districts (camp
    /// to camp). B is unwrapped: it may lie one world-width east or west of the map so the segment A-B is the short way
    /// round (the world wraps east-west across the Pacific).
    /// </summary>
    public readonly struct Route
    {
        public readonly P2 A, B;
        public readonly bool Link;          // true: Outbreak link; false: CATAN trail
        public readonly int From, To;       // cities (Link) or camps (trail)
        public Route(P2 a, P2 b, bool link, int from, int to) { A = a; B = b; Link = link; From = from; To = to; }
        public double Length => P2.Distance(A, B);
    }

    public sealed class LayoutOptions
    {
        public double MetresPerDegree = 12;      // projected degree of the map -> metres of world
        public double TrailMetres = 12;          // a CATAN trail inside a city's cluster (the two camps of a district)
        public double PatchRatio = 0.95;         // patch radius / trail
        public double MaxClusterShare = 0.45;    // a cluster's radius at most this share of the distance to the nearest city
        public bool EvenLinks = true;            // owner, 11 Dec: links as equal in length as possible, real geography dropped; false = real positions
        public double LinkLength = 22;           // the length every link and trail between cities aims for (projected degrees, x MetresPerDegree)
        public double MinCitySpacing = 0.45;     // no two cities closer than this share of LinkLength
        public int StressEpochs = 120;           // first pass: whole-graph layout (stress by hop count)
        public int EvenIterations = 6000;        // second pass: every connection towards LinkLength
        public double OceanGap = 2;              // open ocean east-west between the westernmost and easternmost cities, in LinkLengths
    }

    /// <summary>
    /// Where everything of the combined game stands in the 3D world (docs/world/WORLD_DESIGN.md, section 1).
    /// The Outbreak cities are the source of truth: their network is laid out so every connection is about the same
    /// length, starting from the real map (LayoutOptions.EvenLinks; off = each city at its real latitude / longitude). CATAN is laid over them: a city's camps (its district's CATAN vertices) and a patch of each resource
    /// hex those camps gather from form a small cluster around the city, arranged as on the CATAN board; the same hex
    /// therefore appears as a patch beside each of its corner cities. CATAN trails join camps, across oceans where the
    /// board says so. Deterministic; reads the engine and never changes a game.
    /// </summary>
    public sealed class WorldLayout
    {
        public readonly IslandMap Map;
        public readonly BoardTopology Topo;
        public readonly bool Extended;
        public readonly double MetresPerDegree;
        public readonly bool EvenLinks;
        /// <summary>City positions in metres: the real positions, or laid out so connections are equally long (LayoutOptions.EvenLinks).</summary>
        public readonly P2[] City;
        /// <summary>Camp positions (CATAN vertices), in their city's cluster.</summary>
        public readonly P2[] Spot;
        /// <summary>Scale of each city's cluster (metres per board unit); smaller where cities are crowded.</summary>
        public readonly double[] ClusterScale;
        public readonly double[] ClusterRadius;
        public readonly List<Patch> Patches = new List<Patch>();
        public readonly List<Trail> Trails = new List<Trail>();
        /// <summary>Patches of each hex (one per corner city).</summary>
        public readonly List<int>[] PatchesOfHex;
        /// <summary>Every Outbreak link and every CATAN trail between districts; all must be walkable on land.</summary>
        public readonly List<Route> Routes = new List<Route>();
        /// <summary>East-west size of the world (360 degrees of longitude): walking that far east returns you home.</summary>
        public readonly double Span;
        /// <summary>West edge of the world's one period: the middle of the widest ocean gap (the Pacific).</summary>
        public readonly double SeamX;

        public const double Cos30 = 0.86602540378;
        private static readonly Network Net = Network.World;

        /// <summary>A city's real position projected onto the flat map, in degrees (x = longitude x cos 30°, z = latitude).</summary>
        public static P2 Project(int city) => new P2(Net.Lon[city] * Cos30, Net.Lat[city]);

        private static readonly Dictionary<bool, WorldLayout> Cache = new Dictionary<bool, WorldLayout>();

        /// <summary>The layout for a board size (3-4 players: base, 5-6: extended), built once and cached.</summary>
        public static WorldLayout For(bool extended)
        {
            lock (Cache)
            {
                if (!Cache.TryGetValue(extended, out var w)) { w = new WorldLayout(IslandMap.For(extended), new LayoutOptions()); Cache[extended] = w; }
                return w;
            }
        }

        public WorldLayout(IslandMap map, LayoutOptions o)
        {
            Map = map; Topo = map.Topo; Extended = map.Extended; MetresPerDegree = o.MetresPerDegree; EvenLinks = o.EvenLinks;
            int nc = map.Vertices.Length, nv = Topo.VertexCount;
            City = new P2[nc];
            var deg = Enumerable.Range(0, nc).Select(Project).ToArray();
            double spanDeg = 360 * Cos30;
            if (o.EvenLinks) EvenOut(map, o, deg, ref spanDeg);
            Span = spanDeg * o.MetresPerDegree;
            // One period: wrap every city into [0, Span), put the seam in the middle of the widest gap, and shift the
            // cities west of the seam one circumference east so all lie in [SeamX, SeamX + Span).
            for (int c = 0; c < nc; c++)
            {
                double x = (deg[c].X * o.MetresPerDegree) % Span;
                if (x < 0) x += Span;
                City[c] = new P2(x, deg[c].Z * o.MetresPerDegree);
            }
            var xs = City.Select(c => c.X).OrderBy(x => x).ToArray();
            double gap = xs[0] + Span - xs[xs.Length - 1], seam = xs[xs.Length - 1] + gap / 2;
            for (int i = 1; i < xs.Length; i++)
                if (xs[i] - xs[i - 1] > gap) { gap = xs[i] - xs[i - 1]; seam = xs[i - 1] + gap / 2; }
            SeamX = seam >= Span ? seam - Span : seam;
            for (int c = 0; c < nc; c++) if (City[c].X < SeamX) City[c] = new P2(City[c].X + Span, City[c].Z);

            var board = new P2[nv];
            for (int v = 0; v < nv; v++) board[v] = new P2(Topo.VertexX[v], -Topo.VertexY[v]);   // north up
            var boardHex = new P2[Topo.HexCount];
            for (int h = 0; h < Topo.HexCount; h++) boardHex[h] = new P2(Topo.HexX[h], -Topo.HexY[h]);
            double boardTrail = (board[Topo.EdgeA[0]] - board[Topo.EdgeB[0]]).Length;
            double baseScale = o.TrailMetres / boardTrail;

            // Each city's cluster: its camps and the hexes they touch, arranged as on the board, centred on the city.
            Spot = new P2[nv]; ClusterScale = new double[nc]; ClusterRadius = new double[nc];
            PatchesOfHex = Enumerable.Range(0, Topo.HexCount).Select(_ => new List<int>()).ToArray();
            for (int c = 0; c < nc; c++)
            {
                var vs = map.Vertices[c];
                var centre = Mean(vs.Select(v => board[v]));
                var hexes = vs.SelectMany(v => Topo.VertexHexes[v]).Distinct().OrderBy(h => h).ToArray();
                // Radius at the base scale: furthest hex centre plus its patch.
                double r = 0;
                foreach (int h in hexes) r = Math.Max(r, (boardHex[h] - centre).Length * baseScale + o.PatchRatio * o.TrailMetres);
                double nearest = Enumerable.Range(0, nc).Where(d => d != c).Min(d => P2.Distance(City[c], City[d]));
                double k = Math.Min(1.0, o.MaxClusterShare * nearest / r);
                double s = baseScale * k;
                ClusterScale[c] = s; ClusterRadius[c] = r * k;
                foreach (int v in vs) Spot[v] = City[c] + (board[v] - centre) * s;
                foreach (int h in hexes)
                {
                    PatchesOfHex[h].Add(Patches.Count);
                    Patches.Add(new Patch(c, h, City[c] + (boardHex[h] - centre) * s, o.PatchRatio * boardTrail * s));
                }
            }
            for (int e = 0; e < Topo.EdgeCount; e++)
            {
                int a = Topo.EdgeA[e], b = Topo.EdgeB[e];
                Trails.Add(new Trail(e, a, b, map.DistrictOfVertex[a] == map.DistrictOfVertex[b]));
            }

            var net = Network.World;
            for (int i = 0; i < net.LinkCount; i++)
                Routes.Add(new Route(City[net.LinkA[i]], Unwrap(City[net.LinkA[i]], City[net.LinkB[i]]), true, net.LinkA[i], net.LinkB[i]));
            foreach (var t in Trails)
                if (!t.InsideDistrict) Routes.Add(new Route(Spot[t.SpotA], Unwrap(Spot[t.SpotA], Spot[t.SpotB]), false, t.SpotA, t.SpotB));
        }

        /// <summary>
        /// Lays the cities out so every connection (Outbreak link, or CATAN trail between two districts) is as close to
        /// LinkLength as possible; real geography is only the starting point (owner, 11 Dec: "don't worry about holding
        /// anything like the actual geography"). The world stays a cylinder (wraps east-west).
        /// Pass 1, for each candidate circumference: stress layout by stochastic gradient descent, every pair of cities
        /// aiming for (hops between them) x LinkLength, weighted 1 / hops². Pass 2: connections are springs with rest
        /// LinkLength, other pairs only push apart below MinCitySpacing. The circumference whose result has the most even
        /// connections is kept; candidates run from 10 to 16 LinkLengths round (smaller rings are no more even but make a tall,
        /// narrow world). Positions and circumference in projected degrees. Deterministic.
        /// </summary>
        private static void EvenOut(IslandMap map, LayoutOptions o, P2[] start, ref double span)
        {
            int n = start.Length;
            var edges = Connections(map);
            var adj = new bool[n, n];
            foreach (var (a, b) in edges) adj[a, b] = adj[b, a] = true;
            var hops = new int[n, n];
            for (int s0 = 0; s0 < n; s0++)
            {
                for (int i = 0; i < n; i++) hops[s0, i] = -1;
                hops[s0, s0] = 0;
                var q = new Queue<int>(); q.Enqueue(s0);
                while (q.Count > 0)
                {
                    int u = q.Dequeue();
                    for (int v = 0; v < n; v++) if (adj[u, v] && hops[s0, v] < 0) { hops[s0, v] = hops[s0, u] + 1; q.Enqueue(v); }
                }
                for (int i = 0; i < n; i++) if (hops[s0, i] < 0) hops[s0, i] = n;   // not connected (does not happen): far
            }
            double L = o.LinkLength;
            // Start: the real map, scaled so its connections average LinkLength.
            double realSpan = span;
            double meanReal = edges.Average(e => Wrapped(start[e.a], start[e.b], realSpan, out _, out _));
            double k0 = L / meanReal;
            P2[] best = null; double bestSpan = 0, bestSpread = double.MaxValue;
            for (double sp = 10 * L; sp <= 16 * L + 1e-9; sp += L)
            {
                var pos = start.Select(p => new P2(p.X * k0 * sp / (realSpan * k0), p.Z * k0)).ToArray();
                Stress(pos, hops, L, sp, o.StressEpochs);
                Even(pos, adj, L, o.MinCitySpacing * L, sp, o.EvenIterations);
                double spread = Spread(pos, edges, sp);
                if (spread < bestSpread - 1e-12) { bestSpread = spread; best = pos; bestSpan = sp; }
            }
            // If no connection crosses the widest east-west gap between cities, that gap is open ocean: cut it to
            // OceanGap LinkLengths so the world is not mostly sea (walking on east still returns you home).
            var xs = best.Select(p => ((p.X % bestSpan) + bestSpan) % bestSpan).ToArray();
            var sorted = Enumerable.Range(0, n).OrderBy(i => xs[i]).ToArray();
            int after = sorted[0]; double gap = xs[sorted[0]] + bestSpan - xs[sorted[n - 1]];
            for (int k = 1; k < n; k++)
                if (xs[sorted[k]] - xs[sorted[k - 1]] > gap) { gap = xs[sorted[k]] - xs[sorted[k - 1]]; after = sorted[k]; }
            double from = xs[after];
            var unrolled = xs.Select(x => ((x - from) % bestSpan + bestSpan) % bestSpan).ToArray();   // 0 .. Span - gap, gap at the end
            bool crossed = edges.Any(e =>
            {
                double d = unrolled[e.b] - unrolled[e.a];
                Wrapped(best[e.a], best[e.b], bestSpan, out double dx, out _);
                return Math.Abs(d - dx) > 1e-6;                     // the short way round goes through the gap
            });
            if (!crossed && gap > o.OceanGap * L)
            {
                bestSpan -= gap - o.OceanGap * L;
                for (int c = 0; c < n; c++) best[c] = new P2(unrolled[c], best[c].Z);
            }
            for (int c = 0; c < n; c++) start[c] = best[c];
            span = bestSpan;
        }

        /// <summary>Every pair of cities joined by an Outbreak link or a CATAN trail between their districts.</summary>
        public static List<(int a, int b)> Connections(IslandMap map)
        {
            var set = new HashSet<(int, int)>();
            var net = Network.World;
            for (int i = 0; i < net.LinkCount; i++) set.Add((Math.Min(net.LinkA[i], net.LinkB[i]), Math.Max(net.LinkA[i], net.LinkB[i])));
            var topo = map.Topo;
            for (int e = 0; e < topo.EdgeCount; e++)
            {
                int a = map.DistrictOfVertex[topo.EdgeA[e]], b = map.DistrictOfVertex[topo.EdgeB[e]];
                if (a != b) set.Add((Math.Min(a, b), Math.Max(a, b)));
            }
            return set.OrderBy(p => p.Item1).ThenBy(p => p.Item2).ToList();
        }

        private static double Wrapped(P2 a, P2 b, double sp, out double dx, out double dz)
        {
            dx = b.X - a.X;
            dx -= sp * Math.Round(dx / sp);
            dz = b.Z - a.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Standard deviation / mean of the connections' lengths.</summary>
        private static double Spread(P2[] pos, List<(int a, int b)> edges, double sp)
        {
            var len = edges.Select(e => Wrapped(pos[e.a], pos[e.b], sp, out _, out _)).ToArray();
            double mean = len.Average();
            return Math.Sqrt(len.Sum(x => (x - mean) * (x - mean)) / len.Length) / mean;
        }

        private static void Stress(P2[] pos, int[,] hops, double L, double sp, int epochs)
        {
            int n = pos.Length;
            var pairs = new List<(int a, int b, double d, double w)>();
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    double d = hops[a, b] * L;
                    pairs.Add((a, b, d, 1.0 / (d * d)));
                }
            double wMin = pairs.Min(p => p.w), wMax = pairs.Max(p => p.w);
            double etaMax = 1 / wMin, etaMin = 0.01 / wMax;
            double lambda = Math.Log(etaMax / etaMin) / Math.Max(1, epochs - 1);
            var rng = new Random(12345);
            var order = Enumerable.Range(0, pairs.Count).ToArray();
            for (int t = 0; t < epochs; t++)
            {
                double eta = etaMax * Math.Exp(-lambda * t);
                for (int i = order.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
                foreach (int k in order)
                {
                    var (a, b, d, w) = pairs[k];
                    double len = Wrapped(pos[a], pos[b], sp, out double dx, out double dz);
                    if (len < 1e-9) { dx = 1e-3 * (a - b); dz = 0; len = Math.Abs(dx); }
                    double mu = Math.Min(1, w * eta);
                    double r = mu * (len - d) / 2 / len;
                    pos[a] = new P2(pos[a].X + dx * r, pos[a].Z + dz * r);
                    pos[b] = new P2(pos[b].X - dx * r, pos[b].Z - dz * r);
                }
            }
        }

        private static void Even(P2[] pos, bool[,] adj, double L, double minSpacing, double sp, int iterations)
        {
            int n = pos.Length;
            var move = new P2[n];
            var degree = new int[n];
            for (int a = 0; a < n; a++) for (int b = 0; b < n; b++) if (adj[a, b]) degree[a]++;
            for (int it = 0; it < iterations; it++)
            {
                for (int c = 0; c < n; c++) move[c] = new P2(0, 0);
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                    {
                        double len = Wrapped(pos[a], pos[b], sp, out double dx, out double dz);
                        if (len < 1e-9) continue;
                        double err;
                        if (adj[a, b]) err = len - L;
                        else if (len < minSpacing) err = len - minSpacing;
                        else continue;
                        var f = new P2(dx / len * err, dz / len * err) * 0.5;
                        move[a] = move[a] + f; move[b] = move[b] - f;
                    }
                for (int c = 0; c < n; c++) pos[c] = pos[c] + move[c] * (0.5 / (1 + degree[c]));
            }
            // Finally a hard rule: no two cities closer than minSpacing.
            for (int round = 0; round < 100; round++)
            {
                bool moved = false;
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                    {
                        double len = Wrapped(pos[a], pos[b], sp, out double dx, out double dz);
                        if (len >= minSpacing || len < 1e-9) continue;
                        double k = (minSpacing - len) / 2 / len;
                        pos[a] = new P2(pos[a].X - dx * k, pos[a].Z - dz * k);
                        pos[b] = new P2(pos[b].X + dx * k, pos[b].Z + dz * k);
                        moved = true;
                    }
                if (!moved) break;
            }
        }

        /// <summary>The copy of <paramref name="to"/> (shifted by a world width if need be) nearest <paramref name="from"/>.</summary>
        public P2 Unwrap(P2 from, P2 to)
        {
            double dx = to.X - from.X;
            if (dx > Span / 2) return new P2(to.X - Span, to.Z);
            if (dx < -Span / 2) return new P2(to.X + Span, to.Z);
            return to;
        }

        /// <summary>An x position brought into the world's one period [SeamX, SeamX + Span).</summary>
        public double WrapX(double x)
        {
            double r = (x - SeamX) % Span;
            if (r < 0) r += Span;
            return SeamX + r;
        }

        /// <summary>Distance the short way round the world.</summary>
        public double WrappedDistance(P2 a, P2 b) => P2.Distance(a, Unwrap(a, b));

        /// <summary>Patches of one city (the terrain around its camps).</summary>
        public IEnumerable<Patch> PatchesOf(int city) => Patches.Where(p => p.City == city);


        public string Report()
        {
            double w = Span, h = City.Max(q => q.Z) - City.Min(q => q.Z);
            var inter = Routes.Where(r => !r.Link).Select(r => r.Length).OrderBy(x => x).ToArray();
            int squeezed = ClusterScale.Count(s => s < ClusterScale.Max() - 1e-9);
            return $"{(Extended ? "extended (5-6 players)" : "base (3-4 players)")}: {(EvenLinks ? "links evened out" : "cities at true positions")}, world {w:0} m round (wraps east-west) x {h:0} m " +
                   $"({MetresPerDegree} m per degree); {Patches.Count} hex patches for {Topo.HexCount} hexes; cluster radius " +
                   $"{ClusterRadius.Min():0}-{ClusterRadius.Max():0} m ({squeezed} cities squeezed by close neighbours); {Routes.Count} walkable routes; trails between cities: " +
                   $"median {inter[inter.Length / 2]:0} m, longest {inter[inter.Length - 1]:0} m (camp to camp)";
        }

        public static P2 Mean(IEnumerable<P2> ps)
        {
            double x = 0, z = 0; int n = 0;
            foreach (var q in ps) { x += q.X; z += q.Z; n++; }
            return new P2(x / n, z / n);
        }
    }
}
