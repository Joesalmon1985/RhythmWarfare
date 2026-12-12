using System;
using System.Collections.Generic;
using System.Linq;
using Rng = Catan.Core.Rng;

namespace Cradle.Core
{
    /// <summary>
    /// The authoritative Cradle rules engine (docs/cradle/RULES.md). Every seat chooses its card play for the round in
    /// secret: the engine asks the seats one at a time (<see cref="CurrentPlayer"/>), stores each choice hidden, and
    /// reveals and resolves them together once all have chosen, so no choice can depend on another seat's choice in
    /// the same round. Illegal actions are refused without changing anything. All shuffles come from the seed.
    /// </summary>
    public sealed class CradleGame
    {
        public const int HandSize = 7, Rounds = 6;

        public readonly CradleConfig Config;
        public readonly Catalogue Cat;
        /// <summary>Players (2-7) and seats at the table (3 for two players: the last seat is neutral).</summary>
        public readonly int Players, N, Neutral;
        public readonly City[] Cities;
        public readonly List<int>[] Hands;
        /// <summary>Cards tucked face down under each completed monument stage (hidden; they give nothing).</summary>
        public readonly List<int>[] StageCards;
        /// <summary>The cards each seat passed on last (that seat saw them, so its observation may show them).</summary>
        public readonly List<int>[] Passed;
        public readonly List<int>[] Decks = new List<int>[4];
        public readonly List<int> Discard = new List<int>(64);
        public readonly List<int> GuildsInPlay = new List<int>(8);
        public readonly CAction[] Pending;
        public readonly bool[] HasPending;
        public readonly List<CEvent> Log = new List<CEvent>(512);

        // ---- leaders module (docs/cradle/LEADERS.md); all empty when Config.Leaders is false
        /// <summary>Leader hands being drafted (hidden), the leaders each seat kept and has not played yet (hidden), the
        /// draft hand each seat passed on last (that seat saw it), and leaders tucked under monument stages (hidden).</summary>
        public readonly List<int>[] LeaderHands, LeaderReserve, LeaderPassed, LeaderStageCards;
        /// <summary>Sold leaders and leaders left unplayed at the end (hidden), and leaders never dealt.</summary>
        public readonly List<int> LeaderDiscard = new List<int>(16), LeaderDeck = new List<int>(32);
        /// <summary>Draft pick number (1..LeadersPerSeat) while drafting; LeadersPerSeat + 1 once the draft is over.</summary>
        public int LeaderPick { get; private set; }
        private bool _leaderRound;

        public int Era { get; private set; }
        public int Round { get; private set; }
        public Phase Phase { get; private set; }
        public int CurrentPlayer { get; private set; } = -1;
        public int ActionCount { get; private set; }
        public bool IsOver => Phase == Phase.GameOver;
        /// <summary>Winning seats (more than one only if tied on points and coins).</summary>
        public int[] Winners { get; private set; } = new int[0];
        public ScoreSheet[] Final { get; private set; }

        private readonly Rng _rng;
        private readonly List<int> _discardQueue = new List<int>(4);
        private readonly List<CAction> _scratch = new List<CAction>(128);
        private readonly List<Payment.Option> _opts = new List<Payment.Option>(8), _stageOpts = new List<Payment.Option>(8);
        private bool _lastCardsDiscarded;

        public CradleGame(CradleConfig cfg, Catalogue cat = null)
        {
            Config = cfg.Clone();
            Cat = cat ?? Catalogue.Standard;
            if (Config.Players < 2 || Config.Players > 7) throw new ArgumentException("Cradle needs 2-7 players.");
            Players = Config.Players;
            N = Config.Seats;
            Neutral = Players == 2 ? 2 : -1;
            Cities = new City[N]; Hands = new List<int>[N]; StageCards = new List<int>[N]; Passed = new List<int>[N];
            LeaderHands = new List<int>[N]; LeaderReserve = new List<int>[N]; LeaderPassed = new List<int>[N]; LeaderStageCards = new List<int>[N];
            Pending = new CAction[N]; HasPending = new bool[N];
            for (int s = 0; s < N; s++)
            {
                Cities[s] = new City(Cat, Config.RawPrice, Config.CraftedPrice) { Coins = Config.StartCoins + (Config.Leaders ? Config.LeaderCoins : 0) };
                Hands[s] = new List<int>(HandSize); StageCards[s] = new List<int>(4); Passed[s] = new List<int>(HandSize);
                LeaderHands[s] = new List<int>(4); LeaderReserve[s] = new List<int>(4); LeaderPassed[s] = new List<int>(4); LeaderStageCards[s] = new List<int>(3);
            }
            _rng = new Rng(Rng.Mix(Config.Seed, 0xC4AD1EUL));
            Setup();
        }

