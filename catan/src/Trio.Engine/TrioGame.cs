using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Outbreak.Core;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio
{
    /// <summary>
    /// CATAN + Outbreak + Cradle (docs/trio/RULES.md). Wraps one <see cref="CombinedGame"/> (CATAN + Outbreak, unchanged)
    /// and one <see cref="CR.CradleGame"/> (unchanged) played by the same seats. A primary turn of player P is:
    /// industrial production for P, P's CATAN turn (with the paired phase at 5-6 players), P's Outbreak turn, then a
    /// Cradle drafting round for every seat (hidden simultaneous choices; science sets found in it give cures, resolved
    /// from P in seat order). The only links between the economies are industrial production (Cradle production
    /// symbols roll for CATAN cards from the bank) and science cures (a completed science set cures a disease).
    /// </summary>
    public sealed class TrioGame
    {
        public readonly TrioConfig Config;
        /// <summary>The current CATAN game together with the Outbreak game (see the CATAN-game lifecycle seam below).</summary>
        public CombinedGame Combined { get; private set; }
        /// <summary>CATAN games started in this match (1 under the original rules, up to Config.CatanGames under the match rules).</summary>
        public int CatanGamesStarted { get; private set; }
        /// <summary>Match rules: CATAN games won per player, and the winner of each finished CATAN game (-1 none).</summary>
        public readonly int[] CatanWins;
        public readonly List<int> CatanGameWinners = new List<int>();
        /// <summary>Match rules: the match turn at which each finished CATAN game ended (statistics).</summary>
        public readonly List<int> CatanGameEndTurns = new List<int>();
        /// <summary>CATAN turns of the CATAN games finished before the current one (match turn = this + Catan.Turn).</summary>
        public int TurnOffset { get; private set; }
        public int MatchTurn => TurnOffset + Catan.Turn;
        public bool MatchRules => Config.CatanGames > 1;
        /// <summary>Goods each camp was due from the dice in the current CATAN game (vertex), for the next game's spots.</summary>
        private int[] _gathered;
        private int _primaryOverride = -1;
        public readonly CR.CradleGame Cradle;
        public readonly int N;
        public Game Catan => Combined.Catan;
        public OutbreakGame Outbreak => Combined.Outbreak;
        public TStage Stage { get; private set; } = TStage.Combined;
        public int Winner { get; private set; } = -1;
        public bool CollectiveDefeat { get; private set; }
        public bool Truncated { get; private set; }
        public int ActionCount { get; private set; }
        public int RejectedActionCount { get; private set; }
        public readonly List<TEvent> Log = new List<TEvent>(1024);

        /// <summary>Primary turns completed (CATAN turn, paired phase and Outbreak turn all over).</summary>
        public int PrimaryTurns { get; private set; }
        /// <summary>The primary player whose drafting phase is running (science cures start with this seat).</summary>
        public int DraftPrimary { get; private set; } = -1;
        /// <summary>Science sets per player that have already been counted (each triggers once).</summary>
        public readonly int[] SetsUsed;
        public readonly int[] Map;

        // ---- statistics (public)
        public readonly int[] IndustryRolls, IndustrySuccesses, IndustryCards, IndustryBankEmpty, IndustryCapped, IndustrySymbolsRolled, ScienceCuresBy;
        public int ScienceCures, ScienceSetsWasted, DraftRoundsPlayed;
        /// <summary>CATAN turn of each science cure (in order), and of the end of Cradle (-1 not yet).</summary>
        public readonly List<int> ScienceCureTurns = new List<int>();
        public int CradleFinishedTurn { get; private set; } = -1;
        public int CuresCompleteTurn { get; private set; } = -1;

        private readonly CAT.Rng _rng;
        private int _industryTurn;               // CATAN turn whose industry is resolved
        private int _roundsLeft, _draftEra, _draftRound;
        private TStage _afterCure;
        private readonly List<int> _cureQueue = new List<int>(8);
        private readonly List<int> _cureSet = new List<int>(8);
        private List<int> _allocations = new List<int>();
        private Industry.Symbols _allocFor;
        private readonly List<CAction> _cl = new List<CAction>(256);
        private readonly List<CR.CAction> _dl = new List<CR.CAction>(128);

        public TrioGame(TrioConfig config)
        {
            Config = config.Clone();
            if (Config.Players < 3 || Config.Players > 6) throw new ArgumentException("CATAN + Outbreak + Cradle is for 3-6 players.");
            if (Config.DraftEvery < 1 || Config.DraftRounds < 1) throw new ArgumentException("DraftEvery and DraftRounds must be at least 1.");
            if (Config.IndustryBase < 0 || Config.IndustryBase > 1) throw new ArgumentException("IndustryBase must be in [0, 1].");
            N = Config.Players;
            Map = Config.ParseMapping();
            if (Config.CatanGames < 1 || Config.CatanGames > 3) throw new ArgumentException("CatanGames must be 1-3.");
            CatanWins = new int[N];
            Cradle = new CR.CradleGame(Config.ToCradle());
            if (Cradle.N != N) throw new InvalidOperationException("Cradle seats differ from CATAN players.");
            StartCatanGame();
            var cc = Combined.Config;
            _rng = new CAT.Rng(CAT.Rng.Mix(Config.Seed, 0x1D5751UL));
            SetsUsed = new int[N];
            IndustryRolls = new int[N]; IndustrySuccesses = new int[N]; IndustryCards = new int[N]; IndustryBankEmpty = new int[N];
            IndustryCapped = new int[N]; IndustrySymbolsRolled = new int[N]; ScienceCuresBy = new int[N];
            if (cc.CuresToWin <= 0) CuresCompleteTurn = 0;
            Advance();
        }

        // ---------------------------------------------------------------- CATAN-game lifecycle (the seam)
        //
        // Everything about starting a CATAN game and about what its end means for the match is in the three methods
        // below; the rest of TrioGame only reads Combined/Catan through the property. Under the current rules a match
        // has one CATAN game: StartCatanGame runs once and the end of that game (a 10-point win, or the turn limit)
        // ends the match. A later rule with several CATAN games per match changes these methods only: OnCatanGameOver
        // would start the next CATAN game (keeping Outbreak and Cradle) instead of finishing, and StartCatanGame would
        // build it around the running Outbreak game and reset the per-CATAN-game counter _industryTurn.

        /// <summary>Starts the (first) CATAN game of the match, with the Outbreak game, and installs the victory gate.</summary>
        private void StartCatanGame()
        {
            Combined = new CombinedGame(Config.ToCombined());
            CatanGamesStarted++;
            _industryTurn = 0;
            Combined.Catan.VictoryGate = CatanVictoryAllowed;
            _gathered = new int[Catan.Topo.VertexCount];
            if (ShieldActions) Combined.OutbreakTurnBonus = ShieldBonus;
        }

        /// <summary>Match rules version 3: Cradle shields give Outbreak actions.</summary>
        public bool ShieldActions => MatchRules && Config.MatchRules >= 3 && Config.ShieldsPerAction > 0;

        /// <summary>Extra Outbreak actions for player p from their Cradle shields (0 unless <see cref="ShieldActions"/>).</summary>
        public int ShieldBonus(int p) => ShieldActions ? Math.Min(Config.MaxShieldActions, Cradle.Cities[p].Shields / Config.ShieldsPerAction) : 0;

        /// <summary>Match rules: after a CATAN win the next CATAN game starts on the same board. Each player keeps two
        /// settlements, on the two of their own buildings whose camps gathered most in the game just won (ties: more
        /// pips, then the lower vertex). Own buildings never break the distance rule against each other, so no clash
        /// is possible. The winner's Outbreak turn follows; the new game's first turn is the next player's.</summary>
        private void StartNextCatanGame()
        {
            int primary = Catan.Player1;
            var spots = new int[N][];
            for (int p = 0; p < N; p++) spots[p] = BestSpots(p);
            TurnOffset += Catan.Turn;
            int completed = Combined.PrimaryTurnsCompleted;
            Combined.StartNextCatanGame(spots);
            bool turnOver = Combined.PrimaryTurnsCompleted != completed;
            CatanGamesStarted++;
            _industryTurn = 0;
            Catan.VictoryGate = CatanVictoryAllowed;
            _gathered = new int[Catan.Topo.VertexCount];
            _primaryOverride = Combined.Stage == CStage.Outbreak ? primary : -1;
            Emit(TEventType.CatanGameStarted, -1, CatanGamesStarted, Catan.FirstPlayer);
            if (turnOver) PrimaryTurnEnded(primary);     // the winning turn is over (with the cadence, no Outbreak turn was due)
        }

        /// <summary>A player's two most productive buildings in the current CATAN game.</summary>
        public int[] BestSpots(int p)
        {
            var own = new List<int>();
            for (int v = 0; v < Catan.Topo.VertexCount; v++) if (Catan.VertexOwner[v] == p) own.Add(v);
            return own.OrderByDescending(v => _gathered[v]).ThenByDescending(Pips).ThenBy(v => v).Take(2).ToArray();
        }

        private int Pips(int v)
        {
            int t = 0;
            foreach (int h in Catan.Topo.VertexHexes[v]) { int n = Catan.Board.HexNumber[h]; if (n > 0) t += 6 - Math.Abs(7 - n); }
            return t;
        }

        /// <summary>Goods due to each camp from a roll (camp 1, village 2 per matching hex; not the robber's hex, not
        /// infected districts). Bank shortages are ignored: this ranks spots, it is not a ledger.</summary>
        private void CountGathering(int roll)
        {
            if (roll == 7) return;
            var topo = Catan.Topo; var board = Catan.Board;
            for (int v = 0; v < topo.VertexCount; v++)
            {
                if (Catan.VertexOwner[v] < 0 || Combined.Infected(v)) continue;
                foreach (int h in topo.VertexHexes[v])
                    if (h != Catan.RobberHex && board.HexNumber[h] == roll && CAT.Res.Produces(board.HexTerrain[h]) >= 0) _gathered[v] += Catan.VertexCity[v] ? 2 : 1;
            }
        }

        /// <summary>Match rules: the match ends once every disease is cured (Outbreak won) and Cradle is over.</summary>
        private bool MatchDone() => MatchRules && Outbreak.CuredCount >= Combined.Config.CuresToWin && Cradle.IsOver;

        private void FinishMatch()
        {
            if (CradleFinishedTurn < 0)
            {
                // Era III was just scored: record it as the drafting stage would have.
                CradleFinishedTurn = MatchTurn;
                Emit(TEventType.CradleFinished, -1, Cradle.Winners.Length == 1 ? Cradle.Winners[0] : -1);
            }
            if (CuresCompleteTurn < 0) CuresCompleteTurn = MatchTurn;
            // The CATAN game in progress goes to the player with the most points (a tie: nobody).
            int best = -1, top = -1; bool tie = false;
            for (int p = 0; p < N; p++)
            {
                int vp = Catan.TotalVictoryPoints(p);
                if (vp > top) { top = vp; best = p; tie = false; } else if (vp == top) tie = true;
            }
            int w = tie ? -1 : best;
            if (w >= 0) CatanWins[w]++;
            CatanGameWinners.Add(w);
            CatanGameEndTurns.Add(MatchTurn);
            Emit(TEventType.CatanGameEnded, w, CatanGamesStarted, 1);
            // Most CATAN wins; ties: Cradle score, then points in the last CATAN game, then the lower seat.
            int winner = 0;
            for (int p = 1; p < N; p++)
            {
                int a = CatanWins[p], b = CatanWins[winner];
                if (a != b) { if (a > b) winner = p; continue; }
                int ca = Cradle.Score(p).Total, cb = Cradle.Score(winner).Total;
                if (ca != cb) { if (ca > cb) winner = p; continue; }
                if (Catan.TotalVictoryPoints(p) > Catan.TotalVictoryPoints(winner)) winner = p;
            }
            Winner = winner; CollectiveDefeat = false; Truncated = false;
            Stage = TStage.Over;
            _cureQueue.Clear(); _cureSet.Clear(); _allocations = new List<int>();
            Emit(TEventType.GameEnded, -1, Winner, 0, 0);
        }

        /// <summary>The three-game victory gate, asked by CATAN when a player has 10 VP on an eligible turn: collective
        /// survival secured (the CATAN + Outbreak cure requirement) and, with RequireEras, all three Cradle eras done.</summary>
        private bool CatanVictoryAllowed(int player) =>
            MatchRules ? CatanGamesStarted < Config.CatanGames      // match rules: plain 10 points, except the last game runs on
                       : Combined.Outbreak.CuredCount >= Combined.Config.CuresToWin && (!Config.RequireEras || Cradle.IsOver);

        /// <summary>The CATAN + Outbreak game has ended: a CATAN win (or the CATAN turn limit) ends the CATAN game, an
        /// Outbreak defeat is a collective defeat. Under the current rules either ends the match.</summary>
        private void OnCombinedOver()
        {
            if (MatchRules && Combined.Winner >= 0 && !Combined.CollectiveDefeat && CatanGamesStarted < Config.CatanGames)
            {
                CatanWins[Combined.Winner]++;
                CatanGameWinners.Add(Combined.Winner);
                CatanGameEndTurns.Add(MatchTurn);
                Emit(TEventType.CatanGameEnded, Combined.Winner, CatanGamesStarted, 0);
                StartNextCatanGame();
                return;
            }
            Finish();
        }

        public bool IsOver => Stage == TStage.Over;
        public int Turn => MatchTurn;
        public int TurnPlayer => Combined.TurnPlayer;

        public int CurrentPlayer
        {
            get
            {
                switch (Stage)
                {
                    case TStage.Combined: return Combined.CurrentPlayer;
                    case TStage.Cradle: return Cradle.CurrentPlayer;
                    case TStage.Cure: return _cureQueue[0];
                    case TStage.Industry: return Catan.Player1;
                    default: return -1;
                }
            }
        }

        /// <summary>Allocation codes on offer (industry stage), or the strains a pending science cure may take (cure stage).</summary>
        public IReadOnlyList<int> Allocations => _allocations;
        public IReadOnlyList<int> CureQueue => _cureQueue;
        public bool CradleOver => Cradle.IsOver;

        private void Emit(TEventType t, int p = -1, int a = 0, int b = 0, int c = 0, int d = 0)
        {
            if (Config.RecordEvents) Log.Add(new TEvent(t, p, a, b, c, d, MatchTurn));
        }

        /// <summary>Completed science sets of a seat from symbols established in play (wildcards excluded).</summary>
        public int EstablishedSets(int p)
        {
            var s = Cradle.Cities[p].Science;
            return Math.Min(s[CR.Sci.Stars], Math.Min(s[CR.Sci.Healing], s[CR.Sci.Mechanics]));
        }

        /// <summary>The industry symbols of a seat now (public: Cradle cities are on the table).</summary>
        public Industry.Symbols IndustrySymbols(int p) => Industry.Count(Cradle.Cities[p], Config, Map);

        // ---------------------------------------------------------------- legal actions

        public void GetLegalActions(List<TAction> list)
        {
            list.Clear();
            switch (Stage)
            {
                case TStage.Combined:
                    Combined.GetLegalActions(_cl);
                    foreach (var a in _cl) list.Add(TAction.Combined(a));
                    break;
                case TStage.Cradle:
                    Cradle.GetLegalActions(_dl);
                    foreach (var a in _dl) list.Add(TAction.Cradle(a));
                    break;
                case TStage.Cure:
                    for (int s = 0; s < OB.Strain.Count; s++) if (!Outbreak.Cured[s]) list.Add(TAction.Cure(s));
                    break;
                case TStage.Industry:
                    foreach (int code in _allocations) list.Add(TAction.Allocate(code));
                    break;
            }
        }

        public bool IsLegal(TAction a)
        {
            switch (Stage)
            {
                case TStage.Combined: return a.Kind == TKind.Combined && Combined.IsLegal(a.C);
                case TStage.Cradle: return a.Kind == TKind.Cradle && Cradle.IsLegal(a.D);
                case TStage.Cure: return a.Kind == TKind.Cure && a.Arg >= 0 && a.Arg < OB.Strain.Count && !Outbreak.Cured[a.Arg];
                case TStage.Industry: return a.Kind == TKind.Allocate && _allocations.Contains(a.Arg);
                default: return false;
            }
        }

        // ---------------------------------------------------------------- applying decisions

        /// <summary>Applies an action of the deciding seat. False (state unchanged) if illegal. CATAN trade proposals
        /// (never in the legal list) are accepted when CATAN accepts them, as in the combined game.</summary>
        public bool Apply(TAction a)
        {
            if (IsOver) { RejectedActionCount++; return false; }
            switch (Stage)
            {
                case TStage.Combined:
                {
                    if (a.Kind != TKind.Combined) { RejectedActionCount++; return false; }
                    int completed = Combined.PrimaryTurnsCompleted;
                    bool wasOutbreak = Combined.Stage == CStage.Outbreak;
                    int tp = _primaryOverride >= 0 ? _primaryOverride : Combined.TurnPlayer;
                    bool roll = a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.RollDice;
                    if (!Combined.Apply(a.C)) { RejectedActionCount++; return false; }
                    ActionCount++;
                    if (roll && MatchRules && Catan.HasRolled) CountGathering(Catan.LastRoll);
                    // A primary turn ends when its Outbreak turn ends (also in a defeat), or, with the Outbreak cadence, when
                    // a CATAN turn passes on without an Outbreak turn.
                    if ((wasOutbreak && Combined.Stage != CStage.Outbreak) || (!wasOutbreak && Combined.PrimaryTurnsCompleted != completed))
                    { _primaryOverride = -1; PrimaryTurnEnded(tp); }
                    break;
                }
                case TStage.Cradle:
                    if (a.Kind != TKind.Cradle || !Cradle.Apply(a.D)) { RejectedActionCount++; return false; }
                    ActionCount++;
                    break;
                case TStage.Cure:
                    if (!IsLegal(a)) { RejectedActionCount++; return false; }
                    ActionCount++;
                    ApplyCure(_cureQueue[0], a.Arg);
                    break;
                case TStage.Industry:
                    if (!IsLegal(a)) { RejectedActionCount++; return false; }
                    ActionCount++;
                    RollIndustry(Catan.Player1, _allocFor, a.Arg, true);
                    Stage = TStage.Combined;
                    break;
                default: RejectedActionCount++; return false;
            }
            Advance();
            return true;
        }

        private void PrimaryTurnEnded(int p)
        {
            PrimaryTurns++;
            Emit(TEventType.PrimaryTurnEnded, p, PrimaryTurns);
            if (CuresCompleteTurn < 0 && Outbreak.CuredCount >= Combined.Config.CuresToWin) CuresCompleteTurn = MatchTurn - 1;
            if (Combined.IsOver || Cradle.IsOver || PrimaryTurns % Config.DraftEvery != 0) return;
            DraftPrimary = p;
            _roundsLeft = Config.DraftRounds;
            StartDraftRound();
        }

        private void StartDraftRound()
        {
            Stage = TStage.Cradle;
            _draftEra = Cradle.Era; _draftRound = Cradle.Round;
            Emit(TEventType.DraftRoundStarted, DraftPrimary, _draftEra, _draftRound);
        }

        /// <summary>Runs automatic steps until someone must decide or the game is over.</summary>
        private void Advance()
        {
            while (true)
            {
                if (Stage == TStage.Over) return;
                if (MatchDone()) { FinishMatch(); return; }
                if (Combined.IsOver) { OnCombinedOver(); if (Stage == TStage.Over || Combined.IsOver) return; continue; }
                switch (Stage)
                {
                    case TStage.Cradle:
                        if (!Cradle.IsOver && Cradle.Era == _draftEra && Cradle.Round == _draftRound) return;   // the round is still open
                        DraftRoundsPlayed++;
                        Emit(TEventType.DraftRoundResolved, DraftPrimary, _draftEra, _draftRound);
                        if (Cradle.IsOver && CradleFinishedTurn < 0)
                        {
                            CradleFinishedTurn = MatchTurn;
                            Emit(TEventType.CradleFinished, -1, Cradle.Winners.Length == 1 ? Cradle.Winners[0] : -1);
                        }
                        _roundsLeft--;
                        _afterCure = _roundsLeft > 0 && !Cradle.IsOver ? TStage.Cradle : TStage.Combined;
                        QueueScience(DraftPrimary);
                        if (_cureQueue.Count > 0) { Stage = TStage.Cure; continue; }
                        if (_afterCure == TStage.Cradle) StartDraftRound(); else Stage = TStage.Combined;
                        continue;
                    case TStage.Cure:
                        while (_cureQueue.Count > 0 && Outbreak.AllCured)
                        {
                            ScienceSetsWasted++;
                            Emit(TEventType.ScienceSetWasted, _cureQueue[0], _cureSet[0]);
                            _cureQueue.RemoveAt(0); _cureSet.RemoveAt(0);
                        }
                        if (_cureQueue.Count > 0) return;
                        if (_afterCure == TStage.Cradle) StartDraftRound(); else Stage = TStage.Combined;
                        continue;
                    case TStage.Industry:
                        return;
                    case TStage.Combined:
                        if (Catan.Turn > 0 && _industryTurn != Catan.Turn && Combined.Stage == CStage.Catan)
                        {
                            _industryTurn = Catan.Turn;
                            BeginIndustry();
                            if (Stage == TStage.Industry) return;
                            continue;
                        }
                        return;
                }
            }
        }

        private void Finish()
        {
            Winner = Combined.Winner; CollectiveDefeat = Combined.CollectiveDefeat; Truncated = Combined.Truncated;
            if (CuresCompleteTurn < 0 && Outbreak.CuredCount >= Combined.Config.CuresToWin) CuresCompleteTurn = MatchTurn;
            Stage = TStage.Over;
            _cureQueue.Clear(); _cureSet.Clear(); _allocations = new List<int>();
            Emit(TEventType.GameEnded, -1, Winner, CollectiveDefeat ? 1 : 0, Truncated ? 1 : 0);
        }

        /// <summary>Ends the game as truncated (runner safety limits).</summary>
        public void ForceTruncate()
        {
            if (IsOver) return;
            Combined.ForceTruncate();
            Finish();
        }

        // ---------------------------------------------------------------- industrial production

        private void BeginIndustry()
        {
            if (!Config.Industry) return;
            int p = Catan.Player1;
            var sym = IndustrySymbols(p);
            var allocs = Industry.Allocations(sym.Choice);
            if (allocs.Count > 1)
            {
                _allocations = allocs; _allocFor = sym;
                Stage = TStage.Industry;
                return;
            }
            RollIndustry(p, sym, allocs[0], sym.Choice.Count > 0);
        }

        /// <summary>One roll per CATAN resource with n &gt; 0 symbols, P = 1 - base^n; a success takes one card from the bank.</summary>
        private void RollIndustry(int p, Industry.Symbols sym, int code, bool logAllocation)
        {
            _allocations = new List<int>(); _allocFor = null;
            if (logAllocation) Emit(TEventType.IndustryAllocation, p, code);
            int given = 0;
            var bank = Catan.Bank; var hand = Catan.Hand[p];
            for (int r = 0; r < Industry.Resources; r++)
            {
                int n = sym.Fixed[r] + Industry.Alloc(code, r);
                if (n <= 0) continue;
                bool ok = _rng.NextDouble() < Config.SuccessChance(n);
                IndustryRolls[p]++; IndustrySymbolsRolled[p] += n;
                int card = 0;
                if (ok)
                {
                    IndustrySuccesses[p]++;
                    if (given >= Config.IndustryMaxCards) { IndustryCapped[p]++; Emit(TEventType.IndustryNoCard, p, r, 2); }
                    else if (bank[r] <= 0) { IndustryBankEmpty[p]++; Emit(TEventType.IndustryNoCard, p, r, 1); }
                    else { bank[r]--; hand[r]++; given++; card = 1; IndustryCards[p]++; }
                }
                Emit(TEventType.IndustryRoll, p, r, n, ok ? 1 : 0, card);
            }
        }

        // ---------------------------------------------------------------- science cures

        private void QueueScience(int start)
        {
            for (int k = 0; k < N; k++)
            {
                int p = (start + k) % N;
                int sets = EstablishedSets(p);
                while (SetsUsed[p] < sets)
                {
                    SetsUsed[p]++;
                    bool pending = Config.ScienceCures && !Outbreak.AllCured;
                    Emit(TEventType.ScienceSet, p, SetsUsed[p], pending ? 1 : 0);
                    if (pending) { _cureQueue.Add(p); _cureSet.Add(SetsUsed[p]); }
                    else if (Config.ScienceCures) { ScienceSetsWasted++; Emit(TEventType.ScienceSetWasted, p, SetsUsed[p]); }
                }
            }
        }

        /// <summary>
        /// A science cure: the strain becomes cured with the Outbreak engine's normal consequences (cured strains are
        /// treated whole, eradication when no cube is on the board, no draws once all are cured). Outbreak.Engine has no
        /// public "grant a cure" call, so this uses its public hook <see cref="OutbreakGame.DebugSetCured"/>, whose body
        /// is exactly the state change of the Cure action without the card discard (Cured = true, then the engine's own
        /// eradication check), and logs the cure in the Outbreak log like a discovered cure. The engine is unchanged.
        /// </summary>
        private void ApplyCure(int p, int strain)
        {
            int set = _cureSet[0];
            _cureQueue.RemoveAt(0); _cureSet.RemoveAt(0);
            if (Outbreak.Config.RecordEvents) Outbreak.Log.Add(new OEvent(OEventType.Cured, p, strain, 1, 0, Outbreak.Turn));
            bool wasEradicated = Outbreak.Eradicated[strain];
            Outbreak.DebugSetCured(strain);
            ScienceCures++; ScienceCuresBy[p]++;
            ScienceCureTurns.Add(MatchTurn);
            Emit(TEventType.ScienceCure, p, strain, set, !wasEradicated && Outbreak.Eradicated[strain] ? 1 : 0);
            if (CuresCompleteTurn < 0 && Outbreak.CuredCount >= Combined.Config.CuresToWin) CuresCompleteTurn = MatchTurn;
        }

        // ---------------------------------------------------------------- results and hashing

        /// <summary>Cradle winners (empty until era III is scored) and score sheets (final once Cradle is over).</summary>
        public int[] CradleWinners => Cradle.IsOver ? Cradle.Winners : new int[0];
        public CR.ScoreSheet CradleScore(int p) => Cradle.Score(p);

        public ulong StateHash()
        {
            ulong h = Rng.Mix(Combined.StateHash(), Cradle.StateHash());
            void Add(long v) { h = Rng.Mix(h, unchecked((ulong)v)); }
            Add((int)Stage); Add(Winner); Add(CollectiveDefeat ? 1 : 0); Add(Truncated ? 1 : 0);
            Add(unchecked((long)_rng.State)); Add(_industryTurn); Add(PrimaryTurns); Add(DraftPrimary);
            Add(_roundsLeft); Add(_draftEra * 16 + _draftRound); Add((int)_afterCure);
            for (int p = 0; p < N; p++) { Add(SetsUsed[p]); Add(IndustryCards[p]); }
            Add(-1); foreach (int q in _cureQueue) Add(q);
            Add(-2); foreach (int c in _allocations) Add(c);
            Add(ScienceCures);
            if (MatchRules)
            {
                Add(-3); Add(CatanGamesStarted); Add(TurnOffset); Add(_primaryOverride);
                for (int p = 0; p < N; p++) Add(CatanWins[p]);
                for (int v = 0; v < _gathered.Length; v++) Add(_gathered[v]);
            }
            return h;
        }

        public string ResultText =>
            !IsOver ? "in progress" : Winner >= 0 && MatchRules ? $"P{Winner + 1} wins the match ({CatanWins[Winner]} CATAN win{(CatanWins[Winner] == 1 ? "" : "s")})" : Winner >= 0 ? $"P{Winner + 1} wins" : CollectiveDefeat ? $"everyone loses ({Outbreak.Defeat})" : "stopped (turn limit)";
    }
}
