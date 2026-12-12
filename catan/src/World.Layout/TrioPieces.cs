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
        /// <summary>A CATAN road (Variant = edge; State 0 roadworks: an end not yet joined to the owner's network; 1 complete).</summary>
        Road,
        // Outbreak (P5)
        /// <summary>A player's shaman (Variant = role).</summary>
        Shaman,
        /// <summary>One demon per disease cube (Variant = strain).</summary>
        Demon,
        /// <summary>A standalone sanctuary (an Outbreak hospital).</summary>
        Sanctuary,
        /// <summary>A sanctuary built onto a CATAN city that serves as a hospital (Variant = vertex); gone when the city goes.</summary>
        CitySanctuary,
        /// <summary>Corrupted ground of a district (State = 1-3 demons of its worst strain, 4 = an outbreak holds it; Variant = that strain).</summary>
        Corruption,
        /// <summary>A ward over a district where no demon can be placed (State 1 = the Sentinel stands there, 2 = a Quarantine Order).</summary>
        Ward,
        // Cradle (P6): each player's capital beside their first settlement
        /// <summary>The palace (Variant = architecture of the Cradle era reached: 1-3, 4 once the Cradle is complete).</summary>
        Palace,
        /// <summary>The monument (Variant = monument, State = stages built, Extra = stages it has).</summary>
        Monument,
        /// <summary>One building per Cradle card built (Variant = colour, State = the card's era, Extra = card id).</summary>
        CradleBuilding,
        /// <summary>A recruited leader's statue (Variant = leader id).</summary>
        LeaderStatue,
        /// <summary>The garrison (State = shields, Variant = conflicts won, Extra = conflicts lost).</summary>
        Garrison,
        /// <summary>The treasury (State = coins).</summary>
        Treasury,
        // resets (P7)
        /// <summary>The ruin of a building an earlier CATAN game lost (Variant = vertex, State 1 = it was a city).</summary>
        Ruin,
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
        public readonly int Extra;      // kind-specific detail (see ObjectKind)
        public WorldObject(string key, ObjectKind kind, P2 at, double yaw, int owner, int variant = 0, int state = 0, int extra = 0)
        { Key = key; Kind = kind; At = at; Yaw = yaw; Owner = owner; Variant = variant; State = state; Extra = extra; }
        public override string ToString() => $"{Key} {Kind} {At} v{Variant} st{State} x{Extra}";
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

        /// <param name="history">Capitals' places and ruins; without it capitals stand only in the first CATAN game (their
        /// places read from its log) and there are no ruins.</param>
        public static List<WorldObject> From(TrioGame g, WorldPlan plan, WorldHistory history = null)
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
            AddOutbreak(g, plan, list);
            AddCradle(g, plan, history, list);
            if (history != null)
                foreach (var ru in history.Ruins)
                {
                    int d = plan.Map.DistrictOfVertex[ru.Vertex];
                    var site = plan.Site[ru.Vertex];
                    list.Add(new WorldObject("ruin v" + ru.Vertex, ObjectKind.Ruin, site, Math.Atan2(site.Z - plan.Geo.Centre[d].Z, site.X - plan.Geo.Centre[d].X), ru.Owner, ru.Vertex, ru.City ? 1 : 0));
                }
            for (int e = 0; e < topo.EdgeCount; e++)
            {
                int p = cat.EdgeOwner[e];
                if (p < 0) continue;
                var route = plan.Route(e);
                list.Add(new WorldObject("road e" + e, ObjectKind.Road, route[route.Count / 2], 0, p, e, RoadComplete(cat, e) ? 1 : 0));
            }
            return list;
        }

        /// <summary>Each player's first settlement of the match, from the history or (first CATAN game only) the log.</summary>
        public static int[] Anchors(TrioGame g, WorldHistory history)
        {
            if (history != null) return history.Anchor;
            var a = Enumerable.Repeat(-1, g.N).ToArray();
            if (g.CatanGamesStarted != 1) return a;
            foreach (var e in g.Catan.Log) if (e.Type == EventType.SettlementBuilt && a[e.Player] < 0) a[e.Player] = e.A;
            return a;
        }

        private static void AddCradle(TrioGame g, WorldPlan plan, WorldHistory history, List<WorldObject> list)
        {
            var anchors = Anchors(g, history);
            var places = plan.Capitals(anchors);
            var cr = g.Cradle;
            int era = cr.IsOver ? 4 : Math.Max(1, cr.Era);
            for (int p = 0; p < g.N; p++)
            {
                var slots = places[p];
                if (anchors[p] < 0 || slots.Count < 8) continue;
                var city = cr.Cities[p];
                double Face(P2 at) { var site = plan.Site[anchors[p]]; return Math.Atan2(site.Z - at.Z, site.X - at.X); }   // buildings face the settlement
                list.Add(new WorldObject("palace p" + p, ObjectKind.Palace, slots[0], Face(slots[0]), p, era));
                if (city.Monument >= 0)
                {
                    var mon = cr.Cat.Monuments[city.Monument];
                    list.Add(new WorldObject("monument p" + p, ObjectKind.Monument, slots[1], Face(slots[1]), p, city.Monument, city.Stages, mon.Sides[city.Side].Length));
                }
                list.Add(new WorldObject("garrison p" + p, ObjectKind.Garrison, slots[2], Face(slots[2]), p, city.Victories, city.Shields, city.Defeats));
                list.Add(new WorldObject("treasury p" + p, ObjectKind.Treasury, slots[3], Face(slots[3]), p, 0, city.Coins));
                for (int i = 0; i < city.Leaders.Count && 4 + i < 8; i++)
                    list.Add(new WorldObject($"leader p{p} l{city.Leaders[i]}", ObjectKind.LeaderStatue, slots[4 + i], Face(slots[4 + i]), p, city.Leaders[i]));
                for (int i = 0; i < city.Built.Count && 8 + i < slots.Count; i++)
                {
                    var card = cr.Cat[city.Built[i]];
                    list.Add(new WorldObject($"cradle p{p} card{card.Id}", ObjectKind.CradleBuilding, slots[8 + i], Face(slots[8 + i]), p, (int)card.Colour, card.Era, card.Id));
                }
            }
        }

        private static void AddOutbreak(TrioGame g, WorldPlan plan, List<WorldObject> list)
        {
            var ob = g.Outbreak; var cat = g.Catan;
            int n = g.N, cities = plan.Geo.N;
            for (int p = 0; p < n; p++)
            {
                int c = ob.Location[p];
                list.Add(new WorldObject("shaman p" + p, ObjectKind.Shaman, plan.ShamanSpot(c, p, n), 0, p, ob.Role[p]));
            }
            for (int c = 0; c < cities; c++)
            {
                int worst = -1, most = 0;
                for (int st = 0; st < Outbreak.Core.Strain.Count; st++)
                {
                    int k = ob.Cubes[c, st];
                    for (int i = 0; i < k; i++) list.Add(new WorldObject($"demon c{c} s{st} {i}", ObjectKind.Demon, plan.DemonSpot(c, st, i), 0, -1, st));
                    if (k > most) { most = k; worst = st; }
                }
                if (ob.InOutbreak(c)) list.Add(new WorldObject("corruption c" + c, ObjectKind.Corruption, plan.Geo.Centre[c], 0, -1, ob.OutbreakStrain[c], 4));
                else if (most > 0) list.Add(new WorldObject("corruption c" + c, ObjectKind.Corruption, plan.Geo.Centre[c], 0, -1, worst, most));
                if (ob.Hospital[c] && !ob.CityHospital[c]) list.Add(new WorldObject("sanctuary c" + c, ObjectKind.Sanctuary, plan.SanctuarySpot(c), 0, -1));
                if (ob.CityHospital[c])
                {
                    // the city hall it is built onto: a city of this district (the first)
                    int v = plan.Map.Vertices[c].FirstOrDefault(x => cat.VertexOwner[x] >= 0 && cat.VertexCity[x]);
                    if (cat.VertexOwner[v] >= 0 && cat.VertexCity[v])
                        list.Add(new WorldObject("citysanctuary c" + c, ObjectKind.CitySanctuary, plan.CitySanctuarySpot(v), 0, cat.VertexOwner[v], v));
                }
                bool sentinel = false;
                for (int p = 0; p < n; p++) if (ob.Role[p] == (int)Outbreak.Core.Role.Sentinel && ob.Location[p] == c) sentinel = true;
                if (sentinel || ob.Quarantined[c]) list.Add(new WorldObject("ward c" + c, ObjectKind.Ward, plan.Geo.Centre[c], 0, -1, 0, sentinel ? 1 : 2));
            }
        }

        /// <summary>A road is complete when both its ends are joined to its owner's network: a building of the owner, or
        /// another of the owner's roads, at each end. The newest road of a line stays roadworks until the line goes on.</summary>
        public static bool RoadComplete(Game cat, int e)
        {
            int p = cat.EdgeOwner[e];
            foreach (int v in new[] { cat.Topo.EdgeA[e], cat.Topo.EdgeB[e] })
            {
                bool joined = cat.VertexOwner[v] == p;
                if (!joined) foreach (int f in cat.Topo.VertexEdges[v]) if (f != e && cat.EdgeOwner[f] == p) { joined = true; break; }
                if (!joined) return false;
            }
            return true;
        }
    }
}
