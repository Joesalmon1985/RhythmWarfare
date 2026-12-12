using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;

namespace CatanOutbreak.World
{
    public enum GoodsMoveKind
    {
        Appear,     // gathered (production, starting goods, Year of Plenty, goods received at a canoe landing): appear in a stash
        Carry,      // a porter carries goods from a stash to a destination (a build site, the elders' fire, a landing, another tribe)
        Rot,        // discarded on a 7: the goods fade where they lie
    }

    /// <summary>
    /// One movement of goods (W4). Carry: from stash FromVertex of Player to To; if ToVertex is set the goods join
    /// that stash (of ToPlayer), otherwise they are used up at To (a build, a development card, a sale at a landing).
    /// </summary>
    public struct GoodsMove
    {
        public GoodsMoveKind Kind;
        public int Player, ToPlayer, Resource, Count, FromVertex, ToVertex;
        public P2 From, To;
        public string Why;
        public override string ToString() => $"{Kind} P{Player + 1} {Count}x{(Resource)Resource} v{FromVertex}->{(ToVertex >= 0 ? "v" + ToVertex : To.ToString())} ({Why})";
    }

    /// <summary>
    /// The stash ledger of docs/world/WORLD_DESIGN.md (section 2, "Resources are physical"). The engine keeps hands
    /// without places; the ledger says which camp holds each good. It is driven only by the CATAN event log (it keeps its
    /// own copy of camp owners, villages and the robber from the events), so it can be rebuilt from any game's log:
    /// production goes to the camps that produced it (recomputed from the roll and the board, as the engine does,
    /// minus camps that lost it to spirits); spending takes goods from the stashes nearest where they are used. After
    /// every update each tribe's ledger totals are compared with its hand: if they ever differ the hand wins, the
    /// ledger is corrected and the correction counted (the tests expect none). Pictures only: never changes a game.
    /// </summary>
    public sealed class WorldGoods
    {
        private readonly P2[] _spot;                    // camp place of each vertex
        private readonly Func<P2, P2, P2> _unwrap;      // the copy of the second point nearest the first (a wrapping world) or the point itself
        private double Dist(P2 a, P2 b) => P2.Distance(a, _unwrap(a, b));
        private readonly Board _board;
        private readonly BoardTopology _topo;
        private readonly int _n;
        private readonly int[][,] _stock;       // [player][vertex, resource]
        private readonly int[] _owner;          // vertex -> owner (from the events)
        private readonly bool[] _village;
        private readonly List<int>[] _camps;    // per player, in the order built (the first is the elders' fire)
        private int _robber, _roll, _seen;
        private readonly Dictionary<(int v, int r), int> _lost = new Dictionary<(int, int), int>();   // this roll's output lost per camp and good
        public int Corrections;
        public readonly List<string> CorrectionNotes = new List<string>();

        public static readonly int[] SettlementCost = { 1, 1, 1, 1, 0 }, CityCost = { 0, 0, 0, 2, 3 }, RoadCost = { 1, 1, 0, 0, 0 }, DevCost = { 0, 0, 1, 1, 1 };

        public WorldGoods(Board board, int players, WorldLayout w) : this(board, players, w.Spot, w.Unwrap) { }

        /// <summary>For any world: <paramref name="spot"/> is each vertex's camp place; <paramref name="unwrap"/> as WorldLayout.Unwrap (null on a flat map).</summary>
        public WorldGoods(Board board, int players, P2[] spot, Func<P2, P2, P2> unwrap = null)
        {
            _spot = spot; _unwrap = unwrap ?? ((a, b) => b); _board = board; _topo = board.Topo; _n = players;
            _stock = new int[players][,];
            _camps = new List<int>[players];
            for (int p = 0; p < players; p++) { _stock[p] = new int[_topo.VertexCount, Res.Count]; _camps[p] = new List<int>(); }
            _owner = Enumerable.Repeat(-1, _topo.VertexCount).ToArray();
            _village = new bool[_topo.VertexCount];
            _robber = board.InitialRobberHex;
        }

        /// <summary>How many goods of resource r player p keeps at camp v.</summary>
        public int At(int p, int v, int r) => _stock[p][v, r];
        public int Total(int p, int r) { int t = 0; for (int v = 0; v < _topo.VertexCount; v++) t += _stock[p][v, r]; return t; }

        /// <summary>Every non-empty stash: owner, camp, counts per resource.</summary>
        public IEnumerable<(int player, int vertex, int[] counts)> Stashes()
        {
            for (int p = 0; p < _n; p++)
                foreach (int v in _camps[p])
                {
                    var c = new int[Res.Count]; bool any = false;
                    for (int r = 0; r < Res.Count; r++) { c[r] = _stock[p][v, r]; any |= c[r] > 0; }
                    if (any) yield return (p, v, c);
                }
        }

        /// <summary>Where a camp's stash pile lies: in front of it, just outside a village's palisade gate (south).</summary>
        public P2 PileAt(int v) => _spot[v] + new P2(0.8, -6.0);
        /// <summary>The elders' fire: the tribe's first camp, where development cards are bought.</summary>
        public int Elders(int p) => _camps[p].Count > 0 ? _camps[p][0] : -1;

