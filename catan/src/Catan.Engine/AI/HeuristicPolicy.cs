using System;
using System.Collections.Generic;
using Catan.Core;

namespace Catan.AI
{
    /// <summary>
    /// A simple weighted-scoring player. It values intersections by expected production (dice pips), resource
    /// diversity and harbours; picks a building goal; builds when it can, otherwise trades toward that goal;
    /// and aims the robber at the strongest opponent. The weights (<see cref="HeuristicWeights"/>) select the
    /// style: Balanced, Expansionist or Development. Explanations describe the scores that drove the decision.
    /// </summary>
    public sealed class HeuristicPolicy : IPolicy
    {
        public readonly HeuristicWeights W;
        private readonly double[] _rw;
        private Rng _rng;
        private int _me;

        // Per-turn memory to avoid circular trading and repeated proposals.
        private int _memoTurn = -1;
        private bool _memoPaired;
        private int _proposals, _maritime;
        private readonly HashSet<long> _proposed = new HashSet<long>();

        // Scratch, recomputed per decision.
        private Observation _o;
        private double[] _vertexValue;
        private readonly double[] _myProd = new double[5];

        public HeuristicPolicy(HeuristicWeights w) { W = w; _rw = w.ResourceWeights; }

        /// <summary>Optional multiplier on the value of an open intersection (null in plain CATAN). The combined
        /// CATAN + Outbreak AI uses it to avoid infected districts.</summary>
        public Func<int, double> VertexFactor;
        public string Name => W.Name;

        public void Reset(int seat, int players, ulong seed)
        {
            _me = seat;
            _rng = new Rng(Rng.Mix(seed, 0x48455552UL + (ulong)seat));
            _memoTurn = -1;
        }

        private struct Goal
        {
            public string Kind;
            public double Value;
            public int[] Cost;
            public GameAction Action;
            public string Why;
        }

        public GameAction Choose(Observation o, IReadOnlyList<GameAction> legal, out string why)
        {
            if (_rng == null) Reset(o.Me, o.N, 1);
            _o = o; _me = o.Me;
            if (o.Turn != _memoTurn || o.InPairedPhase != _memoPaired)
            {
                _memoTurn = o.Turn; _memoPaired = o.InPairedPhase; _proposals = 0; _maritime = 0; _proposed.Clear();
            }
            Production(_me, _myProd);
            ComputeVertexValues();

            switch (o.Phase)
            {
                case Phase.SetupSettlement: return SetupSettlement(legal, out why);
                case Phase.SetupRoad: return BestRoad(legal, out why, setup: true);
                case Phase.PreRoll: return PreRoll(legal, out why);
                case Phase.Main: return Main(legal, out why);
                case Phase.RoadBuilding: return BestRoad(legal, out why, setup: false);
                case Phase.Discard: return Discard(legal, out why);
                case Phase.MoveRobber: return MoveRobber(legal, out why);
                case Phase.Steal: return Steal(legal, out why);
                case Phase.YearOfPlenty: return TakeResource(legal, out why);
                case Phase.TradeResponse: return RespondTrade(out why);
                case Phase.TradeConfirm: return ConfirmTrade(legal, out why);
            }
            why = null;
            return legal[0];
        }

        // ------------------------------------------------------------------ evaluation helpers

        private void Production(int p, double[] prod)
        {
            Array.Clear(prod, 0, 5);
            var topo = _o.Topo;
            for (int v = 0; v < topo.VertexCount; v++)
            {
                if (_o.VertexOwner[v] != p) continue;
                int mult = _o.VertexCity[v] ? 2 : 1;
                foreach (int h in topo.VertexHexes[v])
                {
                    int r = Res.Produces(_o.Board.HexTerrain[h]);
                    if (r < 0) continue;
                    prod[r] += Board.Pips(_o.Board.HexNumber[h]) * mult * (h == _o.RobberHex ? 0.5 : 1.0);
                }
            }
        }

        private bool VertexOpen(int v)
        {
            if (_o.VertexOwner[v] != -1) return false;
            foreach (int n in _o.Topo.VertexNeighbors[v]) if (_o.VertexOwner[n] != -1) return false;
            return true;
        }

        /// <summary>Raw production value of a vertex (sum of pips times resource weight).</summary>
        private double ProductionValue(int v, out int mainResource)
        {
            double total = 0, best = -1; mainResource = -1;
            foreach (int h in _o.Topo.VertexHexes[v])
            {
                int r = Res.Produces(_o.Board.HexTerrain[h]);
                if (r < 0) continue;
                double val = Board.Pips(_o.Board.HexNumber[h]) * _rw[r] * (h == _o.RobberHex ? 0.6 : 1.0);
                total += val;
                if (val > best) { best = val; mainResource = r; }
            }
            return total;
        }

