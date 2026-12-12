using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Trio;

namespace CatanOutbreak.World
{
    public enum MomentKind
    {
        // P4: CATAN
        Construct,      // an object was just built: builders at At (Key names the object)
        Harvest,        // goods gathered: they appear by the hall at At
        Porter,         // goods carried along Line within one player's camps or to a build site
        Caravan,        // goods carried along Line to another player (a trade, a theft)
        Ship,           // goods taken along Line to the coast and shipped (a maritime trade)
        Spoil,          // goods discarded on a 7: they rot where they lie
        Robber,         // the robber's band moves to the fields of hex Variant
    }

    /// <summary>One temporary picture of the world (docs/world/WORLD_V2_DESIGN.md: temporary objects): drawn and
    /// forgotten, never part of the state.</summary>
    public sealed class Moment
    {
        public MomentKind Kind;
        public int Player = -1, ToPlayer = -1, Resource = -1, Count, Variant = -1;
        public P2 At;
        public List<P2> Line;
        public string Key, Text;
        public override string ToString() => $"{Kind} P{Player + 1}{(ToPlayer >= 0 ? "->P" + (ToPlayer + 1) : "")} {(Resource >= 0 ? Count + "x" + (Resource)Resource : "")} {Key} {Text}".TrimEnd();
    }

    /// <summary>
    /// Turns each step of a three-game match into moments for the watch view. It keeps the goods ledger of the running
    /// CATAN game (a new one when a CATAN game starts) and the objects seen at the last step, so it reports what appeared.
    /// After a rewind or a jump call <see cref="Reset"/>: it catches up silently.
    /// </summary>
    public sealed class WorldStory
    {
        public readonly WorldPlan Plan;
        private Game _catan;
        private WorldGoods _goods;
        private int _seen, _trioSeen;
        private Dictionary<string, WorldObject> _last = new Dictionary<string, WorldObject>();

        public WorldStory(WorldPlan plan) { Plan = plan; }

        public WorldGoods Goods => _goods;
        public IReadOnlyDictionary<string, WorldObject> Objects => _last;

        public void Reset(TrioGame g) { _catan = null; Step(g); }

        /// <summary>The moments of everything that happened since the last call (none on the first call or after Reset).</summary>
        public List<Moment> Step(TrioGame g)
        {
            var ms = new List<Moment>();
            bool silent = _catan == null;
            if (!ReferenceEquals(_catan, g.Catan))
            {
                _catan = g.Catan;
                _goods = new WorldGoods(g.Catan.Board, g.N, Plan.Site);
                _seen = 0;
                // trio events of this CATAN game only (hands start afresh with each CATAN game)
                _trioSeen = 0;
                for (int i = g.Log.Count - 1; i >= 0; i--) if (g.Log[i].Type == TEventType.CatanGameStarted) { _trioSeen = i + 1; break; }
            }
            var moves = new List<GoodsMove>();
            for (; _trioSeen < g.Log.Count; _trioSeen++)
            {
                var te = g.Log[_trioSeen];
                if (te.Type == TEventType.IndustryRoll && te.D == 1) _goods.Receive(te.Player, te.A, 1, "from the capital's industry");
            }
            moves.AddRange(_goods.Update(g.Combined));
            if (silent) _goods.ClearCorrections();
            // road materials go to the road's own works (the ledger aims them at the straight middle of the edge)
            var roadsNow = new List<int>();
            for (int i = _seen; i < g.Catan.Log.Count; i++) if (g.Catan.Log[i].Type == EventType.RoadBuilt) roadsNow.Add(g.Catan.Log[i].A);
            var log = g.Catan.Log;
            if (!silent)
            {
                foreach (var m in moves) ms.Add(FromGoods(m, roadsNow));
                for (int i = _seen; i < log.Count; i++)
                    if (log[i].Type == EventType.RobberMoved)
                    {
                        int h = log[i].A;
                        var pi = Plan.PatchesOfHex[h];
                        var at = pi.Count > 0 ? Plan.PatchPoint(Plan.Patches[pi[0]], 0.5, 0.5) : Plan.Geo.Centre[0];
                        ms.Add(new Moment { Kind = MomentKind.Robber, Player = log[i].Player, Variant = h, At = at, Text = "the robber's band moves in" });
                    }
            }
            _seen = log.Count;
            var now = TrioPieces.From(g, Plan).ToDictionary(o => o.Key);
            if (!silent)
                foreach (var kv in now)
                {
                    var o = kv.Value;
                    if (o.Kind == ObjectKind.Production) continue;     // they rise with their hall
                    bool isNew = !_last.ContainsKey(kv.Key) || o.Kind == ObjectKind.Road && _last[kv.Key].State != o.State && o.State == 1;
                    if (isNew) ms.Add(new Moment { Kind = MomentKind.Construct, Player = o.Owner, At = o.At, Key = o.Key, Text = o.Kind.ToString() });
                }
            _last = now;
            return ms;
        }

        private Moment FromGoods(GoodsMove m, List<int> roadsNow)
        {
            if (m.Kind == GoodsMoveKind.Carry && m.ToVertex < 0)
                foreach (int e in roadsNow)
                {
                    var topo = Plan.Topo;
                    var mid = (Plan.Site[topo.EdgeA[e]] + Plan.Site[topo.EdgeB[e]]) * 0.5;
                    if (P2.Distance(mid, m.To) > 1e-6) continue;
                    var route = Plan.Route(e);
                    var line = Plan.WalkLine(m.FromVertex, topo.EdgeA[e]);
                    line.AddRange(route.Skip(1).Take(Math.Max(0, route.Count / 2)));
                    return new Moment { Kind = MomentKind.Porter, Player = m.Player, Resource = m.Resource, Count = m.Count, At = line[line.Count - 1], Line = line, Key = "road e" + e, Text = "to the roadworks" };
                }
            switch (m.Kind)
            {
                case GoodsMoveKind.Appear:
                    return new Moment { Kind = MomentKind.Harvest, Player = m.Player, Resource = m.Resource, Count = m.Count, At = m.From, Text = m.Why };
                case GoodsMoveKind.Rot:
                    return new Moment { Kind = MomentKind.Spoil, Player = m.Player, Resource = m.Resource, Count = m.Count, At = m.From, Text = m.Why };
                default:
                {
                    var line = m.ToVertex >= 0 ? Plan.WalkLine(m.FromVertex, m.ToVertex) : WalkTo(m.FromVertex, m.To);
                    var kind = m.ToPlayer >= 0 && m.ToPlayer != m.Player ? MomentKind.Caravan
                             : m.Why != null && (m.Why.Contains("harbour") || m.Why.Contains("landing") || m.Why.Contains("sea") || m.Why.Contains("maritime")) ? MomentKind.Ship
                             : MomentKind.Porter;
                    return new Moment { Kind = kind, Player = m.Player, ToPlayer = m.ToPlayer, Resource = m.Resource, Count = m.Count, At = m.To, Line = line, Text = m.Why };
                }
            }
        }

        /// <summary>From a vertex's site over the trails to the district nearest a point, then to the point.</summary>
        private List<P2> WalkTo(int fromVertex, P2 to)
        {
            int a = Plan.Map.DistrictOfVertex[fromVertex], b = Plan.NearestDistrict(to);
            var pts = new List<P2> { Plan.Site[fromVertex] };
            var mid = Plan.Along(a, Plan.Walk(a, b));
            if (mid.Count > 2) pts.AddRange(mid.Skip(1).Take(mid.Count - 2));
            pts.Add(to);
            return pts;
        }
    }
}
