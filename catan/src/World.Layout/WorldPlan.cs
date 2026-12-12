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
            BuildRoutes();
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

        // ------------------------------------------------------------------ roads and walking routes

        /// <summary>The Outbreak links a CATAN edge's road follows, from the district of EdgeA to that of EdgeB: none
        /// inside one district, the one link between linked districts, otherwise the shortest walk between them (fewest
        /// links, then shortest) over existing trails, so a road never opens a way that was not there.</summary>
        public int[][] EdgeLinks { get; private set; }
        /// <summary>Lane of each (edge, link) where several roads share one trail: offset across the trail in metres.</summary>
        private readonly Dictionary<(int e, int li), double> _lane = new Dictionary<(int, int), double>();
        private List<(int to, int li)>[] _adj;

        private void BuildRoutes()
        {
            _adj = Enumerable.Range(0, Geo.N).Select(_ => new List<(int, int)>()).ToArray();
            for (int li = 0; li < Geo.L; li++) { _adj[Geo.LinkA[li]].Add((Geo.LinkB[li], li)); _adj[Geo.LinkB[li]].Add((Geo.LinkA[li], li)); }
            EdgeLinks = new int[Topo.EdgeCount][];
            var users = new Dictionary<int, List<int>>();
            for (int e = 0; e < Topo.EdgeCount; e++)
            {
                int a = Map.DistrictOfVertex[Topo.EdgeA[e]], b = Map.DistrictOfVertex[Topo.EdgeB[e]];
                EdgeLinks[e] = a == b ? new int[0] : Walk(a, b);
                foreach (int li in EdgeLinks[e]) { if (!users.TryGetValue(li, out var u)) users[li] = u = new List<int>(); u.Add(e); }
            }
            double lane = Math.Min(1.6, 2 * Geo.Options.PathHalfWidth / Math.Max(1, users.Values.Max(u => u.Count)));
            foreach (var kv in users)
                for (int k = 0; k < kv.Value.Count; k++)
                    _lane[(kv.Value[k], kv.Key)] = (k - (kv.Value.Count - 1) / 2.0) * lane;
        }

        /// <summary>Links of the shortest walk from district a to b (fewest links, then the shortest walk).</summary>
        public int[] Walk(int a, int b)
        {
            if (a == b) return new int[0];
            int n = Geo.N;
            var best = Enumerable.Repeat((hops: int.MaxValue, len: double.MaxValue), n).ToArray();
            var via = Enumerable.Repeat(-1, n).ToArray();
            var done = new bool[n];
            best[a] = (0, 0);
            for (int it = 0; it < n; it++)
            {
                int u = -1;
                for (int c = 0; c < n; c++) if (!done[c] && best[c].hops != int.MaxValue && (u < 0 || best[c].hops < best[u].hops || best[c].hops == best[u].hops && best[c].len < best[u].len)) u = c;
                if (u < 0 || u == b) break;
                done[u] = true;
                foreach (var (to, li) in _adj[u])
                {
                    var cand = (hops: best[u].hops + 1, len: best[u].len + Geo.WalkLength[li]);
                    if (cand.hops < best[to].hops || cand.hops == best[to].hops && cand.len < best[to].len - 1e-9) { best[to] = cand; via[to] = li; }
                }
            }
            var links = new List<int>();
            for (int c = b; c != a; ) { int li = via[c]; links.Add(li); c = Geo.LinkA[li] == c ? Geo.LinkB[li] : Geo.LinkA[li]; }
            links.Reverse();
            return links.ToArray();
        }

        /// <summary>The walking line from district a along the given links (each trail centre to centre), offset across
        /// the trail by <paramref name="offset"/>(link) metres (to the right of the walking direction).</summary>
        public List<P2> Along(int a, IReadOnlyList<int> links, Func<int, double> offset = null)
        {
            var pts = new List<P2>();
            int at = a;
            foreach (int li in links)
            {
                var line = Geo.PathLine[li];
                bool forward = Geo.LinkA[li] == at;
                double off = offset?.Invoke(li) ?? 0;   // lanes are numbered across the link's own direction (LinkA to LinkB)
                int m = line.Length;
                for (int k = 0; k < m; k++)
                {
                    int i = forward ? k : m - 1 - k;
                    var p = line[i];
                    if (off != 0)
                    {
                        var d = line[Math.Min(m - 1, i + 1)] - line[Math.Max(0, i - 1)];
                        double l = d.Length;
                        if (l > 1e-9) p = p + new P2(d.Z / l, -d.X / l) * (forward ? off : -off);   // right of the walking direction; walking back flips it
                    }
                    if (pts.Count == 0 || P2.Distance(pts[pts.Count - 1], p) > 1e-6) pts.Add(p);
                }
                at = forward ? Geo.LinkB[li] : Geo.LinkA[li];
            }
            return pts;
        }

        /// <summary>The road of CATAN edge e: from the site of EdgeA along its trails (in its lane) to the site of EdgeB.</summary>
        public List<P2> Route(int e)
        {
            int va = Topo.EdgeA[e], vb = Topo.EdgeB[e];
            int a = Map.DistrictOfVertex[va];
            var pts = new List<P2> { Site[va] };
            var mid = Along(a, EdgeLinks[e], li => _lane[(e, li)]);
            // leave out the district centres themselves (the road goes from the site to the trail)
            if (mid.Count > 2) pts.AddRange(mid.Skip(1).Take(mid.Count - 2));
            pts.Add(Site[vb]);
            return pts;
        }

        /// <summary>A walking line between two vertices' sites over the trails (for caravans and porters).</summary>
        public List<P2> WalkLine(int fromVertex, int toVertex)
        {
            int a = Map.DistrictOfVertex[fromVertex], b = Map.DistrictOfVertex[toVertex];
            var pts = new List<P2> { Site[fromVertex] };
            var mid = Along(a, Walk(a, b));
            if (mid.Count > 2) pts.AddRange(mid.Skip(1).Take(mid.Count - 2));
            pts.Add(Site[toVertex]);
            return pts;
        }

        /// <summary>The district whose centre is nearest a point.</summary>
        public int NearestDistrict(P2 p)
        {
            int best = 0; double d = double.MaxValue;
            for (int c = 0; c < Geo.N; c++) { double x = P2.Distance(p, Geo.Centre[c]); if (x < d) { d = x; best = c; } }
            return best;
        }

        // ------------------------------------------------------------------ places in the clearing (Outbreak, Cradle)

        /// <summary>Unit direction along a district's clearing: from its second settlement site to its first (east when
        /// the district has one site), and the perpendicular to it.</summary>
        public P2 AxisU(int c)
        {
            var vs = Map.Vertices[c];
            if (vs.Length == 2) { var d = Site[vs[0]] - Site[vs[1]]; double l = d.Length; if (l > 1e-9) return d * (1 / l); }
            return new P2(1, 0);
        }
        public P2 AxisW(int c) { var u = AxisU(c); return new P2(-u.Z, u.X); }

        private P2 Polar(int c, double angleFromW, double r)
        {
            var u = AxisU(c); var w = AxisW(c);
            return Geo.Centre[c] + w * (Math.Cos(angleFromW) * r) + u * (Math.Sin(angleFromW) * r);
        }

        /// <summary>Where player p's shaman stands in district c: on the far side of the clearing from the sanctuary, spread by seat.</summary>
        public P2 ShamanSpot(int c, int p, int players)
        {
            double spread = players <= 1 ? 0 : (p - (players - 1) / 2.0) * (2.2 / Math.Max(1, players - 1));
            return Polar(c, Math.PI + spread, 10.5);
        }

        /// <summary>The standalone sanctuary of district c: on the clearing's side across from its sites.</summary>
        public P2 SanctuarySpot(int c) => Polar(c, 0, 11.5);

        /// <summary>A city sanctuary (a CATAN city serving as a hospital): built onto the city hall, towards the clearing's sanctuary side.</summary>
        public P2 CitySanctuarySpot(int v)
        {
            int c = Map.DistrictOfVertex[v];
            return Site[v] + AxisW(c) * 5.5;
        }

        /// <summary>The k-th demon (0-2) of strain s in district c: each strain holds a quarter of the clearing's rim.</summary>
        public P2 DemonSpot(int c, int s, int k) => Polar(c, Math.PI / 4 + s * Math.PI / 2 + (k - 1) * 0.3, Geo.Options.ClearingRadius - 2.5);

        /// <summary>The k-th Cradle place of player p's capital, beside its first settlement (filled in P6).</summary>
        public P2 Beside(int v, double along, double across)
        {
            int c = Map.DistrictOfVertex[v];
            var outward = Site[v] - Geo.Centre[c]; double l = outward.Length;
            var o = l > 1e-9 ? outward * (1 / l) : AxisU(c);
            var side = new P2(-o.Z, o.X);
            return Site[v] + o * along + side * across;
        }

        // ------------------------------------------------------------------ Cradle capitals (P6)

        public const int CapitalSlots = 40;      // palace, monument, then card buildings, leaders' statues, garrison, treasury
        public const double CapitalSpacing = 6.5;
        private readonly Dictionary<string, List<P2>[]> _capitals = new Dictionary<string, List<P2>[]>();

        /// <summary>
        /// The building places of each player's capital, beside their first settlement (anchor vertex; -1: none yet).
        /// A capital is built on terraces in the barrier land just beyond its district (mountainside, lakeshore,
        /// canyon rim or coast), facing outward from the settlement: never on a trail or within 6 m of one, never on
        /// any district's ground, and not walkable, so it opens no way. Places nearest the settlement first; the
        /// first is the palace and the second the monument. Capitals claim places in seat order.
        /// </summary>
        public List<P2>[] Capitals(int[] anchors)
        {
            string key = string.Join(",", anchors);
            lock (_capitals)
            {
                if (_capitals.TryGetValue(key, out var done)) return done;
                var all = new List<P2>[anchors.Length];
                var taken = new List<P2>();
                for (int p = 0; p < anchors.Length; p++)
                {
                    all[p] = new List<P2>();
                    int v = anchors[p];
                    if (v < 0) continue;
                    int c = Map.DistrictOfVertex[v];
                    var centre = Geo.Centre[c];
                    var outward = Site[v] - centre;
                    double dir = outward.Length > 1e-6 ? Math.Atan2(outward.Z, outward.X) : WidestBarrier(c);
                    var cand = new List<P2>();
                    for (double r = Geo.Options.DistrictRadius + 5; r <= Geo.Options.DistrictRadius + 70; r += 2)
                        for (double a = -Math.PI; a < Math.PI; a += 2.0 / r)
                        {
                            var at = centre + new P2(Math.Cos(dir + a), Math.Sin(dir + a)) * r;
                            if (CapitalGround(at)) cand.Add(at);
                        }
                    var site = Site[v];
                    foreach (var q in cand.OrderBy(q => P2.Distance(q, site) + 0.15 * Math.Abs(AngleDiff(Math.Atan2(q.Z - centre.Z, q.X - centre.X), dir)) * Geo.Options.DistrictRadius))
                    {
                        if (all[p].Count == CapitalSlots) break;
                        // the palace and the monument (the first two places) need more room than other buildings
                        bool big = all[p].Count < 2, clash = false;
                        for (int i = 0; i < all[p].Count && !clash; i++)
                            clash = P2.Distance(all[p][i], q) < (big || i < 2 ? CapitalSpacing * 1.6 : CapitalSpacing);
                        if (clash) continue;
                        if (taken.Any(x => P2.Distance(x, q) < CapitalSpacing * 2)) continue;
                        all[p].Add(q);
                    }
                    taken.AddRange(all[p]);
                }
                _capitals[key] = all;
                return all;
            }
        }

        private static double AngleDiff(double a, double b) { double d = (a - b) % (2 * Math.PI); if (d > Math.PI) d -= 2 * Math.PI; if (d < -Math.PI) d += 2 * Math.PI; return d; }

        /// <summary>Barrier land (not walkable, not open sea) with no walkable ground within 6 m.</summary>
        public bool CapitalGround(P2 at)
        {
            var g = Geo.At(at);
            if (Geography.Walkable(g) || g == GeoGround.Ocean) return false;
            for (int k = 0; k < 12; k++)
            {
                double a = k * Math.PI / 6;
                foreach (double r in new[] { 3.0, 6.0 })
                {
                    var q = Geo.At(at + new P2(Math.Cos(a), Math.Sin(a)) * r);
                    if (Geography.Walkable(q)) return false;
                }
            }
            return true;
        }

        private double WidestBarrier(int c)
        {
            var ex = Exits[c];
            if (ex.Length == 0) return 0;
            double best = 0, gap = -1;
            for (int k = 0; k < ex.Length; k++) { double g = (k + 1 < ex.Length ? ex[k + 1] : ex[0] + 2 * Math.PI) - ex[k]; if (g > gap) { gap = g; best = ex[k] + g / 2; } }
            return best;
        }

        /// <summary>The building places of vertex v in the patch of hex h in its district (nearest first).</summary>
        public IReadOnlyList<Slot> Slots(int v, int h) => _slots.TryGetValue((v, h), out var s) ? s : (IReadOnlyList<Slot>)Array.Empty<Slot>();

        /// <summary>The patch of hex h in district c, or -1.</summary>
        public int PatchOf(int c, int h) { foreach (int i in PatchesOfDistrict[c]) if (Patches[i].Hex == h) return i; return -1; }
    }
}
