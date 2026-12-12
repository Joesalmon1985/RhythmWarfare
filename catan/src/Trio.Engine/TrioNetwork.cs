using System;
using System.Collections.Generic;
using Catan.Core;
using Catan.Training;
using CatanOutbreak;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;
using XDecision = CatanOutbreak.CDecision;
using DDecision = Cradle.Training.CDecision;
using DCodec = Cradle.Training.CCodec;

namespace Trio
{
    /// <summary>
    /// Action ids of the trio network (docs/trio/NETWORK.md). One id space for the four decision kinds:
    /// CATAN + Outbreak ids (the combined network's ids), Cradle card ids (action type × card name, plus Skip; the
    /// Cradle network's ids), Cradle leader ids (leader id × {pick, recruit, stage, sell}), science-cure ids (strain)
    /// and industry-allocation ids (the CATAN resource that receives most either/or units).
    /// </summary>
    public static class TrioCodec
    {
        public static readonly int CombinedBase = 0;
        public static readonly int CradleBase = XDecision.Count;
        public static readonly int Leaders = CR.Catalogue.Standard.Leaders.Count;
        public static readonly int LeaderBase = CradleBase + DCodec.Count;
        public static readonly int CureBase = LeaderBase + Leaders * 4;
        public static readonly int AllocBase = CureBase + OB.Strain.Count;
        public static readonly int Count = AllocBase + Industry.Resources;

        /// <summary>Id of a Cradle action: leader actions get their own ids (leader × kind), card actions the Cradle codec's.</summary>
        public static int Cradle(CR.CAction a)
        {
            if (a.IsLeader)
            {
                int l = a.Card < 0 ? 0 : a.Card >= Leaders ? Leaders - 1 : a.Card;
                return LeaderBase + l * 4 + ((int)a.Type - (int)CR.ActionType.LeaderPick);
            }
            return CradleBase + DCodec.Id(a);
        }

        public static int Cure(int strain) => CureBase + strain;

        /// <summary>Allocation id: the resource with the most either/or units in the code (ties: the first).</summary>
        public static int Allocate(int code)
        {
            int best = 0;
            for (int r = 1; r < Industry.Resources; r++) if (Industry.Alloc(code, r) > Industry.Alloc(code, best)) best = r;
            return AllocBase + best;
        }
    }

    /// <summary>
    /// Inputs of the trio network for one decision, built only from the deciding seat's <see cref="TrioObservation"/>
    /// and the legal actions (so other players' hands, Cradle choices of this round, other seats' leader reserves, deck
    /// orders and future dice never reach it).
    ///
    /// Inputs (sparse): [combined block] the CATAN + Outbreak encoder (<see cref="XDecision"/>, every decision; for
    /// non-CATAN decisions it encodes the board with no legal actions) · [Cradle block] the Cradle encoder
    /// (<see cref="DDecision"/>, Cradle decisions only) · [leader block] own leader hand, reserve and passed hand, each
    /// city's recruited leaders, reserve counts, own leader abilities (Cradle decisions only) · [trio block] the deciding
    /// stage, match turn, CATAN games and wins, cures, Cradle era/round, and per seat science symbols, sets and sets used,
    /// industry symbols per CATAN resource, industry cards (every decision).
    /// Per-action features: the combined network's features (CATAN + Outbreak actions, with the four tendency AIs'
    /// votes), the Cradle network's 40 features (Cradle actions, with the six Cradle styles' votes), and a trio block:
    /// the four trio tendency AIs' votes (Cradle, cure, allocation), industry and science effects of a card, rival
    /// effects, leader facts, cure facts, allocation facts. With <see cref="UseAdvisors"/> off every vote is zero.
    /// </summary>
    public sealed class TrioDecision
    {
        public static readonly int XSize = XDecision.Size;
        public static readonly int DSize = DDecision.Size;
        public const int Slots = 6;
        public static readonly int L = TrioCodec.Leaders;
        public static readonly int LSize = L * 3 + Slots * L + Slots + 7;
        public const int Stages = 8, PerSeat = 17;
        // ... + match rules v3 flag + cities in outbreak (48)
        public static readonly int TSize = Stages + 1 + 3 + 1 + 2 + 5 + 1 + 4 + 7 + 1 + Slots * PerSeat + 5 + 5 + 1 + OB.Cards.Cities + 1;
        public static readonly int Size = XSize + DSize + LSize + TSize;
        public static readonly int XOff = 0, DOff = XSize, LOff = XSize + DSize, TOff = XSize + DSize + LSize;