        public bool IsNeutral(int seat) => seat == Neutral;
        public int Left(int seat) => Scoring.Left(seat, N);
        public int Right(int seat) => Scoring.Right(seat, N);

        private void Emit(CEventType t, int p = -1, int a = 0, int b = 0, int c = 0, int d = 0)
        {
            if (Config.RecordEvents) Log.Add(new CEvent(t, p, a, b, c, d, Era, Round));
        }

        // ---------------------------------------------------------------- setup

        private void Setup()
        {
            Emit(CEventType.GameStarted, -1, Players, N);
            var mons = Enumerable.Range(0, Cat.Monuments.Count).ToList();
            _rng.Shuffle(mons);
            if (Config.Monuments != null)
            {
                if (Config.Monuments.Length < N || Config.Monuments.Take(N).Distinct().Count() != N || Config.Monuments.Take(N).Any(m => m < 0 || m >= Cat.Monuments.Count))
                    throw new ArgumentException("Fixed monuments must be distinct ids, one per seat.");
                mons = Config.Monuments.Take(N).ToList();
            }
            for (int s = 0; s < N; s++)
            {
                int side = Config.Sides >= 0 ? Config.Sides : _rng.Next(2);
                Cities[s].SetMonument(Cat.Monuments[mons[s]], side);
                Emit(CEventType.MonumentDealt, s, mons[s], side);
            }
            var guilds = Cat.Guilds.Select(c => c.Id).ToList();
            _rng.Shuffle(guilds);
            GuildsInPlay.AddRange(guilds.Take(N + 1).OrderBy(x => x));
            for (int era = 1; era <= 3; era++)
            {
                var deck = Cat.EraCards(era, N).Select(c => c.Id).ToList();
                if (era == 3) deck.AddRange(GuildsInPlay);
                _rng.Shuffle(deck);
                Decks[era] = deck;
            }
            if (Config.Leaders)
            {
                if (Config.LeadersPerSeat < 3 || Config.LeadersPerSeat * N > Cat.Leaders.Count) throw new ArgumentException("Not enough leaders for this table.");
                LeaderDeck.AddRange(Cat.Leaders.Select(l => l.Id));
                _rng.Shuffle(LeaderDeck);
                for (int s = 0; s < N; s++)
                    for (int k = 0; k < Config.LeadersPerSeat; k++)
                    {
                        int id = LeaderDeck[LeaderDeck.Count - 1];
                        LeaderDeck.RemoveAt(LeaderDeck.Count - 1);
                        LeaderHands[s].Add(id);
                        Emit(CEventType.LeaderDealt, s, id);
                    }
            }
            StartEra(1);
        }

        private void StartEra(int era)
        {
            Era = era; Round = 1; _lastCardsDiscarded = false;
            Emit(CEventType.EraStarted, -1, era);
            var deck = Decks[era];
            for (int s = 0; s < N; s++)
            {
                Hands[s].Clear(); Passed[s].Clear();
                for (int k = 0; k < HandSize; k++) Hands[s].Add(deck[deck.Count - 1 - k]);
                deck.RemoveRange(deck.Count - HandSize, HandSize);
                Cities[s].FreeBuildUsed = false;
            }
            if (Config.Leaders && era == 1 && LeaderPick == 0) { LeaderPick = 1; BeginPhase(Phase.LeaderDraft); }
            else if (Config.Leaders) BeginLeaderRound();
            else BeginRound();
        }

