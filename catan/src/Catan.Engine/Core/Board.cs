using System;
using System.Collections.Generic;

namespace Catan.Core
{
    /// <summary>
    /// Static graph of a board shape: hexes, vertices (intersections) and edges (paths) with stable integer ids.
    /// Coordinates are abstract 2D units (hex size 1, pointy-top, y grows downward); nothing depends on Unity.
    /// Ids are assigned deterministically from row-major hex order, so the same shape always has the same ids.
    /// </summary>
    public sealed class BoardTopology
    {
        public readonly bool Extended;
        public readonly int HexCount, VertexCount, EdgeCount;
        public readonly double[] HexX, HexY, VertexX, VertexY;
        public readonly int[][] HexVertices;     // 6 per hex, clockwise from top-right corner
        public readonly int[][] HexEdges;        // 6 per hex
        public readonly int[][] HexNeighbors;    // hexes sharing an edge
        public readonly int[][] VertexHexes;     // 1-3 hexes per vertex
        public readonly int[][] VertexEdges;     // 2-3 edges per vertex
        public readonly int[][] VertexNeighbors; // vertices one edge away
        public readonly int[] EdgeA, EdgeB;      // edge endpoints
        public readonly int[][] EdgeHexes;       // 1-2 hexes per edge
        public readonly int[] CoastEdges;        // coastal edges in perimeter order
        public readonly int[] HarbourEdges;      // coastal edges that carry a harbour (fixed per shape)
        public readonly int[] RowLengths;

        private static BoardTopology _base, _ext;
        public static BoardTopology Get(bool extended)
        {
            if (extended) return _ext ??= new BoardTopology(true);
            return _base ??= new BoardTopology(false);
        }

        private BoardTopology(bool extended)
        {
            Extended = extended;
            RowLengths = extended ? new[] { 3, 4, 5, 6, 5, 4, 3 } : new[] { 3, 4, 5, 4, 3 };
            double s3 = Math.Sqrt(3.0);
            var hx = new List<double>(); var hy = new List<double>();
            int rows = RowLengths.Length;
            for (int r = 0; r < rows; r++)
            {
                int n = RowLengths[r];
                for (int i = 0; i < n; i++)
                {
                    hx.Add((i - (n - 1) / 2.0) * s3);
                    hy.Add((r - (rows - 1) / 2.0) * 1.5);
                }
            }
            HexCount = hx.Count;
            HexX = hx.ToArray(); HexY = hy.ToArray();

            var vKey = new Dictionary<long, int>();
            var vx = new List<double>(); var vy = new List<double>();
            HexVertices = new int[HexCount][];
            for (int h = 0; h < HexCount; h++)
            {
                HexVertices[h] = new int[6];
                for (int k = 0; k < 6; k++)
                {
                    double ang = (60.0 * k - 30.0) * Math.PI / 180.0;
                    double x = HexX[h] + Math.Cos(ang), y = HexY[h] + Math.Sin(ang);
                    long key = (long)Math.Round(x * 100) * 1000003L + (long)Math.Round(y * 100);
                    if (!vKey.TryGetValue(key, out int id))
                    {
                        id = vx.Count; vKey[key] = id; vx.Add(x); vy.Add(y);
                    }
                    HexVertices[h][k] = id;
                }
            }
            VertexCount = vx.Count;
            VertexX = vx.ToArray(); VertexY = vy.ToArray();

            var eKey = new Dictionary<long, int>();
            var ea = new List<int>(); var eb = new List<int>();
            HexEdges = new int[HexCount][];
            for (int h = 0; h < HexCount; h++)
            {
                HexEdges[h] = new int[6];
                for (int k = 0; k < 6; k++)
                {
                    int a = HexVertices[h][k], b = HexVertices[h][(k + 1) % 6];
                    int lo = Math.Min(a, b), hi = Math.Max(a, b);
                    long key = (long)lo * 100000 + hi;
                    if (!eKey.TryGetValue(key, out int id))
                    {
                        id = ea.Count; eKey[key] = id; ea.Add(lo); eb.Add(hi);
                    }
                    HexEdges[h][k] = id;
                }
            }
            EdgeCount = ea.Count;
            EdgeA = ea.ToArray(); EdgeB = eb.ToArray();

            var vh = Lists(VertexCount); var ve = Lists(VertexCount); var vn = Lists(VertexCount); var eh = Lists(EdgeCount);
            for (int h = 0; h < HexCount; h++)
            {
                foreach (int v in HexVertices[h]) vh[v].Add(h);
                foreach (int e in HexEdges[h]) eh[e].Add(h);
            }
            for (int e = 0; e < EdgeCount; e++)
            {
                ve[EdgeA[e]].Add(e); ve[EdgeB[e]].Add(e);
                vn[EdgeA[e]].Add(EdgeB[e]); vn[EdgeB[e]].Add(EdgeA[e]);
            }
            VertexHexes = ToArr(vh); VertexEdges = ToArr(ve); VertexNeighbors = ToArr(vn); EdgeHexes = ToArr(eh);

            var hn = Lists(HexCount);
            for (int e = 0; e < EdgeCount; e++)
                if (EdgeHexes[e].Length == 2) { hn[EdgeHexes[e][0]].Add(EdgeHexes[e][1]); hn[EdgeHexes[e][1]].Add(EdgeHexes[e][0]); }
            HexNeighbors = ToArr(hn);

            // Walk the coast: coastal edges belong to exactly one hex; each coastal vertex has exactly two coastal edges.
            var coast = new List<int>();
            int start = -1;
            for (int e = 0; e < EdgeCount; e++) if (EdgeHexes[e].Length == 1) { start = e; break; }
            int cur = start, at = EdgeB[start];
            do
            {
                coast.Add(cur);
                int next = -1;
                foreach (int e in VertexEdges[at]) if (e != cur && EdgeHexes[e].Length == 1) { next = e; break; }
                at = EdgeA[next] == at ? EdgeB[next] : EdgeA[next];
                cur = next;
            } while (cur != start);
            CoastEdges = coast.ToArray();

            // Harbours sit on evenly spaced coastal edges (9 on the base board, 11 on the extended board).
            int harbours = extended ? 11 : 9;
            HarbourEdges = new int[harbours];
            for (int k = 0; k < harbours; k++) HarbourEdges[k] = CoastEdges[(k * CoastEdges.Length) / harbours];
        }

