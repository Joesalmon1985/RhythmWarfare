using System;
using System.Collections.Generic;
using System.Linq;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    /// <summary>What a cell of the world map is. Only <see cref="Clearing"/>, <see cref="District"/> and <see cref="Path"/>
    /// can be walked; everything else is a barrier.</summary>
    public enum GeoGround : byte
    {
        Ocean, Coast, Lake, Mountain, Canyon,
        /// <summary>The village core of a district (settlement sites, later the Cradle capital).</summary>
        Clearing,
        /// <summary>The rest of a district's ground (its CATAN terrain patches).</summary>
        District,
        /// <summary>A wilderness path: one Outbreak connection.</summary>
        Path,
    }

    /// <summary>The barrier filling one region enclosed by paths.</summary>
    public enum RegionKind : byte { Ocean, Lake, Mountains, Canyon }

    /// <summary>Where two paths cross: the lower one runs through a gorge, the upper one over a natural stone arch, so
    /// neither can be left for the other.</summary>
    public readonly struct PathCrossing
    {
        public readonly P2 At;
        public readonly int Over, Under;
        public PathCrossing(P2 at, int over, int under) { At = at; Over = over; Under = under; }
    }

    public sealed class GeoOptions
    {
        /// <summary>Walking length of every path between two districts, edge of one clearing to edge of the other's district, metres (set by the layout).</summary>
        public double PathLength = 0;
        /// <summary>Distance the layout aims for between linked districts (centre to centre).</summary>
        public double LinkTarget = 320;
        /// <summary>Radius of a district's ground (clearing + terrain patches); radius of its clearing.</summary>
        public double DistrictRadius = 42, ClearingRadius = 18;
        /// <summary>Half the width of a walkable path.</summary>
        public double PathHalfWidth = 4;
        /// <summary>Least barrier between two walkable areas that must not connect (two paths, or a path and a district it does not serve).</summary>
        public double BarrierGap = 14;
        /// <summary>Cell size of the map raster, metres.</summary>
        public double Cell = 2;
        /// <summary>Open land between the outermost walkable ground and the sea.</summary>
        public double CoastWidth = 36, SeaMargin = 120;
        public int Restarts = 8, AnnealSteps = 400000;
        /// <summary>Cost of one crossing in the layout, against the squared relative length error of a link (x 6).
        /// The Outbreak network cannot be drawn flat without crossings; each one left becomes a gorge with a stone arch over it.</summary>
        public double CrossCost = 3;
        /// <summary>Radius around a crossing in which the lower path runs in a gorge and the upper one on an arch.</summary>
        public double CrossingRadius = 10;
        public bool SkipUntangle, StressOnly;
        /// <summary>Springs layout (default): even links first, then clearances repaired; remaining crossings become arches.</summary>
        /// <summary>Springs layout (default since 12 Dec): even links first, then annealing against crossings and for
        /// clearances; the crossings left (about 50) become gorges under stone arches.</summary>
        public bool Springs = true;
        /// <summary>Alternative: untangle first, then springs that keep the crossings (fewer arches, much less even paths).</summary>
        public bool PreservedSprings = false;
        public int SpringSteps = 400000;
        public double SpringTemp = 0.5;
        public int UncrossSteps = 60000;
        /// <summary>Cost of a crossing that stage A's drawing did not have.</summary>
        public double NewCrossCost = 60;
        public double ShortWeight = 30;
        /// <summary>How much shorter than the target a link may be drawn: its path winds (switchbacks) to make up the length.</summary>
        public double WindShare = 0.2;
        /// <summary>Least spacing between neighbouring folds of a winding path (so walkers cannot cut across the folds).</summary>
        public double FoldSpacing = 18;
        public int RepairSteps = 200000;
        public ulong Seed = 20261212;
    }

    /// <summary>
    /// The geography of the three-game world (docs/world/WORLD_V2_DESIGN.md, P2). The 48 Outbreak locations are districts;
    /// the 97 Outbreak connections are the only walkable paths, every one of about the same walking length; every other
    /// region of the island is a barrier (lake, mountains or canyon country), so no unconnected districts can be walked
    /// between. One geography for every player count (the CATAN overlay differs, not the land). Deterministic; reads the
    /// Outbreak network and never changes a game.
    /// </summary>
    public sealed class Geography
    {
        public readonly GeoOptions Options;
        public readonly int N, L;
        public readonly int[] LinkA, LinkB;
        /// <summary>District centres (metres, X east, Z north).</summary>
        public readonly P2[] Centre;
        /// <summary>Each link's walkable centre line, from district LinkA to LinkB (centre to centre).</summary>
        public readonly P2[][] PathLine;
        /// <summary>Walking length of each path between the two district edges (along its centre line).</summary>
        public readonly double[] WalkLength;
        /// <summary>Straight-line crossings between links left by the layout (0 = the network is drawn without crossings).</summary>
        public readonly int Crossings;
        /// <summary>The crossings of the walkable paths as drawn (each a gorge under a stone arch).</summary>
        public readonly List<PathCrossing> PathCrossings = new List<PathCrossing>();
        // raster
        public readonly double X0, Z0, Cell;
        public readonly int W, H;
        public readonly GeoGround[] Map;
        /// <summary>Per cell: district (Clearing/District), link (Path) or region (barriers) it belongs to, else -1.</summary>
        public readonly int[] Owner;
        /// <summary>RegionKind of each region (a connected area of barrier cells); region 0 is the sea.</summary>
        public readonly List<RegionKind> Regions = new List<RegionKind>();
        public readonly List<int> RegionArea = new List<int>();
        private static readonly Network Net = Network.World;

        private static readonly Dictionary<string, Geography> Cache = new Dictionary<string, Geography>();
        /// <summary>The default geography, built once.</summary>
        public static Geography Default
        {
            get
            {
                lock (Cache)
                {
                    if (!Cache.TryGetValue("", out var g))
                    {
                        var c = GeographyData.Centres;
                        g = new Geography(new GeoOptions(), c.Length == 0 ? null : Enumerable.Range(0, c.Length / 2).Select(i => new P2(c[2 * i], c[2 * i + 1])).ToArray());
                        Cache[""] = g;
                    }
                    return g;
                }
            }
        }

        /// <summary>C# source of GeographyData with these district centres (written by the CLI command world-geography).</summary>
        public string BakedSource()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("// Generated by `catan world-geography` from the default GeoOptions; do not edit. Regenerate when Geography's layout changes.");
            sb.AppendLine("namespace CatanOutbreak.World");
            sb.AppendLine("{");
            sb.AppendLine("    public static class GeographyData");
            sb.AppendLine("    {");
            sb.AppendLine("        /// <summary>District centres x, z (metres), in Outbreak city order.</summary>");
            sb.AppendLine("        public static readonly double[] Centres =");
            sb.AppendLine("        {");
            for (int c = 0; c < N; c++)
                sb.AppendLine("            " + Centre[c].X.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ", " + Centre[c].Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ",   // " + Net.Names[c]);
            sb.AppendLine("        };");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        /// <param name="baked">District centres computed earlier (GeographyData.Centres for the default options): skips the
        /// layout, which takes several seconds.</param>
        public Geography(GeoOptions o, P2[] baked = null)
        {
            Options = o; N = Net.CityCount; L = Net.LinkCount;
            LinkA = (int[])Net.LinkA.Clone(); LinkB = (int[])Net.LinkB.Clone();
            if (baked != null) { Centre = (P2[])baked.Clone(); Crossings = CountCrossings(Centre); }
            else Centre = Layout(o, out Crossings);
            PathLine = new P2[L][]; WalkLength = new double[L];
            if (o.PathLength <= 0) o.PathLength = o.LinkTarget - 2 * o.DistrictRadius;   // walking length outside the two districts
            for (int i = 0; i < L; i++) PathLine[i] = Meander(i, o, out WalkLength[i]);
            FindCrossings(o);

            // raster
            Cell = o.Cell;
            double minX = Centre.Min(p => p.X), maxX = Centre.Max(p => p.X), minZ = Centre.Min(p => p.Z), maxZ = Centre.Max(p => p.Z);
            double m = o.DistrictRadius + o.CoastWidth + o.SeaMargin;
            X0 = minX - m; Z0 = minZ - m;
            W = (int)Math.Ceiling((maxX - minX + 2 * m) / Cell); H = (int)Math.Ceiling((maxZ - minZ + 2 * m) / Cell);
            Map = new GeoGround[W * H]; Owner = new int[W * H];
            for (int k = 0; k < Owner.Length; k++) { Owner[k] = -1; Map[k] = GeoGround.Ocean; }
            Rasterise(o);
        }

        public int Index(int x, int z) => z * W + x;
        public P2 CellCentre(int x, int z) => new P2(X0 + (x + 0.5) * Cell, Z0 + (z + 0.5) * Cell);
        public bool Inside(int x, int z) => x >= 0 && z >= 0 && x < W && z < H;
        public (int x, int z) CellOf(P2 p) => ((int)Math.Floor((p.X - X0) / Cell), (int)Math.Floor((p.Z - Z0) / Cell));
        public GeoGround At(P2 p) { var (x, z) = CellOf(p); return Inside(x, z) ? Map[Index(x, z)] : GeoGround.Ocean; }
        public int CellAt(P2 p) { var (x, z) = CellOf(p); return Index(Math.Max(0, Math.Min(W - 1, x)), Math.Max(0, Math.Min(H - 1, z))); }
        public static bool Walkable(GeoGround g) => g == GeoGround.Clearing || g == GeoGround.District || g == GeoGround.Path;

        // ------------------------------------------------------------------ layout

        private sealed class Rng
        {
            private ulong _s;
            public Rng(ulong s) { _s = s; }
            public ulong Next() { ulong z = (_s += 0x9E3779B97F4A7C15UL); z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
            public double U() => (Next() >> 11) * (1.0 / (1UL << 53));
            public double Gauss() { double u = Math.Max(1e-12, U()), v = U(); return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v); }
        }

        /// <summary>
        /// Stress layout by hop count from several starts (the real map and random ones), the start with fewest crossings
        /// kept, then annealing that removes crossings and keeps every link near <see cref="GeoOptions.LinkTarget"/>, every
        /// path clear of districts it does not serve and of other paths, and the paths leaving a district apart.
        /// </summary>
        private P2[] Layout(GeoOptions o, out int crossings)
        {
            int n = N;
            var hops = new int[n, n];
            for (int s = 0; s < n; s++)
            {
                for (int t = 0; t < n; t++) hops[s, t] = -1;
                var q = new Queue<int>(); q.Enqueue(s); hops[s, s] = 0;
                while (q.Count > 0) { int a = q.Dequeue(); foreach (int b in Net.Neighbours[a]) if (hops[s, b] < 0) { hops[s, b] = hops[s, a] + 1; q.Enqueue(b); } }
            }
            if (o.Springs)
            {
                // The old world's method on a flat map: stress by hop count from the real map, then springs that pull
                // every link to LinkTarget and push districts apart below the least spacing (spread about 0.10).
                double minNode = 2 * o.DistrictRadius + o.BarrierGap + 2 * o.PathHalfWidth;
                var pos = Enumerable.Range(0, n).Select(c => new P2(Net.Lon[c] * 0.86602540378, Net.Lat[c])).ToArray();
                double meanReal = Enumerable.Range(0, L).Average(i => P2.Distance(pos[LinkA[i]], pos[LinkB[i]]));
                for (int c = 0; c < n; c++) pos[c] = pos[c] * (o.LinkTarget / meanReal);
                Stress(pos, hops, o.LinkTarget, new Rng(o.Seed));
                Springs(pos, o.LinkTarget, minNode, 6000);
                _allowed = null;
                if (o.SpringSteps > 0) Anneal(pos, o, new Rng(o.Seed ^ 0xA5A5A5A5UL), o.SpringSteps, o.SpringTemp);
                Uncross(pos, o, new Rng(o.Seed ^ 0xC0FFEEUL), o.UncrossSteps);
                Repair(pos, o, new Rng(o.Seed ^ 0x5EEDUL));
                crossings = CountCrossings(pos);
                double cx0 = pos.Average(p => p.X), cz0 = pos.Average(p => p.Z);
                for (int c = 0; c < n; c++) pos[c] = new P2(pos[c].X - cx0, pos[c].Z - cz0);
                return pos;
            }
            if (o.StressOnly)
            {
                var rngS = new Rng(o.Seed);
                P2[] bestS = null; double bestSpread = double.MaxValue;
                for (int r = 0; r < o.Restarts; r++)
                {
                    var pos = new P2[n];
                    for (int c = 0; c < n; c++) pos[c] = new P2(rngS.Gauss() * 600, rngS.Gauss() * 600);
                    Stress(pos, hops, o.LinkTarget, rngS);
                    var ls = Enumerable.Range(0, L).Select(i => P2.Distance(pos[LinkA[i]], pos[LinkB[i]])).ToArray();
                    double mean = ls.Average(), sd = Math.Sqrt(ls.Select(x => (x - mean) * (x - mean)).Average());
                    if (sd / mean < bestSpread) { bestSpread = sd / mean; bestS = pos; }
                }
                crossings = CountCrossings(bestS);
                return bestS;
            }
            // Stage A: fewest crossings. Starts: the real map as a ring (longitude -> angle, so the Pacific is no seam)
            // and noisy copies of it; an annealing that only counts crossings (and keeps districts apart).
            P2[] best = null; int bestCross = int.MaxValue;
            for (int r = 0; r < o.Restarts; r++)
            {
                var rng = new Rng(o.Seed * 7919 + (ulong)r);
                var pos = new P2[n];
                for (int c = 0; c < n; c++)
                {
                    double a = Net.Lon[c] * Math.PI / 180, rad = 40 + (90 - Net.Lat[c]);
                    pos[c] = new P2(rad * Math.Cos(a) + (r == 0 ? 0 : rng.Gauss() * 8), rad * Math.Sin(a) + (r == 0 ? 0 : rng.Gauss() * 8));
                }
                if (!o.SkipUntangle) UntangleAnneal(pos, rng, o.AnnealSteps);
                int k = CountCrossings(pos);
                if (k < bestCross) { bestCross = k; best = pos; }
            }
            // Stage B: keep that drawing (a new crossing costs a lot, the crossings already there little) and make the
            // links even, the districts clear of other paths, and the paths leaving a district apart.
            {
                var lens = Enumerable.Range(0, L).Select(i => P2.Distance(best[LinkA[i]], best[LinkB[i]])).OrderBy(x => x).ToArray();
                double k = o.LinkTarget / lens[L / 2];
                for (int c = 0; c < n; c++) best[c] = best[c] * k;
            }
            _allowed = o.SkipUntangle ? null : new HashSet<(int, int)>();
            if (_allowed != null)
                for (int i = 0; i < L; i++) for (int j = i + 1; j < L; j++)
                        if (!Share(i, j) && Cross(best[LinkA[i]], best[LinkB[i]], best[LinkA[j]], best[LinkB[j]])) _allowed.Add((i, j));
            if (o.PreservedSprings) PreservedSprings(best, o, 30000);
            else Anneal(best, o, new Rng(o.Seed ^ 0xA5A5A5A5UL), o.AnnealSteps);
            Repair(best, o, new Rng(o.Seed ^ 0x5EEDUL));
            crossings = CountCrossings(best);
            // centre on the origin
            double cx = best.Average(p => p.X), cz = best.Average(p => p.Z);
            for (int c = 0; c < n; c++) best[c] = new P2(best[c].X - cx, best[c].Z - cz);
            return best;
        }

        private HashSet<(int, int)> _allowed;

        /// <summary>Clearance faults around district c only (no length terms), and its links' crossings.</summary>
        private double Faults(P2[] pos, int c, GeoOptions o, List<int>[] linksOf, out int cross)
        {
            double e = NodeTerm(pos, c, o) * 2 + AngleTerm(pos, c, o);
            foreach (int d in Net.Neighbours[c]) e += AngleTerm(pos, d, o);
            double gap = 2 * o.PathHalfWidth + o.BarrierGap;
            cross = 0;
            foreach (int i in linksOf[c])
            {
                e += PassTerm(pos, i, o);
                for (int j = 0; j < L; j++)
                {
                    if (j == i || Share(i, j)) continue;
                    double dist = SegSegDist(pos[LinkA[i]], pos[LinkB[i]], pos[LinkA[j]], pos[LinkB[j]]);
                    if (dist == 0) cross++;
                    else if (dist < gap) e += Sq((gap - dist) / gap) * 20;
                }
            }
            return e;
        }

        /// <summary>Moves a district that takes part in crossings to near the middle of its neighbours, kept only when its
        /// crossings fall, its links stay within 0.55-1.35 x the target and no clearance fault grows.</summary>
        private void Uncross(P2[] pos, GeoOptions o, Rng rng, int steps)
        {
            var linksOf = Enumerable.Range(0, N).Select(_ => new List<int>()).ToArray();
            for (int i = 0; i < L; i++) { linksOf[LinkA[i]].Add(i); linksOf[LinkB[i]].Add(i); }
            bool LengthsOk(int c) => linksOf[c].All(i => { double d = P2.Distance(pos[LinkA[i]], pos[LinkB[i]]); return d >= 0.55 * o.LinkTarget && d <= 1.35 * o.LinkTarget; });
            for (int s = 0; s < steps; s++)
            {
                int c = (int)(rng.Next() % (ulong)N);
                double fb = Faults(pos, c, o, linksOf, out int cb);
                if (cb == 0) continue;
                var old = pos[c];
                var mid = new P2(Net.Neighbours[c].Average(d => pos[d].X), Net.Neighbours[c].Average(d => pos[d].Z));
                var anchor = rng.U() < 0.5 ? mid : old;
                pos[c] = new P2(anchor.X + rng.Gauss() * o.LinkTarget * 0.35, anchor.Z + rng.Gauss() * o.LinkTarget * 0.35);
                double fa = Faults(pos, c, o, linksOf, out int ca);
                if (!(ca < cb && fa <= fb + 0.5 && LengthsOk(c))) pos[c] = old;
            }
        }

        /// <summary>Final pass: small moves that remove clearance faults without adding crossings or stretching a link past 25 % over the target.</summary>
        private void Repair(P2[] pos, GeoOptions o, Rng rng)
        {
            var linksOf = Enumerable.Range(0, N).Select(_ => new List<int>()).ToArray();
            for (int i = 0; i < L; i++) { linksOf[LinkA[i]].Add(i); linksOf[LinkB[i]].Add(i); }
            bool LengthsOk(int c) => linksOf[c].All(i => P2.Distance(pos[LinkA[i]], pos[LinkB[i]]) <= o.LinkTarget * 1.25 || false);
            for (int s = 0; s < o.RepairSteps; s++)
            {
                int c = (int)(rng.Next() % (ulong)N);
                double before = Faults(pos, c, o, linksOf, out int cb);
                if (before <= 0) continue;
                var old = pos[c];
                double step = o.LinkTarget * 0.04 * (0.2 + rng.U());
                pos[c] = new P2(old.X + rng.Gauss() * step, old.Z + rng.Gauss() * step);
                double after = Faults(pos, c, o, linksOf, out int ca);
                bool wasOk = linksOf[c].All(i => P2.Distance(old, pos[LinkA[i] == c ? LinkB[i] : LinkA[i]]) <= o.LinkTarget * 1.25);
                if (!(after < before && ca <= cb && (LengthsOk(c) || !wasOk))) pos[c] = old;
            }
        }

        /// <summary>Annealing that minimises crossings only (districts kept a little apart so they do not collapse).</summary>
        private void UntangleAnneal(P2[] pos, Rng rng, int steps)
        {
            var linksOf = Enumerable.Range(0, N).Select(_ => new List<int>()).ToArray();
            for (int i = 0; i < L; i++) { linksOf[LinkA[i]].Add(i); linksOf[LinkB[i]].Add(i); }
            double CrossOf(int c)
            {
                double k = 0;
                foreach (int i in linksOf[c])
                    for (int j = 0; j < L; j++)
                        if (j != i && !Share(i, j) && Cross(pos[LinkA[i]], pos[LinkB[i]], pos[LinkA[j]], pos[LinkB[j]])) k++;
                for (int d = 0; d < N; d++) if (d != c) { double dd = P2.Distance(pos[c], pos[d]); if (dd < 8) k += 0.2 * (8 - dd); }
                return k;
            }
            for (int s = 0; s < steps; s++)
            {
                double f = s / (double)steps, temp = 2 * Math.Pow(0.005, f), step = 60 * Math.Pow(0.02, f);
                int c = (int)(rng.Next() % (ulong)N); var old = pos[c];
                double b = CrossOf(c);
                pos[c] = new P2(old.X + (rng.U() * 2 - 1) * step, old.Z + (rng.U() * 2 - 1) * step);
                double a = CrossOf(c);
                if (a > b && rng.U() >= Math.Exp((b - a) / temp)) pos[c] = old;
            }
        }

        /// <summary>
        /// Springs that keep the drawing (its crossings) unchanged: every step a district moves at most a third of its
        /// distance to any path it is not on (the ImPrEd rule), so no crossing appears or disappears. Forces: links
        /// towards LinkTarget, districts apart below the least spacing, districts away from paths that pass too near.
        /// </summary>
        private void PreservedSprings(P2[] pos, GeoOptions o, int iterations)
        {
            int n = pos.Length;
            double minNode = 2 * o.DistrictRadius + o.BarrierGap + 2 * o.PathHalfWidth;
            double clear = o.DistrictRadius + o.PathHalfWidth + o.BarrierGap;
            var adj = new bool[n, n]; var degree = new int[n];
            for (int i = 0; i < L; i++) { adj[LinkA[i], LinkB[i]] = adj[LinkB[i], LinkA[i]] = true; degree[LinkA[i]]++; degree[LinkB[i]]++; }
            var move = new P2[n];
            for (int it = 0; it < iterations; it++)
            {
                for (int c = 0; c < n; c++) move[c] = new P2(0, 0);
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                    {
                        var dv = pos[b] - pos[a]; double l = dv.Length;
                        if (l < 1e-9) continue;
                        double err;
                        if (adj[a, b]) err = l - o.LinkTarget;
                        else if (l < minNode * 1.1) err = (l - minNode * 1.1) * 2;
                        else continue;
                        var f = dv * (err / l * 0.5);
                        move[a] = move[a] + f; move[b] = move[b] - f;
                    }
                // districts pushed off paths that pass too near (and the path pushed the other way)
                for (int i = 0; i < L; i++)
                {
                    P2 pa = pos[LinkA[i]], pb = pos[LinkB[i]];
                    for (int c = 0; c < n; c++)
                    {
                        if (c == LinkA[i] || c == LinkB[i]) continue;
                        var ab = pb - pa; double t = Math.Max(0, Math.Min(1, ((pos[c].X - pa.X) * ab.X + (pos[c].Z - pa.Z) * ab.Z) / Math.Max(1e-9, ab.X * ab.X + ab.Z * ab.Z)));
                        var q = pa + ab * t; var dv = pos[c] - q; double l = dv.Length;
                        if (l >= clear * 1.15 || l < 1e-9) continue;
                        var f = dv * ((clear * 1.15 - l) / l);
                        move[c] = move[c] + f;
                        move[LinkA[i]] = move[LinkA[i]] - f * (0.5 * (1 - t)); move[LinkB[i]] = move[LinkB[i]] - f * (0.5 * t);
                    }
                }
                for (int c = 0; c < n; c++)
                {
                    var m = move[c] * (0.5 / (1 + degree[c]));
                    // ImPrEd bound: a third of the distance to the nearest path the district is not on, and of the
                    // distance from any other district to this district's paths
                    double bound = double.MaxValue;
                    for (int i = 0; i < L; i++)
                    {
                        if (LinkA[i] == c || LinkB[i] == c)
                        {
                            for (int d = 0; d < n; d++) if (d != LinkA[i] && d != LinkB[i]) bound = Math.Min(bound, SegDist(pos[d], pos[LinkA[i]], pos[LinkB[i]]));
                        }
                        else bound = Math.Min(bound, SegDist(pos[c], pos[LinkA[i]], pos[LinkB[i]]));
                    }
                    double ml = m.Length, cap = bound / 3;
                    if (ml > cap && ml > 1e-12) m = m * (cap / ml);
                    pos[c] = pos[c] + m;
                }
            }
        }

        /// <summary>Springs: linked districts pulled towards <paramref name="len"/>, others pushed apart below <paramref name="minSpacing"/>; then a hard least spacing.</summary>
        private void Springs(P2[] pos, double len, double minSpacing, int iterations)
        {
            int n = pos.Length;
            var adj = new bool[n, n];
            var degree = new int[n];
            for (int i = 0; i < L; i++) { adj[LinkA[i], LinkB[i]] = adj[LinkB[i], LinkA[i]] = true; degree[LinkA[i]]++; degree[LinkB[i]]++; }
            var move = new P2[n];
            for (int it = 0; it < iterations; it++)
            {
                for (int c = 0; c < n; c++) move[c] = new P2(0, 0);
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                    {
                        var dv = pos[b] - pos[a]; double l = dv.Length;
                        if (l < 1e-9) continue;
                        double err;
                        if (adj[a, b]) err = l - len;
                        else if (l < minSpacing) err = l - minSpacing;
                        else continue;
                        var f = dv * (err / l * 0.5);
                        move[a] = move[a] + f; move[b] = move[b] - f;
                    }
                for (int c = 0; c < n; c++) pos[c] = pos[c] + move[c] * (0.5 / (1 + degree[c]));
            }
            for (int round = 0; round < 100; round++)
            {
                bool moved = false;
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                    {
                        var dv = pos[b] - pos[a]; double l = dv.Length;
                        if (l >= minSpacing || l < 1e-9) continue;
                        var k = dv * ((minSpacing - l) / 2 / l);
                        pos[a] = pos[a] - k; pos[b] = pos[b] + k; moved = true;
                    }
                if (!moved) break;
            }
        }

        private void Stress(P2[] pos, int[,] hops, double len, Rng rng)
        {
            int n = pos.Length;
            var pairs = new List<(int, int)>();
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) pairs.Add((i, j));
            double dmax = 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) dmax = Math.Max(dmax, hops[i, j]);
            double wmin = 1 / (dmax * dmax * len * len), wmax = 1 / (len * len);
            const int epochs = 160;
            double etaMax = 1 / wmin, etaMin = 0.01 / wmax, lambda = Math.Log(etaMax / etaMin) / (epochs - 1);
            for (int ep = 0; ep < epochs; ep++)
            {
                double eta = etaMax * Math.Exp(-lambda * ep);
                for (int k = pairs.Count - 1; k > 0; k--) { int j = (int)(rng.Next() % (ulong)(k + 1)); var t = pairs[k]; pairs[k] = pairs[j]; pairs[j] = t; }
                foreach (var (i, j) in pairs)
                {
                    double d = hops[i, j] * len, w = 1 / (d * d);
                    double mu = Math.Min(1, w * eta);
                    var dv = pos[i] - pos[j]; double l = dv.Length;
                    if (l < 1e-9) { dv = new P2(rng.U() - 0.5, rng.U() - 0.5); l = dv.Length; }
                    var shift = dv * (mu * (l - d) / 2 / l);
                    pos[i] = pos[i] - shift; pos[j] = pos[j] + shift;
                }
            }
        }

        public static bool SegmentsCross(P2 a, P2 b, P2 c, P2 d) => Cross(a, b, c, d);
        private static bool Cross(P2 a, P2 b, P2 c, P2 d)
        {
            static double O(P2 p, P2 q, P2 r) => (q.X - p.X) * (r.Z - p.Z) - (q.Z - p.Z) * (r.X - p.X);
            double o1 = O(a, b, c), o2 = O(a, b, d), o3 = O(c, d, a), o4 = O(c, d, b);
            return o1 * o2 < 0 && o3 * o4 < 0;
        }

        private bool Share(int i, int j) => LinkA[i] == LinkA[j] || LinkA[i] == LinkB[j] || LinkB[i] == LinkA[j] || LinkB[i] == LinkB[j];

        public int CountCrossings(P2[] pos)
        {
            int k = 0;
            for (int i = 0; i < L; i++)
                for (int j = i + 1; j < L; j++)
                    if (!Share(i, j) && Cross(pos[LinkA[i]], pos[LinkB[i]], pos[LinkA[j]], pos[LinkB[j]])) k++;
            return k;
        }

        private static double SegDist(P2 p, P2 a, P2 b)
        {
            var ab = b - a; double t = ((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / Math.Max(1e-9, ab.X * ab.X + ab.Z * ab.Z);
            t = Math.Max(0, Math.Min(1, t));
            return P2.Distance(p, a + ab * t);
        }

        private static double SegSegDist(P2 a, P2 b, P2 c, P2 d)
        {
            if (Cross(a, b, c, d)) return 0;
            return Math.Min(Math.Min(SegDist(a, c, d), SegDist(b, c, d)), Math.Min(SegDist(c, a, b), SegDist(d, a, b)));
        }

        // energy terms (all >= 0; zero when every rule holds)
        private double NodeTerm(P2[] pos, int c, GeoOptions o)
        {
            double e = 0, minNode = 2 * o.DistrictRadius + o.BarrierGap + 2 * o.PathHalfWidth;
            double clear = o.DistrictRadius + o.PathHalfWidth + o.BarrierGap;
            for (int d = 0; d < N; d++)
            {
                if (d == c) continue;
                double dist = P2.Distance(pos[c], pos[d]);
                if (dist < minNode) e += Sq((minNode - dist) / minNode) * 40;
            }
            for (int i = 0; i < L; i++)
            {
                if (LinkA[i] == c || LinkB[i] == c) continue;
                double dist = SegDist(pos[c], pos[LinkA[i]], pos[LinkB[i]]);
                if (dist < clear) e += Sq((clear - dist) / clear) * 40;
            }
            return e;
        }

        private double LinkTerm(P2[] pos, int i, GeoOptions o)
        {
            double len = P2.Distance(pos[LinkA[i]], pos[LinkB[i]]);
            double dev = (len - o.LinkTarget) / o.LinkTarget;
            double e = dev > 0 ? Sq(dev) * 30 : Sq(Math.Max(0, -dev - o.WindShare)) * o.ShortWeight;   // short links wind to length: tolerated well below
            double gap = 2 * o.PathHalfWidth + o.BarrierGap;
            for (int j = 0; j < L; j++)
            {
                if (j == i) continue;
                if (Share(i, j)) continue;
                double dist = SegSegDist(pos[LinkA[i]], pos[LinkB[i]], pos[LinkA[j]], pos[LinkB[j]]);
                if (dist == 0) e += (_allowed == null || _allowed.Contains((Math.Min(i, j), Math.Max(i, j))) ? o.CrossCost : o.NewCrossCost) + Sq(Math.Max(0, 0.5 - SinAngle(pos, i, j))) * 8;
                else if (dist < gap) e += Sq((gap - dist) / gap) * 20;
            }
            return e;
        }

        private double AngleTerm(P2[] pos, int c, GeoOptions o)
        {
            // two paths leaving a district must separate before they leave its ground
            double need = 2 * Math.Asin(Math.Min(1, (2 * o.PathHalfWidth + o.BarrierGap) / (2 * o.DistrictRadius)));
            var ang = Net.Neighbours[c].Select(d => Math.Atan2(pos[d].Z - pos[c].Z, pos[d].X - pos[c].X)).OrderBy(a => a).ToArray();
            double e = 0;
            for (int k = 0; k < ang.Length; k++)
            {
                double gap = (k + 1 < ang.Length ? ang[k + 1] : ang[0] + 2 * Math.PI) - ang[k];
                if (ang.Length > 1 && gap < need) e += Sq((need - gap) / need) * 30;
            }
            return e;
        }

        private static double Sq(double x) => x * x;

        /// <summary>Breakdown of the layout energy of the final positions (diagnostics).</summary>
        public string EnergyReport()
        {
            var o = Options; var pos = Centre;
            double node = 0, ang = 0, link = 0, pass = 0, len = 0;
            for (int c = 0; c < N; c++) { node += NodeTerm(pos, c, o); ang += AngleTerm(pos, c, o); }
            for (int i = 0; i < L; i++)
            {
                link += LinkTerm(pos, i, o); pass += PassTerm(pos, i, o);
                double d = P2.Distance(pos[LinkA[i]], pos[LinkB[i]]), dev = (d - o.LinkTarget) / o.LinkTarget;
                len += dev > 0 ? Sq(dev) * 30 : Sq(Math.Max(0, -dev - 0.08)) * 30;
            }
            int nodeViol = 0, passViol = 0;
            double clear = o.DistrictRadius + o.PathHalfWidth + o.BarrierGap, minNode = 2 * o.DistrictRadius + o.BarrierGap + 2 * o.PathHalfWidth;
            for (int c = 0; c < N; c++) for (int d = c + 1; d < N; d++) if (P2.Distance(pos[c], pos[d]) < minNode) nodeViol++;
            for (int i = 0; i < L; i++) for (int d = 0; d < N; d++) if (d != LinkA[i] && d != LinkB[i] && SegDist(pos[d], pos[LinkA[i]], pos[LinkB[i]]) < clear) passViol++;
            return $"node {node:0.0} ({nodeViol} pairs too close), angle {ang:0.0}, link incl. length+clearance+crossings {link:0.0} (length part {len:0.0}), pass {pass:0.0} ({passViol} paths too near a district)";
        }

        private double SinAngle(P2[] pos, int i, int j)
        {
            var u = pos[LinkB[i]] - pos[LinkA[i]]; var v = pos[LinkB[j]] - pos[LinkA[j]];
            return Math.Abs(u.X * v.Z - u.Z * v.X) / Math.Max(1e-9, u.Length * v.Length);
        }

        private double Energy(P2[] pos, GeoOptions o)
        {
            double e = 0;
            for (int c = 0; c < N; c++) e += NodeTerm(pos, c, o) / 2 + AngleTerm(pos, c, o);
            for (int i = 0; i < L; i++) e += LinkTerm(pos, i, o) / 2;
            return e;
        }

        /// <summary>Link i passing too close to districts it does not serve.</summary>
        private double PassTerm(P2[] pos, int i, GeoOptions o)
        {
            double e = 0, clear = o.DistrictRadius + o.PathHalfWidth + o.BarrierGap;
            for (int d = 0; d < N; d++)
            {
                if (LinkA[i] == d || LinkB[i] == d) continue;
                double dist = SegDist(pos[d], pos[LinkA[i]], pos[LinkB[i]]);
                if (dist < clear) e += Sq((clear - dist) / clear) * 40;
            }
            return e;
        }

        private double Local(P2[] pos, int c, GeoOptions o, List<int>[] linksOf)
        {
            double e = NodeTerm(pos, c, o) * 2 + AngleTerm(pos, c, o);
            foreach (int d in Net.Neighbours[c]) e += AngleTerm(pos, d, o);
            foreach (int i in linksOf[c]) e += LinkTerm(pos, i, o) * 2 + PassTerm(pos, i, o);
            // links of others passing near c are counted in NodeTerm; paths of others near c's links in LinkTerm
            return e;
        }

        private void Anneal(P2[] pos, GeoOptions o, Rng rng, int steps, double t0 = 0.5)
        {
            var linksOf = Enumerable.Range(0, N).Select(_ => new List<int>()).ToArray();
            for (int i = 0; i < L; i++) { linksOf[LinkA[i]].Add(i); linksOf[LinkB[i]].Add(i); }
            double t1 = 0.0005, step0 = o.LinkTarget * (t0 >= 0.5 ? 0.5 : 0.15), step1 = o.LinkTarget * 0.01;
            for (int s = 0; s < steps; s++)
            {
                double f = s / (double)steps;
                double temp = t0 * Math.Pow(t1 / t0, f), step = step0 * Math.Pow(step1 / step0, f);
                int c = (int)(rng.Next() % (ulong)N);
                var old = pos[c];
                double before = Local(pos, c, o, linksOf);
                pos[c] = new P2(old.X + rng.Gauss() * step, old.Z + rng.Gauss() * step);
                double after = Local(pos, c, o, linksOf);
                if (after > before && rng.U() >= Math.Exp((before - after) / temp)) pos[c] = old;
            }
        }

        // ------------------------------------------------------------------ paths

        /// <summary>
        /// Link i's centre line: straight inside its two districts, winding between them (a sine of switchbacks) so the
        /// walk between the district edges approaches <see cref="GeoOptions.PathLength"/>. The winding stays within the
        /// free space beside the straight line (half the clearance to other paths and districts), tapers to nothing at
        /// both ends and at the link's crossings (where it passes a gorge or arch straight), and keeps its folds
        /// <see cref="GeoOptions.FoldSpacing"/> apart. A link drawn longer than the target stays straight.
        /// </summary>
        private P2[] Meander(int i, GeoOptions o, out double length)
        {
            P2 a = Centre[LinkA[i]], b = Centre[LinkB[i]];
            double r = o.DistrictRadius, walk = o.PathLength;
            var dir = (b - a) * (1 / P2.Distance(a, b));
            var nrm = new P2(-dir.Z, dir.X);
            var s = a + dir * r; var e = b - dir * r;
            double d = P2.Distance(s, e);
            // free space beside the straight line
            double clear = double.MaxValue;
            var crossT = new List<double>();
            for (int j = 0; j < L; j++)
            {
                if (j == i) continue;
                P2 c = Centre[LinkA[j]], f = Centre[LinkB[j]];
                var dj = (f - c) * (1 / P2.Distance(c, f));
                P2 cs = c + dj * r, ce = f - dj * r;
                if (!Share(i, j) && Cross(s, e, cs, ce)) { var x = Intersect(s, e, cs, ce); crossT.Add(P2.Distance(s, x) / d); continue; }
                clear = Math.Min(clear, SegSegDist(s, e, cs, ce));
            }
            for (int c = 0; c < N; c++)
                if (c != LinkA[i] && c != LinkB[i]) clear = Math.Min(clear, SegDist(Centre[c], s, e) - r);
            double maxAmp = Math.Max(0, (clear - 2 * o.PathHalfWidth - o.BarrierGap) / 2);
            int periods = Math.Max(1, (int)Math.Floor(d / (4 * o.FoldSpacing)));
            int samples = Math.Max(24, (int)(d / 1.5));
            double Env(double t)
            {
                double env = Math.Pow(Math.Sin(Math.PI * t), 0.6);
                foreach (double tc in crossT)
                {
                    double u = Math.Abs(t - tc) * d / (o.CrossingRadius * 2.5);
                    env *= u >= 1 ? 1 : u * u * (3 - 2 * u);
                }
                return env;
            }
            P2[] Line(double amp)
            {
                var pts = new P2[samples + 3];
                pts[0] = a;
                for (int k = 0; k <= samples; k++)
                {
                    double t = k / (double)samples;
                    double off = amp * Env(t) * Math.Sin(2 * Math.PI * periods * t) * (((i & 1) == 0) ? 1 : -1);
                    pts[k + 1] = s + (e - s) * t + nrm * off;
                }
                pts[samples + 2] = b;
                return pts;
            }
            double Len(P2[] p) { double l = 0; for (int k = 2; k < p.Length - 1; k++) l += P2.Distance(p[k - 1], p[k]); return l; }
            if (walk <= d * 1.0005 || maxAmp <= 0) { var st = Line(0); length = Len(st); return st; }
            double lo = 0, hi = maxAmp;
            if (Len(Line(hi)) <= walk) { var full = Line(hi); length = Len(full); return full; }
            for (int it = 0; it < 50; it++) { double mid = (lo + hi) / 2; if (Len(Line(mid)) < walk) lo = mid; else hi = mid; }
            var line = Line((lo + hi) / 2);
            length = Len(line);
            return line;
        }

        private void FindCrossings(GeoOptions o)
        {
            for (int i = 0; i < L; i++)
                for (int j = i + 1; j < L; j++)
                {
                    if (Share(i, j)) continue;
                    var a = PathLine[i]; var b = PathLine[j];
                    double ax0 = a.Min(p => p.X), ax1 = a.Max(p => p.X), az0 = a.Min(p => p.Z), az1 = a.Max(p => p.Z);
                    double bx0 = b.Min(p => p.X), bx1 = b.Max(p => p.X), bz0 = b.Min(p => p.Z), bz1 = b.Max(p => p.Z);
                    if (ax1 < bx0 || bx1 < ax0 || az1 < bz0 || bz1 < az0) continue;
                    for (int u = 1; u < a.Length; u++)
                        for (int v = 1; v < b.Length; v++)
                        {
                            if (!Cross(a[u - 1], a[u], b[v - 1], b[v])) continue;
                            var at = Intersect(a[u - 1], a[u], b[v - 1], b[v]);
                            PathCrossings.Add(new PathCrossing(at, j, i));   // the lower-numbered link runs below
                        }
                }
        }

        private static P2 Intersect(P2 a, P2 b, P2 c, P2 d)
        {
            double den = (b.X - a.X) * (d.Z - c.Z) - (b.Z - a.Z) * (d.X - c.X);
            double t = ((c.X - a.X) * (d.Z - c.Z) - (c.Z - a.Z) * (d.X - c.X)) / den;
            return a + (b - a) * t;
        }

        /// <summary>True when the cell lies in the gorge-and-arch zone of a crossing between links i and j.</summary>
        public bool InCrossingZone(int cell, int i, int j)
        {
            var c = CellCentre(cell % W, cell / W);
            foreach (var x in PathCrossings)
                if (((x.Over == i && x.Under == j) || (x.Over == j && x.Under == i)) && P2.Distance(c, x.At) <= Options.CrossingRadius) return true;
            return false;
        }

        /// <summary>True when the cell lies in the zone of any crossing that link i takes part in (its arch or its gorge).</summary>
        public bool InCrossingOf(int cell, int i)
        {
            var c = CellCentre(cell % W, cell / W);
            foreach (var x in PathCrossings)
                if ((x.Over == i || x.Under == i) && P2.Distance(c, x.At) <= Options.CrossingRadius) return true;
            return false;
        }

        // ------------------------------------------------------------------ raster

        private void Rasterise(GeoOptions o)
        {
            // districts
            for (int c = 0; c < N; c++) Stamp(Centre[c], o.DistrictRadius, (k, dist) =>
            {
                Map[k] = dist <= o.ClearingRadius ? GeoGround.Clearing : GeoGround.District; Owner[k] = c;
            });
            // paths (outside districts)
            for (int i = 0; i < L; i++)
            {
                var line = PathLine[i];
                for (int k = 1; k < line.Length; k++)
                {
                    var p = line[k - 1]; var q = line[k];
                    int steps = Math.Max(1, (int)Math.Ceiling(P2.Distance(p, q) / (Cell * 0.5)));
                    for (int t = 0; t <= steps; t++)
                    {
                        var pt = p + (q - p) * (t / (double)steps);
                        int li = i;
                        Stamp(pt, o.PathHalfWidth, (cell, dist) =>
                        {
                            if (Map[cell] == GeoGround.Clearing || Map[cell] == GeoGround.District) return;
                            if (Map[cell] == GeoGround.Path && Owner[cell] != li)
                            {
                                if (InCrossingZone(cell, li, Owner[cell])) { if (li < Owner[cell]) Owner[cell] = li; }   // the gorge keeps the cell
                                else PathOverlaps++;
                                return;
                            }
                            if (Blocked(cell, li)) { PathNarrowed++; return; }
                            Map[cell] = GeoGround.Path; Owner[cell] = li;
                        });
                    }
                }
            }
            // barrier regions: connected areas of non-walkable cells; the one touching the map edge is the sea
            var region = new int[W * H];
            for (int k = 0; k < region.Length; k++) region[k] = -1;
            var stack = new Stack<int>();
            int Flood(int start, int id)
            {
                int area = 0; stack.Push(start); region[start] = id;
                while (stack.Count > 0)
                {
                    int k = stack.Pop(); area++;
                    int x = k % W, z = k / W;
                    void Try(int nx, int nz) { if (!Inside(nx, nz)) return; int nk = Index(nx, nz); if (region[nk] >= 0 || Walkable(Map[nk])) return; region[nk] = id; stack.Push(nk); }
                    Try(x + 1, z); Try(x - 1, z); Try(x, z + 1); Try(x, z - 1);
                }
                return area;
            }
            RegionArea.Add(Flood(0, 0)); Regions.Add(RegionKind.Ocean);
            var rng = new Rng(o.Seed ^ 0x51ED5EEDUL);
            for (int k = 0; k < region.Length; k++)
            {
                if (region[k] >= 0 || Walkable(Map[k])) continue;
                int id = Regions.Count;
                int area = Flood(k, id);
                RegionArea.Add(area);
                double ha = area * Cell * Cell / 10000.0;       // hectares
                double u = rng.U();
                Regions.Add(ha < 0.8 ? RegionKind.Mountains : u < 0.5 ? RegionKind.Lake : u < 0.8 ? RegionKind.Mountains : RegionKind.Canyon);
            }
            // ground of barrier cells: the sea keeps a band of coast next to the land; regions take their barrier
            var distLand = DistanceToWalkable();
            for (int k = 0; k < Map.Length; k++)
            {
                if (Walkable(Map[k])) continue;
                int id = region[k]; Owner[k] = id;
                if (id == 0) Map[k] = distLand[k] * Cell <= o.CoastWidth ? GeoGround.Coast : GeoGround.Ocean;
                else Map[k] = Regions[id] == RegionKind.Lake ? GeoGround.Lake : Regions[id] == RegionKind.Canyon ? GeoGround.Canyon : GeoGround.Mountain;
            }
            DistToWalk = distLand;
        }

        /// <summary>Cells left out of a path because they would have touched another path or a district it does not
        /// serve (the path narrows there; separation holds by construction).</summary>
        public int PathNarrowed { get; private set; }

        /// <summary>True when making the cell part of link li would let it touch another path (outside their crossing) or a district li does not serve.</summary>
        private bool Blocked(int cell, int li)
        {
            int x = cell % W, z = cell / W;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx, nz = z + dz; if (!Inside(nx, nz)) continue;
                    int nk = Index(nx, nz);
                    var g = Map[nk];
                    if (g == GeoGround.Path && Owner[nk] != li && !InCrossingZone(cell, li, Owner[nk])) return true;
                    if ((g == GeoGround.District || g == GeoGround.Clearing) && Owner[nk] != LinkA[li] && Owner[nk] != LinkB[li]) return true;
                }
            return false;
        }

        /// <summary>Paths that ran over another path's ground while being drawn (0 in a valid geography).</summary>
        public int PathOverlaps { get; private set; }
        /// <summary>Per cell, distance to the nearest walkable cell in cells (chamfer); 0 on walkable ground.</summary>
        public float[] DistToWalk { get; private set; }

        private void Stamp(P2 c, double radius, Action<int, double> set)
        {
            var (x0, z0) = CellOf(new P2(c.X - radius, c.Z - radius));
            var (x1, z1) = CellOf(new P2(c.X + radius, c.Z + radius));
            for (int z = Math.Max(0, z0); z <= Math.Min(H - 1, z1); z++)
                for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++)
                {
                    double dist = P2.Distance(CellCentre(x, z), c);
                    if (dist <= radius) set(Index(x, z), dist);
                }
        }

        private float[] DistanceToWalkable()
        {
            var d = new float[W * H];
            const float big = 1e9f, a = 1f, b = 1.41421356f;
            for (int k = 0; k < d.Length; k++) d[k] = Walkable(Map[k]) ? 0 : big;
            for (int z = 0; z < H; z++)
                for (int x = 0; x < W; x++)
                {
                    int k = Index(x, z); float v = d[k];
                    if (x > 0) v = Math.Min(v, d[k - 1] + a);
                    if (z > 0) v = Math.Min(v, d[k - W] + a);
                    if (x > 0 && z > 0) v = Math.Min(v, d[k - W - 1] + b);
                    if (x < W - 1 && z > 0) v = Math.Min(v, d[k - W + 1] + b);
                    d[k] = v;
                }
            for (int z = H - 1; z >= 0; z--)
                for (int x = W - 1; x >= 0; x--)
                {
                    int k = Index(x, z); float v = d[k];
                    if (x < W - 1) v = Math.Min(v, d[k + 1] + a);
                    if (z < H - 1) v = Math.Min(v, d[k + W] + a);
                    if (x < W - 1 && z < H - 1) v = Math.Min(v, d[k + W + 1] + b);
                    if (x > 0 && z < H - 1) v = Math.Min(v, d[k + W - 1] + b);
                    d[k] = v;
                }
            return d;
        }

        // ------------------------------------------------------------------ checks

        public sealed class TopologyReport
        {
            /// <summary>Links whose path connects its two districts on the map, with the walking length between the district edges.</summary>
            public readonly List<(int Link, int A, int B, double Walk)> Found = new List<(int, int, int, double)>();
            /// <summary>Neighbouring cells of two different paths outside the crossing zone of those two paths.</summary>
            public int PathTouches;
            /// <summary>Path cells next to a district the path does not serve.</summary>
            public int WrongDistrict;
            /// <summary>Pairs of districts whose ground touches directly.</summary>
            public readonly HashSet<(int, int)> DistrictTouches = new HashSet<(int, int)>();
            /// <summary>Path cells not reachable along their own path from its first district.</summary>
            public int Stray;
            public bool Valid(int links) => Found.Count == links && PathTouches == 0 && WrongDistrict == 0 && DistrictTouches.Count == 0 && Stray == 0;
        }

        /// <summary>
        /// The movement topology read back from the raster alone. Walkable ground may only join where the network says:
        /// a path touches only its own two districts, two paths touch only inside the zone of their crossing (gorge under
        /// arch), districts never touch each other; and each path, walked over its own cells (stepping over the arch at
        /// its crossings), leads from one of its districts to the other.
        /// </summary>
        public TopologyReport Topology()
        {
            var rep = new TopologyReport();
            bool IsDistrict(int k) => Map[k] == GeoGround.District || Map[k] == GeoGround.Clearing;
            for (int k = 0; k < Map.Length; k++)
            {
                if (!Walkable(Map[k])) continue;
                int x = k % W, z = k / W;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx, nz = z + dz; if (!Inside(nx, nz)) continue;
                        int nk = Index(nx, nz);
                        if (!Walkable(Map[nk])) continue;
                        if (IsDistrict(k) && IsDistrict(nk) && Owner[k] != Owner[nk]) rep.DistrictTouches.Add((Math.Min(Owner[k], Owner[nk]), Math.Max(Owner[k], Owner[nk])));
                        if (Map[k] == GeoGround.Path && IsDistrict(nk) && Owner[nk] != LinkA[Owner[k]] && Owner[nk] != LinkB[Owner[k]]) rep.WrongDistrict++;
                        if (Map[k] == GeoGround.Path && Map[nk] == GeoGround.Path && Owner[k] != Owner[nk] && !InCrossingZone(k, Owner[k], Owner[nk]) && !InCrossingZone(nk, Owner[k], Owner[nk])) rep.PathTouches++;
                    }
            }
            var cellsOf = Enumerable.Range(0, L).Select(_ => new List<int>()).ToArray();
            for (int k = 0; k < Map.Length; k++) if (Map[k] == GeoGround.Path) cellsOf[Owner[k]].Add(k);
            for (int i = 0; i < L; i++)
            {
                double walk = WalkAcross(i, out int reached);
                rep.Stray += cellsOf[i].Count(k => !_reached.Contains(k));
                if (!double.IsNaN(walk)) rep.Found.Add((i, LinkA[i], LinkB[i], walk));
            }
            return rep;
        }

        private readonly HashSet<int> _reached = new HashSet<int>();

        /// <summary>Shortest walk along link i's own cells (and over the arch zones of its crossings) from district A's edge to district B's.</summary>
        private double WalkAcross(int i, out int reached)
        {
            int a = LinkA[i], b = LinkB[i];
            bool Mine(int k) => (Map[k] == GeoGround.Path && Owner[k] == i) || (Map[k] == GeoGround.Path && InCrossingOf(k, i));
            bool NextTo(int k, int d)
            {
                int x = k % W, z = k / W;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (!Inside(nx, nz)) continue;
                        int nk = Index(nx, nz);
                        if ((Map[nk] == GeoGround.District || Map[nk] == GeoGround.Clearing) && Owner[nk] == d) return true;
                    }
                return false;
            }
            _reached.Clear();
            var dist = new Dictionary<int, double>();
            var pq = new SortedSet<(double, int)>();
            var line = PathLine[i];
            // seed: own cells next to district a
            foreach (var p in line)
            {
                var (x, z) = CellOf(p);
                for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (!Inside(nx, nz)) continue;
                        int k = Index(nx, nz);
                        if (Mine(k) && !dist.ContainsKey(k) && NextTo(k, a)) { dist[k] = 0; pq.Add((0, k)); }
                    }
            }
            double best = double.NaN;
            while (pq.Count > 0)
            {
                var (d, c) = pq.Min; pq.Remove(pq.Min);
                _reached.Add(c);
                if (double.IsNaN(best) && NextTo(c, b)) best = d;
                int x = c % W, z = c / W;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx, nz = z + dz; if (!Inside(nx, nz)) continue;
                        int nk = Index(nx, nz);
                        if (!Mine(nk)) continue;
                        double nd = d + Cell * Math.Sqrt(dx * dx + dz * dz);
                        if (!dist.TryGetValue(nk, out double od) || nd < od) { if (dist.ContainsKey(nk)) pq.Remove((od, nk)); dist[nk] = nd; pq.Add((nd, nk)); }
                    }
            }
            reached = _reached.Count;
            return best;
        }
    }
}
