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
        // P5: Outbreak
        Invasion,       // Count demons of strain Variant come to the district at At
        InvasionWave,   // a surge: a great wave strikes the district at At (Count demons of strain Variant)
        OutbreakBurst,  // the district at At overflows: demons of strain Variant spill along every trail (Lines)
        ShamanWalk,     // a shaman walks along Line (one trail)
        Teleport,       // a shaman is carried by a ritual from Line[0] to Line[^1]: Variant 1 card ritual (direct flight),
                        // 2 open ritual (from a district whose card was spent), 3 sanctuary hop, 4 coordinator's swap, 5 emergency rite (event)
        Banish,         // Count demons of strain Variant banished at At by the shaman of Player
        CureRitual,     // the cure of strain Variant found by Player at At
        Cleansing,      // strain Variant eradicated: the land is cleansed
        ScrollGiven,    // Player hands a district scroll to ToPlayer at At
        WardGlow,       // a ward turned demons of strain Variant away at At
        EventRite,      // Player performs the event rite Variant (card id) at At
        // P6: Cradle
        MilitaryClash,  // the armies of Player and ToPlayer meet along Line (between their capitals); Variant +1 Player won, 0 a draw
        Breakthrough,   // a science breakthrough at Player's capital (At): Count = complete sets now
        EraDawn,        // Cradle era Variant begins: every capital takes on its architecture
        IndustryCart,   // a cart from Player's capital (Line[0]) brings CATAN goods (Resource) to their first camp
        Reset,          // a CATAN game ended and the next begins (Variant = its number): roads and lost buildings fall to ruin
    }

    /// <summary>One temporary picture of the world (docs/world/WORLD_V2_DESIGN.md: temporary objects): drawn and
    /// forgotten, never part of the state.</summary>
    public sealed class Moment
    {
        public MomentKind Kind;
        public int Player = -1, ToPlayer = -1, Resource = -1, Count, Variant = -1;
        public P2 At;
        public List<P2> Line;
        /// <summary>Several lines at once (an outbreak spilling along every trail).</summary>
        public List<List<P2>> Lines;
        public string Key, Text;
        public override string ToString() => $"{Kind} P{Player + 1}{(ToPlayer >= 0 ? "->P" + (ToPlayer + 1) : "")} {(Resource >= 0 ? Count + "x" + (Resource)Resource : "")} {Key} {Text}".TrimEnd();
    }

    /// <summary>
    /// Turns each step of a three-game match into moments for the watch view. It keeps the goods ledger of the running
    /// CATAN game (a new one when a CATAN game starts) and the objects seen at the last step, so it reports what appeared.
    /// After a rewind or a jump make a new story with <see cref="WorldHistory.Replay"/> and call <see cref="Reset"/>: it
    /// catches up silently.
    /// </summary>
    public sealed class WorldStory
    {
        public readonly WorldPlan Plan;
        private Game _catan;
        private WorldGoods _goods;
        private int _seen, _trioSeen, _obSeen;
        private P2[] _palaceNow;
        private Outbreak.Core.OutbreakGame _ob;
        private Dictionary<string, WorldObject> _last = new Dictionary<string, WorldObject>();

        /// <summary>The history the story keeps (given, or its own from the first step).</summary>
        public WorldHistory History => _hist;
        private WorldHistory _hist;
        private Cradle.Core.CradleGame _cr;
        private int _crSeen, _catanGames;

        /// <param name="history">The match's history so far (for a story started mid-match, see <see cref="WorldHistory.Replay"/>);
        /// a new one when the story starts with the match.</param>
        public WorldStory(WorldPlan plan, WorldHistory history = null) { Plan = plan; _hist = history; }
        private WorldHistory H(TrioGame g) => _hist ??= new WorldHistory(g.N);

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
            var history = H(g);
            history.Observe(g);
            if (!silent && g.CatanGamesStarted != _catanGames && _catanGames > 0)
                ms.Add(new Moment { Kind = MomentKind.Reset, Variant = g.CatanGamesStarted, Text = "a new CATAN game begins" });
            _catanGames = g.CatanGamesStarted;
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
                _palaceNow = Enumerable.Range(0, g.N).Select(p => Palace(g, p)).ToArray();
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
            if (!ReferenceEquals(_ob, g.Outbreak)) { _ob = g.Outbreak; _obSeen = silent ? _ob.Log.Count : 0; }
            if (silent) _obSeen = _ob.Log.Count;
            for (; _obSeen < _ob.Log.Count; _obSeen++) OutbreakMoment(g, _ob.Log[_obSeen], ms);
            if (!ReferenceEquals(_cr, g.Cradle)) { _cr = g.Cradle; _crSeen = 0; }
            if (silent) _crSeen = _cr.Log.Count;
            for (; _crSeen < _cr.Log.Count; _crSeen++) CradleMoment(g, history, _cr.Log[_crSeen], ms);
            var now = TrioPieces.From(g, Plan, history).ToDictionary(o => o.Key);
            if (!silent)
                foreach (var kv in now)
                {
                    var o = kv.Value;
                    if (!Built.Contains(o.Kind)) continue;     // production buildings rise with their hall; demons and shamans have their own moments
                    bool isNew = !_last.ContainsKey(kv.Key)
                                 || o.Kind == ObjectKind.Road && _last[kv.Key].State != o.State && o.State == 1        // the roadworks finished
                                 || o.Kind == ObjectKind.Monument && o.State > _last[kv.Key].State                       // a new stage
                                 || o.Kind == ObjectKind.Palace && o.Variant != _last[kv.Key].Variant;                   // rebuilt in a new era's style
                    if (isNew) ms.Add(new Moment { Kind = MomentKind.Construct, Player = o.Owner, At = o.At, Key = o.Key, Text = o.Kind.ToString() });
                }
            _last = now;
            return ms;
        }

        /// <summary>Objects whose appearance is a construction.</summary>
        private static readonly HashSet<ObjectKind> Built = new HashSet<ObjectKind>
        {
            ObjectKind.Hall, ObjectKind.CityHall, ObjectKind.Road, ObjectKind.Sanctuary, ObjectKind.CitySanctuary,
            ObjectKind.Palace, ObjectKind.Monument, ObjectKind.CradleBuilding, ObjectKind.LeaderStatue,
        };

        /// <summary>The palace place of player p's capital (or their first camp while the capital has no place).</summary>
        public P2 Palace(TrioGame g, int p)
        {
            var anchors = TrioPieces.Anchors(g, H(g));
            if (anchors[p] < 0) return Plan.Geo.Centre[0];
            var slots = Plan.Capitals(anchors)[p];
            return slots.Count > 0 ? slots[0] : Plan.Site[anchors[p]];
        }

        private void CradleMoment(TrioGame g, WorldHistory history, Cradle.Core.CEvent e, List<Moment> ms)
        {
            switch (e.Type)
            {
                case Cradle.Core.CEventType.Conflict:
                    // reported for each side: keep the winner's report, and one report of a draw
                    if (e.B > 0 || e.B == 0 && e.Player < e.A)
                    {
                        var a = Palace(g, e.Player); var b = Palace(g, e.A);
                        var line = new List<P2> { a };
                        var anchors = TrioPieces.Anchors(g, history);
                        if (anchors[e.Player] >= 0 && anchors[e.A] >= 0)
                        {
                            var walk = Plan.WalkLine(anchors[e.Player], anchors[e.A]);
                            line.AddRange(walk);
                        }
                        line.Add(b);
                        ms.Add(new Moment { Kind = MomentKind.MilitaryClash, Player = e.Player, ToPlayer = e.A, Variant = e.B, At = line[line.Count / 2], Line = line });
                    }
                    break;
                case Cradle.Core.CEventType.ScienceSet:
                    ms.Add(new Moment { Kind = MomentKind.Breakthrough, Player = e.Player, Count = e.A, At = Palace(g, e.Player) });
                    break;
                case Cradle.Core.CEventType.EraStarted:
                    ms.Add(new Moment { Kind = MomentKind.EraDawn, Variant = e.A });
                    break;
            }
        }

        private void OutbreakMoment(TrioGame g, Outbreak.Core.OEvent e, List<Moment> ms)
        {
            var geo = Plan.Geo; int n = g.N;
            switch (e.Type)
            {
                case Outbreak.Core.OEventType.Infected:
                    ms.Add(new Moment { Kind = MomentKind.Invasion, At = geo.Centre[e.A], Variant = e.B, Count = e.C, Text = "demons come" });
                    break;
                case Outbreak.Core.OEventType.Surge:
                    ms.Add(new Moment { Kind = MomentKind.InvasionWave, At = geo.Centre[e.A], Count = 3, Text = "a great wave strikes" });
                    break;
                case Outbreak.Core.OEventType.Outbreak:
                {
                    var m = new Moment { Kind = MomentKind.OutbreakBurst, At = geo.Centre[e.A], Variant = e.B, Count = e.C, Text = "the district overflows", Line = new List<P2>() };
                    m.Lines = new List<List<P2>>();
                    foreach (int d in Outbreak.Core.Network.World.Neighbours[e.A]) m.Lines.Add(Plan.Along(e.A, Plan.Walk(e.A, d)));
                    ms.Add(m);
                    break;
                }
                case Outbreak.Core.OEventType.Moved:
                {
                    int p = e.Player, from = e.A, to = e.B;
                    var type = (Outbreak.Core.ActionType)e.C;
                    var a = Plan.ShamanSpot(from, p, n); var b = Plan.ShamanSpot(to, p, n);
                    bool neighbours = Outbreak.Core.Network.World.Linked(from, to);
                    if ((type == Outbreak.Core.ActionType.Move || type == Outbreak.Core.ActionType.CoordinatorMove) && neighbours)
                    {
                        var line = new List<P2> { a };
                        var mid = Plan.Along(from, Plan.Walk(from, to));
                        if (mid.Count > 2) line.AddRange(mid.Skip(1).Take(mid.Count - 2));
                        line.Add(b);
                        ms.Add(new Moment { Kind = MomentKind.ShamanWalk, Player = p, At = b, Line = line });
                    }
                    else
                    {
                        int rite = type == Outbreak.Core.ActionType.DirectFlight ? 1 : type == Outbreak.Core.ActionType.OpenFlight ? 2
                                 : type == Outbreak.Core.ActionType.HospitalHop ? 3 : type == Outbreak.Core.ActionType.CoordinatorSwap ? 4 : 5;
                        ms.Add(new Moment { Kind = MomentKind.Teleport, Player = p, At = b, Line = new List<P2> { a, b }, Variant = rite });
                    }
                    break;
                }
                case Outbreak.Core.OEventType.Treated:
                    ms.Add(new Moment { Kind = MomentKind.Banish, Player = e.Player, At = geo.Centre[e.A], Variant = e.B, Count = e.C });
                    break;
                case Outbreak.Core.OEventType.Cured:
                    ms.Add(new Moment { Kind = MomentKind.CureRitual, Player = e.Player, At = Plan.ShamanSpot(g.Outbreak.Location[e.Player], e.Player, n), Variant = e.A });
                    break;
                case Outbreak.Core.OEventType.Eradicated:
                    ms.Add(new Moment { Kind = MomentKind.Cleansing, Variant = e.A });
                    break;
                case Outbreak.Core.OEventType.Shared:
                    ms.Add(new Moment { Kind = MomentKind.ScrollGiven, Player = e.Player, ToPlayer = e.A, At = Plan.ShamanSpot(g.Outbreak.Location[e.Player], e.Player, n), Variant = e.B });
                    break;
                case Outbreak.Core.OEventType.PlacementPrevented:
                    ms.Add(new Moment { Kind = MomentKind.WardGlow, At = geo.Centre[e.A], Variant = e.B });
                    break;
                case Outbreak.Core.OEventType.EventPlayed:
                    ms.Add(new Moment { Kind = MomentKind.EventRite, Player = e.Player, At = Plan.ShamanSpot(g.Outbreak.Location[e.Player], e.Player, n), Variant = e.A });
                    break;
            }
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
                case GoodsMoveKind.Appear when m.Why == "from the capital's industry":
                    return new Moment { Kind = MomentKind.IndustryCart, Player = m.Player, Resource = m.Resource, Count = m.Count, At = m.From, Line = new List<P2> { _palaceNow[m.Player], m.From }, Text = m.Why };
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