        /// <summary>Seats that choose this round: a card play (round 7 exists only for seats that play the last card),
        /// or, in the leaders module, a draft pick (while the leader hand has 2+ leaders) or a leader play.</summary>
        public bool IsChooser(int s)
        {
            if (Phase == Phase.LeaderDraft) return LeaderHands[s].Count >= 2;
            if (Phase == Phase.LeaderPlay) return LeaderReserve[s].Count >= 1;
            return Round <= Rounds ? Hands[s].Count >= 2 : Cities[s].HasLastCard && Hands[s].Count == 1;
        }

        private int NextChooser()
        {
            for (int s = 0; s < N; s++) if (s != Neutral && !HasPending[s] && IsChooser(s)) return s;
            return -1;
        }

        private void BeginRound()
        {
            Emit(CEventType.RoundStarted, -1, Era, Round);
            BeginPhase(Phase.Choose);
        }

        private void BeginLeaderRound()
        {
            _leaderRound = true;
            BeginPhase(Phase.LeaderPlay);
        }

        private void BeginPhase(Phase p)
        {
            Array.Clear(HasPending, 0, N);
            Phase = p;
            CurrentPlayer = NextChooser();
            if (CurrentPlayer < 0) AfterCommit();
        }

        /// <summary>Payment options for a goods cost, with <paramref name="wild"/> extra units of any good (leaders'
        /// "cheap" ability) added to the seat's own either/or production for this payment only.</summary>
        private void PayOptions(int s, int[] cost, int budget, int wild, List<Payment.Option> into)
        {
            var c = Cities[s];
            for (int k = 0; k < wild; k++) c.OwnChoice.Add((byte)Res.AllMask);
            Payment.Options(c, Cities[Left(s)], Cities[Right(s)], cost, budget, into);
            if (wild > 0) c.OwnChoice.RemoveRange(c.OwnChoice.Count - wild, wild);
        }

        // ---------------------------------------------------------------- legal actions

        /// <summary>The legal actions of the deciding seat.</summary>
        public void GetLegalActions(List<CAction> into)
        {
            into.Clear();
            if (IsOver || CurrentPlayer < 0) return;
            LegalFor(CurrentPlayer, into);
        }

        private void LegalFor(int s, List<CAction> into)
        {
            into.Clear();
            var c = Cities[s];
            if (Phase == Phase.DiscardBuild)
            {
                var seen = new HashSet<int>();
                foreach (int id in Discard.OrderBy(x => x))
                {
                    var d = Cat[id];
                    if (!c.HasName[d.NameId] && seen.Add(d.NameId)) into.Add(new CAction(ActionType.DiscardBuild, id));
                }
                into.Add(new CAction(ActionType.Skip, -1));
                return;
            }
            var stage = c.NextStage;
            _stageOpts.Clear();
            if (stage != null) PayOptions(s, stage.Cost, c.Coins, c.CheapStage, _stageOpts);
            if (Phase == Phase.LeaderDraft)
            {
                foreach (int id in LeaderHands[s]) into.Add(new CAction(ActionType.LeaderPick, id));
                return;
            }
            if (Phase == Phase.LeaderPlay)
            {
                foreach (int id in LeaderReserve[s])
                {
                    if (c.Coins >= c.LeaderCost(Cat.Leaders[id])) into.Add(new CAction(ActionType.Recruit, id));
                    foreach (var o in _stageOpts) into.Add(new CAction(ActionType.LeaderStage, id, o.Left, o.Right));
                    into.Add(new CAction(ActionType.LeaderSell, id));
                }
                return;
            }
            var hand = Hands[s];
            for (int i = 0; i < hand.Count; i++)
            {
                int id = hand[i];
                var d = Cat[id];
                if (!c.HasName[d.NameId])
                {
                    bool chain = ChainFree(c, d);
                    if (chain || (d.CostUnits == 0 && d.CoinCost == 0)) into.Add(new CAction(ActionType.Build, id));
                    else
                    {
                        if (c.Coins >= d.CoinCost)
                        {
                            PayOptions(s, d.Cost, c.Coins - d.CoinCost, c.CheapFor(d.Colour), _opts);
                            foreach (var o in _opts) into.Add(new CAction(ActionType.Build, id, o.Left, o.Right));
                        }
                        if (c.HasFreeBuild && !c.FreeBuildUsed) into.Add(new CAction(ActionType.BuildFree, id));
                    }
                }
                foreach (var o in _stageOpts) into.Add(new CAction(ActionType.Stage, id, o.Left, o.Right));
                into.Add(new CAction(ActionType.Sell, id));
            }
        }