        private void ComputeVertexValues()
        {
            var topo = _o.Topo;
            if (_vertexValue == null || _vertexValue.Length != topo.VertexCount) _vertexValue = new double[topo.VertexCount];
            for (int v = 0; v < topo.VertexCount; v++)
            {
                if (!VertexOpen(v)) { _vertexValue[v] = 0; continue; }
                double val = ProductionValue(v, out _);
                var seen = 0;
                foreach (int h in topo.VertexHexes[v])
                {
                    int r = Res.Produces(_o.Board.HexTerrain[h]);
                    if (r < 0 || (seen & (1 << r)) != 0) continue;
                    seen |= 1 << r;
                    if (_myProd[r] == 0) val += W.DiversityBonus;
                }
                int hb = _o.Board.VertexHarbour[v];
                if (hb == Harbour.Generic) val += W.GenericHarbourBonus;
                else if (hb >= 0) val += W.SpecificHarbourBonus * Math.Min(1.0, _myProd[hb] / 5.0 + 0.2);
                _vertexValue[v] = VertexFactor == null ? val : val * VertexFactor(v);
            }
        }

        private bool CanPlaceRoad(int e)
        {
            if (_o.EdgeOwner[e] != -1) return false;
            return EndConnects(_o.Topo.EdgeA[e], e) || EndConnects(_o.Topo.EdgeB[e], e);
        }
        private bool EndConnects(int v, int except)
        {
            if (_o.VertexOwner[v] == _me) return true;
            if (_o.VertexOwner[v] != -1) return false;
            foreach (int e in _o.Topo.VertexEdges[v]) if (e != except && _o.EdgeOwner[e] == _me) return true;
            return false;
        }
        private bool InNetwork(int v)
        {
            if (_o.VertexOwner[v] == _me) return true;
            if (_o.VertexOwner[v] != -1) return false;
            foreach (int e in _o.Topo.VertexEdges[v]) if (_o.EdgeOwner[e] == _me) return true;
            return false;
        }

        /// <summary>Value of building road e: the best open spot it reaches within one more edge, discounted.</summary>
        private double RoadValue(int e, out int target)
        {
            var topo = _o.Topo;
            target = -1;
            int a = topo.EdgeA[e], b = topo.EdgeB[e];
            int x = InNetwork(a) ? b : a;
            if (InNetwork(a) && InNetwork(b)) return 0;
            if (_o.VertexOwner[x] != -1) return 0; // ends at an opponent building
            double best = 0;
            if (_vertexValue[x] > best) { best = _vertexValue[x]; target = x; }
            foreach (int e2 in topo.VertexEdges[x])
            {
                if (e2 == e || _o.EdgeOwner[e2] != -1) continue;
                int y = topo.OtherEnd(e2, x);
                double val = _vertexValue[y] * 0.6;
                if (val > best) { best = val; target = y; }
                // two steps away, for long expansion
                foreach (int e3 in topo.VertexEdges[y])
                {
                    if (e3 == e2 || _o.EdgeOwner[e3] != -1 || _o.VertexOwner[y] != -1) continue;
                    int z = topo.OtherEnd(e3, y);
                    double v3 = _vertexValue[z] * 0.3;
                    if (v3 > best) { best = v3; target = z; }
                }
            }
            return best;
        }

        private double LongestRoadPull()
        {
            int mine = _o.RoadLength[_me];
            int holder = _o.LongestRoadHolder;
            if (holder == _me) return 0.3 * W.LongestRoadBias;
            int need = holder >= 0 ? _o.RoadLength[holder] + 1 : 5;
            int gap = need - mine;
            if (gap <= 0) return W.LongestRoadBias;
            return gap <= 2 ? W.LongestRoadBias / gap : 0;
        }

        private static int Missing(int[] hand, int[] cost)
        {
            int m = 0;
            for (int r = 0; r < 5; r++) m += Math.Max(0, cost[r] - hand[r]);
            return m;
        }

        /// <summary>Player reference token; display code replaces {pN} with the player's name.</summary>
        public static string Who(int p) => "{p" + p + "}";

        private static string ResName(int r) => r >= 0 ? Res.Names[r] : "nothing";