        public const int KX = XDecision.K, KD = DDecision.K, KT = 35;
        public const int K = KX + KD + KT;
        public const int MaxLegal = XDecision.MaxLegal;
        public static int Count => TrioCodec.Count;

        public int[] Idx = new int[4096];
        public float[] Val = new float[4096];
        public int Nnz;
        public readonly int[] Legal = new int[MaxLegal];
        public readonly float[] Phi = new float[MaxLegal * K];
        public int LegalCount;
        public readonly List<TAction> LegalActions = new List<TAction>(MaxLegal);
        /// <summary>The seat's tendency (0-3, <see cref="Tendency.Names"/>): an input, so one network plays all four.</summary>
        public int TendencyIndex = 2;
        /// <summary>Whether the tendency AIs' (and Cradle styles') votes are action features; off = zeroed.</summary>
        public bool UseAdvisors = true;
        /// <summary>The deciding stage (one-hot index of the trio block) at the last Build.</summary>
        public int StageIndex { get; private set; }

        private readonly XDecision _x = new XDecision();
        private readonly DDecision _dd = new DDecision();
        private readonly TrioHeuristic[] _advisors = new TrioHeuristic[4];
        private readonly List<CAction> _cl = new List<CAction>(512);
        private readonly List<CR.CAction> _dl = new List<CR.CAction>(256);
        private readonly int[] _vote = new int[4];
        private static readonly OB.Network Net = OB.Network.World;

        public TrioDecision()
        {
            for (int i = 0; i < 4; i++) _advisors[i] = TrioHeuristic.TryCreate(Tendency.Names[i]);
        }

        public void Reset(int seat, int players, ulong seed)
        {
            _x.Reset(seat, players, seed);
            for (int i = 0; i < 4; i++) _advisors[i].Reset(seat, players, Rng.Mix(seed, 0x7A1D0UL + (ulong)i));
        }

        private void Add(int i, float v)
        {
            if (v == 0) return;
            if (Nnz == Idx.Length) { Array.Resize(ref Idx, Nnz * 2); Array.Resize(ref Val, Nnz * 2); }
            Idx[Nnz] = i; Val[Nnz] = v; Nnz++;
        }

        /// <summary>Stage index: 0 CATAN, 1 Outbreak, 2 Cradle card choice, 3 discard-pile build, 4 leader draft,
        /// 5 leader play, 6 science cure, 7 allocation.</summary>
        public static int StageOf(TrioObservation obs)
        {
            switch (obs.Stage)
            {
                case TStage.Combined: return obs.Combined.Stage == CStage.Outbreak ? 1 : 0;
                case TStage.Cradle:
                    switch (obs.Cradle.Phase)
                    {
                        case CR.Phase.DiscardBuild: return 3;
                        case CR.Phase.LeaderDraft: return 4;
                        case CR.Phase.LeaderPlay: return 5;
                        default: return 2;
                    }
                case TStage.Cure: return 6;
                default: return 7;
            }
        }

