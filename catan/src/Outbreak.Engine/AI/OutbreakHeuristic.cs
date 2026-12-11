using System;
using System.Collections.Generic;
using System.Text;
using Outbreak.Core;
using Outbreak.Runner;

namespace Outbreak.AI
{
    /// <summary>Weights for the team evaluation and the planner. Presets: balanced, containment, research.</summary>
    public sealed class OWeights
    {
        public string Name = "balanced";
        public double Cure = 120, Eradicate = 4;
        public double CardScale = 2.0, OtherCards = 0.35, SpareCard = 0.25, EventCard = 3, Scarcity = 6;
        /// <summary>
        /// Prospects, as bonuses that shrink with distance (Gamma per action of travel), so completing a share or
        /// reaching a full set never looks worse than before: CureSoon x Cure x Gamma^(distance to a hospital) for a
        /// full set; ShareSoon x (value of the next card) x Gamma^(meeting distance) for the nearest share.
        /// </summary>
        public double CureSoon = 0.4, ShareSoon = 1.0, Gamma = 0.75;
        public double Danger = 1.0, Chain = 2.0, Supply = 0.5, Response = 0.35;
        /// <summary>Danger of a city holding 1, 2 or 3 cubes of a strain (before the draw-risk factor).</summary>
        public double D1 = 1, D2 = 3, D3 = 8;
        public double Hospital = 3.0, Coverage = 1.0;
        /// <summary>Draw chance (times chain size) above which a protective event is played.</summary>
        public double EventUrgency = 0.35;
        public int Beam = 8;

        /// <summary>A preset with overrides: "balanced:Danger=0.5:CardScale=3" (used for experiments).</summary>
        public static OWeights Parse(string spec)
        {
            var parts = spec.Split(':');
            var w = Preset(parts[0]);
            for (int i = 1; i < parts.Length; i++)
            {
                var kv = parts[i].Split('=');
                var f = typeof(OWeights).GetField(kv[0]) ?? throw new ArgumentException("Unknown weight " + kv[0]);
                f.SetValue(w, Convert.ChangeType(kv[1], f.FieldType, System.Globalization.CultureInfo.InvariantCulture));
            }
            w.Name = spec;
            return w;
        }

        public static OWeights Preset(string name)
        {
            var w = new OWeights { Name = name };
            switch (name)
            {
                case "balanced": break;
                case "containment":
                    w.Danger = 1.8; w.Chain = 3; w.Response = 0.7; w.Supply = 0.8;
                    w.CardScale = 1.4; w.CureSoon = 0.3; w.ShareSoon = 0.6; w.EventUrgency = 0.25;
                    break;
                case "research":
                    w.Danger = 0.7; w.Response = 0.2; w.CardScale = 2.8; w.OtherCards = 0.5;
                    w.CureSoon = 0.5; w.ShareSoon = 1.6; w.Hospital = 4; w.EventUrgency = 0.45;
                    break;
                default: throw new ArgumentException("Unknown preset " + name);
            }
            return w;
        }
    }

    /// <summary>
    /// The team evaluation: how good a position is for the whole team. Uses only public information plus a
    /// per-decision <see cref="Risk"/> table computed from the observation. One instance per seat (scratch buffers).
    /// </summary>
    public sealed class OEvaluator
    {
        public readonly OWeights W;
        /// <summary>Per-city weight for how soon the city's infection card is likely to be drawn (set by <see cref="SetRisk"/>).</summary>
        public readonly double[] Risk = new double[Cards.Cities];
        private readonly int[][] _dist = new int[6][];
        private readonly int[] _hd = new int[Cards.Cities], _queue = new int[Cards.Cities];
        private readonly int[,] _cnt = new int[6, Strain.Count];
        private readonly Network _net = Network.World;

        public OEvaluator(OWeights w) { W = w; for (int i = 0; i < 6; i++) _dist[i] = new int[Cards.Cities]; }

