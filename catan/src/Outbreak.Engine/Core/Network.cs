using System;
using System.Collections.Generic;

namespace Outbreak.Core
{
    /// <summary>
    /// The world network: 48 cities in four regions and the links between them (docs/outbreak/RULES.md, section 1).
    /// Static and shared by every game. Coordinates are for drawing only; rules use the links.
    /// </summary>
    public sealed class Network
    {
        public static readonly Network World = new Network();

        public readonly int CityCount;
        public readonly string[] Names;
        public readonly int[] Region;
        public readonly double[] Lat, Lon;
        public readonly int[][] Neighbours;
        public readonly int LinkCount;
        public readonly int[] LinkA, LinkB;
        private readonly bool[,] _linked;
        private readonly Dictionary<string, int> _byName = new Dictionary<string, int>();

        private Network()
        {
            Names = WorldNetworkData.Names;
            Region = WorldNetworkData.Region;
            Lat = WorldNetworkData.Lat;
            Lon = WorldNetworkData.Lon;
            CityCount = Names.Length;
            if (CityCount != Cards.Cities) throw new InvalidOperationException("The network must have 48 cities.");
            var links = WorldNetworkData.Links;
            LinkCount = links.Length / 2;
            LinkA = new int[LinkCount]; LinkB = new int[LinkCount];
            _linked = new bool[CityCount, CityCount];
            var adj = new List<int>[CityCount];
            for (int c = 0; c < CityCount; c++) { adj[c] = new List<int>(); _byName[Names[c]] = c; }
            for (int i = 0; i < LinkCount; i++)
            {
                int a = links[2 * i], b = links[2 * i + 1];
                LinkA[i] = a; LinkB[i] = b;
                _linked[a, b] = _linked[b, a] = true;
                adj[a].Add(b); adj[b].Add(a);
            }
            Neighbours = new int[CityCount][];
            for (int c = 0; c < CityCount; c++) { adj[c].Sort(); Neighbours[c] = adj[c].ToArray(); }
        }

        public bool Linked(int a, int b) => _linked[a, b];
        public int City(string name) => _byName[name];
        public int StartCity => City("New York");
    }
}
