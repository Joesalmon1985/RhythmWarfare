using System;
using System.Collections.Generic;
using System.Linq;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    public enum PieceKind { Camp, Village, Trail, Bear, Shaman, Spirit, StoneCircle, Shrine, Totems, CureStone }

    /// <summary>
    /// One game piece as it stands in the 3D world (docs/world/WORLD_DESIGN.md, section 2, step W2). Key names the piece
    /// and its look (owner, state), so a view can keep a piece whose key is unchanged and redraw one whose key changed.
    /// </summary>
    public readonly struct Piece
    {
        public readonly PieceKind Kind;
        public readonly string Key;
        public readonly int Owner;          // player (camps, villages, trails, shamans); -1 otherwise
        public readonly int Index;          // vertex, edge, hex, city or strain
        public readonly int Variant;        // role (shaman), strain (spirit), 1 = dimmed camp / village, 1 = cured, 2 = eradicated (cure stone)
        public readonly P2 At, To;          // To: the far end of a trail (unwrapped)
        public readonly double Lift;        // height above the ground (spirits hover)
        public Piece(PieceKind kind, string key, int owner, int index, int variant, P2 at, P2 to = default, double lift = 0)
        { Kind = kind; Key = key; Owner = owner; Index = index; Variant = variant; At = at; To = to; Lift = lift; }
        public override string ToString() => Key;
    }

    /// <summary>
    /// Translates the current state of a CATAN + Outbreak game into pieces in the world. Pure: reads the game, never
    /// changes it, and the same state always gives the same pieces.
    /// </summary>
    public static class WorldPieces
    {
        public const double ShamanRing = 4.5, SpiritRing = 2.4, SpiritHeight = 4.5, TotemRing = 9, StoneRing = 2.6;
        public const int TotemCount = 8, StoneCount = 7;

        /// <summary>Where the cure stones stand: just outside the start city's cluster, towards the middle of the land.</summary>
        public static P2 SacredSite(WorldLayout w)
        {
            int s = Network.World.StartCity;
            var c = w.City[s];
            var mid = WorldLayout.Mean(w.City.Select(x => w.Unwrap(c, x)));
            var dir = mid - c;
            dir = dir.Length < 1e-6 ? new P2(0, -1) : dir * (1.0 / dir.Length);
            return c + dir * (w.ClusterRadius[s] + 9);
        }

        /// <summary>
        /// A free spot near a city for one of its pieces: the first point (searching outwards in rings, then around
        /// each ring) at least <paramref name="clearance"/> from every camp of the city and from <paramref name="taken"/>.
        /// </summary>
        public static P2 FreeSpot(WorldLayout w, int city, double from, double clearance, IList<P2> taken, double startAngle = -90)
        {
            var c = w.City[city];
            var camps = w.Map.Vertices[city].Select(v => w.Spot[v]).ToList();
            for (double r = from; r < from + 30; r += 1.5)
                for (int k = 0; k < 24; k++)
                {
                    double a = (startAngle + k * 15) * Math.PI / 180;
                    var p = new P2(c.X + Math.Cos(a) * r, c.Z + Math.Sin(a) * r);
                    if (camps.All(q => P2.Distance(p, q) >= clearance) && taken.All(q => P2.Distance(p, q) >= clearance)) return p;
                }
            return new P2(c.X, c.Z - from);
        }

        /// <summary>How dark the sky is (0 clear .. 1 storm): rises with outbreaks and the spread rate.</summary>
        public static double Darkness(CombinedGame g)
        {
            var ob = g.Outbreak;
            double outbreaks = Math.Min(1.0, ob.Outbreaks / (double)Math.Max(1, ob.Config.OutbreakLimit));
            double spread = Math.Min(1.0, ob.SpreadIndex / (double)Math.Max(1, ob.Config.SpreadTrack.Length - 1));
            return Math.Min(1.0, outbreaks * 0.65 + spread * 0.35);
        }

        public static List<Piece> From(CombinedGame g, WorldLayout w)
        {
            var list = new List<Piece>(256);
            var cat = g.Catan; var ob = g.Outbreak; var topo = w.Topo;
            bool blocks = g.Config.InfectionBlocksProduction;

            // CATAN: camps (settlements) and villages (cities), dimmed while their district is infected (no production).
            for (int v = 0; v < topo.VertexCount; v++)
            {
                int owner = cat.VertexOwner[v];
                if (owner < 0) continue;
                bool village = cat.VertexCity[v];
                int dim = blocks && g.Infected(v) ? 1 : 0;
                var kind = village ? PieceKind.Village : PieceKind.Camp;
                list.Add(new Piece(kind, $"{(village ? "village" : "camp")} v{v} P{owner + 1}{(dim == 1 ? " dimmed" : "")}", owner, v, dim, w.Spot[v]));
            }
            // Trails (roads): marker stones in the owner's colour along the CATAN edge.
            for (int e = 0; e < topo.EdgeCount; e++)
            {
                int owner = cat.EdgeOwner[e];
                if (owner < 0) continue;
                var a = w.Spot[topo.EdgeA[e]];
                var b = w.Unwrap(a, w.Spot[topo.EdgeB[e]]);
                list.Add(new Piece(PieceKind.Trail, $"trail e{e} P{owner + 1}", owner, e, 0, a, b));
            }
            // The robber: a cave bear on every patch of its hex.
            int hex = cat.RobberHex;
            if (hex >= 0)
                foreach (int i in w.PatchesOfHex[hex])
                {
                    var pa = w.Patches[i];
                    list.Add(new Piece(PieceKind.Bear, $"bear h{hex} c{pa.City}", -1, hex, 0, pa.Centre + new P2(1.8, -1.2)));
                }

            // Outbreak: per city, the shamans standing there, its spirits, its hospital and quarantine.
            var shamansAt = new Dictionary<int, List<int>>();
            for (int p = 0; p < ob.N; p++)
            {
                if (!shamansAt.TryGetValue(ob.Location[p], out var l)) shamansAt[ob.Location[p]] = l = new List<int>();
                l.Add(p);
            }
            for (int c = 0; c < w.City.Length; c++)
            {
                var taken = new List<P2>();
                var centre = w.City[c];
                if (shamansAt.TryGetValue(c, out var here))
                    foreach (int p in here)
                    {
                        var at = FreeSpot(w, c, ShamanRing, 3.2, taken, -100 + 25 * p);
                        taken.Add(at);
                        list.Add(new Piece(PieceKind.Shaman, $"shaman P{p + 1} {Roles.Names[ob.Role[p]]} c{c}", p, c, ob.Role[p], at));
                    }
                int total = ob.CubesOn(c), k = 0;
                for (int s = 0; s < Strain.Count; s++)
                    for (int i = 0; i < ob.Cubes[c, s]; i++, k++)
                    {
                        double a = 2 * Math.PI * k / Math.Max(1, total);
                        var at = new P2(centre.X + Math.Cos(a) * SpiritRing, centre.Z + Math.Sin(a) * SpiritRing);
                        list.Add(new Piece(PieceKind.Spirit, $"spirit c{c} {Strain.Names[s]} {i + 1}", -1, c, s, at, default, SpiritHeight + 0.7 * s));
                    }
                if (ob.CityHospital[c])
                {
                    // A village counted as a hospital: a shrine inside its palisade.
                    int v = w.Map.Vertices[c].FirstOrDefault(x => cat.VertexOwner[x] >= 0 && cat.VertexCity[x]);
                    if (cat.VertexOwner[v] < 0 || !cat.VertexCity[v]) v = w.Map.Vertices[c][0];
                    list.Add(new Piece(PieceKind.Shrine, $"shrine c{c}", -1, c, 0, w.Spot[v] + new P2(2.2, 2.2)));
                }
                else if (ob.Hospital[c])
                {
                    var at = FreeSpot(w, c, 7, StoneRing + 3.5, taken, 90);
                    taken.Add(at);
                    list.Add(new Piece(PieceKind.StoneCircle, $"stone circle c{c}", -1, c, 0, at));
                }
                if (ob.Quarantined[c]) list.Add(new Piece(PieceKind.Totems, $"totems c{c}", -1, c, 0, centre));
            }
            // Cures: a carved stone per spirit kind at the sacred site, raised once cured, capped once eradicated.
            var site = SacredSite(w);
            for (int s = 0; s < Strain.Count; s++)
            {
                int state = ob.Eradicated[s] ? 2 : ob.Cured[s] ? 1 : 0;
                var at = site + new P2((s - 1.5) * 2.4, 0);
                list.Add(new Piece(PieceKind.CureStone, $"cure stone {Strain.Names[s]} {(state == 2 ? "eradicated" : state == 1 ? "cured" : "not cured")}", -1, s, state, at));
            }
            return list;
        }

        /// <summary>
        /// Checks a set of piece keys against the engine state directly (not through <see cref="From"/>): the right
        /// number of camps, villages, trails, bears, shamans, spirits, shrines, stone circles, totems and cure stones,
        /// each with the right owner or strain. Returns the problems found (empty when everything matches).
        /// </summary>
        public static List<string> Check(CombinedGame g, WorldLayout w, IEnumerable<string> keys)
        {
            var problems = new List<string>();
            var have = new HashSet<string>(keys);
            var cat = g.Catan; var ob = g.Outbreak; var topo = w.Topo;
            int Count(string prefix) => have.Count(k => k.StartsWith(prefix, StringComparison.Ordinal));
            void Need(string key) { if (!have.Contains(key)) problems.Add("missing " + key); }
            void Expect(string what, int want, int got) { if (want != got) problems.Add($"{what}: {got} drawn, {want} in the game"); }

            int camps = 0, villages = 0, trails = 0;
            for (int v = 0; v < topo.VertexCount; v++)
            {
                int o = cat.VertexOwner[v];
                if (o < 0) continue;
                bool dim = g.Config.InfectionBlocksProduction && ob.CubesOn(w.Map.DistrictOfVertex[v]) > 0;
                if (cat.VertexCity[v]) { villages++; Need($"village v{v} P{o + 1}{(dim ? " dimmed" : "")}"); }
                else { camps++; Need($"camp v{v} P{o + 1}{(dim ? " dimmed" : "")}"); }
            }
            for (int e = 0; e < topo.EdgeCount; e++) if (cat.EdgeOwner[e] >= 0) { trails++; Need($"trail e{e} P{cat.EdgeOwner[e] + 1}"); }
            Expect("camps", camps, Count("camp "));
            Expect("villages", villages, Count("village "));
            Expect("trails", trails, Count("trail "));
            Expect("bears", cat.RobberHex >= 0 ? w.PatchesOfHex[cat.RobberHex].Count : 0, Count($"bear h{cat.RobberHex} "));
            Expect("bears anywhere", cat.RobberHex >= 0 ? w.PatchesOfHex[cat.RobberHex].Count : 0, Count("bear "));
            for (int p = 0; p < ob.N; p++) Need($"shaman P{p + 1} {Roles.Names[ob.Role[p]]} c{ob.Location[p]}");
            Expect("shamans", ob.N, Count("shaman "));
            int cubes = 0, shrines = 0, circles = 0, quarantines = 0;
            for (int c = 0; c < w.City.Length; c++)
            {
                for (int s = 0; s < Strain.Count; s++)
                {
                    cubes += ob.Cubes[c, s];
                    Expect($"{Strain.Names[s]} spirits at {Network.World.Names[c]}", ob.Cubes[c, s], Count($"spirit c{c} {Strain.Names[s]} "));
                }
                if (ob.CityHospital[c]) { shrines++; Need($"shrine c{c}"); }
                else if (ob.Hospital[c]) { circles++; Need($"stone circle c{c}"); }
                if (ob.Quarantined[c]) { quarantines++; Need($"totems c{c}"); }
            }
            Expect("spirits", cubes, Count("spirit "));
            Expect("shrines", shrines, Count("shrine "));
            Expect("stone circles", circles, Count("stone circle "));
            Expect("totem rings", quarantines, Count("totems "));
            for (int s = 0; s < Strain.Count; s++)
                Need($"cure stone {Strain.Names[s]} {(ob.Eradicated[s] ? "eradicated" : ob.Cured[s] ? "cured" : "not cured")}");
            Expect("cure stones", Strain.Count, Count("cure stone "));
            return problems;
        }
    }
}