        /// <param name="allowProposals">Offer catalogue trade proposals in CATAN (the caller enforces its per-turn cap).</param>
        public void Build(TrioObservation obs, IReadOnlyList<TAction> legal, bool allowProposals)
        {
            Nnz = 0;
            int me = obs.Me, n = obs.N;
            var stage = obs.Stage;
            StageIndex = StageOf(obs);

            // ---- combined block (every decision; legal CATAN + Outbreak actions only in that stage)
            _cl.Clear();
            if (stage == TStage.Combined) foreach (var a in legal) _cl.Add(a.C);
            _x.TendencyIndex = TendencyIndex; _x.UseAdvisors = UseAdvisors;
            _x.Build(obs.Combined, _cl, stage == TStage.Combined && allowProposals);
            for (int i = 0; i < _x.Nnz; i++) Add(XOff + _x.Idx[i], _x.Val[i]);

            // ---- Cradle and leader blocks (Cradle decisions only: the Cradle observation is a copy of every city)
            CR.CradleObservation co = null;
            if (stage == TStage.Cradle)
            {
                co = obs.Cradle;
                _dl.Clear(); foreach (var a in legal) _dl.Add(a.D);
                _dd.Build(co, _dl);
                for (int i = 0; i < _dd.Nnz; i++) Add(DOff + _dd.Idx[i], _dd.Val[i]);
                LeaderBlock(co);
            }

            // ---- trio block
            TrioBlock(obs);

            // ---- legal actions, ids and features
            LegalActions.Clear();
            LegalCount = 0;
            switch (stage)
            {
                case TStage.Combined:
                    for (int k = 0; k < _x.LegalCount && LegalCount < MaxLegal; k++)
                    {
                        LegalActions.Add(TAction.Combined(_x.LegalActions[k]));
                        Legal[LegalCount++] = TrioCodec.CombinedBase + _x.Legal[k];
                    }
                    break;
                case TStage.Cradle:
                    for (int k = 0; k < _dd.LegalCount && LegalCount < MaxLegal; k++)
                    {
                        LegalActions.Add(TAction.Cradle(_dd.LegalActions[k]));
                        Legal[LegalCount++] = TrioCodec.Cradle(_dd.LegalActions[k]);
                    }
                    break;
                case TStage.Cure:
                    foreach (var a in legal) if (LegalCount < MaxLegal) { LegalActions.Add(a); Legal[LegalCount++] = TrioCodec.Cure(a.Arg); }
                    break;
                case TStage.Industry:
                    foreach (var a in legal) if (LegalCount < MaxLegal) { LegalActions.Add(a); Legal[LegalCount++] = TrioCodec.Allocate(a.Arg); }
                    break;
            }
            Array.Clear(Phi, 0, LegalCount * K);
            if (LegalCount <= 1) return;

            switch (stage)
            {
                case TStage.Combined:
                    // XDecision zeroes its own votes when UseAdvisors is off.
                    for (int k = 0; k < LegalCount; k++) Array.Copy(_x.Phi, k * KX, Phi, k * K, KX);
                    break;
                case TStage.Cradle:
                    for (int k = 0; k < LegalCount; k++)
                    {
                        int f = k * K + KX;
                        Array.Copy(_dd.Phi, k * KD, Phi, f, KD);
                        if (!UseAdvisors) for (int i = 1; i <= 6; i++) Phi[f + i] = 0;   // the six Cradle styles' votes
                    }
                    CradleFeatures(obs, co);
                    break;
                case TStage.Cure: CureFeatures(obs); break;
                case TStage.Industry: AllocationFeatures(obs); break;
            }

            // ---- trio advisor votes (Cradle, cure, allocation): the four trio tendency AIs
            if (UseAdvisors && stage != TStage.Combined)
            {
                for (int i = 0; i < 4; i++)
                {
                    var v = _advisors[i].Choose(obs, legal, out _);
                    _vote[i] = IndexOf(v);
                    if (_vote[i] >= 0) Phi[_vote[i] * K + KX + KD + i] = 1;
                }
            }
        }