        /// <summary>Risk from public information: known top set, the discard pile (returns at the next surge), the rest.</summary>
        public void SetRisk(OutbreakObservation obs)
        {
            var g = obs.Game;
            int known = g.InfectionKnownTop, deck = g.InfectionDeck.Count, unknown = Math.Max(1, deck - known);
            int n = g.SpreadsLeftThisTurn >= 0 ? g.SpreadsLeftThisTurn : g.SpreadRate;
            double pSurge = Math.Min(1, obs.SurgeChanceNextDraw() * 2);
            for (int c = 0; c < Risk.Length; c++) Risk[c] = 0.5 + 1.4 * Math.Min(1, Math.Max(0, n - known) / (double)unknown);
            foreach (int c in obs.KnownTop()) Risk[c] = 0.6 + 1.4 * Math.Min(1, n / (double)Math.Max(1, known));
            foreach (int c in g.InfectionDiscard) Risk[c] = 0.35 + 1.2 * pSurge;
        }

        /// <summary>Distances in actions using moves and hospital hops, from city <paramref name="from"/>.</summary>
        public void Distances(OutbreakGame s, int from, int[] d)
        {
            for (int i = 0; i < d.Length; i++) d[i] = 99;
            int head = 0, tail = 0;
            d[from] = 0; _queue[tail++] = from;
            bool hopped = false;
            while (head < tail)
            {
                int c = _queue[head++];
                foreach (int nb in _net.Neighbours[c]) if (d[nb] > d[c] + 1) { d[nb] = d[c] + 1; _queue[tail++] = nb; }
                if (!hopped && s.Hospital[c])
                {
                    hopped = true;   // the first hospital reached gives the shortest hop to every other hospital
                    for (int h = 0; h < d.Length; h++) if (s.Hospital[h] && d[h] > d[c] + 1) { d[h] = d[c] + 1; _queue[tail++] = h; }
                }
            }
        }

        private void HospitalDistances(OutbreakGame s)
        {
            int head = 0, tail = 0;
            for (int c = 0; c < _hd.Length; c++) { _hd[c] = 99; if (s.Hospital[c]) { _hd[c] = 0; _queue[tail++] = c; } }
            while (head < tail)
            {
                int c = _queue[head++];
                foreach (int nb in _net.Neighbours[c]) if (_hd[nb] > _hd[c] + 1) { _hd[nb] = _hd[c] + 1; _queue[tail++] = nb; }
            }
        }

        public int HospitalDistance(int city) => _hd[city];
        public int[] DistanceFrom(int player) => _dist[player];

        /// <summary>Card count of strain x needed by player p (the Geneticist may use one other card).</summary>
        public static int Need(OutbreakGame s, int p) => s.Config.CureCards;

        /// <summary>Effective cards toward strain x for player p, capped at the requirement.</summary>
        public int Effective(OutbreakGame s, int p, int x)
        {
            int need = s.Config.CureCards, c = _cnt[p, x];
            if (s.Role[p] == (int)Role.Geneticist && c >= 1)
            {
                int other = 0;
                foreach (int card in s.Hand[p]) if (card < Cards.Cities && _net.Region[card] != x) { other = 1; break; }
                c += other;
            }
            return Math.Min(c, need);
        }

        /// <summary>Who is best placed to cure strain x (most effective cards; ties: nearer a hospital). Call after Evaluate/Prepare.</summary>
        public int Collector(OutbreakGame s, int x)
        {
            int best = 0, be = -1;
            for (int p = 0; p < s.N; p++)
            {
                int e = Effective(s, p, x);
                if (e > be || (e == be && _hd[s.Location[p]] < _hd[s.Location[best]])) { be = e; best = p; }
            }
            return best;
        }

        /// <summary>Fills the card counts and distance tables for state s.</summary>
        public void Prepare(OutbreakGame s)
        {
            for (int p = 0; p < s.N; p++)
            {
                for (int x = 0; x < Strain.Count; x++) _cnt[p, x] = 0;
                foreach (int c in s.Hand[p]) if (c < Cards.Cities) _cnt[p, _net.Region[c]]++;
                Distances(s, s.Location[p], _dist[p]);
            }
            HospitalDistances(s);
        }

        /// <summary>Optional extra term (null in plain Outbreak): the combined AI adds its own interests here.
        /// When set, the value is TeamScale x team evaluation + Extra(state).</summary>
        public Func<OutbreakGame, double> Extra;
        public double TeamScale = 1.0;

        public double Evaluate(OutbreakGame s)
        {
            if (s.Won) return 1e7;
            if (s.Defeat != Defeat.None) return -1e7;
            double team = TeamEvaluate(s);
            return Extra == null ? team : TeamScale * team + Extra(s);
        }

