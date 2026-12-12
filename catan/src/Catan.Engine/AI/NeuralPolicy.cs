using System;
using System.Collections.Generic;
using Catan.Core;
using Catan.Training;

namespace Catan.AI
{
    /// <summary>
    /// Plays with a trained <see cref="PolicyNetwork"/>. Sees only the Observation and legal actions, like every
    /// other policy. Its action features include what the three heuristic styles would do here (advisor votes),
    /// computed from that same Observation. Greedy by default (always the most likely legal action); Sample mode draws from the network's
    /// distribution with the seat's seeded RNG (used while training).
    /// </summary>
    public sealed class NeuralPolicy : IPolicy
    {
        public readonly PolicyNetwork Net;
        public readonly bool Sample;
        /// <summary>Self-imposed limit on domestic trade proposals per turn (a policy choice, not a rule).</summary>
        public int MaxProposalsPerTurn = 3;
        /// <summary>When set, every decision with more than one legal option is recorded (training).</summary>
        public List<DecisionSample> Recorder;
        /// <summary>False: advisor votes zeroed in the inputs (vote ablation).</summary>
        public bool UseAdvisors { get => _f.UseAdvisors; set => _f.UseAdvisors = value; }
        /// <summary>Decisions with 2+ options, and those where the choice differs from every advisor's (votes on only).</summary>
        public long Decisions, Deviations;
        /// <summary>Last decision: the features (legal list, advisor picks) and the chosen index.</summary>
        public DecisionFeatures LastFeatures => _f;
        public int LastPick { get; private set; } = -1;

        private readonly string _name;
        private readonly DecisionFeatures _f = new DecisionFeatures();
        private readonly PolicyNetwork.Activations _act;
        private readonly float[] _probs = new float[ActionCodec.Count];
        private Rng _rng;
        private int _seat, _propKey = -1, _propCount;

        public NeuralPolicy(PolicyNetwork net, bool sample = false, string name = "nn")
        {
            Net = net; Sample = sample; _name = name;
            _act = new PolicyNetwork.Activations(net);
        }

        public string Name => _name;

        public void Reset(int seat, int players, ulong seed)
        {
            _seat = seat; _rng = new Rng(seed); _propKey = -1; _propCount = 0;
            _f.Reset(seat, players, seed);
        }

        /// <summary>Scores every option for this decision; fills _probs and returns the value estimate.</summary>
        private float Score(Observation obs, IReadOnlyList<GameAction> legal)
        {
            int key = obs.Turn * 2 + (obs.InPairedPhase ? 1 : 0);
            if (key != _propKey) { _propKey = key; _propCount = 0; }
            _f.Build(obs, legal, _propCount < MaxProposalsPerTurn);
            return Net.Forward(_f.Idx, _f.Val, _f.Nnz, _f.Legal, _f.LegalCount, _f.Phi, _probs, _act);
        }

        /// <summary>One option the network suggests, with how likely it is to choose it.</summary>
        public struct Suggestion
        {
            public GameAction Action;
            public float Probability;
        }

        /// <summary>
        /// The network's top <paramref name="k"/> options for this decision, most likely first (advice for a person).
        /// Uses only the Observation, like Choose. Returns the network's estimate of this seat's win chance (0-1).
        /// Call <see cref="NoteChosen"/> with whatever is then played, so the per-turn proposal limit stays in step.
        /// </summary>
        public float Suggest(Observation obs, IReadOnlyList<GameAction> legal, int k, List<Suggestion> into)
        {
            into.Clear();
            float v = Score(obs, legal);
            int n = _f.LegalCount;
            var order = new List<int>(n);
            for (int i = 0; i < n; i++) order.Add(i);
            // Most likely first; ties keep the engine's order, so the advice is deterministic.
            order.Sort((a, b) => _probs[b] != _probs[a] ? _probs[b].CompareTo(_probs[a]) : a.CompareTo(b));
            for (int i = 0; i < n && i < k; i++)
                into.Add(new Suggestion { Action = _f.LegalActions[order[i]], Probability = _probs[order[i]] });
            return Math.Max(0, Math.Min(1, v));
        }

        /// <summary>Tell an advising network what its seat actually played (counts trade proposals per turn).</summary>
        public void NoteChosen(Observation obs, GameAction a)
        {
            int key = obs.Turn * 2 + (obs.InPairedPhase ? 1 : 0);
            if (key != _propKey) { _propKey = key; _propCount = 0; }
            if (a.Type == ActionType.ProposeTrade) _propCount++;
        }

        public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
        {
            float v = Score(obs, legal);
            int n = _f.LegalCount;

            int pick = 0;
            if (Sample)
            {
                double u = _rng.NextDouble(), acc = 0;
                pick = n - 1;
                for (int k = 0; k < n; k++) { acc += _probs[k]; if (u < acc) { pick = k; break; } }
            }
            else
            {
                for (int k = 1; k < n; k++) if (_probs[k] > _probs[pick]) pick = k;
            }

            LastPick = pick;
            if (n > 1)
            {
                Decisions++;
                bool any = false, votes = false;
                foreach (int k in _f.AdvisorPick) { if (k >= 0) votes = true; if (k == pick) any = true; }
                if (votes && !any) Deviations++;
            }
            if (Recorder != null && n > 1)
            {
                var s = DecisionSample.From(_f, pick, _seat);
                s.LogProb = (float)Math.Log(Math.Max(_probs[pick], 1e-12f));
                s.Value = v;
                Recorder.Add(s);
            }

            var a = _f.LegalActions[pick];
            if (a.Type == ActionType.ProposeTrade) _propCount++;
            explanation = n > 1
                ? $"{Describe(a)} (network {_probs[pick] * 100:0}% on this; estimates its win chance at {Math.Max(0, Math.Min(1, v)) * 100:0}%)"
                : null;
            return a;
        }

        private static string Describe(GameAction a)
        {
            switch (a.Type)
            {
                case ActionType.StealFrom: return "steals from {p" + a.Arg + "}";
                case ActionType.ConfirmTrade: return "trades with {p" + a.Arg + "}";
                case ActionType.ProposeTrade: return $"offers {Bundle.ToText(a.Give)} for {Bundle.ToText(a.Get)}";
                case ActionType.PlaceSettlement: return "builds a settlement";
                case ActionType.BuildCity: return "builds a city";
                case ActionType.PlaceRoad: return "builds a road";
                case ActionType.BuyDevCard: return "buys a development card";
                case ActionType.MaritimeTrade: return $"trades {Res.Names[a.Arg]} for {Res.Names[a.Arg2]} with the supply";
                case ActionType.MoveRobber: return "moves the robber";
                case ActionType.EndTurn: return "ends the turn";
                case ActionType.RollDice: return "rolls";
                case ActionType.AcceptTrade: return "accepts the offer";
                case ActionType.RejectTrade: return "rejects the offer";
                case ActionType.CancelTrade: return "withdraws the offer";
                default: return a.ToString();
            }
        }

        // One loaded network per file, shared by every seat that uses it (read-only during play).
        private static readonly Dictionary<string, PolicyNetwork> Cache = new Dictionary<string, PolicyNetwork>();

        public static PolicyNetwork LoadShared(string path)
        {
            lock (Cache)
            {
                string full = System.IO.Path.GetFullPath(path);
                if (!Cache.TryGetValue(full, out var net)) { net = PolicyNetwork.Load(full); Cache[full] = net; }
                return net;
            }
        }
    }
}
