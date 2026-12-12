using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    /// <summary>One CATAN hex as it appears in one district: an annular sector of the district's ground in that terrain.</summary>
    public readonly struct TerrainPatch
    {
        public readonly int District, Hex;
        /// <summary>Angles (radians, counter-clockwise from east) and radii of the sector around the district centre.</summary>
        public readonly double A0, A1, R0, R1;
        public TerrainPatch(int district, int hex, double a0, double a1, double r0, double r1) { District = district; Hex = hex; A0 = a0; A1 = a1; R0 = r0; R1 = r1; }
        public double Mid => (A0 + A1) / 2;
    }

    /// <summary>A place for one production building: where it stands and which way it faces (towards its terrain).</summary>
    public readonly struct Slot
    {
        public readonly P2 At;
        public readonly double Yaw;     // radians, the direction the front faces (counter-clockwise from east)
        public Slot(P2 at, double yaw) { At = at; Yaw = yaw; }
    }

    /// <summary>
    /// The CATAN board laid over the geography (docs/world/WORLD_V2_DESIGN.md, P3). A district's settlement sites are
    /// its CATAN vertices, standing in its clearing; each hex those vertices touch appears as a patch of its terrain in
    /// the ring of district ground around the clearing, in the free sectors between the paths that leave the district,
    /// keeping the board's order around the district. The same hex therefore appears in every district at its corners
    /// (its number, robber and production stay one). Production buildings stand in the patch of their hex, facing out to
    /// it: one building per pip of the hex's number for a settlement, twice that for a city (owner's brief, 12 Dec).
    /// Deterministic; reads the engine and never changes a game.
    /// </summary>
    public sealed class WorldPlan
    {
        public readonly Geography Geo;
        public readonly IslandMap Map;
        public readonly Board Board;
        public readonly BoardTopology Topo;
        /// <summary>Settlement site of each CATAN vertex.</summary>
        public readonly P2[] Site;
        public readonly List<TerrainPatch> Patches = new List<TerrainPatch>();
        /// <summary>Patch indices per hex (one per district at its corners) and per district.</summary>
        public readonly List<int>[] PatchesOfHex, PatchesOfDistrict;
        /// <summary>Directions (radians) of the paths leaving each district.</summary>
        public readonly double[][] Exits;
        private readonly Dictionary<(int v, int h), List<Slot>> _slots = new Dictionary<(int, int), List<Slot>>();

        public const int MaxBuildingsPerHex = 10;     // a city on a 6 or 8
        private static readonly Network Net = Network.World;

        /// <summary>Pips of a CATAN number (dots under it): 2/12 one ... 6/8 five; 0 for the desert.</summary>
        public static int Pips(int number) => number <= 1 || number == 7 ? 0 : 6 - Math.Abs(7 - number);

        /// <summary>Visual production buildings of one hex for one building (owner's brief: one per pip, doubled for a city).</summary>
        public static int ProductionBuildings(int number, bool city) => Pips(number) * (city ? 2 : 1);

        public WorldPlan(Geography geo, IslandMap map, Board board)
        {
            Geo = geo; Map = map; Board = board; Topo = map.Topo;
            int nd = geo.N, nv = Topo.VertexCount;
            var o = geo.Options;
            Site = new P2[nv];
            PatchesOfHex = Enumerable.Range(0, Topo.HexCount).Select(_ => new List<int>()).ToArray();
            PatchesOfDistrict = Enumerable.Range(0, nd).Select(_ => new List<int>()).ToArray();
            Exits = new double[nd][];
            var boardPos = Enumerable.Range(0, nv).Select(v => new P2(Topo.VertexX[v], -Topo.VertexY[v])).ToArray();   // north up
            var hexPos = Enumerable.Range(0, Topo.HexCount).Select(h => new P2(Topo.HexX[h], -Topo.HexY[h])).ToArray();
            for (int c = 0; c < nd; c++)
            {
                var centre = geo.Centre[c];
                Exits[c] = Net.Neighbours[c].Select(d => Norm(Math.Atan2(geo.Centre[d].Z - centre.Z, geo.Centre[d].X - centre.X))).OrderBy(a => a).ToArray();
                var ex = Exits[c];
                var vs = map.Vertices[c];
                var bc = Mean(vs.Select(v => boardPos[v]));
                var hexes = vs.SelectMany(v => Topo.VertexHexes[v]).Distinct().ToArray();
                int m = hexes.Length;
                // the ring is shared out whole (the trails run across the fields); boundaries sit on path exits where
                // one is near the equal division, so a field usually lies between two trails
                double start = 0;
                if (ex.Length > 0)
                {
                    // start at the exit after the widest gap
                    int wi = 0; double wg = -1;
                    for (int k = 0; k < ex.Length; k++) { double gap = (k + 1 < ex.Length ? ex[k + 1] : ex[0] + 2 * Math.PI) - ex[k]; if (gap > wg) { wg = gap; wi = k; } }
                    start = ex[wi];
                }
                var bounds = new double[m + 1];
                bounds[0] = start; bounds[m] = start + 2 * Math.PI;
                var used = new HashSet<int>();
                for (int k = 1; k < m; k++)
                {
                    double ideal = start + 2 * Math.PI * k / m, best = ideal, bestD = Math.PI / m * 0.6;
                    for (int e = 0; e < ex.Length; e++)
                    {
                        double a = ex[e]; while (a < start) a += 2 * Math.PI;
                        double d = Math.Abs(a - ideal);
                        if (d < bestD && !used.Contains(e) && a > bounds[k - 1] + 0.25) { bestD = d; best = a; }
                    }
                    int chosen = Array.FindIndex(ex, a => Math.Abs(Norm(a - best)) < 1e-12);
                    if (chosen >= 0) used.Add(chosen);
                    bounds[k] = Math.Max(best, bounds[k - 1] + 0.25);
                }
                // hexes in the board's order around the district, starting from the board direction matching 'start'
                var order = hexes.OrderBy(h => Norm(Math.Atan2(hexPos[h].Z - bc.Z, hexPos[h].X - bc.X) - start)).ToArray();
                var cuts = Enumerable.Range(0, m).Select(k => (bounds[k], bounds[k + 1])).ToList();
                for (int k = 0; k < order.Length; k++)
                {
                    var (a0, a1) = cuts[k];
                    int idx = Patches.Count;
                    Patches.Add(new TerrainPatch(c, order[k], a0, a1, o.ClearingRadius + 1.5, o.DistrictRadius - 1.5));
                    PatchesOfHex[order[k]].Add(idx); PatchesOfDistrict[c].Add(idx);
                }
                // settlement sites: one vertex at the centre, two side by side across the clearing, each towards its own hexes
                if (vs.Length == 1) Site[vs[0]] = centre;
                else
                {
                    double MeanAngle(int v)
                    {
                        double sx = 0, sz = 0;
                        foreach (int h in Topo.VertexHexes[v])
                        {
                            var p = Patches[PatchesOfDistrict[c].First(i => Patches[i].Hex == h)];
                            sx += Math.Cos(p.Mid); sz += Math.Sin(p.Mid);
                        }
                        return Math.Atan2(sz, sx);
                    }
                    double a = MeanAngle(vs[0]), b = MeanAngle(vs[1]);
                    // the two sites stand opposite each other along the line between their directions
                    var u = new P2(Math.Cos(a) - Math.Cos(b), Math.Sin(a) - Math.Sin(b));
                    if (u.Length < 1e-6) u = new P2(1, 0);
                    u = u * (1 / u.Length);
                    double off = o.ClearingRadius * 0.42;
                    Site[vs[0]] = centre + u * off; Site[vs[1]] = centre - u * off;
                }
            }
            BuildSlots();
        }

        private static double Norm(double a) { a %= 2 * Math.PI; return a < 0 ? a + 2 * Math.PI : a; }
        private static P2 Mean(IEnumerable<P2> ps) { double x = 0, z = 0; int n = 0; foreach (var p in ps) { x += p.X; z += p.Z; n++; } return new P2(x / n, z / n); }

        public P2 PatchPoint(TerrainPatch p, double angleShare, double radiusShare)
        {
            double a = p.A0 + (p.A1 - p.A0) * angleShare, r = p.R0 + (p.R1 - p.R0) * radiusShare;
            return Geo.Centre[p.District] + new P2(Math.Cos(a), Math.Sin(a)) * r;
        }

        /// <summary>Building places in each patch: points of the district's own ground (checked on the raster) inside the
        /// sector, chosen nearest the site first with the widest spacing at which all ten places fit; a patch shared by
        /// both vertices of a district is split between them by angle (each takes the half nearer its site).</summary>
        private void BuildSlots()
        {
            foreach (var p in Patches)
            {
                var users = Map.Vertices[p.District].Where(v => Topo.VertexHexes[v].Contains(p.Hex)).ToArray();
                bool firstToUser0 = users.Length < 2 ||
                    P2.Distance(PatchPoint(p, 0.25, 0.5), Site[users[0]]) + P2.Distance(PatchPoint(p, 0.75, 0.5), Site[users[1]]) <=
                    P2.Distance(PatchPoint(p, 0.75, 0.5), Site[users[0]]) + P2.Distance(PatchPoint(p, 0.25, 0.5), Site[users[1]]);
                var c = Geo.Centre[p.District];
                for (int ui = 0; ui < users.Length; ui++)
                {
                    int v = users[ui];
                    bool firstHalf = (ui == 0) == firstToUser0;
                    double s0 = users.Length == 1 ? 0 : firstHalf ? 0 : 0.5, s1 = users.Length == 1 ? 1 : firstHalf ? 0.5 : 1;
                    // candidate points on a fine polar lattice, on the district's own ground with a margin
                    var cand = new List<P2>();
                    for (double r = p.R0 + 1.5; r <= p.R1 - 1.0; r += 0.7)
                    {
                        double a0 = p.A0 + (p.A1 - p.A0) * s0, a1 = p.A0 + (p.A1 - p.A0) * s1;
                        double margin = 1.6 / r;
                        for (double a = a0 + margin; a <= a1 - margin; a += 0.7 / r)
                        {
                            var at = c + new P2(Math.Cos(a), Math.Sin(a)) * r;
                            if (OwnGround(at, p.District, 1.2)) cand.Add(at);
                        }
                    }
                    var site = Site[v];
                    cand = cand.OrderBy(q => P2.Distance(q, site)).ToList();
                    List<P2> best = null;
                    for (double spacing = 4.5; spacing >= 1.6; spacing -= 0.25)
                    {
                        var pick = new List<P2>();
                        foreach (var q in cand)
                        {
                            if (pick.Count == MaxBuildingsPerHex) break;
                            if (pick.All(x => P2.Distance(x, q) >= spacing)) pick.Add(q);
                        }
                        best = pick;
                        if (pick.Count == MaxBuildingsPerHex) break;
                    }
                    _slots[(v, p.Hex)] = best.Select(at => new Slot(at, Math.Atan2(at.Z - c.Z, at.X - c.X))).ToList();   // facing out over the terrain
                }
            }
        }

        /// <summary>True when every raster cell within <paramref name="margin"/> of the point is district ground of district c.</summary>
        private bool OwnGround(P2 at, int c, double margin)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int k = Geo.CellAt(new P2(at.X + dx * margin, at.Z + dz * margin));
                    if (Geo.Map[k] != GeoGround.District || Geo.Owner[k] != c) return false;
                }
            return true;
        }

        /// <summary>The building places of vertex v in the patch of hex h in its district (nearest first).</summary>
        public IReadOnlyList<Slot> Slots(int v, int h) => _slots.TryGetValue((v, h), out var s) ? s : (IReadOnlyList<Slot>)Array.Empty<Slot>();

        /// <summary>The patch of hex h in district c, or -1.</summary>
        public int PatchOf(int c, int h) { foreach (int i in PatchesOfDistrict[c]) if (Patches[i].Hex == h) return i; return -1; }
    }
}