        /// <summary>Processes the CATAN events since the last update and returns the movements of goods.</summary>
        public List<GoodsMove> Update(CombinedGame g)
        {
            var moves = new List<GoodsMove>();
            var log = g.Catan.Log;
            for (; _seen < log.Count; _seen++) Apply(log[_seen], moves);
            foreach (var (p, r, n, why) in _pending) if (Elders(p) >= 0) Add(p, Elders(p), r, n, why, moves);
            _pending.Clear();
            Reconcile(g, moves);
            return moves;
        }

        private void Apply(GameEvent e, List<GoodsMove> moves)
        {
            int p = e.Player;
            switch (e.Type)
            {
                case EventType.SettlementBuilt:
                    _owner[e.A] = p; _camps[p].Add(e.A);
                    if (e.B == 0) Spend(p, SettlementCost, _spot[e.A], "camp", moves);
                    break;
                case EventType.CityBuilt:
                    _village[e.A] = true;
                    Spend(p, CityCost, _spot[e.A], "village", moves);
                    break;
                case EventType.RoadBuilt:
                    if (e.B == 0)
                    {
                        var a = _spot[_topo.EdgeA[e.A]];
                        var b = _unwrap(a, _spot[_topo.EdgeB[e.A]]);
                        Spend(p, RoadCost, a + (b - a) * 0.5, "trail", moves);
                    }
                    break;
                case EventType.DevCardBought:
                    if (Elders(p) >= 0) Spend(p, DevCost, _spot[Elders(p)], "elders' fire", moves);
                    break;
                case EventType.DiceRolled:
                    _roll = e.A + e.B; _lost.Clear();
                    break;
                case EventType.ProductionInfected:
                    // per hex: with outbreaks shutting hexes (match rules v4) a camp may lose one hex's output and keep another's
                    _lost[(e.C, e.A)] = _lost.TryGetValue((e.C, e.A), out var l) ? l + e.B : e.B;
                    break;
                case EventType.Produced:
                    Produce(p, e.A, e.B, moves);
                    break;
                case EventType.StartingResources:
                    if (_camps[p].Count > 0) Add(p, _camps[p][_camps[p].Count - 1], e.A, e.B, "starting goods", moves);
                    break;
                case EventType.YearOfPlentyTaken:
                    if (Elders(p) >= 0) Add(p, Elders(p), e.A, 1, "Year of Plenty", moves);
                    break;
                case EventType.Discarded:
                {
                    int v = Largest(p, e.A);
                    if (v >= 0) { _stock[p][v, e.A]--; moves.Add(new GoodsMove { Kind = GoodsMoveKind.Rot, Player = p, ToPlayer = -1, Resource = e.A, Count = 1, FromVertex = v, ToVertex = -1, From = PileAt(v), To = PileAt(v), Why = "discarded on a 7" }); }
                    break;
                }
                case EventType.RobberMoved:
                    _robber = e.A;
                    break;
                case EventType.Stole:
                    Give(e.A, p, e.B, 1, "stolen", moves);
                    break;
                case EventType.MonopolyTaken:
                    for (int q = 0; q < _n; q++) if (q != p) Give(q, p, e.A, Total(q, e.A), "Monopoly", moves);
                    break;
                case EventType.MaritimeTrade:
                {
                    int landing = Landing(p, e.A, e.C);
                    if (landing < 0) break;
                    var cost = new int[Res.Count]; cost[e.A] = e.C;
                    var to = _spot[landing] + new P2(2.4, 0);       // the canoe (WorldBuilder draws it 2.4 m east of the camp)
                    Spend(p, cost, to, "traded at the landing", moves);
                    Add(p, landing, e.B, 1, "received at the landing", moves);
                    break;
                }
                case EventType.TradeCompleted:
                    for (int r = 0; r < Res.Count; r++)
                    {
                        Give(p, e.A, r, Bundle.Count(e.B, r), "trade", moves);
                        Give(e.A, p, r, Bundle.Count(e.C, r), "trade", moves);
                    }
                    break;
            }
        }

        /// <summary>The engine's production rule for one player and resource, camp by camp.</summary>
        private void Produce(int p, int r, int n, List<GoodsMove> moves)
        {
            foreach (int v in _camps[p])
            {
                if (n <= 0) break;
                int due = 0;
                foreach (int h in _topo.VertexHexes[v])
                    if (h != _robber && _board.HexNumber[h] == _roll && Res.Produces(_board.HexTerrain[h]) == r) due += _village[v] ? 2 : 1;
                if (_lost.TryGetValue((v, r), out var lost)) due -= lost;
                due = Math.Max(0, Math.Min(due, n));
                if (due > 0) { Add(p, v, r, due, "gathered", moves); n -= due; }
            }
            if (n > 0) Note($"P{p + 1} produced {n} {(Resource)r} that no camp of the ledger accounts for");
            if (n > 0 && Elders(p) >= 0) Add(p, Elders(p), r, n, "gathered (unattributed)", moves);
        }

