using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Trio;

namespace CatanOutbreak.World
{
    public enum ObjectKind
    {
        // CATAN (P3-P4)
        Hall, CityHall, Production,
    }

    /// <summary>One object of the three-game world. Key names it uniquely and stays the same while the object exists
    /// (a view keeps one object per key); State changes without rebuilding it.</summary>
    public readonly struct WorldObject
    {
        public readonly string Key;
        public readonly ObjectKind Kind;
        public readonly P2 At;
        public readonly double Yaw;
        public readonly int Owner;      // player, or -1
        public readonly int Variant;    // kind-specific: resource of a production building, ...
        public readonly int State;      // kind-specific: 0 active, 1 idle (production stopped), ...
        public WorldObject(string key, ObjectKind kind, P2 at, double yaw, int owner, int variant = 0, int state = 0)
        { Key = key; Kind = kind; At = at; Yaw = yaw; Owner = owner; Variant = variant; State = state; }
        public override string ToString() => $"{Key} {Kind} {At} st{State}";
    }

    /// <summary>
    /// The world's objects for the current state of a three-game match (docs/world/WORLD_V2_DESIGN.md: authoritative and
    /// derived objects; temporary animations are planned elsewhere). A pure function of the state: rewinding gives the
    /// same pieces.
    /// </summary>
    public static class TrioPieces
    {
        /// <summary>Production state of a hex for a vertex: 0 produces, 1 stopped (infection, an outbreak's shutdown or the robber).</summary>
        public static int ProductionState(TrioGame g, int v, int h)
        {
            var cg = g.Combined;
            if (cg.Config.InfectionBlocksProduction && cg.Infected(v)) return 1;
            if (cg.Config.OutbreakBlocksHexes && cg.HexInOutbreak(h)) return 1;
            if (g.Catan.RobberHex == h) return 1;
            return 0;
        }

        public static List<WorldObject> From(TrioGame g, WorldPlan plan)
        {
            var list = new List<WorldObject>(1024);
            var cat = g.Catan; var topo = cat.Topo; var board = cat.Board;
            for (int v = 0; v < topo.VertexCount; v++)
            {
                int p = cat.VertexOwner[v];
                if (p < 0) continue;
                bool city = cat.VertexCity[v];
                var site = plan.Site[v];
                int d = plan.Map.DistrictOfVertex[v];
                double yaw = Math.Atan2(site.Z - plan.Geo.Centre[d].Z, site.X - plan.Geo.Centre[d].X);
                list.Add(new WorldObject((city ? "cityhall v" : "hall v") + v, city ? ObjectKind.CityHall : ObjectKind.Hall, site, yaw, p));
                foreach (int h in topo.VertexHexes[v])
                {
                    int n = WorldPlan.ProductionBuildings(board.HexNumber[h], city);
                    var slots = plan.Slots(v, h);
                    int res = Res.Produces(board.HexTerrain[h]);
                    int st = ProductionState(g, v, h);
                    for (int k = 0; k < n && k < slots.Count; k++)
                        list.Add(new WorldObject($"prod v{v} h{h} {k}", ObjectKind.Production, slots[k].At, slots[k].Yaw, p, res, st));
                }
            }
            return list;
        }
    }
}