        private List<Goal> Goals()
        {
            var goals = new List<Goal>();
            var topo = _o.Topo;
            var hand = _o.Hand[_me];
            int maxVp = 0;
            for (int q = 0; q < _o.N; q++) if (q != _me) maxVp = Math.Max(maxVp, _o.PublicVictoryPoints[q]);

            if (_o.CitiesLeft[_me] > 0)
            {
                for (int v = 0; v < topo.VertexCount; v++)
                {
                    if (_o.VertexOwner[v] != _me || _o.VertexCity[v]) continue;
                    double prod = ProductionValue(v, out int main);
                    goals.Add(new Goal
                    {
                        Kind = "city", Value = W.CityBias + prod * 0.5, Cost = Costs.City,
                        Action = new GameAction(ActionType.BuildCity, v),
                        Why = $"upgrades to a city to double {ResName(main)} production"
                    });
                }
            }
            bool spotAvailable = false;
            if (_o.SettlementsLeft[_me] > 0)
            {
                for (int v = 0; v < topo.VertexCount; v++)
                {
                    if (_vertexValue[v] <= 0 || !HasOwnRoad(v)) continue;
                    spotAvailable = true;
                    ProductionValue(v, out int main);
                    goals.Add(new Goal
                    {
                        Kind = "settlement", Value = W.SettlementBias + _vertexValue[v] * 0.5, Cost = Costs.Settlement,
                        Action = new GameAction(ActionType.PlaceSettlement, v),
                        Why = $"builds a settlement to improve {ResName(main)} production"
                    });
                }
            }
            if (_o.RoadsLeft[_me] > 0)
            {
                double best = -1; int bestE = -1, bestT = -1;
                for (int e = 0; e < topo.EdgeCount; e++)
                {
                    if (!CanPlaceRoad(e)) continue;
                    double val = RoadValue(e, out int t);
                    if (val > best) { best = val; bestE = e; bestT = t; }
                }
                if (bestE >= 0)
                {
                    double lr = LongestRoadPull();
                    double expansion = _o.SettlementsLeft[_me] > 0 ? W.ExpansionWeight * best * (spotAvailable ? 0.4 : 1.0) : 0;
                    double val = W.RoadBias + expansion + lr;
                    string why;
                    if (lr > expansion && lr > 0) why = "extends its road toward Longest Road";
                    else if (bestT >= 0) { ProductionValue(bestT, out int main); why = $"builds a road toward a {ResName(main)} spot"; }
                    else why = "builds a road";
                    goals.Add(new Goal { Kind = "road", Value = val, Cost = Costs.Road, Action = new GameAction(ActionType.PlaceRoad, bestE), Why = why });
                }
            }
            if (_o.DevDeckRemaining > 0)
            {
                double val = W.DevCardBias;
                int myK = _o.DevPlayed[_me][(int)DevCard.Knight];
                int holder = _o.LargestArmyHolder;
                if (holder != _me && (holder < 0 ? myK >= 1 : myK + 1 >= _o.DevPlayed[holder][(int)DevCard.Knight])) val += W.LargestArmyBias * 0.5;
                goals.Add(new Goal { Kind = "devcard", Value = val, Cost = Costs.DevCard, Action = GameAction.Simple(ActionType.BuyDevCard),
                    Why = "buys a development card" });
            }
            // Late game: anything that gives a VP is worth more when close to winning or when someone else is.
            if (_o.MyVictoryPoints >= 7 || maxVp >= 8)
            {
                for (int i = 0; i < goals.Count; i++)
                {
                    var g = goals[i];
                    if (g.Kind == "city" || g.Kind == "settlement") { g.Value += 3; goals[i] = g; }
                }
            }
            return goals;
        }

        private bool HasOwnRoad(int v)
        {
            foreach (int e in _o.Topo.VertexEdges[v]) if (_o.EdgeOwner[e] == _me) return true;
            return false;
        }

        private Goal? TargetGoal(List<Goal> goals)
        {
            var hand = _o.Hand[_me];
            Goal? best = null; double bestScore = double.MinValue;
            foreach (var g in goals)
            {
                double s = g.Value / (1.0 + 0.6 * Missing(hand, g.Cost));
                if (s > bestScore) { bestScore = s; best = g; }
            }
            return best;
        }

        // ------------------------------------------------------------------ phases

