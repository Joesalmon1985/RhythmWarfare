using System.Collections.Generic;
using System.Linq;
using Catan.Core;

namespace Catan.Tests
{
    public static class TestUtil
    {
        public static Game NewGame(int players = 4, ulong seed = 1, BoardLayout layout = BoardLayout.Random)
            => new Game(new GameConfig { Players = players, Seed = seed, Layout = layout });

        public static List<GameAction> Legal(Game g)
        {
            var l = new List<GameAction>();
            g.GetLegalActions(l);
            return l;
        }

        /// <summary>Play the whole setup by always taking the first legal action.</summary>
        public static void AutoSetup(Game g)
        {
            while (g.Phase == Phase.SetupSettlement || g.Phase == Phase.SetupRoad)
                Assert.That(g.Apply(Legal(g)[0]), Is.True);
        }

        /// <summary>A game past setup with every hand emptied back into the bank, in player 1's Main phase.</summary>
        public static Game MainPhaseGame(int players = 4, ulong seed = 1)
        {
            var g = NewGame(players, seed);
            AutoSetup(g);
            for (int p = 0; p < g.N; p++) g.DebugSetHand(p, new int[5]);
            // Roll until we land in Main without a 7 interfering.
            int guard = 0;
            while (g.Phase != Phase.Main)
            {
                if (g.Phase == Phase.PreRoll) g.Apply(GameAction.Simple(ActionType.RollDice));
                else if (g.Phase == Phase.MoveRobber) g.Apply(Legal(g).First());
                else if (g.Phase == Phase.Steal || g.Phase == Phase.Discard) g.Apply(Legal(g).First());
                else Assert.Fail("Unexpected phase " + g.Phase);
                Assert.That(++guard, Is.LessThan(100));
            }
            for (int p = 0; p < g.N; p++) g.DebugSetHand(p, new int[5]);
            return g;
        }

        public static int[] Hand(int brick = 0, int wood = 0, int wool = 0, int wheat = 0, int ore = 0) => new[] { brick, wood, wool, wheat, ore };

        public static int TotalResources(Game g)
        {
            int t = g.BankTotal();
            for (int p = 0; p < g.N; p++) t += g.HandSize(p);
            return t;
        }

        /// <summary>A free vertex where the distance rule allows a settlement and none of its edges are taken.</summary>
        public static int FreeVertex(Game g, System.Func<int, bool> extra = null)
        {
            for (int v = 0; v < g.Topo.VertexCount; v++)
            {
                if (!g.VertexOpen(v)) continue;
                if (g.Topo.VertexEdges[v].Any(e => g.EdgeOwner[e] != -1)) continue;
                bool farFromRoads = g.Topo.VertexNeighbors[v].All(n => g.Topo.VertexEdges[n].All(e => g.EdgeOwner[e] == -1));
                if (!farFromRoads) continue;
                if (extra != null && !extra(v)) continue;
                return v;
            }
            return -1;
        }
    }
}