        private double TeamEvaluate(OutbreakGame s)
        {
            Prepare(s);
            var w = W;
            int n = s.N, need = s.Config.CureCards;
            double v = 0;

            // Cures and cards.
            for (int x = 0; x < Strain.Count; x++)
            {
                if (s.Cured[x])
                {
                    v += w.Cure + (s.Eradicated[x] ? w.Eradicate : 0);
                    for (int p = 0; p < n; p++) v += w.SpareCard * _cnt[p, x];
                    continue;
                }
                int col = Collector(s, x), eff = Effective(s, col, x), total = 0;
                for (int p = 0; p < n; p++) total += _cnt[p, x];
                int others = total - _cnt[col, x];
                v += w.CardScale * (eff * (eff + 1) / 2.0);
                // Every other hand's concentration of this colour also counts (convex), so spending cards is never free.
                for (int p = 0; p < n; p++)
                {
                    if (p == col) continue;
                    int k = Math.Min(_cnt[p, x], need);
                    v += w.CardScale * w.OtherCards * (k * (k + 1) / 2.0);
                }
                // Cards of this colour still obtainable: held plus not yet discarded.
                int discarded = 0;
                foreach (int c in s.PlayerDiscard) if (c < Cards.Cities && _net.Region[c] == x) discarded++;
                int slack = 12 - discarded - need;
                if (slack < 0) v -= 300; else if (slack < 3) v -= w.Scarcity * (3 - slack);
                if (eff >= need) v += w.CureSoon * w.Cure * Math.Pow(w.Gamma, Math.Min(_hd[s.Location[col]], 12));
                else if (others > 0)
                {
                    // Meeting distance for the nearest card of this colour that a teammate holds (shares need the card's city).
                    int best = 99;
                    for (int q = 0; q < n; q++)
                    {
                        if (q == col) continue;
                        bool courier = s.Role[q] == (int)Role.Courier || s.Role[col] == (int)Role.Courier;
                        foreach (int c in s.Hand[q])
                        {
                            if (c >= Cards.Cities || _net.Region[c] != x) continue;
                            int d = _dist[col][c] + _dist[q][c] - (courier ? 1 : 0);
                            if (d < best) best = d;
                        }
                    }
                    if (best < 99) v += w.ShareSoon * w.CardScale * (eff + 1) * Math.Pow(w.Gamma, Math.Max(0, best));
                }
            }
            foreach (var h in s.Hand)
                foreach (int c in h) if (Cards.IsEvent(c)) v += w.EventCard;

            // Disease.
            double danger = 0, response = 0;
            for (int c = 0; c < Cards.Cities; c++)
            {
                bool prot = false, checkedProt = false;
                for (int x = 0; x < Strain.Count; x++)
                {
                    int k = s.Cubes[c, x];
                    if (k == 0) continue;
                    if (!checkedProt) { prot = s.Protected(c); checkedProt = true; }
                    double L = Risk[c] * (prot ? 0.15 : 1);
                    double d = (k == 1 ? w.D1 : k == 2 ? w.D2 : w.D3) * L;
                    if (k == 3)
                    {
                        int chain = 0;
                        foreach (int nb in _net.Neighbours[c]) if (s.Cubes[nb, x] == 3) chain++;
                        d += w.Chain * chain * L;
                        if (L >= 0.9)
                        {
                            int near = 99;
                            for (int p = 0; p < n; p++) if (_dist[p][c] < near) near = _dist[p][c];
                            response += L * Math.Min(near, 8);
                        }
                    }
                    if (s.Cured[x]) d *= 0.7;
                    danger += d;
                }
            }
            v -= w.Danger * danger + w.Response * response;
            for (int x = 0; x < Strain.Count; x++)
                if (!s.Eradicated[x] && s.Supply[x] < 8) v -= w.Supply * (8 - s.Supply[x]) * (8 - s.Supply[x]);

            // Hospitals.
            v += w.Hospital * Math.Log(1 + s.HospitalsPlaced, 2);
            double cov = 0;
            for (int c = 0; c < Cards.Cities; c++) cov += Math.Min(_hd[c], 5);
            v -= w.Coverage * cov / Cards.Cities;
            return v;
        }
    }