        private void LeaderBlock(CR.CradleObservation co)
        {
            int o = LOff, me = co.Me, n = co.N;
            foreach (int l in co.LeaderHand) if (l >= 0 && l < L) Add(o + l, 1);
            o += L;
            foreach (int l in co.LeaderReserve) if (l >= 0 && l < L) Add(o + l, 1);
            o += L;
            foreach (int l in co.LeaderPassed) if (l >= 0 && l < L) Add(o + l, 1);
            o += L;
            for (int slot = 0; slot < Slots; slot++, o += L)
            {
                if (slot >= n) continue;
                foreach (int l in co.Cities[(me + slot) % n].Leaders) if (l >= 0 && l < L) Add(o + l, 1);
            }
            for (int slot = 0; slot < Slots; slot++)
                if (slot < n) Add(o + slot, co.LeaderReserveCounts[(me + slot) % n] / 4f);
            o += Slots;
            var c = co.MyCity;
            int cheap = 0; for (int b = 0; b < 8; b++) if ((c.CheapMask >> b & 1) != 0) cheap++;
            Add(o, cheap / 3f); Add(o + 1, c.Toll / 2f); Add(o + 2, c.ChainCoins / 2f); Add(o + 3, c.StageCoins / 2f);
            Add(o + 4, c.SellPlus / 2f); Add(o + 5, c.LeaderDiscount / 2f); Add(o + 6, co.Leaders ? 1 : 0);
            o += 7;
            if (o != TOff) throw new InvalidOperationException("Trio leader block layout drift: " + o);
        }

        private void TrioBlock(TrioObservation obs)
        {
            int o = TOff, me = obs.Me, n = obs.N;
            var cfg = obs.Config;
            Add(o + StageIndex, 1); o += Stages;
            Add(o, obs.MatchRules ? 1 : 0); o += 1;
            if (obs.MatchRules) Add(o + Math.Max(0, Math.Min(2, obs.CatanGamesStarted - 1)), 1);
            o += 3;
            Add(o, obs.MatchRules && obs.CatanGamesStarted >= cfg.CatanGames ? 1 : 0); o += 1;
            Add(o, Math.Min(obs.MatchTurn, 200) / 150f); Add(o + 1, Math.Min(obs.PrimaryTurns, 200) / 150f); o += 2;
            Add(o + Math.Max(0, Math.Min(4, obs.CuredCount)), 1); o += 5;
            Add(o, obs.ScienceCures / 4f); o += 1;
            if (obs.CradleOver) Add(o + 3, 1); else Add(o + Math.Max(0, Math.Min(2, obs.Era - 1)), 1);
            o += 4;
            if (!obs.CradleOver) Add(o + Math.Max(0, Math.Min(6, obs.Round - 1)), 1);
            o += 7;
            Add(o, obs.DraftRoundsLeft / 18f); o += 1;
            var one = new double[Industry.Resources];
            for (int r = 0; r < one.Length; r++) one[r] = 1;
            for (int slot = 0; slot < Slots; slot++, o += PerSeat)
            {
                if (slot >= n) continue;
                int p = (me + slot) % n;
                Add(o, 1);
                for (int s = 0; s < 3; s++) Add(o + 1 + s, obs.Science(p, s) / 4f);
                Add(o + 4, obs.EstablishedSets(p) / 3f);
                Add(o + 5, obs.SetsUsed(p) / 3f);
                var sym = obs.IndustrySymbols(p);
                for (int r = 0; r < Industry.Resources; r++) Add(o + 6 + r, sym.Fixed[r] / 3f);
                Add(o + 11, sym.Choice.Count / 3f);
                Add(o + 12, (float)(TrioHeuristic.WeightedExpected(sym, one, cfg, out _) / 5));
                Add(o + 13, obs.IndustryCards(p) / 40f);
                Add(o + 14, obs.MatchRules ? obs.CatanWins(p) / 3f : 0);
                Add(o + 15, p == obs.TurnPlayer ? 1 : 0);
                Add(o + 16, obs.ShieldBonus(p) / 2f);   // extra Outbreak actions from shields (match rules v3)
            }
            var pips = Pips(obs, me);
            for (int r = 0; r < Industry.Resources; r++) Add(o + r, (float)(pips[r] / 15)); o += 5;
            for (int r = 0; r < Industry.Resources; r++) Add(o + r, obs.Bank(r) / 19f); o += 5;
            Add(o, 1); o += 1;   // bias
            Add(o, obs.ShieldActions ? 1 : 0); o += 1;
            for (int city = 0; city < OB.Cards.Cities; city++) if (obs.Combined.InOutbreak(city)) Add(o + city, 1);
            o += OB.Cards.Cities;
            if (o != Size) throw new InvalidOperationException("Trio encoder layout drift: " + o);
        }