        private GameAction SetupSettlement(IReadOnlyList<GameAction> legal, out string why)
        {
            GameAction best = legal[0]; double bestVal = double.MinValue;
            foreach (var a in legal)
            {
                double val = _vertexValue[a.Arg] + _rng.NextDouble() * 0.01;
                if (val > bestVal) { bestVal = val; best = a; }
            }
            ProductionValue(best.Arg, out int main);
            why = $"places a starting settlement on strong {ResName(main)} production";
            return best;
        }

        private GameAction BestRoad(IReadOnlyList<GameAction> legal, out string why, bool setup)
        {
            GameAction best = legal[0]; double bestVal = double.MinValue; int bestT = -1;
            foreach (var a in legal)
            {
                double val = RoadValue(a.Arg, out int t) + _rng.NextDouble() * 0.01;
                if (val > bestVal) { bestVal = val; best = a; bestT = t; }
            }
            if (bestT >= 0) { ProductionValue(bestT, out int main); why = $"points a road toward a {ResName(main)} spot"; }
            else why = setup ? "places its starting road" : "places a free road";
            return best;
        }

        private bool RobberHurtsMe()
        {
            if (_o.RobberHex < 0) return false;
            foreach (int v in _o.Topo.HexVertices[_o.RobberHex])
                if (_o.VertexOwner[v] == _me && Board.Pips(_o.Board.HexNumber[_o.RobberHex]) >= 3) return true;
            return false;
        }

        private bool KnightWins()
        {
            int myK = _o.DevPlayed[_me][(int)DevCard.Knight] + 1;
            int holder = _o.LargestArmyHolder;
            if (holder == _me) return false;
            return myK >= 3 && (holder < 0 || myK > _o.DevPlayed[holder][(int)DevCard.Knight]);
        }

        private static bool Has(IReadOnlyList<GameAction> legal, ActionType t)
        {
            foreach (var a in legal) if (a.Type == t) return true;
            return false;
        }

        private GameAction PreRoll(IReadOnlyList<GameAction> legal, out string why)
        {
            if (Has(legal, ActionType.PlayKnight))
            {
                if (KnightWins()) { why = "plays a knight to take Largest Army"; return GameAction.Simple(ActionType.PlayKnight); }
                if (RobberHurtsMe()) { why = "plays a knight before rolling to free its blocked hex"; return GameAction.Simple(ActionType.PlayKnight); }
            }
            why = null;
            return GameAction.Simple(ActionType.RollDice);
        }