    /// <summary>
    /// The heuristic player. Action step: beam search over the rest of its actions on hidden-order-randomised copies,
    /// scoring end states with <see cref="OEvaluator"/>. Events: explicit timing rules. Discards: the card whose loss
    /// hurts the evaluation least. Never sees real deck orders.
    /// </summary>
    public sealed class OutbreakHeuristic : IOutbreakPolicy
    {
        public readonly OWeights W;
        public readonly OEvaluator Eval;
        private int _seat;
        private readonly List<OAction> _legal = new List<OAction>(256);
        private readonly HashSet<ulong> _seen = new HashSet<ulong>();
        private readonly bool[] _interesting = new bool[Cards.Cities];

        public OutbreakHeuristic(OWeights w) { W = w; Eval = new OEvaluator(w); }
        public string Name => W.Name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; }

        public OAction Choose(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            explanation = null;
            if (legal.Count == 1) return legal[0];
            Eval.SetRisk(obs);
            var g = obs.Game;
            var ev = EventRule(obs, legal, out explanation);
            if (ev.HasValue && Contains(legal, ev.Value)) return ev.Value;
            explanation = null;
            switch (g.Phase)
            {
                case Phase.Actions: return Plan(obs, legal, out explanation);
                case Phase.Discard: return BestDiscard(obs, legal, out explanation);
                default:
                    foreach (var a in legal) if (a.Type == ActionType.Pass) return a;
                    return legal[0];
            }
        }

        // ------------------------------------------------------------------ action step

        private sealed class Node
        {
            public OutbreakGame S; public Node Parent; public OAction A; public double Score; public int Depth;
        }

        // The rest of the current plan, and the planning key of the state each step expects to start from.
        private readonly List<OAction> _plan = new List<OAction>();
        private readonly List<ulong> _planKeys = new List<ulong>();
        private string _planText;
        /// <summary>Re-plan before every action (slower; for testing). Default: follow the plan while the state is as expected.</summary>
        public bool ReplanEveryAction;
        /// <summary>Never end the action step early when another action exists (default on).</summary>
        public bool UseAllActions = true;

        public OAction Plan(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            if (!ReplanEveryAction && _plan.Count > 0 && _planKeys[0] == Key(obs.Game))
            {
                var next = _plan[0];
                _plan.RemoveAt(0); _planKeys.RemoveAt(0);
                if (Contains(legal, next)) { explanation = _planText; return next; }
            }
            _plan.Clear(); _planKeys.Clear();
            var root = obs.Planning(haltAfterActions: true);
            MarkInteresting(root);
            var beam = new List<Node> { new Node { S = root, Score = Eval.Evaluate(root) } };
            Node best = null;
            _seen.Clear();
            while (beam.Count > 0)
            {
                var next = new List<Node>();
                foreach (var node in beam)
                {
                    var s = node.S;
                    if (s.Phase != Phase.Actions || s.CurrentPlayer != _seat || s.IsOver)
                    {
                        if (best == null || node.Score > best.Score) best = node;
                        continue;
                    }
                    s.GetLegalActions(_legal);
                    foreach (var a in _legal)
                    {
                        if (!Keep(a, s)) continue;
                        var child = s.Clone();
                        child.ApplyTrusted(a);
                        if (!_seen.Add(Key(child))) continue;
                        next.Add(new Node { S = child, Parent = node, A = a, Score = Eval.Evaluate(child), Depth = node.Depth + 1 });
                    }
                }
                next.Sort((x, y) => y.Score.CompareTo(x.Score));
                if (next.Count > W.Beam) next.RemoveRange(W.Beam, next.Count - W.Beam);
                beam = next;
            }
            if (best == null || best.Parent == null)
            {
                explanation = "nothing improves the position; ends the action step";
                foreach (var a in legal) if (a.Type == ActionType.Pass) return a;
                return legal[0];
            }
            var seq = new List<OAction>();
            var path = new List<Node>();
            for (var n = best; n.Parent != null; n = n.Parent) { seq.Add(n.A); path.Add(n); }
            seq.Reverse(); path.Reverse();
            for (int i = 1; i < seq.Count; i++) { _plan.Add(seq[i]); _planKeys.Add(Key(path[i - 1].S)); }
            var sb = new StringBuilder("plan: ");
            for (int i = 0; i < seq.Count; i++) { if (i > 0) sb.Append(", "); sb.Append(OutbreakText.Action(seq[i], obs.Game)); }
            explanation = _planText = sb.ToString();
            // The plan's first action is legal in the real game: planning copies differ only in hidden orders.
            foreach (var a in legal) if (a.Equals(seq[0])) return a;
            return legal[0];
        }

