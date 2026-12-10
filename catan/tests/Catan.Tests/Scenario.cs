using System.Collections.Generic;
using System.Linq;
using Catan.Core;

namespace Catan.Tests
{
    /// <summary>Builds hand-made positions on an empty board for rules tests.</summary>
    public static class Scenario
    {
        /// <summary>Setup done, board and hands cleared, player 0 to roll (turn 2).</summary>
        public static Game Clean(int players = 4, ulong seed = 1)
        {
            var g = TestUtil.NewGame(players, seed);
            TestUtil.AutoSetup(g);
            g.DebugClearBoard();
            g.DebugStartTurn(0);
            return g;
        }

        /// <summary>Clean game advanced to player 0's Main phase with a non-7 roll that produces nothing (no pieces).</summary>
        public static Game CleanMain(int players = 4, ulong seed = 1)
        {
            var g = Clean(players, seed);
            g.DebugForceNextRoll(2, 3);
            Assert.That(g.Apply(GameAction.Simple(ActionType.RollDice)), Is.True);
            Assert.That(g.Phase, Is.EqualTo(Phase.Main));
            return g;
        }

        /// <summary>A simple path of the given number of edges starting at vertex v (vertices never repeat).</summary>
        public static (List<int> edges, List<int> verts) Path(Game g, int v, int length, ISet<int> avoid = null)
        {
            var edges = new List<int>(); var verts = new List<int> { v };
            var seen = new HashSet<int> { v };
            if (avoid != null) seen.UnionWith(avoid);
            bool Walk(int at, int left)
            {
                if (left == 0) return true;
                foreach (int e in g.Topo.VertexEdges[at])
                {
                    int o = g.Topo.OtherEnd(e, at);
                    if (seen.Contains(o)) continue;
                    seen.Add(o); edges.Add(e); verts.Add(o);
                    if (Walk(o, left - 1)) return true;
                    seen.Remove(o); edges.RemoveAt(edges.Count - 1); verts.RemoveAt(verts.Count - 1);
                }
                return false;
            }
            Assert.That(Walk(v, length), Is.True, "could not build path");
            return (edges, verts);
        }

        public static void Roads(Game g, int p, IEnumerable<int> edges) { foreach (int e in edges) g.DebugPlaceRoad(p, e); }

        public static int Hex(Game g, Terrain t, System.Func<int, bool> extra = null)
        {
            for (int h = 0; h < g.Topo.HexCount; h++) if (g.Board.HexTerrain[h] == t && (extra == null || extra(h))) return h;
            return -1;
        }
    }
}