        /// <summary>Dice pips per CATAN resource from a seat's uninfected buildings not under the robber (public board).</summary>
        public static double[] Pips(TrioObservation obs, int seat)
        {
            var c = obs.Combined.Catan;
            var pips = new double[Industry.Resources];
            for (int v = 0; v < c.Topo.VertexCount; v++)
            {
                if (c.VertexOwner[v] != seat || obs.Combined.Infected(v)) continue;
                foreach (int h in c.Topo.VertexHexes[v])
                {
                    int r = CAT.Res.Produces(c.Board.HexTerrain[h]);
                    if (r >= 0 && h != c.RobberHex && !obs.Combined.HexBlocked(h)) pips[r] += Board.Pips(c.Board.HexNumber[h]) * (c.VertexCity[v] ? 2 : 1);
                }
            }
            return pips;
        }

        private static double[] Need(double[] pips)
        {
            var need = new double[pips.Length];
            for (int r = 0; r < need.Length; r++) need[r] = 1 + 1.0 / (1 + pips[r] / 3.0);
            return need;
        }

        private const int TV = KX + KD;   // start of the trio feature block

        private void CradleFeatures(TrioObservation obs, CR.CradleObservation co)
        {
            var cfg = obs.Config;
            var mine = co.MyCity;
            int me = obs.Me;
            var one = new double[Industry.Resources];
            for (int r = 0; r < one.Length; r++) one[r] = 1;
            var need = Need(Pips(obs, me));
            double eBefore = TrioHeuristic.WeightedExpected(Industry.Count(mine, cfg, obs.Map), one, cfg, out _);
            double wBefore = TrioHeuristic.WeightedExpected(Industry.Count(mine, cfg, obs.Map), need, cfg, out _);
            int next = co.Era == 2 ? co.Right(me) : co.Left(me);
            bool passes = co.Round < CR.CradleGame.Rounds && co.Phase == CR.Phase.Choose;
            var nextCity = co.Cities[next];
            double nextE = TrioHeuristic.WeightedExpected(Industry.Count(nextCity, cfg, obs.Map), one, cfg, out _);
            for (int k = 0; k < LegalCount; k++)
            {
                var a = LegalActions[k].D;
                int f = k * K + TV;
                Phi[f + 4] = 1;
                if (a.IsLeader)
                {
                    Phi[f + 5] = 1;
                    if (a.Card >= 0 && a.Card < co.Cat.Leaders.Count)
                    {
                        var l = co.Cat.Leaders[a.Card];
                        Phi[f + 14] = mine.LeaderCost(l) / 7f;
                        Phi[f + 15] = l.E.Points / 8f;
                        Phi[f + 16] = l.E.Shields / 3f;
                        if (a.Type == CR.ActionType.Recruit) Phi[f + 34] = TrioHeuristic.ExtraActions(cfg, mine.Shields, l.E.Shields) / 2f;
                        Phi[f + 17] = l.E.Science != CR.Sci.None ? 1 : 0;
                        Phi[f + 18] = l.E.Coins / 6f;
                        Phi[f + 19] = l.E.HasLeaderOnly ? 1 : 0;
                        Phi[f + 20] = l.E.EndPer.Count > 0 ? 1 : 0;
                        if (a.Type == CR.ActionType.Recruit || a.Type == CR.ActionType.LeaderPick)
                        {
                            Phi[f + 10] = (float)TrioHeuristic.ScienceProgress(mine.Science, l.E.Science, out bool c1);
                            Phi[f + 11] = c1 ? 1 : 0;
                        }
                    }
                    if (a.Type == CR.ActionType.LeaderStage && mine.NextStage != null)
                    {
                        Phi[f + 10] = (float)TrioHeuristic.ScienceProgress(mine.Science, mine.NextStage.E.Science, out bool c2);
                        Phi[f + 11] = c2 ? 1 : 0;
                    }
                    continue;
                }
                var card = a.Card >= 0 && a.Card < co.Cat.Cards.Count ? co.Cat[a.Card] : null;
                bool builds = a.Type == CR.ActionType.Build || a.Type == CR.ActionType.BuildFree || a.Type == CR.ActionType.DiscardBuild;
                if (builds && card != null)
                {
                    var after = mine.Clone(); after.AddCard(card);
                    var sa = Industry.Count(after, cfg, obs.Map);
                    if (cfg.Industry)
                    {
                        Phi[f + 8] = (float)(2 * (TrioHeuristic.WeightedExpected(sa, one, cfg, out _) - eBefore));
                        Phi[f + 9] = (float)(TrioHeuristic.WeightedExpected(sa, need, cfg, out _) - wBefore);
                    }
                    Phi[f + 10] = (float)TrioHeuristic.ScienceProgress(mine.Science, card.E.Science, out bool c3);
                    Phi[f + 11] = c3 ? 1 : 0;
                    Phi[f + 34] = TrioHeuristic.ExtraActions(cfg, mine.Shields, card.E.Shields) / 2f;   // Outbreak actions
                }
                else if (a.Type == CR.ActionType.Stage && mine.NextStage != null)
                {
                    Phi[f + 10] = (float)TrioHeuristic.ScienceProgress(mine.Science, mine.NextStage.E.Science, out bool c4);
                    Phi[f + 11] = c4 ? 1 : 0;
                    Phi[f + 34] = TrioHeuristic.ExtraActions(cfg, mine.Shields, mine.NextStage.E.Shields) / 2f;
                }
                // The card leaves the hand the next seat receives.
                if (passes && card != null && a.Type != CR.ActionType.DiscardBuild && !nextCity.HasName[card.NameId])
                {
                    if (cfg.Industry && (card.Colour == CR.Colour.Raw || card.Colour == CR.Colour.Crafted))
                    {
                        var rc = nextCity.Clone(); rc.AddCard(card);
                        Phi[f + 12] = (float)(2 * (TrioHeuristic.WeightedExpected(Industry.Count(rc, cfg, obs.Map), one, cfg, out _) - nextE));
                    }
                    TrioHeuristic.ScienceProgress(nextCity.Science, card.E.Science, out bool c5);
                    Phi[f + 13] = c5 ? 1 : 0;
                }
            }
        }

