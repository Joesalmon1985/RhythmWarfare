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
        /// <summary>City positions in metres: exactly the projected real positions.</summary>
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
            Map = map; Topo = map.Topo; Extended = map.Extended; MetresPerDegree = o.MetresPerDegree;
            int nc = map.Vertices.Length, nv = Topo.VertexCount;
            City = new P2[nc];
            for (int c = 0; c < nc; c++) City[c] = Project(c) * o.MetresPerDegree;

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

            Span = 360 * Cos30 * o.MetresPerDegree;
            var xs = City.Select(c => c.X).OrderBy(x => x).ToArray();
            double gap = xs[0] + Span - xs[xs.Length - 1], seam = xs[xs.Length - 1] + gap / 2;
            for (int i = 1; i < xs.Length; i++)
                if (xs[i] - xs[i - 1] > gap) { gap = xs[i] - xs[i - 1]; seam = xs[i - 1] + gap / 2; }
            SeamX = seam > xs[xs.Length - 1] ? seam - Span : seam;
            var net = Network.World;
            for (int i = 0; i < net.LinkCount; i++)
                Routes.Add(new Route(City[net.LinkA[i]], Unwrap(City[net.LinkA[i]], City[net.LinkB[i]]), true, net.LinkA[i], net.LinkB[i]));
            foreach (var t in Trails)
                if (!t.InsideDistrict) Routes.Add(new Route(Spot[t.SpotA], Unwrap(Spot[t.SpotA], Spot[t.SpotB]), false, t.SpotA, t.SpotB));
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
            return $"{(Extended ? "extended (5-6 players)" : "base (3-4 players)")}: cities at true positions, world {w:0} m round (wraps east-west) x {h:0} m " +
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
