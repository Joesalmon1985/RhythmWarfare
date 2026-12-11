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
        Tundra, Grassland, Steppe, Jungle, Camp             // wild land by latitude; the trodden ground at camps
    }

    /// <summary>
    /// Generated land around the true city positions (owner decision: no downloaded coastlines). Land = a disc around
    /// every city, bridges along short links between cities, and the triangles between mutually bridged cities, with
    /// coastlines warped by seeded noise. Ground: CATAN patches next to the camps (terrain from the game's board), wild
    /// land elsewhere by latitude. Heights: gentle hills, mountains and hills patches raised, camps flat, sea floor
    /// below the coast. Pure function of the layout and the board terrain; deterministic.
    /// </summary>
    public sealed class WorldTerrain
    {
        public readonly WorldLayout L;
        private readonly Terrain[] _hexTerrain;
        private readonly List<(P2 a, P2 b)> _bridges = new List<(P2, P2)>();
        private readonly List<(P2 a, P2 b, P2 c)> _fills = new List<(P2, P2, P2)>();
        public const double CityLand = 70, BridgeHalfWidth = 22, MaxBridgeDegrees = 30, CoastNoise = 22;

        public int BridgeCount => _bridges.Count;
        public int FillCount => _fills.Count;

        /// <param name="hexTerrain">The game's terrain per hex (Board.HexTerrain); null shows every patch as grassland.</param>
        public WorldTerrain(WorldLayout layout, Terrain[] hexTerrain)
        {
            L = layout; _hexTerrain = hexTerrain;
            var net = Network.World;
            int n = layout.City.Length;
            double max = MaxBridgeDegrees * layout.MetresPerDegree;
            var bridged = new bool[n, n];
            void Bridge(int a, int b)
            {
                if (a == b || bridged[a, b]) return;
                if (P2.Distance(layout.City[a], layout.City[b]) > max) return;
                bridged[a, b] = bridged[b, a] = true;
                _bridges.Add((layout.City[a], layout.City[b]));
            }
            for (int i = 0; i < net.LinkCount; i++) Bridge(net.LinkA[i], net.LinkB[i]);
            foreach (var t in layout.Trails) Bridge(layout.Map.DistrictOfVertex[t.SpotA], layout.Map.DistrictOfVertex[t.SpotB]);
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                    if (bridged[a, b])
                        for (int c = b + 1; c < n; c++)
                            if (bridged[a, c] && bridged[b, c]) _fills.Add((layout.City[a], layout.City[b], layout.City[c]));
        }

        /// <summary>Signed distance to the coast (metres, positive on land), before the coastline noise.</summary>
        private double RawLand(P2 p)
        {
            double best = double.NegativeInfinity;
            foreach (var c in L.City) best = Math.Max(best, CityLand - P2.Distance(p, c));
            foreach (var (a, b) in _bridges) best = Math.Max(best, BridgeHalfWidth - SegmentDistance(p, a, b));
            foreach (var (a, b, c) in _fills) if (InTriangle(p, a, b, c)) best = Math.Max(best, BridgeHalfWidth);
            return best;
        }

        /// <summary>Signed distance to the coast in metres (positive = land), coastline warped by noise.</summary>
        public double Land(P2 p)
        {
            double d = RawLand(p);
            if (d < -3 * CoastNoise) return d;
            double nearCity = L.City.Min(c => P2.Distance(p, c));
            double warp = Noise.Fbm(p.X / 90, p.Z / 90, 3, 11) * CoastNoise;
            // Never warp the sea into a city's cluster.
            double keep = Math.Max(0, 1 - Math.Max(0, nearCity - 35) / 25);
            return d + warp * (1 - keep) + keep * Math.Max(0, 30 - nearCity);
        }

        /// <summary>The patch (index into the layout's Patches) covering this point, or -1.</summary>
        public int PatchAt(P2 p)
        {
            int best = -1; double bestD = double.MaxValue;
            for (int i = 0; i < L.Patches.Count; i++)
            {
                var pa = L.Patches[i];
                double d = P2.Distance(p, pa.Centre);
                double edge = pa.Radius * (1 + 0.12 * Noise.Value(p.X / 4, p.Z / 4, 7));
                if (d <= edge && d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public bool NearCamp(P2 p, double r)
        {
            foreach (var s in L.Spot) if (P2.Distance(p, s) < r) return true;
            return false;
        }

        public Ground GroundAt(P2 p) { Sample(p, out var g, out _); return g; }

        /// <summary>Ground and height together (one pass; what the 3D viewer samples on its grid).</summary>
        public void Sample(P2 p, out Ground ground, out double height)
        {
            double raw = RawLand(p);
            if (raw < -3 * CoastNoise - 30) { ground = Ground.Sea; height = -6.3; return; }
            double land = Land(p);
            int patch = land < 0 ? -1 : PatchAt(p);
            height = HeightFrom(p, land, patch);
            if (land < 0) ground = Ground.Sea;
            else if (NearCamp(p, 3.2)) ground = Ground.Camp;
            else if (patch >= 0) ground = _hexTerrain == null ? Ground.Grassland : (Ground)((int)Ground.Hills + (int)_hexTerrain[L.Patches[patch].Hex]);
            else if (land < 4) ground = Ground.Beach;
            else ground = Wild(p);
        }

        /// <summary>Wild land by latitude (with a little noise so belts are not straight).</summary>
        public Ground Wild(P2 p)
        {
            double lat = Math.Abs(p.Z / L.MetresPerDegree) + Noise.Fbm(p.X / 150, p.Z / 150, 2, 5) * 6;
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
            double h = 0.6 + Math.Min(1, land / 25) * (1.5 + 2.5 * (Noise.Fbm(p.X / 60, p.Z / 60, 3, 3) + 1) * 0.5);
            if (patch >= 0 && _hexTerrain != null)
            {
                var pa = L.Patches[patch];
                double t = 1 - P2.Distance(p, pa.Centre) / pa.Radius;   // 1 at the centre
                t = Math.Max(0, Math.Min(1, t));
                double bump = 0;
                switch (_hexTerrain[pa.Hex])
                {
                    case Terrain.Mountains: bump = 4.5 * t * t + 1.2 * Noise.Value(p.X / 2.5, p.Z / 2.5, 9) * t; break;
                    case Terrain.Hills: bump = 2.5 * t; break;
                    case Terrain.Forest: bump = 0.6 * t; break;
                }
                h += bump;
            }
            // Camps stand on level ground.
            double nearest = double.MaxValue; P2 camp = default;
            foreach (var s in L.Spot) { double d = P2.Distance(p, s); if (d < nearest) { nearest = d; camp = s; } }
            if (nearest < 5)
            {
                double flat = CampLevel(camp);
                double k = nearest < 3 ? 1 : 1 - (nearest - 3) / 2;
                h = h * (1 - k) + flat * k;
            }
            return Math.Min(h, Math.Max(0.4, land * 0.15 + 0.4));
        }

        /// <summary>The level a camp is built at (height of open land there, no patch bumps).</summary>
        public double CampLevel(P2 s) => 0.6 + 1.5 + 2.5 * (Noise.Fbm(s.X / 60, s.Z / 60, 3, 3) + 1) * 0.5;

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

        /// <summary>Smooth value noise in [-1, 1].</summary>
        public static double Value(double x, double z, int seed)
        {
            long xi = (long)Math.Floor(x), zi = (long)Math.Floor(z);
            double fx = x - xi, fz = z - zi;
            double sx = fx * fx * (3 - 2 * fx), sz = fz * fz * (3 - 2 * fz);
            double a = Hash(xi, zi, seed), b = Hash(xi + 1, zi, seed), c = Hash(xi, zi + 1, seed), d = Hash(xi + 1, zi + 1, seed);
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