        private void CureFeatures(TrioObservation obs)
        {
            var c = obs.Combined;
            var cat = c.Catan;
            var mineIn = new double[OB.Cards.Cities];
            for (int v = 0; v < cat.Topo.VertexCount; v++)
                if (cat.VertexOwner[v] == obs.Me) mineIn[c.Map.DistrictOfVertex[v]] += cat.VertexCity[v] ? 2 : 1;
            var o = c.Outbreak.Game;   // a copy with hidden orders re-randomised; only hands (public) are read
            for (int k = 0; k < LegalCount; k++)
            {
                int s = LegalActions[k].Arg, f = k * K + TV;
                double onBoard = 0, threes = 0, mine = 0, held = 0, total = 0;
                for (int city = 0; city < OB.Cards.Cities; city++)
                {
                    int q = c.Cubes(city, s);
                    onBoard += q;
                    if (q == 3) threes++;
                    if (q > 0) mine += mineIn[city];
                }
                for (int p = 0; p < obs.N; p++)
                {
                    int h = 0;
                    foreach (int card in o.Hand[p]) if (card < OB.Cards.Cities && Net.Region[card] == s) h++;
                    held = Math.Max(held, h); total += h;
                }
                Phi[f + 6] = 1;
                Phi[f + 21] = (float)(onBoard / 24);
                Phi[f + 22] = (float)(threes / 4);
                Phi[f + 23] = (float)(mine / 6);
                Phi[f + 24] = onBoard == 0 ? 1 : 0;
                Phi[f + 25] = (float)(held / 5);
                Phi[f + 33] = (float)(total / 10);
            }
        }