        public static bool ChainFree(City c, CardDef d)
        {
            foreach (int n in d.ChainFromIds) if (c.HasName[n]) return true;
            return false;
        }

        public bool IsLegal(CAction a)
        {
            if (IsOver || CurrentPlayer < 0) return false;
            LegalFor(CurrentPlayer, _scratch);
            foreach (var x in _scratch) if (x.Equals(a)) return true;
            return false;
        }

        // ---------------------------------------------------------------- applying decisions

        /// <summary>Applies the deciding seat's action. False (and nothing changes) if it is not legal.</summary>
        public bool Apply(CAction a)
        {
            if (!IsLegal(a)) return false;
            ApplyTrusted(a);
            return true;
        }

        /// <summary>Applies an action already known to be legal (from <see cref="GetLegalActions"/>).</summary>
        public void ApplyTrusted(CAction a)
        {
            int s = CurrentPlayer;
            ActionCount++;
            if (Phase == Phase.DiscardBuild)
            {
                if (a.Type == ActionType.DiscardBuild) BuildFromDiscard(s, a.Card);
                _discardQueue.RemoveAt(0);
                ContinueDiscardBuilds();
                return;
            }
            Pending[s] = a; HasPending[s] = true;
            Emit(CEventType.Committed, s);
            AfterCommit();
        }

        private void AfterCommit()
        {
            int next = NextChooser();
            if (next >= 0) { CurrentPlayer = next; return; }
            if (Neutral >= 0 && IsChooser(Neutral) && !HasPending[Neutral]) { Pending[Neutral] = NeutralChoice(); HasPending[Neutral] = true; }
            CurrentPlayer = -1;
            ResolveRound();
        }

        /// <summary>The neutral seat (two players): a card it can build with its own goods, else a stage it can build with
        /// its own goods, else it sells a card; the card is the first that fits in a seeded random order of its hand.</summary>
        private CAction NeutralChoice()
        {
            int s = Neutral; var c = Cities[s];
            if (Phase == Phase.LeaderDraft) return new CAction(ActionType.LeaderPick, LeaderHands[s][_rng.Next(LeaderHands[s].Count)]);
            if (Phase == Phase.LeaderPlay)
            {
                var res = new List<int>(LeaderReserve[s]);
                _rng.Shuffle(res);
                foreach (int id in res) if (c.Coins >= c.LeaderCost(Cat.Leaders[id])) return new CAction(ActionType.Recruit, id);
                return new CAction(ActionType.LeaderSell, res[0]);
            }
            var order = new List<int>(Hands[s]);
            _rng.Shuffle(order);
            foreach (int id in order)
            {
                var d = Cat[id];
                if (c.HasName[d.NameId]) continue;
                if (ChainFree(c, d) || (c.Coins >= d.CoinCost && Payment.OwnProduces(c, d.Cost))) return new CAction(ActionType.Build, id);
            }
            var st = c.NextStage;
            if (st != null && Payment.OwnProduces(c, st.Cost)) return new CAction(ActionType.Stage, order[0]);
            return new CAction(ActionType.Sell, order[0]);
        }

