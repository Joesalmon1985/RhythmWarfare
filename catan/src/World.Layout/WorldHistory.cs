using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Trio;

namespace CatanOutbreak.World
{
    /// <summary>A building of an earlier CATAN game that the reset took away (WORLD_V2_DESIGN.md, P7: ruins are kept
    /// until something new is built on the spot).</summary>
    public readonly struct Ruin
    {
        public readonly int Vertex, Owner, CatanGame;
        public readonly bool City;
        public Ruin(int vertex, int owner, bool city, int catanGame) { Vertex = vertex; Owner = owner; City = city; CatanGame = catanGame; }
    }

    /// <summary>
    /// What the world remembers that the current state alone does not say: where each Cradle capital stands (beside the
    /// player's first settlement of the match) and the ruins left by CATAN resets. Feed it every step (cheap: it reads
    /// only new CATAN events); after a rewind make a new one and feed it the match again from the start.
    /// </summary>
    public sealed class WorldHistory
    {
        /// <summary>Vertex of each player's first settlement of the match (-1 until they have one).</summary>
        public readonly int[] Anchor;
        private readonly Dictionary<int, Ruin> _ruins = new Dictionary<int, Ruin>();
        private Game _catan;
        private int _seen, _games;

        public WorldHistory(int players) { Anchor = Enumerable.Repeat(-1, players).ToArray(); }

        /// <summary>The history of a match after its first <paramref name="count"/> actions (replayed; for a story started
        /// mid-match or after a rewind).</summary>
        public static WorldHistory Replay(TrioConfig cfg, IReadOnlyList<TAction> actions, int count)
        {
            var g = new TrioGame(cfg);
            var h = new WorldHistory(g.N);
            h.Observe(g);
            for (int i = 0; i < count && i < actions.Count; i++)
            {
                if (!g.Apply(actions[i])) throw new InvalidOperationException($"Replay action {i} rejected: {actions[i]}");
                h.Observe(g);
            }
            return h;
        }

        public IEnumerable<Ruin> Ruins => _ruins.Values.OrderBy(r => r.Vertex);
        public bool HasAnchors => Anchor.All(a => a >= 0);

        public void Observe(TrioGame g)
        {
            var cat = g.Catan;
            if (!ReferenceEquals(cat, _catan))
            {
                if (_catan != null)
                {
                    // the reset: every building of the old game that the new one does not keep becomes a ruin
                    for (int v = 0; v < _catan.Topo.VertexCount; v++)
                    {
                        int p = _catan.VertexOwner[v];
                        if (p < 0) continue;
                        bool kept = cat.VertexOwner[v] == p;
                        if (!kept) _ruins[v] = new Ruin(v, p, _catan.VertexCity[v], _games);
                    }
                }
                _catan = cat; _seen = 0; _games++;
            }
            var log = cat.Log;
            for (; _seen < log.Count; _seen++)
            {
                var e = log[_seen];
                if (e.Type != EventType.SettlementBuilt && e.Type != EventType.CityBuilt) continue;
                _ruins.Remove(e.A);   // built over
                if (e.Type == EventType.SettlementBuilt && Anchor[e.Player] < 0) Anchor[e.Player] = e.A;
            }
            // a ruin under a building kept or placed by the preset start of the new game is gone too
            foreach (int v in _ruins.Keys.Where(v => cat.VertexOwner[v] >= 0).ToList()) _ruins.Remove(v);
        }
    }
}
