using System;
using System.Collections.Generic;
using Catan.Core;
using Catan.Training;
using Outbreak.Core;
using Outbreak.Training;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>
    /// Inputs of the combined network for one decision, built only from a <see cref="CombinedObservation"/> (so
    /// other players' development cards and both games' deck orders never reach it) and the legal actions.
    ///
    /// Observation (sparse): the CATAN encoder, the Outbreak encoder (Outbreak turns only), and a combined block:
    /// stage, the seat's tendency, per district its disease and whose buildings stand there, per player infection
    /// losses and points, and the cure gate.
    /// Actions: CATAN catalogue ids, then Outbreak ids, then one id per medical Knight target (city x strain).
    /// Per-action features: the CATAN features, the Outbreak features, and a combined block with the four tendency
    /// AIs' votes (advisors) and the disease facts of the action's district.
    /// </summary>
    public sealed class CDecision
    {
        public static readonly int CatanSize = ObservationEncoder.Size;
        public static readonly int OutSize = ODecision.Size;
        public const int Districts = OB.Cards.Cities;
        public const int PerDistrict = 7, PerPlayer = 4;
        public static readonly int ExtraSize = 2 + 4 + Districts * PerDistrict + 6 * PerPlayer + 4 + 4 + 9 + 5 + 1 + 1;
        public static readonly int Size = CatanSize + OutSize + ExtraSize;

        public static readonly int CatanActions = ActionCodec.Count;
        public static readonly int KnightBase = ActionCodec.Count + OCodec.Count;
        public static readonly int Count = KnightBase + Districts * OB.Strain.Count;

        public const int KC = ActionFeatures.Count, KO = ODecision.K, KX = 12;
        public const int K = KC + KO + KX;
        public const int MaxLegal = 1100;

        public int[] Idx = new int[2048];
        public float[] Val = new float[2048];
        public int Nnz;
        public readonly int[] Legal = new int[MaxLegal];
        public readonly float[] Phi = new float[MaxLegal * K];
        public int LegalCount;
        public readonly List<CAction> LegalActions = new List<CAction>(MaxLegal);
        /// <summary>The seat's tendency (0-3, <see cref="Tendency.Names"/>): an input, so one network plays all four.</summary>
        public int TendencyIndex = 2;
        /// <summary>Votes of the four tendency AIs at the last Build (advisor features).</summary>
        public readonly CAction[] Votes = new CAction[4];
        public bool UseAdvisors = true;

        private readonly ODecision _o = new ODecision();
        private readonly ActionFeatures.Context _ctx = new ActionFeatures.Context();
        private float[] _dense;
        private readonly CombinedHeuristic[] _advisors = new CombinedHeuristic[4];
        private readonly List<OAction> _oLegal = new List<OAction>(256);
        private readonly List<GameAction> _cLegal = new List<GameAction>(256);
        private readonly bool[] _voted = new bool[4];
        private int _me;

        public CDecision()
        {
            for (int i = 0; i < 4; i++) _advisors[i] = new CombinedHeuristic(Tendency.Preset(Tendency.Names[i]));
        }

        public void Reset(int seat, int players, ulong seed)
        {
            _me = seat;
            _o.Reset(seat, players, Rng.Mix(seed, 0x0D));
            for (int i = 0; i < 4; i++) _advisors[i].Reset(seat, players, Rng.Mix(seed, 0xAD0UL + (ulong)i));
        }

        private void Add(int i, float v)
        {
            if (v == 0) return;
            if (Nnz == Idx.Length) { Array.Resize(ref Idx, Nnz * 2); Array.Resize(ref Val, Nnz * 2); }
            Idx[Nnz] = i; Val[Nnz] = v; Nnz++;
        }

        /// <param name="allowProposals">Offer catalogue trade proposals (the caller enforces its per-turn cap).</param>
        public void Build(CombinedObservation obs, IReadOnlyList<CAction> legal, bool allowProposals)
        {
            Nnz = 0;
            var c = obs.Catan;
            int me = obs.Me, n = obs.N;
            bool outbreak = obs.Stage == CStage.Outbreak;

            // ---- CATAN observation
            _dense = ObservationEncoder.Encode(c, _dense);
            for (int i = 0; i < _dense.Length; i++) Add(i, _dense[i]);

            // ---- Outbreak observation and actions (Outbreak turns): the Outbreak network's inputs, reused
            _oLegal.Clear();
            if (outbreak)
            {
                foreach (var a in legal) _oLegal.Add(a.O);
                _o.Build(obs.Outbreak, _oLegal);
                for (int i = 0; i < _o.Nnz; i++) Add(CatanSize + _o.Idx[i], _o.Val[i]);
            }

            // ---- combined block
            int x = CatanSize + OutSize;
            Add(x + (outbreak ? 1 : 0), 1); x += 2;
            Add(x + TendencyIndex, 1); x += 4;
            int leader = -1, lvp = -1;
            for (int p = 0; p < n; p++) if (p != me && obs.PublicVictoryPoints(p) > lvp) { lvp = obs.PublicVictoryPoints(p); leader = p; }
            var map = obs.Map;
            for (int d = 0; d < Districts; d++, x += PerDistrict)
            {
                int tot = obs.CubesOn(d), max = 0;
                for (int s = 0; s < OB.Strain.Count; s++) max = Math.Max(max, obs.Cubes(d, s));
                Add(x, tot / 6f);
                Add(x + 1, max == 3 ? 1 : 0);
                Add(x + 2, obs.Hospital(d) ? 1 : 0);
                float mine = 0, others = 0, lead = 0, pips = 0;
                foreach (int v in map.Vertices[d])
                {
                    int owner = c.VertexOwner[v];
                    if (owner < 0) continue;
                    float w = c.VertexCity[v] ? 2 : 1;
                    if (owner == me) mine += w; else { others += w; if (owner == leader) lead += w; }
                    foreach (int h in c.Topo.VertexHexes[v])
                        if (Res.Produces(c.Board.HexTerrain[h]) >= 0) pips += Board.Pips(c.Board.HexNumber[h]) * w;
                }
                Add(x + 3, mine / 4f);
                Add(x + 4, others / 4f);
                Add(x + 5, lead / 4f);
                Add(x + 6, pips / 30f);
            }
            for (int slot = 0; slot < 6; slot++, x += PerPlayer)
            {
                if (slot >= n) continue;
                int p = (me + slot) % n;
                Add(x, obs.LostToInfection(p) / 20f);
                Add(x + 1, (p == me ? obs.MyVictoryPoints : obs.PublicVictoryPoints(p)) / 10f);
                Add(x + 2, obs.OutbreakHandCount(p) / 7f);
                Add(x + 3, p == obs.TurnPlayer ? 1 : 0);
            }
            for (int s = 0; s < OB.Strain.Count; s++) Add(x + s, obs.Cured(s) ? 1 : 0); x += 4;
            for (int s = 0; s < OB.Strain.Count; s++) Add(x + s, obs.Supply(s) / 24f); x += 4;
            Add(x + Math.Min(obs.Outbreaks, 8), 1); x += 9;
            Add(x + Math.Max(0, Math.Min(4, obs.Config.CuresToWin - obs.CuredCount)), 1); x += 5;
            Add(x, (float)CombinedHeuristic.Danger(obs.Outbreak.Game)); x += 1;
            Add(x, Math.Min(obs.CatanTurn, 300) / 300f); x += 1;
            if (x != Size) throw new InvalidOperationException("Combined encoder layout drift: " + x);

            // ---- legal actions
            LegalActions.Clear();
            LegalCount = 0;
            if (outbreak)
            {
                for (int k = 0; k < _o.LegalCount && LegalCount < MaxLegal; k++)
                {
                    LegalActions.Add(CAction.Outbreak(_o.LegalActions[k]));
                    Legal[LegalCount++] = CatanActions + _o.Legal[k];
                }
            }
            else
            {
                _cLegal.Clear();
                foreach (var a in legal)
                {
                    if (LegalCount >= MaxLegal) break;
                    if (a.Kind == CKind.Catan)
                    {
                        int id = ActionCodec.Encode(a.C, me, n);
                        if (id < 0) continue;
                        _cLegal.Add(a.C);
                        LegalActions.Add(a); Legal[LegalCount++] = id;
                    }
                    else if (a.Kind == CKind.MedicalKnight)
                    {
                        LegalActions.Add(a); Legal[LegalCount++] = KnightBase + a.City * OB.Strain.Count + a.Strain;
                    }
                }
                if (allowProposals && c.CanProposeTrade)
                {
                    var hand = c.Hand[me];
                    for (int i = 0; i < ActionCodec.ProposalGive.Length && LegalCount < MaxLegal; i++)
                    {
                        int give = ActionCodec.ProposalGive[i];
                        bool ok = true;
                        for (int r = 0; r < Res.Count && ok; r++) if (hand[r] < Bundle.Count(give, r)) ok = false;
                        if (!ok) continue;
                        LegalActions.Add(CAction.Catan(new GameAction(CAT.ActionType.ProposeTrade, 0, 0, give, ActionCodec.ProposalGet[i])));
                        Legal[LegalCount++] = ActionCodec.ProposeBase + i;
                    }
                }
            }

            // ---- per-action features
            Array.Clear(Phi, 0, LegalCount * K);
            if (LegalCount <= 1) return;
            if (UseAdvisors)
                for (int i = 0; i < 4; i++) Votes[i] = _advisors[i].Choose(obs, legal, out _);
            if (!outbreak) _ctx.Set(c);
            for (int k = 0; k < LegalCount; k++)
            {
                var a = LegalActions[k];
                int f = k * K, e = f + KC + KO;
                if (a.Kind == CKind.Catan)
                {
                    Phi[f] = 1;
                    ActionFeatures.Compute(_ctx, a.C, Phi, f);
                    int v = a.C.Type == CAT.ActionType.PlaceSettlement || a.C.Type == CAT.ActionType.BuildCity ? a.C.Arg : -1;
                    if (v >= 0)
                    {
                        int d = map.DistrictOfVertex[v];
                        Phi[e + 8] = obs.CubesOn(d) / 6f;
                        Phi[e + 9] = obs.CubesOn(d) > 0 ? 1 : 0;
                    }
                    if (a.C.Type == CAT.ActionType.MoveRobber)
                    {
                        int inf = 0;
                        foreach (int hv in c.Topo.HexVertices[a.C.Arg]) if (c.VertexOwner[hv] >= 0 && obs.Infected(hv)) inf++;
                        Phi[e + 10] = inf / 3f;
                    }
                }
                else if (a.Kind == CKind.Outbreak)
                {
                    Array.Copy(_o.Phi, k * KO, Phi, f + KC, KO);
                    int t = Target(a.O, obs);
                    if (t >= 0) { Phi[e + 6] = Owners(obs, t, true); Phi[e + 7] = Owners(obs, t, false); }
                }
                else
                {
                    Phi[e + 4] = 1;
                    Phi[e + 5] = obs.Cubes(a.City, a.Strain) / 3f;
                    Phi[e + 6] = Owners(obs, a.City, true);
                    Phi[e + 7] = Owners(obs, a.City, false);
                    Phi[e + 8] = obs.CubesOn(a.City) / 6f;
                    Phi[e + 9] = obs.Cubes(a.City, a.Strain) == obs.CubesOn(a.City) ? 1 : 0;   // frees the district
                    Phi[e + 11] = obs.Cured(a.Strain) ? 1 : 0;
                }
                if (UseAdvisors) for (int i = 0; i < 4; i++) if (a.Equals(Votes[i])) Phi[e + i] = 1;
            }
        }

        private static float Owners(CombinedObservation obs, int city, bool mine)
        {
            var c = obs.Catan; float w = 0;
            foreach (int v in obs.Map.Vertices[city])
            {
                int o = c.VertexOwner[v];
                if (o < 0 || (o == obs.Me) != mine) continue;
                w += c.VertexCity[v] ? 2 : 1;
            }
            return w / 2f;
        }

        private static int Target(OAction a, CombinedObservation obs)
        {
            switch (a.Type)
            {
                case OB.ActionType.Move: case OB.ActionType.DirectFlight: case OB.ActionType.OpenFlight: case OB.ActionType.HospitalHop: return a.Arg;
                case OB.ActionType.CoordinatorMove: return a.Arg2;
                case OB.ActionType.Treat: case OB.ActionType.BuildHospital: return obs.Location(obs.Outbreak.Game.CurrentPlayer);
            }
            return -1;
        }

        public int IndexOf(CAction a)
        {
            for (int k = 0; k < LegalCount; k++) if (LegalActions[k].Equals(a)) return k;
            return -1;
        }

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
    /// Plays CATAN + Outbreak with a trained <see cref="PolicyNetwork"/> for one tendency (an input of the network).
    /// Sees only the <see cref="CombinedObservation"/> and the legal actions. Greedy unless Sample (training).
    /// Name: nn:path (pragmatic) or nn:path@tendency.
    /// </summary>
    public sealed class NeuralCombinedPolicy : ICombinedPolicy
    {
        public const string Magic = "CATAN-OUTBREAK";
        public readonly PolicyNetwork Net;
        public readonly bool Sample;
        public readonly int TendencyIndex;
        public int MaxProposalsPerTurn = 3;
        public List<DecisionSample> Recorder;
        private readonly string _name;
        private readonly CDecision _d = new CDecision();
        private readonly PolicyNetwork.Activations _act;
        private readonly float[] _probs = new float[CDecision.MaxLegal];
        private Rng _rng;
        private int _seat, _propKey = -1, _propCount;

        /// <param name="advisors">Whether the tendency AIs' votes are inputs (must match how the network was trained).</param>
        public NeuralCombinedPolicy(PolicyNetwork net, string tendency = "pragmatic", bool sample = false, string name = null, bool advisors = true)
        {
            int t = Array.IndexOf(Tendency.Names, tendency);
            if (t < 0) throw new ArgumentException("Unknown tendency " + tendency);
            Net = net; Sample = sample; TendencyIndex = t; _name = name ?? "nn@" + tendency;
            _d.TendencyIndex = t; _d.UseAdvisors = advisors;
            _act = new PolicyNetwork.Activations(net);
        }

        public string Name => _name;
        public void Reset(int seat, int players, ulong seed)
        {
            _seat = seat; _rng = new Rng(Rng.Mix(seed, 0x4E4EUL)); _propKey = -1; _propCount = 0;
            _d.Reset(seat, players, seed);
        }

        public static PolicyNetwork NewNetwork(ulong seed, int hidden = 256) => PolicyNetwork.Create(CDecision.Size, CDecision.Count, CDecision.K, seed, hidden, hidden);
        public static PolicyNetwork Load(string path) => PolicyNetwork.Load(path, CDecision.Size, CDecision.Count, CDecision.K);

        private float Score(CombinedObservation obs, IReadOnlyList<CAction> legal)
        {
            int key = obs.Catan.Turn * 2 + (obs.Catan.InPairedPhase ? 1 : 0);
            if (key != _propKey) { _propKey = key; _propCount = 0; }
            _d.Build(obs, legal, obs.Stage == CStage.Catan && _propCount < MaxProposalsPerTurn);
            return Net.Forward(_d.Idx, _d.Val, _d.Nnz, _d.Legal, _d.LegalCount, _d.Phi, _probs, _act);
        }

        public struct Suggestion { public CAction Action; public float Probability; }

        /// <summary>Top options for a person; returns the network's estimate of this seat's win chance.</summary>
        public float Suggest(CombinedObservation obs, IReadOnlyList<CAction> legal, int k, List<Suggestion> into)
        {
            into.Clear();
            float v = Score(obs, legal);
            var order = new List<int>();
            for (int i = 0; i < _d.LegalCount; i++) order.Add(i);
            order.Sort((a, b) => _probs[b] != _probs[a] ? _probs[b].CompareTo(_probs[a]) : a.CompareTo(b));
            for (int i = 0; i < order.Count && i < k; i++) into.Add(new Suggestion { Action = _d.LegalActions[order[i]], Probability = _probs[order[i]] });
            return Math.Max(0, Math.Min(1, v));
        }

        public CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            if (legal.Count == 1 && !(obs.Stage == CStage.Catan && obs.Catan.CanProposeTrade)) { explanation = null; return legal[0]; }
            float v = Score(obs, legal);
            int n = _d.LegalCount, pick = 0;
            if (n == 0) { explanation = null; return legal[0]; }
            if (Sample)
            {
                double u = _rng.NextDouble(), acc = 0; pick = n - 1;
                for (int k = 0; k < n; k++) { acc += _probs[k]; if (u < acc) { pick = k; break; } }
            }
            else for (int k = 1; k < n; k++) if (_probs[k] > _probs[pick]) pick = k;
            var a = _d.LegalActions[pick];
            if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.ProposeTrade) _propCount++;
            if (Recorder != null && n > 1)
            {
                var s = _d.Sample(pick, _seat);
                s.LogProb = (float)Math.Log(Math.Max(_probs[pick], 1e-12f));
                s.Value = v;
                Recorder.Add(s);
            }
            explanation = $"[network, {Tendency.Names[TendencyIndex]}] {_probs[pick] * 100:0}% on this; own win chance estimate {Math.Max(0, Math.Min(1, v)) * 100:0}%";
            return a;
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

        /// <summary>Creates "nn:path" or "nn:path@tendency"; null for other names.</summary>
        public static ICombinedPolicy TryCreate(string name)
        {
            if (!name.StartsWith("nn:")) return null;
            string spec = name.Substring(3), tendency = "pragmatic";
            int at = spec.LastIndexOf('@');
            if (at > 0) { tendency = spec.Substring(at + 1); spec = spec.Substring(0, at); }
            return new NeuralCombinedPolicy(LoadShared(spec), tendency, false, name);
        }
    }
}
