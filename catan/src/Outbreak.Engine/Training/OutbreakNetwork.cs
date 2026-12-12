using System;
using System.Collections.Generic;
using Rng = Catan.Core.Rng;
using Catan.Training;
using Outbreak.AI;
using Outbreak.Core;

namespace Outbreak.Training
{
    /// <summary>Fixed action ids for the network's per-action weights. Several legal actions may share an id; their
    /// action features tell them apart.</summary>
    public static class OCodec
    {
        public const int Count = 311;
        public static int Id(OAction a)
        {
            switch (a.Type)
            {
                case ActionType.Move: return a.Arg;
                case ActionType.DirectFlight: return 48 + a.Arg;
                case ActionType.OpenFlight: return 96 + a.Arg;
                case ActionType.HospitalHop: return 144 + a.Arg;
                case ActionType.BuildHospital: return 192;
                case ActionType.Treat: return 193 + a.Arg;
                case ActionType.Give: return 197;
                case ActionType.Take: return 198;
                case ActionType.Cure: return 199 + a.Arg;
                case ActionType.CoordinatorMove: return 203 + a.Arg2;
                case ActionType.CoordinatorSwap: return 251;
                case ActionType.Pass: return 252;
                case ActionType.PlayEvent: return 253 + (a.Arg - Cards.Cities);
                case ActionType.Discard: return 258 + a.Arg;
            }
            throw new ArgumentException(a.ToString());
        }
    }

    /// <summary>
    /// Builds the network inputs for one decision from an <see cref="OutbreakObservation"/> only: sparse observation
    /// features (seats relative to the decider), the legal actions (dominated duplicates dropped), their ids and
    /// per-action features, including what the three heuristic styles would choose here (advisor votes).
    /// </summary>
    public sealed class ODecision
    {
        public const int Size = 1534;
        public const int K = 26;
        public const int MaxLegal = 640;

        public readonly int[] Idx = new int[1024];
        public readonly float[] Val = new float[1024];
        public int Nnz;
        public readonly int[] Legal = new int[MaxLegal];
        public readonly float[] Phi = new float[MaxLegal * K];
        public int LegalCount;
        public readonly List<OAction> LegalActions = new List<OAction>(MaxLegal);

        private readonly OutbreakHeuristic[] _advisors =
        {
            new OutbreakHeuristic(OWeights.Preset("balanced")),
            new OutbreakHeuristic(OWeights.Preset("containment")),
            new OutbreakHeuristic(OWeights.Preset("research")),
        };
        private readonly OEvaluator _eval = new OEvaluator(OWeights.Preset("balanced"));
        public readonly OAction[] Votes = new OAction[3];
        /// <summary>False: advisor-vote features stay zero (vote ablation); the legal list is unchanged.</summary>
        public bool UseAdvisors = true;

        public void Reset(int seat, int players, ulong seed) { foreach (var a in _advisors) a.Reset(seat, players, seed); }

        private void Add(int i, float v) { Idx[Nnz] = i; Val[Nnz] = v; Nnz++; }