        private void ResolveRound()
        {
            if (Phase == Phase.LeaderDraft) { ResolveDraft(); return; }
            if (Phase == Phase.LeaderPlay) { ResolveLeaderRound(); return; }
            // 1. Payments: every seat pays from its coins before anyone receives (coins received this round cannot pay).
            var income = new int[N];
            var built = new List<(int seat, CardDef card)>(N);
            var chained = new List<int>(2);
            var stageCoins = new List<(int seat, StageDef st)>(2);
            for (int s = 0; s < N; s++)
            {
                if (!HasPending[s]) continue;
                var a = Pending[s]; var c = Cities[s];
                if (a.Type == ActionType.Build)
                {
                    var d = Cat[a.Card];
                    bool chain = ChainFree(c, d);
                    if (!chain) c.Coins -= d.CoinCost;
                    else if (d.CostUnits > 0 || d.CoinCost > 0) c.ChainBuilds++;
                }
                if (a.Type == ActionType.Build || a.Type == ActionType.Stage)
                {
                    c.Coins -= a.PayLeft + a.PayRight;
                    c.TradeSpent += a.PayLeft + a.PayRight;
                    income[Left(s)] += a.PayLeft; income[Right(s)] += a.PayRight;
                }
                if (c.Coins < 0) throw new InvalidOperationException($"seat {s} paid more than it had: {a}");
            }
            // 2. Reveal: every chosen card is placed at once.
            for (int s = 0; s < N; s++)
            {
                if (!HasPending[s]) continue;
                var a = Pending[s]; var c = Cities[s];
                Hands[s].Remove(a.Card);
                switch (a.Type)
                {
                    case ActionType.Build:
                    case ActionType.BuildFree:
                    {
                        var d = Cat[a.Card];
                        bool chain = a.Type == ActionType.Build && ChainFree(c, d) && (d.CostUnits > 0 || d.CoinCost > 0);
                        if (a.Type == ActionType.BuildFree) { c.FreeBuildUsed = true; c.FreeBuilds++; }
                        c.AddCard(d);
                        built.Add((s, d));
                        if (chain && c.ChainCoins > 0) chained.Add(s);
                        Emit(CEventType.Built, s, a.Card, a.PayLeft, a.PayRight, a.Type == ActionType.BuildFree ? 2 : chain ? 1 : 0);
                        break;
                    }
                    case ActionType.Stage:
                    {
                        var st = c.NextStage;
                        StageCards[s].Add(a.Card);
                        c.AddStage(st);
                        stageCoins.Add((s, st));
                        if (st.E.DiscardBuild) _discardQueue.Add(s);
                        Emit(CEventType.StageBuilt, s, c.Stages, a.PayLeft, a.PayRight);
                        break;
                    }
                    case ActionType.Sell:
                    {
                        int gain = Config.SellBase + Era + c.SellPlus;
                        Discard.Add(a.Card);
                        c.Coins += gain; c.Sold++; c.CoinsFromSales += gain;
                        Emit(CEventType.Sold, s, a.Card, gain);
                        break;
                    }
                }
            }
            // 3. Coins from neighbours' purchases arrive (plus the leaders' toll).
            Income(income);
            // 4. Coin effects, counted with every card of this round on the table.
            foreach (var (s, d) in built) GainCoins(s, d.E, d.Id);
            foreach (var (s, st) in stageCoins) { GainCoins(s, st.E, -1); LeaderBonus(s, Cities[s].StageCoins); }
            foreach (int s in chained) LeaderBonus(s, Cities[s].ChainCoins);
            CheckScienceSets();
            EndOfRound();
        }

        private void Income(int[] income)
        {
            for (int s = 0; s < N; s++)
                if (income[s] > 0)
                {
                    Cities[s].Coins += income[s]; Cities[s].TradeIncome += income[s]; Emit(CEventType.TradeIncome, s, income[s]);
                    LeaderBonus(s, Cities[s].Toll);
                }
        }

        /// <summary>Coins from a recruited leader's ability (toll, chain coins, stage coins).</summary>
        private void LeaderBonus(int s, int k)
        {
            if (k <= 0) return;
            Cities[s].Coins += k; Cities[s].CoinsFromLeaders += k;
            Emit(CEventType.CoinsGained, s, k, -2);
        }

        // ---------------------------------------------------------------- leaders module