        private static List<int>[] Lists(int n) { var a = new List<int>[n]; for (int i = 0; i < n; i++) a[i] = new List<int>(); return a; }
        private static int[][] ToArr(List<int>[] l) { var a = new int[l.Length][]; for (int i = 0; i < l.Length; i++) a[i] = l[i].ToArray(); return a; }

        /// <summary>Hex ids in spiral order (outer ring, then inner ring, then centre), starting at the given
        /// corner (0-5) and running counterclockwise. Only defined for the base 19-hex board.</summary>
        public int[] SpiralOrder(int startCorner)
        {
            if (Extended) throw new InvalidOperationException("Spiral order is only defined for the base board.");
            var order = new List<int>();
            double startAng = startCorner * 60.0;
            for (int ring = 2; ring >= 0; ring--)
            {
                var ringHexes = new List<(double ang, int h)>();
                for (int h = 0; h < HexCount; h++)
                {
                    double d = Math.Sqrt(HexX[h] * HexX[h] + HexY[h] * HexY[h]);
                    int rr = d < 0.1 ? 0 : d < 2.0 ? 1 : 2;
                    if (rr != ring) continue;
                    double ang = Math.Atan2(-HexY[h], HexX[h]) * 180.0 / Math.PI; // y up, counterclockwise positive
                    double rel = ang - startAng;
                    rel = ((rel % 360.0) + 360.0 + 0.001) % 360.0;
                    ringHexes.Add((rel, h));
                }
                ringHexes.Sort((a, b) => a.ang.CompareTo(b.ang));
                foreach (var x in ringHexes) order.Add(x.h);
            }
            return order.ToArray();
        }

        public int EdgeBetween(int v1, int v2)
        {
            foreach (int e in VertexEdges[v1]) if (EdgeA[e] == v2 || EdgeB[e] == v2) return e;
            return -1;
        }

        public int OtherEnd(int e, int v) => EdgeA[e] == v ? EdgeB[e] : EdgeA[e];
    }

    public enum BoardLayout { Random = 0, Beginner = 1 }

    /// <summary>A concrete board: topology plus terrain, numbers and harbours.</summary>
    public sealed class Board
    {
        public readonly BoardTopology Topo;
        public readonly Terrain[] HexTerrain;
        public readonly int[] HexNumber;      // 0 for desert
        public readonly int[] HarbourType;    // per harbour index (parallel to Topo.HarbourEdges)
        public readonly int[] VertexHarbour;  // harbour kind at each vertex or -1
        public readonly int InitialRobberHex;