        public void Build(OutbreakObservation obs, IReadOnlyList<OAction> legal)
        {
            var g = obs.Game;
            int me = obs.Me, n = g.N;
            Nnz = 0;
            _eval.SetRisk(obs);
            // ---- observation
            var known = new bool[Cards.Cities];
            foreach (int c in obs.KnownTop()) known[c] = true;
            var inDiscard = new bool[Cards.Cities];
            foreach (int c in g.InfectionDiscard) inDiscard[c] = true;
            for (int c = 0; c < Cards.Cities; c++)
            {
                for (int x = 0; x < Strain.Count; x++) { int k = g.Cubes[c, x]; if (k > 0) Add((c * 4 + x) * 3 + k - 1, 1); }
                if (g.Hospital[c]) Add(576 + c, 1);
                if (g.Quarantined[c]) Add(624 + c, 1);
                if (known[c]) Add(672 + c, 1);
                if (inDiscard[c]) Add(720 + c, 1);
                if (g.Protected(c)) Add(768 + c, 1);
            }
            for (int slot = 0; slot < n; slot++)
            {
                int p = (me + slot) % n, b = 816 + slot * 109;
                Add(b + g.Role[p], 1);
                Add(b + 7 + g.Location[p], 1);
                foreach (int c in g.Hand[p]) Add(b + 55 + c, 1);
                Add(b + 108, 1);
            }
            int o = 1470;
            for (int x = 0; x < 4; x++) { if (g.Cured[x]) Add(o + x, 1); if (g.Eradicated[x]) Add(o + 4 + x, 1); Add(o + 8 + x, g.Supply[x] / (float)g.Config.CubesPerStrain); }
            o += 12;
            Add(o + Math.Min(g.Outbreaks, 8), 1); o += 9;
            Add(o + Math.Min(g.SpreadIndex, 6), 1); o += 7;
            Add(o + Math.Min(g.SurgesDrawn, 6), 1); o += 7;
            Add(o, obs.PlayerDeckCount / 50f); o += 1;
            if (g.Phase == Phase.Actions) Add(o + Math.Min(g.ActionsLeft, 4), 1); o += 5;
            Add(o + Math.Min((int)g.Phase, 3), 1); o += 4;
            Add(o + (int)g.Window, 1); o += 5;
            Add(o + Math.Min(n, 6) - 2, 1); o += 5;
            Add(o, (float)obs.SurgeChanceNextDraw()); o += 1;
            Add(o + Math.Min(5, g.SpreadsLeftThisTurn + 1), 1); o += 6;
            Add(o, g.LockdownPending); o += 1;
            if (g.Active == me) Add(o, 1); o += 1;
            if (o != Size) throw new InvalidOperationException("Encoder layout drift: " + o);

            // ---- legal actions (dominated duplicates dropped) and advisor votes
            for (int i = 0; i < 3; i++) Votes[i] = _advisors[i].Choose(obs, legal, out _);
            LegalActions.Clear();
            var cureSeen = new bool[Strain.Count];
            foreach (var a in legal)
            {
                bool vote = a.Equals(Votes[0]) || a.Equals(Votes[1]) || a.Equals(Votes[2]);
                if (!vote)
                {
                    if (a.Type == ActionType.PlayEvent && a.Arg == Cards.RapidResponse && a.Arg4 >= 0 && a.Arg4 != a.Arg3) continue;
                    if (a.Type == ActionType.Cure) { if (cureSeen[a.Arg]) continue; cureSeen[a.Arg] = true; }
                }
                if (LegalActions.Count < MaxLegal) LegalActions.Add(a);
            }
            LegalCount = LegalActions.Count;

            // ---- per-action features
            bool actions = g.Phase == Phase.Actions;
            double baseEval = 0;
            OutbreakGame plan = null;
            if (actions || g.Phase == Phase.Discard) { plan = obs.Planning(); baseEval = _eval.Evaluate(plan); }
            Array.Clear(Phi, 0, LegalCount * K);
            _eval.Prepare(g);
            var progress = new float[Strain.Count];
            for (int x = 0; x < Strain.Count; x++) progress[x] = _eval.Effective(g, _eval.Collector(g, x), x) / (float)g.Config.CureCards;
            for (int k = 0; k < LegalCount; k++)
            {
                var a = LegalActions[k];
                Legal[k] = OCodec.Id(a);
                int f = k * K;
                Phi[f] = 1;
                if (UseAdvisors) for (int i = 0; i < 3; i++) if (a.Equals(Votes[i])) Phi[f + 1 + i] = 1;
                double delta = 0;
                if (actions && a.Type != ActionType.PlayEvent)
                {
                    var c = plan.Clone(); c.ApplyTrusted(a); delta = _eval.Evaluate(c) - baseEval;
                }
                else if (g.Phase == Phase.Discard && a.Type == ActionType.Discard)
                {
                    var c = plan.Clone(); c.Hand[me].Remove(a.Arg); c.PlayerDiscard.Add(a.Arg); delta = _eval.Evaluate(c) - baseEval;
                }
                Phi[f + 4] = (float)Math.Max(-3, Math.Min(3, delta / 10));
                Phi[f + 5 + (int)a.Type] = 1;
                int target = Target(a, g);
                if (target >= 0)
                {
                    int tot = 0, max = 0;
                    for (int x = 0; x < 4; x++) { tot += g.Cubes[target, x]; max = Math.Max(max, g.Cubes[target, x]); }
                    Phi[f + 19] = tot / 6f;
                    Phi[f + 20] = max == 3 ? 1 : 0;
                    Phi[f + 21] = (float)(_eval.Risk[target] / 2);
                    Phi[f + 22] = g.Hospital[target] ? 1 : 0;
                }
                int card = Card(a);
                if (card >= 0 && card < Cards.Cities)
                {
                    int x = g.Net.Region[card];
                    Phi[f + 23] = progress[x];
                    Phi[f + 24] = g.Cured[x] ? 1 : 0;
                }
                Phi[f + 25] = g.Hand[me].Count / 7f;
            }
        }