        /// <summary>Every drafting seat keeps its chosen leader; the rest of each leader hand passes to the right
        /// neighbour. When one leader is left in each hand it is kept automatically and the first leader round begins.</summary>
        private void ResolveDraft()
        {
            for (int s = 0; s < N; s++)
            {
                if (!HasPending[s]) continue;
                int id = Pending[s].Card;
                LeaderHands[s].Remove(id); LeaderReserve[s].Add(id);
                Emit(CEventType.LeaderKept, s, id);
            }
            var old = LeaderHands.Select(h => new List<int>(h)).ToArray();
            for (int s = 0; s < N; s++)
            {
                int to = Right(s);
                LeaderHands[to].Clear(); LeaderHands[to].AddRange(old[s]);
                LeaderPassed[s].Clear(); LeaderPassed[s].AddRange(old[s]);
            }
            LeaderPick++;
            if (Enumerable.Range(0, N).Any(s => LeaderHands[s].Count >= 2)) { BeginPhase(Phase.LeaderDraft); return; }
            for (int s = 0; s < N; s++)
            {
                foreach (int id in LeaderHands[s]) { LeaderReserve[s].Add(id); Emit(CEventType.LeaderKept, s, id); }
                LeaderHands[s].Clear();
            }
            LeaderPick = Config.LeadersPerSeat + 1;
            BeginLeaderRound();
        }

        /// <summary>The leader round at the start of an era: recruit (coins to the bank), monument stage (as with a card),
        /// or sell. Paid from the coins held when the round starts; coins received arrive after every payment; coin
        /// effects count every leader and stage placed this round. Then round 1 of the era begins.</summary>
        private void ResolveLeaderRound()
        {
            var income = new int[N];
            var recruited = new List<(int seat, LeaderDef l)>(N);
            var stageCoins = new List<(int seat, StageDef st)>(2);
            for (int s = 0; s < N; s++)
            {
                if (!HasPending[s]) continue;
                var a = Pending[s]; var c = Cities[s];
                if (a.Type == ActionType.Recruit) { int k = c.LeaderCost(Cat.Leaders[a.Card]); c.Coins -= k; c.LeaderCoinsSpent += k; }
                if (a.Type == ActionType.LeaderStage)
                {
                    c.Coins -= a.PayLeft + a.PayRight;
                    c.TradeSpent += a.PayLeft + a.PayRight;
                    income[Left(s)] += a.PayLeft; income[Right(s)] += a.PayRight;
                }
                if (c.Coins < 0) throw new InvalidOperationException($"seat {s} paid more than it had: {a}");
            }
            for (int s = 0; s < N; s++)
            {
                if (!HasPending[s]) continue;
                var a = Pending[s]; var c = Cities[s];
                LeaderReserve[s].Remove(a.Card);
                switch (a.Type)
                {
                    case ActionType.Recruit:
                    {
                        var l = Cat.Leaders[a.Card];
                        int paid = c.LeaderCost(l);
                        c.AddLeader(l);
                        recruited.Add((s, l));
                        Emit(CEventType.LeaderRecruited, s, a.Card, paid);
                        break;
                    }
                    case ActionType.LeaderStage:
                    {
                        var st = c.NextStage;
                        LeaderStageCards[s].Add(a.Card);
                        c.AddStage(st);
                        stageCoins.Add((s, st));
                        if (st.E.DiscardBuild) _discardQueue.Add(s);
                        Emit(CEventType.LeaderStaged, s, c.Stages, a.PayLeft, a.PayRight);
                        break;
                    }
                    case ActionType.LeaderSell:
                    {
                        int gain = Config.LeaderSellCoins;
                        LeaderDiscard.Add(a.Card);
                        c.Coins += gain; c.CoinsFromSales += gain;
                        Emit(CEventType.LeaderSold, s, a.Card, gain);
                        break;
                    }
                }
            }
            Income(income);
            foreach (var (s, l) in recruited) GainCoins(s, l.E, -3);
            foreach (var (s, st) in stageCoins) { GainCoins(s, st.E, -1); LeaderBonus(s, Cities[s].StageCoins); }
            CheckScienceSets();
            ContinueDiscardBuilds();
        }