        private void MarkInteresting(OutbreakGame s)
        {
            for (int c = 0; c < Cards.Cities; c++)
                _interesting[c] = s.Hospital[c] || s.CubesOn(c) >= 2 || (s.CubesOn(c) >= 1 && Eval.Risk[c] >= 1.0);
            for (int p = 0; p < s.N; p++) _interesting[s.Location[p]] = true;
        }

        private bool Keep(OAction a, OutbreakGame s)
        {
            switch (a.Type)
            {
                case ActionType.PlayEvent: return false;
                case ActionType.Pass: return !UseAllActions;   // actions are free: ending early is almost never better
                case ActionType.OpenFlight: return _interesting[a.Arg];
                case ActionType.DirectFlight: return a.Arg == a.Arg2 || _interesting[a.Arg];
                default: return true;
            }
        }

        private static ulong Key(OutbreakGame s)
        {
            ulong h = 1469598103934665603UL;
            void M(ulong v) { h = (h ^ v) * 1099511628211UL; }
            M((ulong)s.ActionsLeft); M((ulong)s.Phase);
            for (int p = 0; p < s.N; p++)
            {
                M((ulong)s.Location[p]);
                ulong m = 0; foreach (int c in s.Hand[p]) m |= 1UL << c;
                M(m);
            }
            ulong hosp = 0, cured = 0;
            for (int c = 0; c < Cards.Cities; c++) { if (s.Hospital[c]) hosp |= 1UL << c; for (int x = 0; x < Strain.Count; x++) if (s.Cubes[c, x] != 0) M((ulong)(c * 16 + x * 4 + s.Cubes[c, x])); }
            for (int x = 0; x < Strain.Count; x++) if (s.Cured[x]) cured |= 1UL << x;
            M(hosp); M(cured);
            return h;
        }

        // ------------------------------------------------------------------ discards