        private static int Target(OAction a, OutbreakGame g)
        {
            switch (a.Type)
            {
                case ActionType.Move: case ActionType.DirectFlight: case ActionType.OpenFlight: case ActionType.HospitalHop: return a.Arg;
                case ActionType.CoordinatorMove: return a.Arg2;
                case ActionType.Treat: case ActionType.BuildHospital: case ActionType.Cure: return g.Location[g.CurrentPlayer];
                case ActionType.PlayEvent:
                    if (a.Arg == Cards.EmergencyFlight) return a.Arg3;
                    if (a.Arg == Cards.FieldClinic || a.Arg == Cards.QuarantineOrder || a.Arg == Cards.RapidResponse) return a.Arg2;
                    return -1;
            }
            return -1;
        }

        private static int Card(OAction a)
        {
            switch (a.Type)
            {
                case ActionType.DirectFlight: return a.Arg2;
                case ActionType.BuildHospital: case ActionType.Give: case ActionType.Take: case ActionType.Discard: return a.Arg;
            }
            return -1;
        }

        /// <summary>Index of an action in <see cref="LegalActions"/>, or -1 (dropped as dominated or not legal).</summary>
        public int IndexOf(OAction a) { for (int k = 0; k < LegalCount; k++) if (LegalActions[k].Equals(a)) return k; return -1; }

        public DecisionSample Sample(int chosen, int seat)
        {
            var s = new DecisionSample { Chosen = chosen, Seat = seat };
            s.Idx = new int[Nnz]; s.Val = new float[Nnz]; s.Legal = new int[LegalCount];
            Array.Copy(Idx, s.Idx, Nnz); Array.Copy(Val, s.Val, Nnz); Array.Copy(Legal, s.Legal, LegalCount);
            int total = LegalCount * K, nz = 0;
            for (int i = 0; i < total; i++) if (Phi[i] != 0) nz++;
            s.PhiIdx = new int[nz]; s.PhiVal = new float[nz]; nz = 0;
            for (int i = 0; i < total; i++) if (Phi[i] != 0) { s.PhiIdx[nz] = i; s.PhiVal[nz] = Phi[i]; nz++; }
            return s;
        }
    }

    /// <summary>
    /// Plays Outbreak with a trained <see cref="PolicyNetwork"/>. Sees only the observation and the legal actions.
    /// Greedy by default; Sample draws from the network's distribution with the seat's seeded generator (training).
    /// </summary>
    public sealed class NeuralOutbreakPolicy : IOutbreakPolicy
    {
        public const string Magic = "OUTBREAK";
        public readonly PolicyNetwork Net;
        public readonly bool Sample;
        public List<DecisionSample> Recorder;
        public bool UseAdvisors { get => _d.UseAdvisors; set => _d.UseAdvisors = value; }
        /// <summary>Decisions with 2+ options, and those where the choice differs from every advisor's.</summary>
        public long Decisions, Deviations;
        public ODecision LastDecision => _d;
        public int LastPick { get; private set; } = -1;
        private readonly string _name;
        private readonly ODecision _d = new ODecision();
        private readonly PolicyNetwork.Activations _act;
        private readonly float[] _probs = new float[ODecision.MaxLegal];
        private Rng _rng;
        private int _seat;