        private void AllocationFeatures(TrioObservation obs)
        {
            var need = Need(Pips(obs, obs.Me));
            var hand = obs.Combined.Catan.Hand[obs.Me];
            for (int r = 0; r < need.Length; r++) if (hand[r] == 0) need[r] += 0.5;
            var sym = obs.IndustrySymbols(obs.Me);
            var value = new double[LegalCount];
            double best = double.NegativeInfinity;
            for (int k = 0; k < LegalCount; k++)
            {
                int code = LegalActions[k].Arg;
                double v = 0, e = 0;
                for (int r = 0; r < Industry.Resources; r++)
                {
                    double pr = obs.Config.SuccessChance(sym.Fixed[r] + Industry.Alloc(code, r));
                    v += need[r] * pr; e += pr;
                    Phi[k * K + TV + 27 + r] = Industry.Alloc(code, r) / 3f;
                }
                value[k] = v; best = Math.Max(best, v);
                Phi[k * K + TV + 7] = 1;
                Phi[k * K + TV + 32] = (float)(e / 5);
            }
            for (int k = 0; k < LegalCount; k++) Phi[k * K + TV + 26] = (float)(value[k] - best);
        }

        public int IndexOf(TAction a)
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
    /// Plays the three-game match with a trained <see cref="PolicyNetwork"/> (trio layout). Sees only the
    /// <see cref="TrioObservation"/> and the legal actions. Greedy unless <see cref="Sample"/>. One network plays all four
    /// tendencies (an input). Name: "nn:path" or "trionn:path", optionally "@tendency" (default pragmatic) and the
    /// options "#noadv" (advisor votes zeroed) and "#sample" (draw from the network's distribution).
    /// </summary>
    public sealed class NeuralTrioPolicy : ITrioPolicy
    {
        public readonly PolicyNetwork Net;
        public readonly bool Sample;
        public readonly int TendencyIndex;
        public int MaxProposalsPerTurn = 3;
        public List<DecisionSample> Recorder;
        /// <summary>Decisions scored by the network (statistics).</summary>
        public long Decisions;
        /// <summary>The last <see cref="Choose"/>'s options with the network's probability, best first (empty when the
        /// choice was forced), and its survival estimate: advice and the guided seat read these.</summary>
        public readonly List<(TAction Action, float P)> LastRanking = new List<(TAction, float)>();
        public float LastValue;
        private readonly string _name;
        private readonly TrioDecision _d = new TrioDecision();
        private readonly PolicyNetwork.Activations _act;
        private readonly float[] _probs = new float[TrioDecision.MaxLegal];
        private Rng _rng;
        private int _seat, _propKey = -1, _propCount;

        public NeuralTrioPolicy(PolicyNetwork net, string tendency = "pragmatic", bool sample = false, string name = null, bool advisors = true)
        {
            int t = Array.IndexOf(Tendency.Names, tendency);
            if (t < 0) throw new ArgumentException("Unknown tendency " + tendency);
            Net = net; Sample = sample; TendencyIndex = t; _name = name ?? "trionn@" + tendency;
            _d.TendencyIndex = t; _d.UseAdvisors = advisors;
            _act = new PolicyNetwork.Activations(net);
        }

