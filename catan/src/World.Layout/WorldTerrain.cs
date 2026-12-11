using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    /// <summary>What covers a point of land.</summary>
    public enum Ground : byte
    {
        Sea, Beach,
        Hills, Forest, Pasture, Fields, Mountains, Desert,   // CATAN patches (same order as Catan.Core.Terrain)
        Tundra, Grassland, Steppe, Jungle, Camp,            // wild land by latitude; the trodden ground at camps
        Dunes                                               // desert land carrying long routes where there would be sea
    }

    /// <summary>
    /// Generated land around the true city positions (owner decision: no downloaded coastlines). Land = a disc around
    /// every city, wide land bridges along short routes and the triangles between mutually bridged cities ("natural"
    /// land); then broad desert (dunes) along every longer route, and sea channels narrower than 2 x CloseRadius and
    /// every sea enclosed by land filled with desert too, so every Outbreak link and every CATAN trail can
    /// be walked on dry land (no boats, no flights) and there are no thin strips of land. Coastlines are warped by
    /// seeded noise, never onto a route.
    /// The world wraps east-west (one period of LayoutOptions.MetresPerDegree x 360° x cos 30°, seam in the Pacific).
    /// Ground: CATAN patches next to the camps (terrain from the game's board), wild land elsewhere by latitude.
    /// Heights: gentle hills, mountains and hills patches raised, camps flat, sea floor below the coast.
    /// Pure function of the layout and the board terrain; deterministic.
    /// </summary>
    public sealed class WorldTerrain
    {
        public readonly WorldLayout L;
        private readonly Terrain[] _hexTerrain;
        private readonly List<(P2 a, P2 b, double half)> _bridges = new List<(P2, P2, double)>();
        private readonly List<(P2 a, P2 b, double half)> _desert = new List<(P2, P2, double)>();
        private readonly List<(P2 a, P2 b)> _routes = new List<(P2, P2)>();
        private readonly List<(P2 a, P2 b, P2 c)> _fills = new List<(P2, P2, P2)>();
        public const double CityLand = 70, BridgeHalfWidth = 22, DesertHalfWidth = 45, RouteDry = 24, MaxBridgeDegrees = 30, CoastNoise = 22;
        /// <summary>Sea channels narrower than twice this are filled with desert.</summary>
        public const double CloseRadius = 40;
        private const double FillCell = 6;

        // Desert fill raster over one period: 1 where channels / small seas were filled (plus a rim into the land).
        private float[] _fill;
        private int _fw, _fh;
        private double _fz0;
        public int FilledCells { get; private set; }

        public int BridgeCount => _bridges.Count;
        public int FillCount => _fills.Count;

        /// <param name="hexTerrain">The game's terrain per hex (Board.HexTerrain); null shows every patch as grassland.</param>
        public WorldTerrain(WorldLayout layout, Terrain[] hexTerrain)
        {
            L = layout; _hexTerrain = hexTerrain;
            int n = layout.City.Length;
            double max = MaxBridgeDegrees * layout.MetresPerDegree;
            var bridged = new bool[n, n];
            foreach (var r in layout.Routes)
            {
                int a = r.Link ? r.From : layout.Map.DistrictOfVertex[r.From], b = r.Link ? r.To : layout.Map.DistrictOfVertex[r.To];
                bool wide = layout.WrappedDistance(layout.City[a], layout.City[b]) <= max;
                if (wide) AddSegment(_bridges, r.A, r.B, BridgeHalfWidth);
                else AddSegment(_desert, r.A, r.B, DesertHalfWidth);
                AddSegment(_routes, r.A, r.B);
                if (wide && a != b && !bridged[a, b])
                {
                    bridged[a, b] = bridged[b, a] = true;
                    AddSegment(_bridges, layout.City[a], layout.Unwrap(layout.City[a], layout.City[b]), BridgeHalfWidth);
                }
            }
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                    if (bridged[a, b])
                        for (int c = b + 1; c < n; c++)
                            if (bridged[a, c] && bridged[b, c]) _fills.Add((layout.City[a], layout.Unwrap(layout.City[a], layout.City[b]), layout.Unwrap(layout.City[a], layout.City[c])));
            BuildFill();
        }

        /// <summary>
        /// Rasterise the land (6 m cells, one period, wrapping in x), close it (fill sea narrower than 2 x CloseRadius)
        /// and fill every enclosed sea; the filled cells become desert.
        /// </summary>
        private void BuildFill()
        {
            _fw = (int)Math.Round(L.Span / FillCell);
            double cell = L.Span / _fw;
            _fz0 = L.City.Min(c => c.Z) - 140;
            _fh = (int)Math.Ceiling((L.City.Max(c => c.Z) + 140 - _fz0) / FillCell) + 1;
            int w = _fw, h = _fh, n = w * h;
            var land = new bool[n];
            System.Threading.Tasks.Parallel.For(0, h, z =>
            {
                for (int x = 0; x < w; x++) land[z * w + x] = LandWithoutFill(new P2(L.SeamX + x * cell, _fz0 + z * FillCell)) > 0;
            });
            // Closing: grow the land by CloseRadius, then shrink it back by the same amount.
            var toLand = Chamfer(land, false);
            var grown = new bool[n];
            for (int i = 0; i < n; i++) grown[i] = toLand[i] * FillCell <= CloseRadius;
            var toSea = Chamfer(grown, true);
            var closed = new bool[n];
            for (int i = 0; i < n; i++) closed[i] = land[i] || toSea[i] * FillCell > CloseRadius;
            // Enclosed small seas.
            var comp = new int[n];
            for (int i = 0; i < n; i++) comp[i] = -1;
            var stack = new Stack<int>();
            int id = 0;
            for (int start = 0; start < n; start++)
            {
                if (closed[start] || comp[start] >= 0) continue;
                var cells = new List<int>();
                bool edge = false;
                comp[start] = id; stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); cells.Add(i);
                    int x = i % w, z = i / w;
                    if (z == 0 || z == h - 1) edge = true;
                    foreach (int j in new[] { z * w + (x + 1) % w, z * w + (x + w - 1) % w, z > 0 ? i - w : -1, z < h - 1 ? i + w : -1 })
                        if (j >= 0 && !closed[j] && comp[j] < 0) { comp[j] = id; stack.Push(j); }
                }
                if (!edge) foreach (int i in cells) closed[i] = true;   // every enclosed sea becomes desert (owner)
                id++;
            }
            // Filled = land now that was sea; widened by two cells into the old land so the seams are covered.
            var filled = new bool[n];
            int count = 0;
            for (int i = 0; i < n; i++) if (closed[i] && !land[i]) { filled[i] = true; count++; }
            FilledCells = count;
            var toFilled = Chamfer(filled, false);
            _fill = new float[n];
            for (int i = 0; i < n; i++) _fill[i] = filled[i] || (land[i] && toFilled[i] <= 2.01) ? 1f : 0f;
        }

        /// <summary>Approximate distance in cells to the nearest true cell (or false cell if fromFalse); two-pass chamfer, x wraps.</summary>
        private float[] Chamfer(bool[] source, bool fromFalse)
        {
            int w = _fw, h = _fh, n = w * h;
            const float big = 1e6f, d1 = 1f, d2 = 1.4142f;
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = source[i] != fromFalse ? 0 : big;
            for (int iter = 0; iter < 2; iter++)
            {
                for (int z = 0; z < h; z++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = z * w + x; float v = d[i];
                        int xl = (x + w - 1) % w, xr = (x + 1) % w;
                        v = Math.Min(v, d[z * w + xl] + d1);
                        if (z > 0) { v = Math.Min(v, d[(z - 1) * w + x] + d1); v = Math.Min(v, d[(z - 1) * w + xl] + d2); v = Math.Min(v, d[(z - 1) * w + xr] + d2); }
                        d[i] = v;
                    }
                for (int z = h - 1; z >= 0; z--)
                    for (int x = w - 1; x >= 0; x--)
                    {
                        int i = z * w + x; float v = d[i];
                        int xl = (x + w - 1) % w, xr = (x + 1) % w;
                        v = Math.Min(v, d[z * w + xr] + d1);
                        if (z < h - 1) { v = Math.Min(v, d[(z + 1) * w + x] + d1); v = Math.Min(v, d[(z + 1) * w + xl] + d2); v = Math.Min(v, d[(z + 1) * w + xr] + d2); }
                        d[i] = v;
                    }
            }
            return d;
        }

        /// <summary>The fill raster at a point (bilinear, 0..1).</summary>
        private double FillAt(P2 p)
        {
            if (_fill == null) return 0;
            double fx = (p.X - L.SeamX) / (L.Span / _fw), fz = (p.Z - _fz0) / FillCell;
            int ix = (int)Math.Floor(fx), iz = (int)Math.Floor(fz);
            if (iz < 0 || iz >= _fh - 1) return 0;
            double ax = fx - ix, az = fz - iz;
            int x0 = ((ix % _fw) + _fw) % _fw, x1 = (x0 + 1) % _fw;
            double a = _fill[iz * _fw + x0], b = _fill[iz * _fw + x1], c = _fill[(iz + 1) * _fw + x0], e = _fill[(iz + 1) * _fw + x1];
            return (a + (b - a) * ax) * (1 - az) + (c + (e - c) * ax) * az;
        }

        /// <summary>A segment plus its copies one world-width east / west where it crosses the seam.</summary>
        private void AddSegment(List<(P2, P2, double)> list, P2 a, P2 b, double half)
        {
            list.Add((a, b, half));
            double lo = Math.Min(a.X, b.X) - 100, hi = Math.Max(a.X, b.X) + 100;
            if (lo < L.SeamX) list.Add((new P2(a.X + L.Span, a.Z), new P2(b.X + L.Span, b.Z), half));
            if (hi > L.SeamX + L.Span) list.Add((new P2(a.X - L.Span, a.Z), new P2(b.X - L.Span, b.Z), half));
        }

        private void AddSegment(List<(P2, P2)> list, P2 a, P2 b)
        {
            list.Add((a, b));
            double lo = Math.Min(a.X, b.X) - 100, hi = Math.Max(a.X, b.X) + 100;
            if (lo < L.SeamX) list.Add((new P2(a.X + L.Span, a.Z), new P2(b.X + L.Span, b.Z)));
            if (hi > L.SeamX + L.Span) list.Add((new P2(a.X - L.Span, a.Z), new P2(b.X - L.Span, b.Z)));
        }

        private P2 Wrap(P2 p) => new P2(L.WrapX(p.X), p.Z);

        /// <summary>Seeded fractal noise that wraps exactly with the world (its lattice repeats once per circumference).</summary>
        private double PFbm(P2 p, double scale, int oct, int seed)
        {
            int k = Math.Max(1, (int)Math.Round(L.Span / scale));
            double eff = L.Span / k, x = (L.WrapX(p.X) - L.SeamX) / eff, z = p.Z / eff;
            double sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < oct; o++)
            {
                sum += Noise.Value(x, z, seed + o * 31, k << o) * amp; norm += amp; amp *= 0.5; x *= 2; z *= 2;
            }
            return sum / norm;
        }

        private double PValue(P2 p, double scale, int seed) => PFbm(p, scale, 1, seed);

        /// <summary>Distance to the nearest route's centre line (metres).</summary>
        public double RouteDistance(P2 p)
        {
            p = Wrap(p);
            double best = double.MaxValue;
            foreach (var (a, b) in _routes) best = Math.Min(best, SegmentDistance(p, a, b));
            return best;
        }

        /// <summary>Signed distance to the coast (metres, positive on land), before the coastline noise.</summary>
        private double RawNatural(P2 p)
        {
            double best = double.NegativeInfinity;
            foreach (var c in L.City) best = Math.Max(best, CityLand - L.WrappedDistance(p, c));
            foreach (var (a, b, half) in _bridges) best = Math.Max(best, half - SegmentDistance(p, a, b));
            foreach (var (a, b, c) in _fills)
                if (InTriangle(p, a, b, c) || InTriangle(new P2(p.X + L.Span, p.Z), a, b, c) || InTriangle(new P2(p.X - L.Span, p.Z), a, b, c))
                    best = Math.Max(best, BridgeHalfWidth);
            return best;
        }

        private double RawDesert(P2 p)
        {
            double best = double.NegativeInfinity;
            foreach (var (a, b, half) in _desert) best = Math.Max(best, half - SegmentDistance(p, a, b));
            return best;
        }

        /// <summary>Signed distance to the coast in metres (positive = land), coastline warped by noise.</summary>
        public double Land(P2 p) { Split(Wrap(p), out double land, out _); return land; }

        /// <summary>Land before the desert fill (what the fill raster is computed from).</summary>
        private double LandWithoutFill(P2 p) { p = Wrap(p); return Combine(p, RawNatural(p), RawDesert(p), 0, out _); }

        /// <summary>Land (signed coast distance) and whether the point is natural land (not added desert).</summary>
        private void Split(P2 p, out double land, out bool natural)
        {
            land = Combine(p, RawNatural(p), RawDesert(p), FillAt(p), out double nat);
            natural = nat > 0;
        }

        private double Combine(P2 p, double rawNatural, double rawDesert, double fill, out double natural)
        {
            double far = -3 * CoastNoise;
            if (rawNatural < far && rawDesert < far && fill <= 0) { natural = rawNatural; return Math.Max(rawNatural, rawDesert); }
            double nearCity = L.City.Min(c => L.WrappedDistance(p, c));
            double warp = PFbm(p, 90, 3, 11) * CoastNoise;
            // Never warp the sea into a city's cluster.
            double keep = Math.Max(0, 1 - Math.Max(0, nearCity - 35) / 25);
            natural = rawNatural + warp * (1 - keep) + keep * Math.Max(0, 30 - nearCity);
            double desert = rawDesert + warp * 0.5;
            double filled = (fill - 0.5) * 24 + PFbm(p, 30, 2, 17) * 3;
            // Never warp the sea onto a route: its centre line stays at least RouteDry metres from the coast.
            double route = double.MaxValue;
            foreach (var (a, b) in _routes) route = Math.Min(route, SegmentDistance(p, a, b));
            return Math.Max(Math.Max(natural, desert), Math.Max(filled, RouteDry - route));
        }

        /// <summary>The patch (index into the layout's Patches) covering this point, or -1.</summary>
        public int PatchAt(P2 p)
        {
            int best = -1; double bestD = double.MaxValue;
            for (int i = 0; i < L.Patches.Count; i++)
            {
                var pa = L.Patches[i];
                double d = L.WrappedDistance(p, pa.Centre);
                double edge = pa.Radius * (1 + 0.12 * PValue(p, 4, 7));
                if (d <= edge && d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public bool NearCamp(P2 p, double r)
        {
            foreach (var s in L.Spot) if (L.WrappedDistance(p, s) < r) return true;
            return false;
        }

        public Ground GroundAt(P2 p) { Sample(p, out var g, out _); return g; }

        /// <summary>Ground and height together (one pass; what the 3D viewer samples on its grid).</summary>
        public void Sample(P2 p, out Ground ground, out double height)
        {
            p = Wrap(p);
            double fill = FillAt(p);
            double rn = RawNatural(p), rd = RawDesert(p);
            if (rn < -3 * CoastNoise - 30 && rd < -3 * CoastNoise - 30 && fill <= 0) { ground = Ground.Sea; height = -6.3; return; }
            double land = Combine(p, rn, rd, fill, out double nat);
            int patch = land < 0 ? -1 : PatchAt(p);
            height = HeightFrom(p, land, patch);
            if (land < 0) ground = Ground.Sea;
            else if (NearCamp(p, 3.2)) ground = Ground.Camp;
            else if (patch >= 0) ground = _hexTerrain == null ? Ground.Grassland : (Ground)((int)Ground.Hills + (int)_hexTerrain[L.Patches[patch].Hex]);
            else if (land < 4) ground = Ground.Beach;
            else if (nat <= 0) ground = Ground.Dunes;
            else ground = Wild(p);
        }

        /// <summary>Wild land by latitude (with a little noise so belts are not straight).</summary>
        public Ground Wild(P2 p)
        {
            double lat = Math.Abs(p.Z / L.MetresPerDegree) + PFbm(p, 150, 2, 5) * 6;
            if (lat > 58) return Ground.Tundra;
            if (lat > 34) return Ground.Grassland;
            if (lat > 14) return Ground.Steppe;
            return Ground.Jungle;
        }

        /// <summary>Ground height in metres (sea level 0).</summary>
        public double Height(P2 p) { Sample(p, out _, out var h); return h; }

        private double HeightFrom(P2 p, double land, int patch)
        {
            if (land < 0) return Math.Max(-6, land * 0.12) - 0.3;
            double h = 0.6 + Math.Min(1, land / 25) * (1.5 + 2.5 * (PFbm(p, 60, 3, 3) + 1) * 0.5);
            if (patch >= 0 && _hexTerrain != null)
            {
                var pa = L.Patches[patch];
                double t = 1 - L.WrappedDistance(p, pa.Centre) / pa.Radius;   // 1 at the centre
                t = Math.Max(0, Math.Min(1, t));
                double bump = 0;
                switch (_hexTerrain[pa.Hex])
                {
                    case Terrain.Mountains: bump = 4.5 * t * t + 1.2 * PValue(p, 2.5, 9) * t; break;
                    case Terrain.Hills: bump = 2.5 * t; break;
                    case Terrain.Forest: bump = 0.6 * t; break;
                }
                h += bump;
            }
            // Camps stand on level ground.
            double nearest = double.MaxValue; P2 camp = default;
            foreach (var s in L.Spot) { double d = L.WrappedDistance(p, s); if (d < nearest) { nearest = d; camp = s; } }
            if (nearest < 5)
            {
                double flat = CampLevel(camp);
                double k = nearest < 3 ? 1 : 1 - (nearest - 3) / 2;
                h = h * (1 - k) + flat * k;
            }
            return Math.Min(h, Math.Max(0.4, land * 0.15 + 0.4));
        }

        /// <summary>The level a camp is built at (height of open land there, no patch bumps).</summary>
        public double CampLevel(P2 s) => 0.6 + 1.5 + 2.5 * (PFbm(s, 60, 3, 3) + 1) * 0.5;

        private static double SegmentDistance(P2 p, P2 a, P2 b)
        {
            var ab = b - a; var ap = p - a;
            double t = (ap.X * ab.X + ap.Z * ab.Z) / Math.Max(1e-9, ab.X * ab.X + ab.Z * ab.Z);
            t = Math.Max(0, Math.Min(1, t));
            return P2.Distance(p, a + ab * t);
        }

        private static bool InTriangle(P2 p, P2 a, P2 b, P2 c)
        {
            double C(P2 u, P2 v, P2 w) => (v.X - u.X) * (w.Z - u.Z) - (v.Z - u.Z) * (w.X - u.X);
            double d1 = C(a, b, p), d2 = C(b, c, p), d3 = C(c, a, p);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }

    /// <summary>Seeded value noise (no Unity dependency), deterministic on every platform.</summary>
    public static class Noise
    {
        private static double Hash(long x, long z, int seed)
        {
            ulong h = (ulong)(x * 374761393L + z * 668265263L + seed * 2147483647L);
            h = (h ^ (h >> 13)) * 1274126177UL;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0xFFFFFF * 2 - 1;
        }

        /// <summary>Smooth value noise in [-1, 1]; with period &gt; 0 it repeats every <paramref name="period"/> units in x.</summary>
        public static double Value(double x, double z, int seed, int period = 0)
        {
            long xi = (long)Math.Floor(x), zi = (long)Math.Floor(z);
            double fx = x - xi, fz = z - zi;
            double sx = fx * fx * (3 - 2 * fx), sz = fz * fz * (3 - 2 * fz);
            long x0 = xi, x1 = xi + 1;
            if (period > 0) { x0 = ((x0 % period) + period) % period; x1 = ((x1 % period) + period) % period; }
            double a = Hash(x0, zi, seed), b = Hash(x1, zi, seed), c = Hash(x0, zi + 1, seed), d = Hash(x1, zi + 1, seed);
            return (a + (b - a) * sx) * (1 - sz) + (c + (d - c) * sx) * sz;
        }

        public static double Fbm(double x, double z, int octaves, int seed)
        {
            double sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++) { sum += Value(x, z, seed + o * 31) * amp; norm += amp; amp *= 0.5; x *= 2; z *= 2; }
            return sum / norm;
        }
    }
}