        private OAction BestDiscard(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            OAction pick = legal[0]; double best = double.NegativeInfinity;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.Discard) continue;
                var s = obs.Planning();
                s.Hand[obs.Me].Remove(a.Arg);
                s.PlayerDiscard.Add(a.Arg);
                double v = Eval.Evaluate(s);
                if (v > best) { best = v; pick = a; }
            }
            explanation = "over the hand limit: " + OutbreakText.Action(pick, obs.Game) + " (the card the team needs least)";
            return pick;
        }

        // ------------------------------------------------------------------ events

        /// <summary>Chance that city c's infection card is drawn in this turn's spread step, from public information.</summary>
        private static double DrawChance(OutbreakObservation obs, int c, HashSet<int> knownTop)
        {
            var g = obs.Game;
            int n = g.SpreadsLeftThisTurn >= 0 ? g.SpreadsLeftThisTurn : Math.Max(0, g.SpreadRate - g.LockdownPending);
            if (n == 0) return 0;
            if (g.Window == WindowPoint.Recycle)   // the discard pile (struck city included) is about to go on top
            {
                int k = g.InfectionDiscard.Count;
                return g.InfectionDiscard.Contains(c) ? Math.Min(1, n / (double)Math.Max(1, k)) : 0;
            }
            int known = knownTop.Count;
            if (knownTop.Contains(c)) return Math.Min(1, n / (double)known);
            if (g.InfectionDiscard.Contains(c) || known >= n) return 0;
            return (n - known) / (double)Math.Max(1, g.InfectionDeck.Count - known);
        }

        private OAction? EventRule(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            explanation = null;
            var g = obs.Game;
            bool rr = false, qo = false, ld = false, ef = false, fc = false;
            foreach (var a in legal)
                if (a.Type == ActionType.PlayEvent)
                    switch (a.Arg)
                    {
                        case Cards.RapidResponse: rr = true; break;
                        case Cards.QuarantineOrder: qo = true; break;
                        case Cards.Lockdown: ld = true; break;
                        case Cards.EmergencyFlight: ef = true; break;
                        case Cards.FieldClinic: fc = true; break;
                    }
            if (!(rr || qo || ld || ef || fc)) return null;

            // Threats: unprotected 3-cube cities weighted by draw chance and chain size.
            var knownTop = new HashSet<int>(obs.KnownTop());
            int tc = -1, ts = -1; double tv = 0, expected = 0;
            for (int c = 0; c < Cards.Cities; c++)
            {
                double p = -1;
                for (int x = 0; x < Strain.Count; x++)
                {
                    if (g.Cubes[c, x] < 3 || g.Protected(c)) continue;
                    if (p < 0) p = DrawChance(obs, c, knownTop);
                    int chain = 0;
                    foreach (int nb in g.Net.Neighbours[c]) if (g.Cubes[nb, x] == 3) chain++;
                    double t = p * (1 + chain);
                    expected += p;
                    if (t > tv) { tv = t; tc = c; ts = x; }
                }
            }
            double urgency = g.Outbreaks >= g.Config.OutbreakLimit - 2 ? W.EventUrgency * 0.5 : W.EventUrgency;
            bool inTurnWindow = g.Phase == Phase.EventWindow || g.Phase == Phase.Discard;
            if (tc >= 0 && tv >= urgency)
            {
                if (rr) { explanation = $"{OutbreakText.City(tc)} has 3 {Strain.Names[ts]} cubes and may be drawn ({tv:0.00})"; return new OAction(ActionType.PlayEvent, Cards.RapidResponse, tc, ts, ts); }
                if (qo && inTurnWindow) { explanation = $"protects {OutbreakText.City(tc)} (3 {Strain.Names[ts]}, threat {tv:0.00})"; return new OAction(ActionType.PlayEvent, Cards.QuarantineOrder, tc); }
            }
            if (ld && inTurnWindow && g.Window != WindowPoint.None && expected >= 0.5)
            {
                explanation = $"expects {expected:0.0} threatened cities among this turn's spread cards";
                return new OAction(ActionType.PlayEvent, Cards.Lockdown);
            }

            // Getting a collector with a full set of cards to a hospital.
            if (ef || fc)
            {
                var s = g;
                Eval.Prepare(s);
                for (int x = 0; x < Strain.Count; x++)
                {
                    if (s.Cured[x]) continue;
                    int col = Eval.Collector(s, x);
                    if (Eval.Effective(s, col, x) < s.Config.CureCards) continue;
                    int hd = Eval.HospitalDistance(s.Location[col]);
                    if (fc && hd >= 3 && !s.Hospital[s.Location[col]])
                    {
                        var a = new OAction(ActionType.PlayEvent, Cards.FieldClinic, s.Location[col], s.HospitalsPlaced < s.Config.Hospitals ? -1 : FirstHospitalAwayFrom(s, s.Location[col]));
                        if (Contains(legal, a)) { explanation = $"{OutbreakText.Player(col, s)} holds a full {Strain.Names[x]} set far from a hospital"; return a; }
                    }
                    if (ef && hd >= 2)
                    {
                        int dest = NearestHospital(s, s.Location[col]);
                        var a = new OAction(ActionType.PlayEvent, Cards.EmergencyFlight, col, dest);
                        if (Contains(legal, a)) { explanation = $"flies {OutbreakText.Player(col, s)} (full {Strain.Names[x]} set) to the hospital in {OutbreakText.City(dest)}"; return a; }
                    }
                }
            }

            // Forced to discard: use Rapid Response on the worst city rather than throwing it away.
            if (g.Phase == Phase.Discard && rr)
            {
                int bc = -1, bx = -1; double bv = 0;
                for (int c = 0; c < Cards.Cities; c++)
                    for (int x = 0; x < Strain.Count; x++)
                    {
                        double v = g.Cubes[c, x] * Eval.Risk[c];
                        if (v > bv) { bv = v; bc = c; bx = x; }
                    }
                if (bc >= 0) { explanation = "plays Rapid Response instead of discarding"; return new OAction(ActionType.PlayEvent, Cards.RapidResponse, bc, bx, g.Cubes[bc, bx] >= 2 ? bx : -1); }
            }
            return null;
        }

        private static bool Contains(IReadOnlyList<OAction> legal, OAction a) { foreach (var x in legal) if (x.Equals(a)) return true; return false; }

        private int NearestHospital(OutbreakGame s, int from)
        {
            var d = new int[Cards.Cities];
            Eval.Distances(s, from, d);
            int best = -1;
            for (int c = 0; c < Cards.Cities; c++) if (s.Hospital[c] && (best < 0 || d[c] < d[best])) best = c;
            return best;
        }

        private static int FirstHospitalAwayFrom(OutbreakGame s, int city)
        {
            for (int c = 0; c < Cards.Cities; c++) if (s.Hospital[c] && !s.CityHospital[c] && c != city) return c;
            return -1;
        }
    }
}
