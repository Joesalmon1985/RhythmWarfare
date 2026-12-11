using System;
using System.Collections.Generic;
using Catan.Core;
using Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>
    /// The Outbreak cities as districts of the CATAN island (docs/outbreak/ISLAND_MAPPING.md). Each district is one
    /// vertex or two vertices joined by a CATAN edge. The two games keep their own graphs: CATAN roads use board
    /// edges; Outbreak movement and disease use the 97 network links, which are either adjacent districts
    /// (<see cref="Realised"/>) or <see cref="Transport"/> connections between districts that do not touch.
    /// Adjacent districts whose cities are not linked are <see cref="Blocked"/>: nothing crosses between them.
    /// </summary>
    public sealed class IslandMap
    {
        public readonly bool Extended;
        public readonly BoardTopology Topo;
        public readonly int[] DistrictOfVertex;
        public readonly int[][] Vertices;            // per city
        public readonly List<(int A, int B)> Realised = new List<(int, int)>();
        public readonly List<(int A, int B)> Transport = new List<(int, int)>();
        public readonly List<(int A, int B)> Blocked = new List<(int, int)>();
        public readonly bool[,] Adjacent;

        private static readonly IslandMap BaseMap = new IslandMap(false), ExtendedMap = new IslandMap(true);
        public static IslandMap For(bool extended) => extended ? ExtendedMap : BaseMap;

        private IslandMap(bool extended)
        {
            Extended = extended;
            Topo = BoardTopology.Get(extended);
            Vertices = extended ? IslandMapData.ExtendedDistricts : IslandMapData.BaseDistricts;
            int nv = extended ? IslandMapData.ExtendedVertices : IslandMapData.BaseVertices;
            if (nv != Topo.VertexCount) throw new InvalidOperationException("Island mapping was made for a different board.");
            var net = Network.World;
            if (Vertices.Length != net.CityCount) throw new InvalidOperationException("Island mapping must name every city.");
            DistrictOfVertex = new int[nv];
            for (int v = 0; v < nv; v++) DistrictOfVertex[v] = -1;
            for (int c = 0; c < Vertices.Length; c++)
            {
                var vs = Vertices[c];
                if (vs.Length < 1 || vs.Length > 2) throw new InvalidOperationException($"District {c} has {vs.Length} vertices.");
                if (vs.Length == 2 && Topo.EdgeBetween(vs[0], vs[1]) < 0) throw new InvalidOperationException($"District {c}: vertices not joined by an edge.");
                foreach (int v in vs)
                {
                    if (DistrictOfVertex[v] >= 0) throw new InvalidOperationException($"Vertex {v} is in two districts.");
                    DistrictOfVertex[v] = c;
                }
            }
            for (int v = 0; v < nv; v++) if (DistrictOfVertex[v] < 0) throw new InvalidOperationException($"Vertex {v} is in no district.");
            int n = net.CityCount;
            Adjacent = new bool[n, n];
            for (int e = 0; e < Topo.EdgeCount; e++)
            {
                int a = DistrictOfVertex[Topo.EdgeA[e]], b = DistrictOfVertex[Topo.EdgeB[e]];
                if (a != b) { Adjacent[a, b] = Adjacent[b, a] = true; }
            }
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    bool linked = net.Linked(a, b);
                    if (Adjacent[a, b] && linked) Realised.Add((a, b));
                    else if (Adjacent[a, b]) Blocked.Add((a, b));
                    else if (linked) Transport.Add((a, b));
                }
            // The generated lists must agree with what the topology implies.
            var tr = extended ? IslandMapData.ExtendedTransport : IslandMapData.BaseTransport;
            var bl = extended ? IslandMapData.ExtendedBlocked : IslandMapData.BaseBlocked;
            if (tr.Length / 2 != Transport.Count || bl.Length / 2 != Blocked.Count)
                throw new InvalidOperationException("Island mapping transport/blocked lists disagree with the board.");
        }

        /// <summary>The district (Outbreak city) a CATAN building on this vertex belongs to.</summary>
        public int District(int vertex) => DistrictOfVertex[vertex];
    }
}