        private GameAction Main(IReadOnlyList<GameAction> legal, out string why)
        {
            var hand = _o.Hand[_me];
            var goals = Goals();
            var target = TargetGoal(goals);

            // 1. Development cards.
            if (Has(legal, ActionType.PlayKnight) && (KnightWins() || RobberHurtsMe()))
            {
                why = KnightWins() ? "plays a knight to take Largest Army" : "plays a knight to move the robber off its land";
                return GameAction.Simple(ActionType.PlayKnight);
            }
            if (Has(legal, ActionType.PlayMonopoly))
            {
                int bestR = -1; double bestV = 0; int bestCount = 0;
                for (int r = 0; r < 5; r++)
                {
                    int count = 0;
                    for (int q = 0; q < _o.N; q++) if (q != _me) count += _o.Hand[q][r];
                    double need = target.HasValue ? Math.Max(0, target.Value.Cost[r] - hand[r]) : 0;
                    double v = count * _rw[r] * (1 + need);
                    if (count >= W.MonopolyMinCards && v > bestV) { bestV = v; bestR = r; bestCount = count; }
                }
                if (bestR >= 0) { why = $"plays Monopoly on {Res.Names[bestR]} ({bestCount} cards in other hands)"; return new GameAction(ActionType.PlayMonopoly, bestR); }
            }
            if (Has(legal, ActionType.PlayYearOfPlenty) && target.HasValue)
            {
                int miss = Missing(hand, target.Value.Cost);
                if (miss >= 1 && miss <= 2) { why = $"plays Year of Plenty to complete a {target.Value.Kind}"; return GameAction.Simple(ActionType.PlayYearOfPlenty); }
            }
            if (Has(legal, ActionType.PlayRoadBuilding))
            {
                foreach (var g in goals) if (g.Kind == "road" && g.Value > W.RoadBias + 0.5) { why = "plays Road Building to expand"; return GameAction.Simple(ActionType.PlayRoadBuilding); }
            }

            // 2. Build the best affordable goal unless it would spend cards needed for a clearly better goal.
            Goal? afford = null;
            foreach (var g in goals)
                if (Missing(hand, g.Cost) == 0 && (!afford.HasValue || g.Value > afford.Value.Value)) afford = g;
            if (afford.HasValue)
            {
                var a = afford.Value;
                bool fine = !target.HasValue || target.Value.Action.Equals(a.Action) || a.Value >= 0.7 * target.Value.Value
                            || !Conflicts(hand, a.Cost, target.Value.Cost);
                if (fine && a.Value > 0)
                {
                    why = a.Why;
                    return a.Action;
                }
            }

            // 3. Trade toward the target goal.
            if (target.HasValue)
            {
                var cost = target.Value.Cost;
                int[] missing = new int[5], surplus = new int[5];
                for (int r = 0; r < 5; r++) { missing[r] = Math.Max(0, cost[r] - hand[r]); surplus[r] = hand[r] - cost[r]; }
                if (_maritime < 4)
                {
                    int bestG = -1, bestW = -1; double bestCost = double.MaxValue;
                    foreach (var a in legal)
                    {
                        if (a.Type != ActionType.MaritimeTrade || missing[a.Arg2] == 0) continue;
                        int rate = MaritimeRate(a.Arg);
                        if (surplus[a.Arg] < rate) continue;
                        double c = rate * _rw[a.Arg];
                        if (c < bestCost) { bestCost = c; bestG = a.Arg; bestW = a.Arg2; }
                    }
                    if (bestG >= 0)
                    {
                        _maritime++;
                        why = $"trades {MaritimeRate(bestG)} {Res.Names[bestG]} for 1 {Res.Names[bestW]} toward a {target.Value.Kind}";
                        return new GameAction(ActionType.MaritimeTrade, bestG, bestW);
                    }
                }
                if (_o.CanProposeTrade && _proposals < W.MaxProposalsPerTurn)
                {
                    int give = -1, want = -1;
                    for (int r = 0; r < 5; r++)
                        if (surplus[r] > 0 && (give < 0 || surplus[r] * 1.0 / _rw[r] > surplus[give] * 1.0 / _rw[give])) give = r;
                    for (int r = 0; r < 5; r++)
                        if (missing[r] > 0 && (want < 0 || _rw[r] > _rw[want])) want = r;
                    if (give >= 0 && want >= 0)
                    {
                        long key = give * 10 + want;
                        if (!_proposed.Contains(key))
                        {
                            _proposed.Add(key); _proposals++;
                            var g = new int[5]; var w = new int[5]; g[give] = 1; w[want] = 1;
                            why = $"offers 1 {Res.Names[give]} for 1 {Res.Names[want]} toward a {target.Value.Kind}";
                            return GameAction.Propose(g, w);
                        }
                    }
                }
            }
            why = target.HasValue ? $"ends its turn saving for a {target.Value.Kind}" : "ends its turn";
            return GameAction.Simple(ActionType.EndTurn);
        }

        private static bool Conflicts(int[] hand, int[] spend, int[] goalCost)
        {
            for (int r = 0; r < 5; r++)
                if (spend[r] > 0 && goalCost[r] > 0 && hand[r] - spend[r] < goalCost[r]) return true;
            return false;
        }

        private int MaritimeRate(int r)
        {
            int rate = 4;
            for (int v = 0; v < _o.Topo.VertexCount; v++)
            {
                if (_o.VertexOwner[v] != _me) continue;
                int h = _o.Board.VertexHarbour[v];
                if (h == r) return 2;
                if (h == Harbour.Generic) rate = 3;
            }
            return rate;
        }

        private int[] GoalCostOrZero()
        {
            var t = TargetGoal(Goals());
            return t.HasValue ? t.Value.Cost : new int[5];
        }

        private GameAction Discard(IReadOnlyList<GameAction> legal, out string why)
        {
            var hand = _o.Hand[_me];
            var cost = GoalCostOrZero();
            int best = legal[0].Arg; double bestScore = double.MinValue;
            foreach (var a in legal)
            {
                int r = a.Arg;
                double s = (hand[r] - cost[r]) - 0.5 * _rw[r];
                if (s > bestScore) { bestScore = s; best = r; }
            }
            why = $"discards {Res.Names[best]}, which it needs least";
            return new GameAction(ActionType.Discard, best);
        }