        private void GainCoins(int s, Effects e, int source)
        {
            int k = Scoring.ImmediateCoins(e, Cities, s);
            if (k <= 0) return;
            Cities[s].Coins += k; Cities[s].CoinsFromEffects += k;
            Emit(CEventType.CoinsGained, s, k, source);
        }

        private readonly int[] _sets = new int[8];
        private void CheckScienceSets()
        {
            for (int s = 0; s < N; s++)
            {
                int now = Cities[s].ScienceSets;
                if (now > _sets[s]) Emit(CEventType.ScienceSet, s, now);
                _sets[s] = now;
            }
        }

        private void BuildFromDiscard(int s, int card)
        {
            var c = Cities[s]; var d = Cat[card];
            Discard.Remove(card);
            c.AddCard(d); c.DiscardBuilds++;
            Emit(CEventType.Built, s, card, 0, 0, 3);
            GainCoins(s, d.E, card);
            CheckScienceSets();
        }

        private void EndOfRound()
        {
            if (Round == Rounds && !_lastCardsDiscarded)
            {
                _lastCardsDiscarded = true;
                for (int s = 0; s < N; s++)
                    if (!Cities[s].HasLastCard && Hands[s].Count > 0) DiscardLast(s);
            }
            ContinueDiscardBuilds();
        }

        private void DiscardLast(int s)
        {
            foreach (int id in Hands[s]) { Discard.Add(id); Emit(CEventType.LastCardDiscarded, s, id); }
            Hands[s].Clear();
        }

        private void ContinueDiscardBuilds()
        {
            while (_discardQueue.Count > 0)
            {
                int s = _discardQueue[0];
                Phase = Phase.DiscardBuild;
                CurrentPlayer = s;
                LegalFor(s, _scratch);
                if (_scratch.Count > 1 && s != Neutral) return;               // a real choice: wait for the seat
                if (_scratch.Count > 1) BuildFromDiscard(s, NeutralDiscardPick(_scratch));
                _discardQueue.RemoveAt(0);
            }
            CurrentPlayer = -1;
            if (_leaderRound) { _leaderRound = false; BeginRound(); return; }
            NextRound();
        }

        private int NeutralDiscardPick(List<CAction> legal) => legal[_rng.Next(legal.Count - 1)].Card;

        private void NextRound()
        {
            if (Round < Rounds)
            {
                // Era I and III pass to the left neighbour, era II to the right.
                var old = Hands.Select(h => new List<int>(h)).ToArray();
                for (int s = 0; s < N; s++)
                {
                    int to = Era == 2 ? Right(s) : Left(s);
                    Hands[to].Clear(); Hands[to].AddRange(old[s]);
                    Passed[s].Clear(); Passed[s].AddRange(old[s]);
                }
                Round++;
                BeginRound();
                return;
            }
            if (Round == Rounds && Enumerable.Range(0, N).Any(s => Cities[s].HasLastCard && Hands[s].Count == 1))
            {
                Round = Rounds + 1;
                BeginRound();
                return;
            }
            for (int s = 0; s < N; s++) if (Hands[s].Count > 0) DiscardLast(s);
            EndEra();
        }

        private void EndEra()
        {
            int win = Config.WinPoints[Era], loss = Config.LossPoints[Era];
            for (int s = 0; s < N; s++)
            {
                var c = Cities[s]; int wins = 0;
                foreach (int nb in new[] { Left(s), Right(s) })
                {
                    int o = Cities[nb].Shields, result = c.Shields > o ? 1 : c.Shields < o ? -1 : 0;
                    if (result > 0) { c.ConflictPoints += win; c.Victories++; c.Coins += Config.ConflictCoins; c.CoinsFromConflicts += Config.ConflictCoins; wins++; }
                    else if (result < 0) { c.ConflictPoints += loss; c.Defeats++; }
                    Emit(CEventType.Conflict, s, nb, result, result > 0 ? win : result < 0 ? loss : 0);
                }
                if (wins == 2) c.DominantEras |= 1 << Era;
            }
            Emit(CEventType.EraEnded, -1, Era);
            if (Era < 3) StartEra(Era + 1);
            else EndGame();
        }

