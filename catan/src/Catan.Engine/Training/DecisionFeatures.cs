using System.Collections.Generic;
using Catan.Core;

namespace Catan.Training
{
    /// <summary>
    /// One decision as the network sees it: the observation's non-zero features, the legal action ids, and the
    /// engine action behind each id. Built only from an Observation and the legal actions a policy is given.
    /// </summary>
    public sealed class DecisionFeatures
    {
        public int[] Idx = new int[1024];
        public float[] Val = new float[1024];
        public int Nnz;
        public int[] Legal = new int[ActionCodec.Count];
        public GameAction[] LegalActions = new GameAction[ActionCodec.Count];
        public int LegalCount;
        /// <summary>Action features, <see cref="ActionFeatures.Count"/> per legal action.</summary>
        public float[] Phi = new float[ActionCodec.Count * ActionFeatures.Count];
        private float[] _dense;
        private readonly ActionFeatures.Context _ctx = new ActionFeatures.Context();
        private AI.HeuristicPolicy[] _advisors;
        /// <summary>False: advisor-vote features stay zero (vote ablation); nothing else changes.</summary>
        public bool UseAdvisors = true;
        /// <summary>Index in the legal list of each advisor's choice at the last Build (-1 none or votes off).</summary>
        public readonly int[] AdvisorPick = new int[ActionFeatures.Advisors];

        /// <summary>Seeds the advisor heuristics for a new game (they keep small per-turn memories).</summary>
        public void Reset(int seat, int players, ulong seed)
        {
            EnsureAdvisors();
            for (int i = 0; i < _advisors.Length; i++) _advisors[i].Reset(seat, players, Rng.Mix(seed, 0xADu + (ulong)i));
        }

        private void EnsureAdvisors()
        {
            if (_advisors != null) return;
            _advisors = new AI.HeuristicPolicy[ActionFeatures.Advisors];
            for (int i = 0; i < _advisors.Length; i++) _advisors[i] = new AI.HeuristicPolicy(AI.HeuristicWeights.Preset(ActionFeatures.AdvisorNames[i]));
        }

        /// <param name="allowProposals">Whether catalogue trade proposals may be offered (caller enforces any per-turn cap).</param>
        public void Build(Observation obs, IReadOnlyList<GameAction> legal, bool allowProposals)
        {
            _dense = ObservationEncoder.Encode(obs, _dense);
            Nnz = 0;
            for (int i = 0; i < _dense.Length; i++)
            {
                float x = _dense[i];
                if (x == 0) continue;
                if (Nnz == Idx.Length) { System.Array.Resize(ref Idx, Nnz * 2); System.Array.Resize(ref Val, Nnz * 2); }
                Idx[Nnz] = i; Val[Nnz] = x; Nnz++;
            }

            LegalCount = 0;
            int me = obs.Me, n = obs.N;
            for (int i = 0; i < legal.Count; i++)
            {
                int id = ActionCodec.Encode(legal[i], me, n);
                if (id < 0) continue;
                Legal[LegalCount] = id; LegalActions[LegalCount] = legal[i]; LegalCount++;
            }
            if (allowProposals && obs.CanProposeTrade)
            {
                var hand = obs.Hand[me];
                for (int i = 0; i < ActionCodec.ProposalGive.Length; i++)
                {
                    int give = ActionCodec.ProposalGive[i];
                    bool ok = true;
                    for (int r = 0; r < Res.Count && ok; r++) if (hand[r] < Bundle.Count(give, r)) ok = false;
                    if (!ok) continue;
                    Legal[LegalCount] = ActionCodec.ProposeBase + i;
                    LegalActions[LegalCount] = new GameAction(ActionType.ProposeTrade, 0, 0, give, ActionCodec.ProposalGet[i]);
                    LegalCount++;
                }
            }

            int K = ActionFeatures.Count;
            System.Array.Clear(Phi, 0, LegalCount * K);
            if (LegalCount <= 1) return;   // nothing to choose: skip the feature work
            _ctx.Set(obs);
            for (int k = 0; k < LegalCount; k++) ActionFeatures.Compute(_ctx, LegalActions[k], Phi, k * K);
            for (int i = 0; i < AdvisorPick.Length; i++) AdvisorPick[i] = -1;
            if (!UseAdvisors) return;
            EnsureAdvisors();
            for (int i = 0; i < _advisors.Length; i++)
            {
                int k = IndexOf(_advisors[i].Choose(obs, legal, out _), me, n);
                AdvisorPick[i] = k;
                if (k >= 0) Phi[k * K + i] = 1;
            }
        }

        /// <summary>Index in the legal list of the given action, or -1.</summary>
        public int IndexOf(GameAction a, int me, int n)
        {
            int id = ActionCodec.Encode(a, me, n);
            if (id < 0) return -1;
            for (int k = 0; k < LegalCount; k++) if (Legal[k] == id) return k;
            return -1;
        }
    }

    /// <summary>A recorded decision for training.</summary>
    public sealed class DecisionSample
    {
        public int[] Idx; public float[] Val; public int[] Legal;
        public int[] PhiIdx; public float[] PhiVal;   // non-zero action features (index k*K + f)
        public int Chosen;          // index into Legal
        public float LogProb;       // log π_old(chosen)
        public float Value;         // V_old
        public float Advantage, Return;
        public int Seat;

        public static DecisionSample From(DecisionFeatures f, int chosen, int seat)
        {
            var s = new DecisionSample { Chosen = chosen, Seat = seat };
            s.Idx = new int[f.Nnz]; s.Val = new float[f.Nnz]; s.Legal = new int[f.LegalCount];
            System.Array.Copy(f.Idx, s.Idx, f.Nnz); System.Array.Copy(f.Val, s.Val, f.Nnz);
            System.Array.Copy(f.Legal, s.Legal, f.LegalCount);
            int total = f.LegalCount * ActionFeatures.Count, nz = 0;
            for (int i = 0; i < total; i++) if (f.Phi[i] != 0) nz++;
            s.PhiIdx = new int[nz]; s.PhiVal = new float[nz]; nz = 0;
            for (int i = 0; i < total; i++) if (f.Phi[i] != 0) { s.PhiIdx[nz] = i; s.PhiVal[nz] = f.Phi[i]; nz++; }
            return s;
        }

        /// <summary>Writes this sample's action features densely into <paramref name="phi"/>.</summary>
        public void ExpandPhi(float[] phi) => ExpandPhi(phi, ActionFeatures.Count);

        /// <summary>As <see cref="ExpandPhi(float[])"/> for a network with <paramref name="k"/> action features.</summary>
        public void ExpandPhi(float[] phi, int k)
        {
            System.Array.Clear(phi, 0, Legal.Length * k);
            for (int i = 0; i < PhiIdx.Length; i++) phi[PhiIdx[i]] = PhiVal[i];
        }
    }
}