        // Official component counts.
        public static readonly int[] BaseTerrainCounts = { 3, 4, 4, 4, 3, 1 };     // hills, forest, pasture, fields, mountains, desert
        public static readonly int[] ExtTerrainCounts = { 5, 6, 6, 6, 5, 2 };
        // Base number discs in official A-R order (variable setup spiral).
        public static readonly int[] BaseNumberSequence = { 5, 2, 6, 3, 8, 10, 9, 12, 11, 4, 8, 10, 9, 4, 5, 6, 3, 11 };
        // 5-6 extension: 28 discs.
        public static readonly int[] ExtNumbers = { 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 5, 6, 6, 6, 8, 8, 8, 9, 9, 9, 10, 10, 10, 11, 11, 11, 12, 12 };
        public static readonly int[] BaseHarbours = { 5, 5, 5, 5, 0, 1, 2, 3, 4 };
        public static readonly int[] ExtHarbours = { 5, 5, 5, 5, 5, 0, 1, 2, 2, 3, 4 };

        // Classic beginner layout (row-major), 4th/5th edition starter board.
        private static readonly Terrain[] BeginnerTerrain =
        {
            Terrain.Mountains, Terrain.Pasture, Terrain.Forest,
            Terrain.Fields, Terrain.Hills, Terrain.Pasture, Terrain.Hills,
            Terrain.Fields, Terrain.Forest, Terrain.Desert, Terrain.Forest, Terrain.Mountains,
            Terrain.Forest, Terrain.Mountains, Terrain.Fields, Terrain.Pasture,
            Terrain.Hills, Terrain.Fields, Terrain.Pasture
        };
        private static readonly int[] BeginnerNumbers = { 10, 2, 9, 12, 6, 4, 10, 9, 11, 0, 3, 8, 8, 3, 4, 5, 5, 6, 11 };

        public Board(BoardTopology topo, Terrain[] terrain, int[] numbers, int[] harbourTypes)
        {
            Topo = topo; HexTerrain = terrain; HexNumber = numbers; HarbourType = harbourTypes;
            VertexHarbour = new int[topo.VertexCount];
            for (int v = 0; v < VertexHarbour.Length; v++) VertexHarbour[v] = Harbour.None;
            for (int k = 0; k < topo.HarbourEdges.Length; k++)
            {
                int e = topo.HarbourEdges[k];
                VertexHarbour[topo.EdgeA[e]] = harbourTypes[k];
                VertexHarbour[topo.EdgeB[e]] = harbourTypes[k];
            }
            InitialRobberHex = -1;
            for (int h = 0; h < terrain.Length; h++) if (terrain[h] == Terrain.Desert) { InitialRobberHex = h; break; }
        }

        public static Board Generate(bool extended, Rng rng, BoardLayout layout = BoardLayout.Random)
        {
            var topo = BoardTopology.Get(extended);
            if (layout == BoardLayout.Beginner && !extended)
                return new Board(topo, (Terrain[])BeginnerTerrain.Clone(), (int[])BeginnerNumbers.Clone(), (int[])BaseHarbours.Clone());

            int[] counts = extended ? ExtTerrainCounts : BaseTerrainCounts;
            var terr = new List<Terrain>();
            for (int t = 0; t < 6; t++) for (int i = 0; i < counts[t]; i++) terr.Add((Terrain)t);
            rng.Shuffle(terr);
            var terrain = terr.ToArray();
            var numbers = new int[topo.HexCount];

            if (!extended)
            {
                // Official variable setup: discs in A-R order placed counterclockwise from a corner, skipping the desert.
                int[] order = topo.SpiralOrder(rng.Next(6));
                int k = 0;
                foreach (int h in order)
                    if (terrain[h] != Terrain.Desert) numbers[h] = BaseNumberSequence[k++];
            }
            else
            {
                // Extended board: random placement, re-drawn until no two red numbers (6/8) are adjacent.
                var nums = new List<int>(ExtNumbers);
                while (true)
                {
                    rng.Shuffle(nums);
                    int k = 0;
                    for (int h = 0; h < topo.HexCount; h++) numbers[h] = terrain[h] == Terrain.Desert ? 0 : nums[k++];
                    if (!HasAdjacentRed(topo, numbers)) break;
                }
            }

            var harb = new List<int>(extended ? ExtHarbours : BaseHarbours);
            rng.Shuffle(harb);
            return new Board(topo, terrain, numbers, harb.ToArray());
        }

        public static bool HasAdjacentRed(BoardTopology topo, int[] numbers)
        {
            for (int h = 0; h < topo.HexCount; h++)
            {
                if (numbers[h] != 6 && numbers[h] != 8) continue;
                foreach (int n in topo.HexNeighbors[h]) if (numbers[n] == 6 || numbers[n] == 8) return true;
            }
            return false;
        }

        /// <summary>Number of dice combinations (out of 36) that roll this number.</summary>
        public static int Pips(int number) => number == 0 || number == 7 ? 0 : 6 - Math.Abs(7 - number);
    }
}