        private void EndGame()
        {
            Phase = Phase.GameOver; CurrentPlayer = -1;
            for (int s = 0; s < N; s++)
            {
                foreach (int id in LeaderReserve[s]) { LeaderDiscard.Add(id); Emit(CEventType.LeaderLost, s, id); }
                LeaderReserve[s].Clear();
            }
            Final = new ScoreSheet[N];
            for (int s = 0; s < N; s++) Final[s] = Scoring.Score(Cities, s, Config.CoinsPerPoint);
            int best = int.MinValue, bestCoins = int.MinValue;
            for (int s = 0; s < N; s++)
            {
                if (s == Neutral) continue;
                int t = Final[s].Total, k = Cities[s].Coins;
                if (t > best || (t == best && k > bestCoins)) { best = t; bestCoins = k; }
            }
            Winners = Enumerable.Range(0, N).Where(s => s != Neutral && Final[s].Total == best && Cities[s].Coins == bestCoins).ToArray();
            Emit(CEventType.GameEnded, -1, Winners.Length == 1 ? Winners[0] : -1, best);
        }

        // ---------------------------------------------------------------- queries

        /// <summary>The current score sheet of a seat (final once the game is over).</summary>
        public ScoreSheet Score(int seat) => IsOver ? Final[seat] : Scoring.Score(Cities, seat, Config.CoinsPerPoint);

        /// <summary>Every card id in this game (the three era decks as dealt, guilds included).</summary>
        public IEnumerable<int> CardsInGame() =>
            Enumerable.Range(1, 3).SelectMany(e => Cat.EraCards(e, N).Select(c => c.Id)).Concat(GuildsInPlay);

        /// <summary>A hash of the whole state, hidden parts included (determinism and replay checks).</summary>
        public ulong StateHash()
        {
            ulong h = Rng.Mix((ulong)Era, (ulong)Round * 31UL + (ulong)Phase);
            void Add(long v) { h = Rng.Mix(h, unchecked((ulong)v)); }
            Add(CurrentPlayer); Add(ActionCount); Add(unchecked((long)_rng.State));
            for (int s = 0; s < N; s++)
            {
                var c = Cities[s];
                Add(c.Coins); Add(c.Shields); Add(c.Stages); Add(c.Monument * 2 + c.Side); Add(c.ConflictPoints); Add(c.Victories); Add(c.Defeats);
                Add(c.FreeBuildUsed ? 1 : 0);
                if (HasPending[s]) { Add((int)Pending[s].Type); Add(Pending[s].Card); Add(Pending[s].PayLeft); Add(Pending[s].PayRight); } else Add(-7);
                foreach (int id in c.Built) Add(id);
                Add(-1);
                foreach (int id in Hands[s]) Add(id);
                Add(-2);
                foreach (int id in StageCards[s]) Add(id);
                Add(-3);
            }
            foreach (int id in Discard) Add(id);
            for (int e = 1; e <= 3; e++) { Add(-10 - e); foreach (int id in Decks[e]) Add(id); }
            foreach (int s in _discardQueue) Add(s);
            if (Config.Leaders)
            {
                Add(-20); Add(LeaderPick); Add(_leaderRound ? 1 : 0);
                for (int s = 0; s < N; s++)
                {
                    var c = Cities[s];
                    foreach (int id in c.Leaders) Add(id);
                    Add(-21); foreach (int id in LeaderHands[s]) Add(id);
                    Add(-22); foreach (int id in LeaderReserve[s]) Add(id);
                    Add(-23); foreach (int id in LeaderStageCards[s]) Add(id);
                    Add(-24); foreach (int id in LeaderPassed[s]) Add(id);
                }
                Add(-25); foreach (int id in LeaderDiscard) Add(id);
                Add(-26); foreach (int id in LeaderDeck) Add(id);
            }
            return h;
        }
    }
}