        public NeuralOutbreakPolicy(PolicyNetwork net, bool sample = false, string name = "nn")
        {
            Net = net; Sample = sample; _name = name; _act = new PolicyNetwork.Activations(net);
        }

        public string Name => _name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _rng = new Rng(Rng.Mix(seed, 0x4E4EUL)); _d.Reset(seat, players, seed); }

        public static PolicyNetwork NewNetwork(ulong seed, int hidden = 256) => PolicyNetwork.Create(ODecision.Size, OCodec.Count, ODecision.K, seed, hidden, hidden);
        public static PolicyNetwork Load(string path) => PolicyNetwork.Load(path, ODecision.Size, OCodec.Count, ODecision.K);

        private float Score(OutbreakObservation obs, IReadOnlyList<OAction> legal)
        {
            _d.Build(obs, legal);
            return Net.Forward(_d.Idx, _d.Val, _d.Nnz, _d.Legal, _d.LegalCount, _d.Phi, _probs, _act);
        }

        public struct Suggestion { public OAction Action; public float Probability; }

        /// <summary>Top options for a person (viewer advice); returns the network's estimate of the team's win chance.</summary>
        public float Suggest(OutbreakObservation obs, IReadOnlyList<OAction> legal, int k, List<Suggestion> into)
        {
            into.Clear();
            float v = Score(obs, legal);
            var order = new List<int>();
            for (int i = 0; i < _d.LegalCount; i++) order.Add(i);
            order.Sort((a, b) => _probs[b] != _probs[a] ? _probs[b].CompareTo(_probs[a]) : a.CompareTo(b));
            for (int i = 0; i < order.Count && i < k; i++) into.Add(new Suggestion { Action = _d.LegalActions[order[i]], Probability = _probs[order[i]] });
            return Math.Max(0, Math.Min(1, v));
        }

        public OAction Choose(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            if (legal.Count == 1) { explanation = null; return legal[0]; }
            float v = Score(obs, legal);
            int n = _d.LegalCount, pick = 0;
            if (Sample)
            {
                double u = _rng.NextDouble(), acc = 0; pick = n - 1;
                for (int k = 0; k < n; k++) { acc += _probs[k]; if (u < acc) { pick = k; break; } }
            }
            else for (int k = 1; k < n; k++) if (_probs[k] > _probs[pick]) pick = k;
            LastPick = pick;
            if (n > 1) { Decisions++; var c = _d.LegalActions[pick]; if (!c.Equals(_d.Votes[0]) && !c.Equals(_d.Votes[1]) && !c.Equals(_d.Votes[2])) Deviations++; }
            if (Recorder != null && n > 1)
            {
                var s = _d.Sample(pick, _seat);
                s.LogProb = (float)Math.Log(Math.Max(_probs[pick], 1e-12f));
                s.Value = v;
                Recorder.Add(s);
            }
            explanation = $"network {_probs[pick] * 100:0}% on this; team win chance estimate {Math.Max(0, Math.Min(1, v)) * 100:0}%";
            return _d.LegalActions[pick];
        }

        private static readonly Dictionary<string, PolicyNetwork> Cache = new Dictionary<string, PolicyNetwork>();
        public static PolicyNetwork LoadShared(string path)
        {
            lock (Cache)
            {
                string full = System.IO.Path.GetFullPath(path);
                if (!Cache.TryGetValue(full, out var net)) { net = Load(full); Cache[full] = net; }
                return net;
            }
        }

        /// <summary>Registers "nn:path" with <see cref="OutbreakPolicyFactory"/>.</summary>
        public static void Register() =>
            OutbreakPolicyFactory.NetworkFactory = name => name.StartsWith("nnnv:")
                ? new NeuralOutbreakPolicy(LoadShared(name.Substring(5)), false, name) { UseAdvisors = false }
                : new NeuralOutbreakPolicy(LoadShared(name.Substring(3)), false, name);
    }
}
