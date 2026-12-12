using System;
using System.Collections.Generic;
using Catan.Training;
using Cradle.AI;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.Training
{
    /// <summary>Fixed action ids for the network's per-action weights: action type × card name (copies of one name share
    /// an id), plus Skip. Payment variants share an id; their action features tell them apart.</summary>
    public static class CCodec
    {
        public static int Names => Catalogue.Standard.NameCount;
        public static int Count => 5 * Names + 1;
        /// <summary>Leaders-module actions share the Skip id (the shipped network's layout predates leaders, so they are told
        /// apart by their action features only).</summary>
        public static int Id(CAction a)
        {
            if (a.Type == ActionType.Skip || a.IsLeader) return 5 * Names;
            return (int)a.Type * Names + Catalogue.Standard[a.Card].NameId;
        }
    }

    /// <summary>
    /// Builds the network inputs for one decision from a <see cref="CradleObservation"/> only (so it never sees other
    /// hands, this round's other choices, tucked stage cards or deck order): sparse observation features with seats
    /// relative to the decider, the legal actions, their ids, and per-action features including the heuristic's 13
    /// measurements and which of the six heuristic styles would choose each action (advisor votes).
    /// </summary>
    public sealed class CDecision
    {
        public const int Slots = 7, SlotNums = 30, K = 40, MaxLegal = 256;
        public static int NamesN => CCodec.Names;
        public static int Size => NamesN * (3 + Slots) + Slots * SlotNums + 14 + 3 + 7 + 3 + 6 + 2;

        public readonly int[] Idx = new int[2048];
        public readonly float[] Val = new float[2048];
        public int Nnz;
        public readonly int[] Legal = new int[MaxLegal];
        public readonly float[] Phi = new float[MaxLegal * K];
        public int LegalCount;
        public readonly List<CAction> LegalActions = new List<CAction>(MaxLegal);
        public readonly CAction[] Votes = new CAction[CradlePolicyFactory.Heuristics.Length];
        /// <summary>False: advisor-vote features stay zero (vote ablation); nothing else changes.</summary>
        public bool UseAdvisors = true;
        private readonly CradleHeuristic[] _advisors;
        private readonly double[][] _f = new double[MaxLegal][];

        public CDecision()
        {
            _advisors = new CradleHeuristic[CradlePolicyFactory.Heuristics.Length];
            for (int i = 0; i < _advisors.Length; i++) _advisors[i] = new CradleHeuristic(CWeights.Preset(CradlePolicyFactory.Heuristics[i]));
            for (int i = 0; i < MaxLegal; i++) _f[i] = new double[CradleHeuristic.Count];
        }

        private void Add(int i, float v) { if (v != 0) { Idx[Nnz] = i; Val[Nnz] = v; Nnz++; } }

        public void Build(CradleObservation obs, IReadOnlyList<CAction> legal)
        {
            var cat = obs.Cat; int me = obs.Me, n = obs.N, names = NamesN;
            Nnz = 0;
            foreach (int id in obs.Hand) Add(cat[id].NameId, 1);
            foreach (int id in obs.Passed) Add(names + cat[id].NameId, 1);
            foreach (int id in obs.DiscardVisible) Add(2 * names + cat[id].NameId, 1);
            int o = 3 * names;
            for (int slot = 0; slot < Slots; slot++)
            {
                if (slot >= n) continue;
                int s = (me + slot) % n;
                var c = obs.Cities[s];
                foreach (int id in c.Built) Add(o + slot * names + cat[id].NameId, 1);
            }
            o += Slots * names;
            for (int slot = 0; slot < Slots && slot < n; slot++)
            {
                int s = (me + slot) % n, b = o + slot * SlotNums;
                var c = obs.Cities[s];
                Add(b, 1);
                Add(b + 1, s == obs.Neutral ? 1 : 0);
                Add(b + 2, c.Coins / 10f);
                Add(b + 3, c.Shields / 10f);
                Add(b + 4, c.Stages / 3f);
                Add(b + 5 + c.Monument, 1);
                Add(b + 12, c.Side);
                for (int k = 0; k < 4; k++) Add(b + 13 + k, c.Science[k] / 4f);
                Add(b + 17, c.ConflictPoints / 10f);
                Add(b + 18, obs.Chosen[s] ? 1 : 0);
                Add(b + 19, obs.HandCounts[s] / 7f);
                for (int r = 0; r < Res.Count; r++) Add(b + 20 + r, c.ProductionSymbols(r) / 3f);
                Add(b + 27, obs.Score(s).Total / 60f);
                Add(b + 28, c.HasFreeBuild && !c.FreeBuildUsed ? 1 : 0);
                Add(b + 29, c.HasLastCard || c.HasCopyGuild ? 1 : 0);
            }
            o += Slots * SlotNums;
            var mine = obs.MyCity;
            for (int r = 0; r < 2 * Res.Count; r++) Add(o + r, mine.Price[r] / 3f);
            o += 14;
            Add(o + obs.Era - 1, 1); o += 3;
            Add(o + Math.Min(6, obs.Round - 1), 1); o += 7;
            Add(o + (obs.Phase == Phase.LeaderDraft || obs.Phase == Phase.LeaderPlay ? (int)Phase.Choose : (int)obs.Phase), 1); o += 3;
            Add(o + Math.Min(5, obs.Players - 2), 1); o += 6;
            Add(o, obs.DiscardCount / 30f); o += 1;
            Add(o, 1); o += 1;   // bias
            if (o != Size) throw new InvalidOperationException("Encoder layout drift: " + o);

            // ---- legal actions, heuristic features, advisor votes
            LegalActions.Clear();
            foreach (var a in legal) if (LegalActions.Count < MaxLegal) LegalActions.Add(a);
            LegalCount = LegalActions.Count;
            var ctx = new CradleHeuristic.Context(obs);
            for (int k = 0; k < LegalCount; k++) CradleHeuristic.Features(ctx, LegalActions[k], _f[k]);
            var best = new int[_advisors.Length];
            for (int i = 0; i < _advisors.Length; i++)
            {
                double bv = double.NegativeInfinity;
                for (int k = 0; k < LegalCount; k++) { double v = _advisors[i].Value(_f[k]); if (v > bv) { bv = v; best[i] = k; } }
                if (LegalCount > 0) Votes[i] = LegalActions[best[i]];
            }
            Array.Clear(Phi, 0, LegalCount * K);
            for (int k = 0; k < LegalCount; k++)
            {
                var a = LegalActions[k];
                Legal[k] = CCodec.Id(a);
                int f = k * K;
                Phi[f] = 1;
                if (UseAdvisors) for (int i = 0; i < _advisors.Length; i++) if (best[i] == k) Phi[f + 1 + i] = 1;
                for (int j = 0; j < CradleHeuristic.Count; j++) Phi[f + 7 + j] = (float)Math.Max(-3, Math.Min(3, _f[k][j] / 5));
                Phi[f + 20 + TypeSlot(a.Type)] = 1;
                Phi[f + 26] = a.PayLeft / 3f; Phi[f + 27] = a.PayRight / 3f; Phi[f + 28] = (a.PayLeft + a.PayRight) / 5f;
                if (a.Card >= 0 && !a.IsLeader)
                {
                    var d = obs.Cat[a.Card];
                    Phi[f + 29 + (int)d.Colour] = 1;
                    Phi[f + 36] = CradleGame.ChainFree(mine, d) ? 1 : 0;
                    Phi[f + 37] = d.E.Points / 8f;
                    Phi[f + 38] = d.E.Shields / 3f;
                    Phi[f + 39] = d.Era / 3f;
                }
            }
        }

        /// <summary>Action-type feature slot: leader actions use the slot of the card action they resemble.</summary>
        public static int TypeSlot(ActionType t)
        {
            switch (t)
            {
                case ActionType.LeaderPick: case ActionType.Recruit: return (int)ActionType.Build;
                case ActionType.LeaderStage: return (int)ActionType.Stage;
                case ActionType.LeaderSell: return (int)ActionType.Sell;
                default: return (int)t;
            }
        }

        public int IndexOf(CAction a) { for (int k = 0; k < LegalCount; k++) if (LegalActions[k].Equals(a)) return k; return -1; }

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
    /// Plays Cradle with a trained <see cref="PolicyNetwork"/>. Sees only the observation and the legal actions.
    /// Greedy by default (deterministic); Sample draws from the network's distribution with the seat's seeded generator.
    /// </summary>
    public sealed class NeuralCradlePolicy : ICradlePolicy
    {
        public readonly PolicyNetwork Net;
        public readonly bool Sample;
        public List<DecisionSample> Recorder;
        public bool UseAdvisors { get => _d.UseAdvisors; set => _d.UseAdvisors = value; }
        /// <summary>Decisions with 2+ options, and those where the choice differs from every advisor's.</summary>
        public long Decisions, Deviations;
        public CDecision LastDecision => _d;
        public int LastPick { get; private set; } = -1;
        private readonly string _name;
        private readonly CDecision _d = new CDecision();
        private readonly PolicyNetwork.Activations _act;
        private readonly float[] _probs = new float[CDecision.MaxLegal];
        private Rng _rng;
        private int _seat;

        public NeuralCradlePolicy(PolicyNetwork net, bool sample = false, string name = "nn")
        {
            Net = net; Sample = sample; _name = name; _act = new PolicyNetwork.Activations(net);
        }

        public string Name => _name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _rng = new Rng(Rng.Mix(seed, 0x4E4EUL)); }

        public static PolicyNetwork NewNetwork(ulong seed, int hidden = 256) => PolicyNetwork.Create(CDecision.Size, CCodec.Count, CDecision.K, seed, hidden, hidden);
        public static PolicyNetwork Load(string path) => PolicyNetwork.Load(path, CDecision.Size, CCodec.Count, CDecision.K);

        private float Score(CradleObservation obs, IReadOnlyList<CAction> legal)
        {
            _d.Build(obs, legal);
            return Net.Forward(_d.Idx, _d.Val, _d.Nnz, _d.Legal, _d.LegalCount, _d.Phi, _probs, _act);
        }

        public struct Suggestion { public CAction Action; public float Probability; }

        /// <summary>Top options for a person (viewer advice); returns the network's win-chance estimate.</summary>
        public float Suggest(CradleObservation obs, IReadOnlyList<CAction> legal, int k, List<Suggestion> into)
        {
            into.Clear();
            float v = Score(obs, legal);
            var order = new List<int>();
            for (int i = 0; i < _d.LegalCount; i++) order.Add(i);
            order.Sort((a, b) => _probs[b] != _probs[a] ? _probs[b].CompareTo(_probs[a]) : a.CompareTo(b));
            for (int i = 0; i < order.Count && i < k; i++) into.Add(new Suggestion { Action = _d.LegalActions[order[i]], Probability = _probs[order[i]] });
            return Math.Max(0, Math.Min(1, v));
        }

        public CAction Choose(CradleObservation obs, IReadOnlyList<CAction> legal, out string explanation)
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
            if (n > 1) { Decisions++; var c = _d.LegalActions[pick]; bool any = false; foreach (var vt in _d.Votes) if (vt.Equals(c)) any = true; if (!any) Deviations++; }
            if (Recorder != null && n > 1)
            {
                var s = _d.Sample(pick, _seat);
                s.LogProb = (float)Math.Log(Math.Max(_probs[pick], 1e-12f));
                s.Value = v;
                Recorder.Add(s);
            }
            explanation = $"network {_probs[pick] * 100:0}%: {Runner.CradleText.Action(_d.LegalActions[pick], obs.Cat)}; win chance estimate {Math.Max(0, Math.Min(1, v)) * 100:0}%";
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

        /// <summary>Registers "nn:path" with <see cref="CradlePolicyFactory"/>.</summary>
        public static void Register() =>
            CradlePolicyFactory.NetworkFactory = name => name.StartsWith("nnnv:")
                ? new NeuralCradlePolicy(LoadShared(name.Substring(5)), false, name) { UseAdvisors = false }
                : new NeuralCradlePolicy(LoadShared(name.Substring(3)), false, name);
    }
}