        /// <summary>Goods that reach a hand from outside the CATAN log (in the three-game match: a card from the Cradle
        /// capital's industry): they appear at the player's first camp during the next <see cref="Update"/>, after that
        /// step's CATAN events (so a new game's camps exist).</summary>
        public void Receive(int p, int r, int n, string why) => _pending.Add((p, r, n, why));
        private readonly List<(int p, int r, int n, string why)> _pending = new List<(int, int, int, string)>();

        /// <summary>Forgets the corrections counted so far (after a silent catch-up, whose order of events is approximate).</summary>
        public void ClearCorrections() { Corrections = 0; CorrectionNotes.Clear(); }

        private void Add(int p, int v, int r, int n, string why, List<GoodsMove> moves)
        {
            if (n <= 0) return;
            _stock[p][v, r] += n;
            moves.Add(new GoodsMove { Kind = GoodsMoveKind.Appear, Player = p, ToPlayer = p, Resource = r, Count = n, FromVertex = v, ToVertex = v, From = PileAt(v), To = PileAt(v), Why = why });
        }

        /// <summary>Porters carry the cost from the stashes nearest the destination, where it is used up.</summary>
        private void Spend(int p, int[] cost, P2 to, string why, List<GoodsMove> moves)
        {
            for (int r = 0; r < Res.Count; r++)
                foreach (var (v, k) in Take(p, r, cost[r], to))
                    moves.Add(new GoodsMove { Kind = GoodsMoveKind.Carry, Player = p, ToPlayer = -1, Resource = r, Count = k, FromVertex = v, ToVertex = -1, From = PileAt(v), To = _unwrap(PileAt(v), to), Why = why });
        }

        /// <summary>Goods passed from one tribe to another: from the giver's stash nearest the taker to the taker's nearest camp.</summary>
        private void Give(int from, int to, int r, int n, string why, List<GoodsMove> moves)
        {
            if (n <= 0 || _camps[to].Count == 0) return;
            var target = _camps[from].Count > 0 ? Nearest(_camps[to], PileAt(_camps[from][0])) : _camps[to][0];
            foreach (var (v, k) in Take(from, r, n, PileAt(target)))
            {
                int dest = Nearest(_camps[to], PileAt(v));
                _stock[to][dest, r] += k;
                moves.Add(new GoodsMove { Kind = GoodsMoveKind.Carry, Player = from, ToPlayer = to, Resource = r, Count = k, FromVertex = v, ToVertex = dest, From = PileAt(v), To = _unwrap(PileAt(v), PileAt(dest)), Why = why });
            }
        }

        /// <summary>Takes n of resource r from p's stashes, nearest to `to` first. Short goods are noted (the ledger is then wrong).</summary>
        private List<(int v, int k)> Take(int p, int r, int n, P2 to)
        {
            var got = new List<(int, int)>();
            if (n <= 0) return got;
            foreach (int v in _camps[p].OrderBy(v => Dist(PileAt(v), to)).ThenBy(v => v))
            {
                int k = Math.Min(n, _stock[p][v, r]);
                if (k <= 0) continue;
                _stock[p][v, r] -= k; n -= k; got.Add((v, k));
                if (n == 0) break;
            }
            if (n > 0) Note($"P{p + 1} spent {n} {(Resource)r} the ledger did not have");
            return got;
        }

        private int Nearest(List<int> camps, P2 at)
        {
            int best = camps[0]; double d = double.MaxValue;
            foreach (int v in camps) { double x = Dist(PileAt(v), at); if (x < d - 1e-9) { d = x; best = v; } }
            return best;
        }

        private int Largest(int p, int r)
        {
            int best = -1;
            foreach (int v in _camps[p]) if (_stock[p][v, r] > 0 && (best < 0 || _stock[p][v, r] > _stock[p][best, r])) best = v;
            return best;
        }

        /// <summary>Where a maritime trade happens: the tribe's camp on a harbour of the rate it used (2:1 of that good,
        /// 3:1 any), else (4:1) the camp holding most of the good given.</summary>
        private int Landing(int p, int give, int rate)
        {
            foreach (int v in _camps[p])
            {
                int h = _board.VertexHarbour[v];
                if ((rate == 2 && h == give) || (rate == 3 && h == 5)) return v;
            }
            int best = Largest(p, give);
            return best >= 0 ? best : Elders(p);
        }

        /// <summary>The hand wins: any difference between ledger totals and hands is corrected and counted.</summary>
        private void Reconcile(CombinedGame g, List<GoodsMove> moves)
        {
            for (int p = 0; p < _n; p++)
                for (int r = 0; r < Res.Count; r++)
                {
                    int have = Total(p, r), hand = g.Catan.Hand[p][r];
                    if (have == hand) continue;
                    Note($"P{p + 1} {(Resource)r}: ledger {have}, hand {hand}");
                    if (have < hand && Elders(p) >= 0) Add(p, Elders(p), r, hand - have, "correction", moves);
                    while (have > hand) { int v = Largest(p, r); _stock[p][v, r]--; have--; }
                }
        }

        private void Note(string s) { Corrections++; if (CorrectionNotes.Count < 20) CorrectionNotes.Add(s); }
    }
}