        private GameAction MoveRobber(IReadOnlyList<GameAction> legal, out string why)
        {
            var topo = _o.Topo;
            GameAction best = legal[0]; double bestScore = double.MinValue; int bestVictim = -1;
            foreach (var a in legal)
            {
                int h = a.Arg;
                double s = 0; bool mine = false; int victim = -1; double victimHit = 0;
                int pips = Board.Pips(_o.Board.HexNumber[h]);
                foreach (int v in topo.HexVertices[h])
                {
                    int q = _o.VertexOwner[v];
                    if (q < 0) continue;
                    if (q == _me) { mine = true; continue; }
                    double hit = pips * (_o.VertexCity[v] ? 2 : 1) * (1 + W.LeaderTargetWeight * _o.PublicVictoryPoints[q] / 5.0);
                    if (_o.HandSize(q) > 0) hit += 0.5;
                    s += hit;
                    if (hit > victimHit) { victimHit = hit; victim = q; }
                }
                if (mine) s -= 100;
                s += _rng.NextDouble() * 0.01;
                if (s > bestScore) { bestScore = s; best = a; bestVictim = victim; }
            }
            var t = _o.Board.HexTerrain[best.Arg];
            why = bestVictim >= 0
                ? $"moves the robber onto the {t} {_o.Board.HexNumber[best.Arg]} to disrupt {Who(bestVictim)}"
                : "moves the robber where it hurts nobody of its own";
            return best;
        }

        private GameAction Steal(IReadOnlyList<GameAction> legal, out string why)
        {
            GameAction best = legal[0]; double bestScore = double.MinValue;
            foreach (var a in legal)
            {
                double s = _o.PublicVictoryPoints[a.Arg] * 2 + _o.HandSize(a.Arg) * 0.3;
                if (s > bestScore) { bestScore = s; best = a; }
            }
            why = $"robs {Who(best.Arg)}, the strongest player at the robber";
            return best;
        }

        private GameAction TakeResource(IReadOnlyList<GameAction> legal, out string why)
        {
            var hand = _o.Hand[_me];
            var cost = GoalCostOrZero();
            int best = legal[0].Arg; double bestScore = double.MinValue;
            foreach (var a in legal)
            {
                int r = a.Arg;
                double s = (cost[r] - hand[r]) * 3 + _rw[r] - _myProd[r] * 0.1;
                if (s > bestScore) { bestScore = s; best = r; }
            }
            why = $"takes {Res.Names[best]} from the supply";
            return new GameAction(ActionType.TakeResource, best);
        }

        private double CardValue(int r, int[] hand, int[] cost)
        {
            double need = cost[r] - hand[r];
            double factor = need > 0 ? 1 + W.SaveForGoal : (hand[r] > cost[r] + 1 ? 0.6 : 1.0);
            return _rw[r] * factor;
        }

        private GameAction RespondTrade(out string why)
        {
            int proposer = _o.TurnOwner;
            var hand = _o.Hand[_me];
            var cost = GoalCostOrZero();
            if (_o.PublicVictoryPoints[proposer] >= W.RefuseTradesWithPlayersAtVp)
            {
                why = $"rejects the trade because {Who(proposer)} is close to winning";
                return GameAction.Simple(ActionType.RejectTrade);
            }
            double gain = 0, loss = 0; int neededGive = -1;
            for (int r = 0; r < 5; r++)
            {
                int receive = Bundle.Count(_o.TradeGive, r), give = Bundle.Count(_o.TradeGet, r);
                gain += receive * CardValue(r, hand, cost);
                loss += give * CardValue(r, hand, cost);
                if (give > 0 && cost[r] > 0 && hand[r] - give < cost[r]) neededGive = r;
            }
            if (gain - loss > W.TradeAcceptMargin)
            {
                why = $"accepts: gains {Bundle.ToText(_o.TradeGive)} for {Bundle.ToText(_o.TradeGet)}";
                return GameAction.Simple(ActionType.AcceptTrade);
            }
            why = neededGive >= 0 ? $"rejects the trade because it needs {Res.Names[neededGive]}" : "rejects the trade as poor value";
            return GameAction.Simple(ActionType.RejectTrade);
        }

        private GameAction ConfirmTrade(IReadOnlyList<GameAction> legal, out string why)
        {
            GameAction best = default; int bestVp = int.MaxValue;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.ConfirmTrade) continue;
                int vp = _o.PublicVictoryPoints[a.Arg];
                if (vp < bestVp) { bestVp = vp; best = a; }
            }
            if (best.Type == ActionType.ConfirmTrade)
            {
                why = $"completes the trade with {Who(best.Arg)}, the weakest acceptor";
                return best;
            }
            why = "cancels the trade";
            return GameAction.Simple(ActionType.CancelTrade);
        }
    }
}