        public string Name => _name;
        public bool UseAdvisors => _d.UseAdvisors;

        public void Reset(int seat, int players, ulong seed)
        {
            _seat = seat; _rng = new Rng(Rng.Mix(seed, 0x4E4E7UL)); _propKey = -1; _propCount = 0;
            _d.Reset(seat, players, seed);
        }

        public static PolicyNetwork NewNetwork(ulong seed, int hidden = 256) => PolicyNetwork.Create(TrioDecision.Size, TrioDecision.Count, TrioDecision.K, seed, hidden, hidden);
        public static PolicyNetwork Load(string path) => PolicyNetwork.Load(path, TrioDecision.Size, TrioDecision.Count, TrioDecision.K);

        public TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            LastRanking.Clear(); LastValue = float.NaN;
            bool catan = obs.Stage == TStage.Combined && obs.Combined.Stage == CStage.Catan;
            if (legal.Count == 1 && !(catan && obs.Combined.Catan.CanProposeTrade)) { explanation = null; return legal[0]; }
            int key = obs.MatchTurn * 2 + (catan && obs.Combined.Catan.InPairedPhase ? 1 : 0);
            if (key != _propKey) { _propKey = key; _propCount = 0; }
            _d.Build(obs, legal, catan && _propCount < MaxProposalsPerTurn);
            int n = _d.LegalCount, pick = 0;
            if (n == 0) { explanation = null; return legal[0]; }
            if (n == 1) { explanation = null; return _d.LegalActions[0]; }
            float v = Net.Forward(_d.Idx, _d.Val, _d.Nnz, _d.Legal, n, _d.Phi, _probs, _act);
            Decisions++;
            LastValue = v;
            for (int k = 0; k < n; k++) LastRanking.Add((_d.LegalActions[k], _probs[k]));
            LastRanking.Sort((x, y) => y.P.CompareTo(x.P));
            if (Sample)
            {
                double u = _rng.NextDouble(), acc = 0; pick = n - 1;
                for (int k = 0; k < n; k++) { acc += _probs[k]; if (u < acc) { pick = k; break; } }
            }
            else for (int k = 1; k < n; k++) if (_probs[k] > _probs[pick]) pick = k;
            var a = _d.LegalActions[pick];
            if (a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.ProposeTrade) _propCount++;
            if (Recorder != null)
            {
                var s = _d.Sample(pick, _seat);
                s.LogProb = (float)Math.Log(Math.Max(_probs[pick], 1e-12f));
                s.Value = v;
                Recorder.Add(s);
            }
            explanation = $"[trio network, {Tendency.Names[TendencyIndex]}] {_probs[pick] * 100:0}% on this; survival estimate {Math.Max(0, Math.Min(1, v)) * 100:0}%";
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

        /// <summary>"nn:path[@tendency][#noadv][#sample]" or the same with "trionn:"; null for other names.</summary>
        public static ITrioPolicy TryCreate(string name)
        {
            string s = name.Trim();
            string spec = s.StartsWith("trionn:") ? s.Substring(7) : s.StartsWith("nn:") ? s.Substring(3) : null;
            if (spec == null) return null;
            bool advisors = true, sample = false;
            int hash = spec.IndexOf('#');
            if (hash >= 0)
            {
                foreach (var opt in spec.Substring(hash + 1).Split('#'))
                {
                    if (opt == "noadv") advisors = false;
                    else if (opt == "sample") sample = true;
                    else if (opt.Length > 0) throw new ArgumentException("Unknown trio network option #" + opt);
                }
                spec = spec.Substring(0, hash);
            }
            string tendency = "pragmatic";
            int at = spec.LastIndexOf('@');
            if (at > 0) { tendency = spec.Substring(at + 1); spec = spec.Substring(0, at); }
            return new NeuralTrioPolicy(LoadShared(spec), tendency, sample, s, advisors);
        }
    }
}
