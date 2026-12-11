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
        public bool PullTogether = true;         // shorten long connections (owner, 11 Dec); false = cities at their exact real positions
        public double LongestConnection = 22;    // connections longer than this (projected degrees, ~2,400 km) are pulled in to it
        public double MinCitySpacing = 5;        // no two cities closer than this (degrees); Berlin-Vienna is 5.0 in reality
        public int RelaxIterations = 3000;
        public double OceanGap = 12;
        public double ShapeRadius = 32;
        public double ShapeHold = 0.2;          // stiffness of a region's shape
        public double LatitudeHold = 0.02;
        public double LinkPull = 4;            // strength of the pull on long links       // pull back to the real latitude
        public bool PullCatanTrails = false;     // CATAN trails join districts the island mapping made adjacent (e.g. Addis Ababa-Sydney); pulling on them scrambles the map          // cities this close in reality (degrees) keep their real distance: regions keep their shape             // the widest east-west gap between cities (the Pacific) is cut to this (degrees)
    }

    /// <summary>
    /// Where everything of the combined game stands in the 3D world (docs/world/WORLD_DESIGN.md, section 1).
    /// The Outbreak cities are the source of truth: each stands exactly at its real latitude / longitude (projected,
    /// north up). CATAN is laid over them: a city's camps (its district's CATAN vertices) and a patch of each resource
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
        public readonly bool PulledTogether;
        /// <summary>City positions in metres: the real positions, with long connections pulled in (LayoutOptions.PullTogether).</summary>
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
            Map = map; Topo = map.Topo; Extended = map.Extended; MetresPerDegree = o.MetresPerDegree; PulledTogether = o.PullTogether;
            int nc = map.Vertices.Length, nv = Topo.VertexCount;
            City = new P2[nc];
            var deg = Enumerable.Range(0, nc).Select(Project).ToArray();
            double spanDeg = 360 * Cos30;
            if (o.PullTogether) Relax(map, o, deg, ref spanDeg);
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
        /// Pull far-apart connected cities closer (owner request): every Outbreak link and every pair of districts joined
        /// by a CATAN trail is a spring that only pulls when it is longer than LongestConnection; shorter connections
        /// keep their real length, so local geography is kept; no two cities come closer than MinCitySpacing (or their
        /// real distance if already closer); a weak pull to the real latitude keeps north and south recognisable. In six
        /// rounds the world's east-west circumference is shortened by cutting the widest gap between cities (the Pacific
        /// at first) down to OceanGap, which shortens the links across it without moving any city relative to its
        /// neighbours, and then the springs relax.
        /// Positions and circumference are in projected degrees. Deterministic.
        /// </summary>
        private static void Relax(IslandMap map, LayoutOptions o, P2[] pos, ref double span)
        {
            int n = pos.Length;
            var spring = new bool[n, n];
            var net = Network.World;
            for (int i = 0; i < net.LinkCount; i++) { spring[net.LinkA[i], net.LinkB[i]] = spring[net.LinkB[i], net.LinkA[i]] = true; }
            if (o.PullCatanTrails)
            {
                var topo = map.Topo;
                for (int e = 0; e < topo.EdgeCount; e++)
                {
                    int a = map.DistrictOfVertex[topo.EdgeA[e]], b = map.DistrictOfVertex[topo.EdgeB[e]];
                    if (a != b) spring[a, b] = spring[b, a] = true;
                }
            }
            double Delta(P2 a, P2 b, double sp, out double dx, out double dz)
            {
                dx = b.X - a.X;
                if (dx > sp / 2) dx -= sp; else if (dx < -sp / 2) dx += sp;
                dz = b.Z - a.Z;
                return Math.Sqrt(dx * dx + dz * dz);
            }
            var rest = new double[n, n];
            var shape = new bool[n, n];
            var offset = new P2[n, n];
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    double d = Delta(pos[a], pos[b], span, out double ox, out double oz);
                    offset[a, b] = new P2(ox, oz);
                    shape[a, b] = d < o.ShapeRadius;                    // a region's own shape: hold the real offset (distance and direction)
                    rest[a, b] = spring[a, b] ? Math.Min(d, o.LongestConnection) : Math.Min(d, o.MinCitySpacing);
                }
            var realZ = pos.Select(q => q.Z).ToArray();
            // Linked cities whose compass order is clear in reality (8 degrees or more apart) keep it: a hard constraint.
            var compass = new List<(int a, int b, bool x, int sign)>();
            var cap = new List<(int a, int b, double max)>();     // no link ends up longer than it really is
            for (int i = 0; i < net.LinkCount; i++)
            {
                int a = net.LinkA[i], b = net.LinkB[i];
                cap.Add((a, b, Math.Sqrt(offset[a, b].X * offset[a, b].X + offset[a, b].Z * offset[a, b].Z)));
            }
            for (int i = 0; i < net.LinkCount; i++)
            {
                int a = net.LinkA[i], b = net.LinkB[i];
                if (Math.Abs(offset[a, b].X) >= 8) compass.Add((a, b, true, Math.Sign(offset[a, b].X)));
                if (Math.Abs(offset[a, b].Z) >= 8) compass.Add((a, b, false, Math.Sign(offset[a, b].Z)));
            }
            // Each city's step is divided by how many pairs act on it, so the iteration stays stable.
            var weight = new double[n];
            for (int a = 0; a < n; a++)
            {
                weight[a] = 1;
                for (int b = 0; b < n; b++) if (a != b && (shape[a, b] || spring[a, b])) weight[a] += 1;
            }
            var move = new P2[n];
            const int rounds = 6;
            for (int round = 0; round < rounds; round++)
            {
                // Rotate the ring so its widest gap is at the end, then cut that gap down to OceanGap.
                double sp = span;
                var xs = pos.Select(q => ((q.X % sp) + sp) % sp).ToArray();
                var order = Enumerable.Range(0, n).OrderBy(i => xs[i]).ToArray();
                int after = order[0]; double gap = xs[order[0]] + span - xs[order[n - 1]];
                for (int k = 1; k < n; k++)
                    if (xs[order[k]] - xs[order[k - 1]] > gap) { gap = xs[order[k]] - xs[order[k - 1]]; after = order[k]; }
                double start = xs[after];
                for (int c = 0; c < n; c++) pos[c] = new P2(((xs[c] - start) % span + span) % span, pos[c].Z);
                span -= Math.Max(0, gap - o.OceanGap);
                for (int it = 0; it < o.RelaxIterations / rounds; it++)
                {
                    for (int c = 0; c < n; c++) move[c] = new P2(0, 0);
                    for (int a = 0; a < n; a++)
                        for (int b = a + 1; b < n; b++)
                        {
                            double len = Delta(pos[a], pos[b], span, out double dx, out double dz);
                            if (shape[a, b])
                            {
                                var e = (new P2(dx, dz) - offset[a, b]) * o.ShapeHold;
                                move[a] = move[a] + e; move[b] = move[b] - e;
                                continue;
                            }
                            double err = len - rest[a, b];
                            // Long links only pull (down to LongestConnection); other pairs only push apart.
                            if (spring[a, b] ? err <= 0 : err >= 0) continue;
                            if (len < 1e-9) continue;
                            var f = new P2(dx / len * err, dz / len * err) * (spring[a, b] ? o.LinkPull : 0.5);
                            move[a] = move[a] + f; move[b] = move[b] - f;
                        }
                    // A weak pull back to the real latitude keeps north and south recognisable.
                    for (int c = 0; c < n; c++) pos[c] = pos[c] + (move[c] * (1.0 / weight[c]) + new P2(0, (realZ[c] - pos[c].Z) * o.LatitudeHold)) * 0.5;
                    Constrain(pos, span, compass, cap, o.MinCitySpacing, rest);
                }
            }
        }

        /// <summary>Projection step: restore compass orders (with a 3-degree margin) and minimum spacing.</summary>
        private static void Constrain(P2[] pos, double span, List<(int a, int b, bool x, int sign)> order, List<(int a, int b, double max)> cap, double minSpacing, double[,] rest)
        {
            foreach (var (a, b, max) in cap)
            {
                double dx = pos[b].X - pos[a].X;
                if (dx > span / 2) dx -= span; else if (dx < -span / 2) dx += span;
                double dz = pos[b].Z - pos[a].Z, len = Math.Sqrt(dx * dx + dz * dz);
                if (len <= max) continue;
                double k = (len - max) / 2 / len;
                pos[a] = new P2(pos[a].X + dx * k, pos[a].Z + dz * k);
                pos[b] = new P2(pos[b].X - dx * k, pos[b].Z - dz * k);
            }
            const double margin = 3;
            foreach (var (a, b, isX, sign) in order)
            {
                double d = isX ? pos[b].X - pos[a].X : pos[b].Z - pos[a].Z;
                if (isX) { if (d > span / 2) d -= span; else if (d < -span / 2) d += span; }
                double short_ = margin - sign * d;
                if (short_ <= 0) continue;
                double h = short_ / 2 * sign;
                if (isX) { pos[a] = new P2(pos[a].X - h, pos[a].Z); pos[b] = new P2(pos[b].X + h, pos[b].Z); }
                else { pos[a] = new P2(pos[a].X, pos[a].Z - h); pos[b] = new P2(pos[b].X, pos[b].Z + h); }
            }
            int n = pos.Length;
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    double need = Math.Min(minSpacing, rest[a, b] > 0 ? Math.Max(rest[a, b], 0) : minSpacing);
                    double dx = pos[b].X - pos[a].X;
                    if (dx > span / 2) dx -= span; else if (dx < -span / 2) dx += span;
                    double dz = pos[b].Z - pos[a].Z, len = Math.Sqrt(dx * dx + dz * dz);
                    if (len >= need || len < 1e-9) continue;
                    double k = (need - len) / 2 / len;
                    pos[a] = new P2(pos[a].X - dx * k, pos[a].Z - dz * k);
                    pos[b] = new P2(pos[b].X + dx * k, pos[b].Z + dz * k);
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

        public double KmPerMetre => 111.32 / MetresPerDegree;

        public string Report()
        {
            double w = Span, h = City.Max(q => q.Z) - City.Min(q => q.Z);
            var inter = Routes.Where(r => !r.Link).Select(r => r.Length * KmPerMetre).OrderBy(x => x).ToArray();
            int squeezed = ClusterScale.Count(s => s < ClusterScale.Max() - 1e-9);
            return $"{(Extended ? "extended (5-6 players)" : "base (3-4 players)")}: {(PulledTogether ? "cities pulled together" : "cities at true positions")}, world {w:0} m round (wraps east-west) x {h:0} m " +
                   $"({MetresPerDegree} m per degree); {Patches.Count} hex patches for {Topo.HexCount} hexes; cluster radius " +
                   $"{ClusterRadius.Min():0}-{ClusterRadius.Max():0} m ({squeezed} cities squeezed by close neighbours); {Routes.Count} walkable routes; trails between cities: " +
                   $"median {inter[inter.Length / 2]:0} km, longest {inter[inter.Length - 1]:0} km";
        }

        public static P2 Mean(IEnumerable<P2> ps)
        {
            double x = 0, z = 0; int n = 0;
            foreach (var q in ps) { x += q.X; z += q.Z; n++; }
            return new P2(x / n, z / n);
        }
    }
}
