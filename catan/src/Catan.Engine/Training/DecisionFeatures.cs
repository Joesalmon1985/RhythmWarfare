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
        private float[] _dense;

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
            return s;
        }
    }
}
