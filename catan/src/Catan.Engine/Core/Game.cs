using System;
using System.Collections.Generic;

namespace Catan.Core
{
    public struct OwnedDevCard
    {
        public DevCard Card;
        public int BoughtTurn;
    }

    public sealed class PlayerStats
    {
        public int ResourcesProduced, ResourcesSpent, ResourcesDiscarded, ResourcesStolen, ResourcesLostToRobber;
        public int RoadsBuilt, SettlementsBuilt, CitiesBuilt, DevCardsBought, DevCardsPlayed;
        public int TradesProposed, TradesCompleted, MaritimeTrades, RobberMoves;
        public int ResourcesLostToInfection;   // combined game only
    }

    /// <summary>
    /// The authoritative CATAN game state and rules. Everything that changes the game goes through
    /// <see cref="Apply"/>; an illegal action returns false and leaves the state untouched.
    /// </summary>
    public sealed class Game
    {
        // --- Hooks for the combined CATAN + Outbreak game. Null in plain CATAN, where they change nothing. ---
        /// <summary>True when the building on this vertex produces nothing (its district is infected).</summary>
        public Func<int, bool> ProductionBlocked;
        /// <summary>Optional hook (three-game match): a hex for which this returns true produces nothing for anyone; the
        /// goods are recorded as lost to infection. Null (default): no effect.</summary>
        public Func<int, bool> HexProductionBlocked;
        /// <summary>False when this player may not win yet even with enough victory points.</summary>
        public Func<int, bool> VictoryGate;

        public readonly GameConfig Config;
        public readonly Board Board;
        public readonly BoardTopology Topo;
        public readonly int N;
        private readonly Rng _rng;

        // --- Supply ---
        public readonly int[] Bank = new int[Res.Count];
        private readonly List<DevCard> _deck = new List<DevCard>();
        private int _deckPos;
        public int DevDeckRemaining => _deck.Count - _deckPos;
        public readonly int ResourcesPerType;
        public readonly int[] DevCardTotals;

        // --- Players ---
        public readonly int[][] Hand;              // [player][resource]
        public readonly List<OwnedDevCard>[] DevHand;
        public readonly int[][] DevPlayed;         // [player][card type] played face up
        public readonly int[] RoadsLeft, SettlementsLeft, CitiesLeft;
        public readonly int[] RoadLength;
        public readonly PlayerStats[] Stats;
        public const int RoadPieces = 15, SettlementPieces = 5, CityPieces = 4;

        // --- Board pieces ---
        public readonly int[] VertexOwner;
        public readonly bool[] VertexCity;
        public readonly int[] EdgeOwner;
        public int RobberHex { get; private set; }
        public int LongestRoadHolder { get; private set; } = -1;
        public int LargestArmyHolder { get; private set; } = -1;

        // --- Turn state ---
        public Phase Phase { get; private set; }
        public int Turn { get; private set; }             // 0 during setup, then 1, 2, ...
        public int FirstPlayer { get; private set; }
        public int Player1 { get; private set; } = -1;    // the player whose turn it is
        public int Player2 { get; private set; } = -1;    // paired player (5-6 players), else -1
        public int TurnOwner { get; private set; } = -1;  // player 1, or player 2 during the paired action phase
        public bool InPairedPhase { get; private set; }
        public bool HasRolled { get; private set; }
        public bool DevCardPlayedThisPhase { get; private set; }
        public int Die1 { get; private set; }
        public int Die2 { get; private set; }
        public int LastRoll => Die1 + Die2;

        // Setup
        private int[] _setupOrder;
        public int SetupIndex { get; private set; }
        public int LastSetupVertex { get; private set; } = -1;

        // Sub-phases
        public readonly int[] PendingDiscard;
        private Phase _resumePhase;
        private readonly List<int> _stealCandidates = new List<int>();
        public IReadOnlyList<int> StealCandidates => _stealCandidates;
        public int FreeRoadsLeft { get; private set; }
        public int FreeResourcesLeft { get; private set; }

        // Domestic trade in progress
        public int TradeGive { get; private set; }   // packed bundle offered by player 1
        public int TradeGet { get; private set; }    // packed bundle player 1 wants
        private readonly List<int> _tradeResponders = new List<int>();
        private int _tradeResponderIdx;
        public readonly bool[] TradeAccepted;
        public IReadOnlyList<int> TradeResponders => _tradeResponders;

        // Outcome
        public int Winner { get; private set; } = -1;
        public bool Truncated { get; private set; }
        public bool IsOver => Phase == Phase.GameOver;
        public int ActionCount { get; private set; }
        public int RejectedActionCount { get; private set; }

        public readonly List<GameEvent> Log = new List<GameEvent>();

        public Game(GameConfig config)
        {
            config.Validate();
            Config = config.Clone();
            N = Config.Players;
            _rng = new Rng(Rng.Mix(Config.Seed, 0xCA7A9));
            Board = Board.Generate(Config.Extended, _rng, Config.Layout);
            Topo = Board.Topo;

            ResourcesPerType = Config.Extended ? 24 : 19;
            for (int r = 0; r < Res.Count; r++) Bank[r] = ResourcesPerType;
            // Knight, VP, Road Building, Year of Plenty, Monopoly
            DevCardTotals = Config.Extended ? new[] { 20, 5, 3, 3, 3 } : new[] { 14, 5, 2, 2, 2 };
            for (int t = 0; t < DevCardTotals.Length; t++) for (int i = 0; i < DevCardTotals[t]; i++) _deck.Add((DevCard)t);
            _rng.Shuffle(_deck);

            Hand = new int[N][]; DevHand = new List<OwnedDevCard>[N]; DevPlayed = new int[N][];
            RoadsLeft = new int[N]; SettlementsLeft = new int[N]; CitiesLeft = new int[N]; RoadLength = new int[N];
            Stats = new PlayerStats[N]; PendingDiscard = new int[N]; TradeAccepted = new bool[N];
            for (int p = 0; p < N; p++)
            {
                Hand[p] = new int[Res.Count]; DevHand[p] = new List<OwnedDevCard>(); DevPlayed[p] = new int[5];
                RoadsLeft[p] = RoadPieces; SettlementsLeft[p] = SettlementPieces; CitiesLeft[p] = CityPieces;
                Stats[p] = new PlayerStats();
            }
            VertexOwner = new int[Topo.VertexCount]; VertexCity = new bool[Topo.VertexCount]; EdgeOwner = new int[Topo.EdgeCount];
            for (int v = 0; v < VertexOwner.Length; v++) VertexOwner[v] = -1;
            for (int e = 0; e < EdgeOwner.Length; e++) EdgeOwner[e] = -1;
            RobberHex = Board.InitialRobberHex;

            // Starting player: highest die roll. A roll-off between equal players is a uniform random choice.
            FirstPlayer = _rng.Next(N);
            _setupOrder = new int[2 * N];
            for (int i = 0; i < N; i++) { _setupOrder[i] = (FirstPlayer + i) % N; _setupOrder[2 * N - 1 - i] = (FirstPlayer + i) % N; }
            Phase = Phase.SetupSettlement;
            SetupIndex = 0;
            Emit(EventType.GameStarted, -1, FirstPlayer);
        }

        /// <summary>
        /// Three-game match (docs/match/DECISIONS.md): starts this newly constructed game (same seed, so the same board)
        /// from given settlements instead of the setup round. Player p gets settlements on spots[p][0] and spots[p][1]
        /// (no roads), takes starting resources from the second as in setup, and the first turn is firstPlayer's.
        /// Dice and the development deck use a new stream so the new game does not repeat the old one.
        /// Additive: games that do not call this are unchanged.
        /// </summary>
        /// <summary>
        /// Scenario rollouts (docs/training/TRAINING_APPROACH.md section 2): forgets the game's own future by reseeding
        /// the generator (dice, robber steals) and reshuffling the undrawn development cards from <paramref name="seed"/>.
        /// The undrawn cards are put in a canonical order first, so the result depends only on which cards are undrawn
        /// and on the seed, never on the original deck order. Drawn and held cards are untouched. Additive: games that
        /// do not call this are unchanged.
        /// </summary>
        public void RerandomiseFuture(ulong seed)
        {
            _rng.Reseed(seed);
            int n = _deck.Count - _deckPos;
            if (n <= 1) return;
            var rest = _deck.GetRange(_deckPos, n);
            rest.Sort();
            _rng.Shuffle(rest);
            for (int i = 0; i < n; i++) _deck[_deckPos + i] = rest[i];
        }

        public void StartFromPreset(int[][] spots, int firstPlayer, ulong stream)
        {
            if (Phase != Phase.SetupSettlement || SetupIndex != 0) throw new InvalidOperationException("A preset start needs a game that has not begun its setup.");
            if (spots == null || spots.Length != N) throw new ArgumentException("One pair of spots per player.");
            if (firstPlayer < 0 || firstPlayer >= N) throw new ArgumentOutOfRangeException(nameof(firstPlayer));
            _rng.Reseed(Rng.Mix(Config.Seed, stream));
            _rng.Shuffle(_deck);
            _deckPos = 0;
            for (int i = 0; i < 2; i++)
                for (int p = 0; p < N; p++)
                {
                    int v = spots[p][i];
                    if (v < 0 || v >= Topo.VertexCount || VertexOwner[v] >= 0) throw new ArgumentException($"Spot {v} of player {p} is not free.");
                    foreach (int w in Topo.VertexNeighbors[v]) if (VertexOwner[w] >= 0) throw new ArgumentException($"Spot {v} of player {p} breaks the distance rule.");
                    PutSettlement(p, v, true);
                    if (i == 1)
                        foreach (int h in Topo.VertexHexes[v])
                        {
                            int r = Res.Produces(Board.HexTerrain[h]);
                            if (r < 0 || Bank[r] == 0) continue;
                            Bank[r]--; Hand[p][r]++;
                            Emit(EventType.StartingResources, p, r, 1);
                        }
                }
            SetupIndex = _setupOrder.Length;
            FirstPlayer = firstPlayer;
            StartTurn(firstPlayer);
        }

        // ================================================================ Queries

        /// <summary>The player who must make the next decision, or -1 when the game is over.</summary>
        public int CurrentPlayer
        {
            get
            {
                switch (Phase)
                {
                    case Phase.SetupSettlement:
                    case Phase.SetupRoad: return _setupOrder[SetupIndex];
                    case Phase.Discard:
                        for (int i = 0; i < N; i++) { int p = (Player1 + i) % N; if (PendingDiscard[p] > 0) return p; }
                        return -1;
                    case Phase.TradeResponse: return _tradeResponders[_tradeResponderIdx];
                    case Phase.GameOver: return -1;
                    default: return TurnOwner;
                }
            }
        }

        public int HandSize(int p) { int t = 0; for (int r = 0; r < Res.Count; r++) t += Hand[p][r]; return t; }
        public int BankTotal() { int t = 0; for (int r = 0; r < Res.Count; r++) t += Bank[r]; return t; }
        public int SettlementsOnBoard(int p) => SettlementPieces - SettlementsLeft[p];
        public int CitiesOnBoard(int p) => CityPieces - CitiesLeft[p];
        public int RoadsOnBoard(int p) => RoadPieces - RoadsLeft[p];
        public int KnightsPlayed(int p) => DevPlayed[p][(int)DevCard.Knight];
        public int HiddenVictoryPoints(int p) { int n = 0; foreach (var c in DevHand[p]) if (c.Card == DevCard.VictoryPoint) n++; return n; }

        /// <summary>Victory points visible to everyone (excludes unrevealed Victory Point cards).</summary>
        public int PublicVictoryPoints(int p)
        {
            int vp = SettlementsOnBoard(p) + 2 * CitiesOnBoard(p);
            if (LongestRoadHolder == p) vp += 2;
            if (LargestArmyHolder == p) vp += 2;
            return vp;
        }
        public int TotalVictoryPoints(int p) => PublicVictoryPoints(p) + HiddenVictoryPoints(p);

        public int MaritimeRate(int p, int r)
        {
            int rate = 4;
            for (int v = 0; v < VertexOwner.Length; v++)
            {
                if (VertexOwner[v] != p) continue;
                int h = Board.VertexHarbour[v];
                if (h == r) return 2;
                if (h == Harbour.Generic) rate = 3;
            }
            return rate;
        }

        public bool CanAfford(int p, int[] cost) { for (int r = 0; r < Res.Count; r++) if (Hand[p][r] < cost[r]) return false; return true; }

        /// <summary>Distance rule: the vertex and all adjacent vertices are empty.</summary>
        public bool VertexOpen(int v)
        {
            if (VertexOwner[v] != -1) return false;
            foreach (int n in Topo.VertexNeighbors[v]) if (VertexOwner[n] != -1) return false;
            return true;
        }

        public bool RoadConnects(int p, int e)
        {
            return EndConnects(p, Topo.EdgeA[e], e) || EndConnects(p, Topo.EdgeB[e], e);
        }
        private bool EndConnects(int p, int v, int exceptEdge)
        {
            if (VertexOwner[v] == p) return true;
            if (VertexOwner[v] != -1) return false; // cannot build past an opponent's building
            foreach (int e in Topo.VertexEdges[v]) if (e != exceptEdge && EdgeOwner[e] == p) return true;
            return false;
        }

        public bool CanPlaceRoadAt(int p, int e) => EdgeOwner[e] == -1 && RoadConnects(p, e);

        public bool CanPlaceSettlementAt(int p, int v)
        {
            if (!VertexOpen(v)) return false;
            foreach (int e in Topo.VertexEdges[v]) if (EdgeOwner[e] == p) return true;
            return false;
        }

        public bool HasAnyRoadSpot(int p)
        {
            for (int e = 0; e < EdgeOwner.Length; e++) if (CanPlaceRoadAt(p, e)) return true;
            return false;
        }

        /// <summary>A development card of this type that was not bought during the current turn.</summary>
        public bool HasPlayableDevCard(int p, DevCard c)
        {
            foreach (var d in DevHand[p]) if (d.Card == c && d.BoughtTurn < Turn) return true;
            return false;
        }

        private bool CanPlayDev(int p) =>
            p == TurnOwner && !DevCardPlayedThisPhase &&
            ((Phase == Phase.PreRoll) || Phase == Phase.Main);

        /// <summary>Player 1 may propose domestic trades during their action phase; player 2 may not trade with players.</summary>
        public bool CanProposeTrade(int p) => Phase == Phase.Main && p == TurnOwner && !InPairedPhase && HandSize(p) > 0;

        // ================================================================ Legal actions

        /// <summary>
        /// Fills <paramref name="list"/> with every legal action for the current decision, except domestic trade
        /// proposals (unbounded bundles); use <see cref="CanProposeTrade"/> and <see cref="IsLegal"/> for those.
        /// </summary>
        public void GetLegalActions(List<GameAction> list)
        {
            list.Clear();
            int p = CurrentPlayer;
            switch (Phase)
            {
                case Phase.SetupSettlement:
                    for (int v = 0; v < Topo.VertexCount; v++) if (VertexOpen(v)) list.Add(new GameAction(ActionType.PlaceSettlement, v));
                    break;
                case Phase.SetupRoad:
                    foreach (int e in Topo.VertexEdges[LastSetupVertex]) if (EdgeOwner[e] == -1) list.Add(new GameAction(ActionType.PlaceRoad, e));
                    break;
                case Phase.PreRoll:
                    list.Add(GameAction.Simple(ActionType.RollDice));
                    AddDevPlays(p, list);
                    break;
                case Phase.Main:
                    list.Add(GameAction.Simple(ActionType.EndTurn));
                    if (RoadsLeft[p] > 0 && CanAfford(p, Costs.Road))
                        for (int e = 0; e < Topo.EdgeCount; e++) if (CanPlaceRoadAt(p, e)) list.Add(new GameAction(ActionType.PlaceRoad, e));
                    if (SettlementsLeft[p] > 0 && CanAfford(p, Costs.Settlement))
                        for (int v = 0; v < Topo.VertexCount; v++) if (CanPlaceSettlementAt(p, v)) list.Add(new GameAction(ActionType.PlaceSettlement, v));
                    if (CitiesLeft[p] > 0 && CanAfford(p, Costs.City))
                        for (int v = 0; v < Topo.VertexCount; v++) if (VertexOwner[v] == p && !VertexCity[v]) list.Add(new GameAction(ActionType.BuildCity, v));
                    if (DevDeckRemaining > 0 && CanAfford(p, Costs.DevCard)) list.Add(GameAction.Simple(ActionType.BuyDevCard));
                    AddDevPlays(p, list);
                    for (int g = 0; g < Res.Count; g++)
                    {
                        if (Hand[p][g] < 2) continue;
                        int rate = MaritimeRate(p, g);
                        if (Hand[p][g] < rate) continue;
                        for (int w = 0; w < Res.Count; w++) if (w != g && Bank[w] > 0) list.Add(new GameAction(ActionType.MaritimeTrade, g, w));
                    }
                    break;
                case Phase.Discard:
                    for (int r = 0; r < Res.Count; r++) if (Hand[p][r] > 0) list.Add(new GameAction(ActionType.Discard, r));
                    break;
                case Phase.MoveRobber:
                    for (int h = 0; h < Topo.HexCount; h++) if (h != RobberHex) list.Add(new GameAction(ActionType.MoveRobber, h));
                    break;
                case Phase.Steal:
                    foreach (int v in _stealCandidates) list.Add(new GameAction(ActionType.StealFrom, v));
                    break;
                case Phase.RoadBuilding:
                    for (int e = 0; e < Topo.EdgeCount; e++) if (CanPlaceRoadAt(p, e)) list.Add(new GameAction(ActionType.PlaceRoad, e));
                    break;
                case Phase.YearOfPlenty:
                    for (int r = 0; r < Res.Count; r++) if (Bank[r] > 0) list.Add(new GameAction(ActionType.TakeResource, r));
                    break;
                case Phase.TradeResponse:
                    list.Add(GameAction.Simple(ActionType.AcceptTrade));
                    list.Add(GameAction.Simple(ActionType.RejectTrade));
                    break;
                case Phase.TradeConfirm:
                    for (int q = 0; q < N; q++) if (TradeAccepted[q]) list.Add(new GameAction(ActionType.ConfirmTrade, q));
                    list.Add(GameAction.Simple(ActionType.CancelTrade));
                    break;
            }
        }

        private void AddDevPlays(int p, List<GameAction> list)
        {
            if (!CanPlayDev(p)) return;
            if (HasPlayableDevCard(p, DevCard.Knight)) list.Add(GameAction.Simple(ActionType.PlayKnight));
            if (HasPlayableDevCard(p, DevCard.RoadBuilding) && RoadsLeft[p] > 0 && HasAnyRoadSpot(p)) list.Add(GameAction.Simple(ActionType.PlayRoadBuilding));
            if (HasPlayableDevCard(p, DevCard.YearOfPlenty) && BankTotal() > 0) list.Add(GameAction.Simple(ActionType.PlayYearOfPlenty));
            if (HasPlayableDevCard(p, DevCard.Monopoly))
                for (int r = 0; r < Res.Count; r++) list.Add(new GameAction(ActionType.PlayMonopoly, r));
        }

        /// <summary>Whether the current decider may take this action now.</summary>
        public bool IsLegal(GameAction a)
        {
            if (Phase == Phase.GameOver) return false;
            int p = CurrentPlayer;
            switch (a.Type)
            {
                case ActionType.ProposeTrade:
                {
                    if (!CanProposeTrade(p)) return false;
                    if (a.Give == 0 || a.Get == 0) return false;
                    for (int r = 0; r < Res.Count; r++)
                    {
                        int g = Bundle.Count(a.Give, r), w = Bundle.Count(a.Get, r);
                        if (g > 0 && w > 0) return false;  // no like-for-like: you may not give cards away
                        if (Hand[p][r] < g) return false;
                    }
                    return true;
                }
                case ActionType.AcceptTrade:
                    return Phase == Phase.TradeResponse && Holds(p, TradeGet);
                case ActionType.PlaceSettlement:
                    if (a.Arg < 0 || a.Arg >= Topo.VertexCount) return false;
                    if (Phase == Phase.SetupSettlement) return VertexOpen(a.Arg);
                    return Phase == Phase.Main && SettlementsLeft[p] > 0 && CanAfford(p, Costs.Settlement) && CanPlaceSettlementAt(p, a.Arg);
                case ActionType.PlaceRoad:
                    if (a.Arg < 0 || a.Arg >= Topo.EdgeCount) return false;
                    if (Phase == Phase.SetupRoad) return EdgeOwner[a.Arg] == -1 && (Topo.EdgeA[a.Arg] == LastSetupVertex || Topo.EdgeB[a.Arg] == LastSetupVertex);
                    if (Phase == Phase.RoadBuilding) return CanPlaceRoadAt(p, a.Arg);
                    return Phase == Phase.Main && RoadsLeft[p] > 0 && CanAfford(p, Costs.Road) && CanPlaceRoadAt(p, a.Arg);
                case ActionType.BuildCity:
                    if (a.Arg < 0 || a.Arg >= Topo.VertexCount) return false;
                    return Phase == Phase.Main && CitiesLeft[p] > 0 && CanAfford(p, Costs.City) && VertexOwner[a.Arg] == p && !VertexCity[a.Arg];
                case ActionType.MaritimeTrade:
                    if (Phase != Phase.Main || a.Arg < 0 || a.Arg >= Res.Count || a.Arg2 < 0 || a.Arg2 >= Res.Count || a.Arg == a.Arg2) return false;
                    return Hand[p][a.Arg] >= MaritimeRate(p, a.Arg) && Bank[a.Arg2] > 0;
                case ActionType.PlayMonopoly:
                    if (a.Arg < 0 || a.Arg >= Res.Count) return false;
                    return CanPlayDev(p) && HasPlayableDevCard(p, DevCard.Monopoly);
                case ActionType.Discard:
                    return Phase == Phase.Discard && a.Arg >= 0 && a.Arg < Res.Count && Hand[p][a.Arg] > 0;
                case ActionType.TakeResource:
                    return Phase == Phase.YearOfPlenty && a.Arg >= 0 && a.Arg < Res.Count && Bank[a.Arg] > 0;
                case ActionType.MoveRobber:
                    return Phase == Phase.MoveRobber && a.Arg >= 0 && a.Arg < Topo.HexCount && a.Arg != RobberHex;
                case ActionType.StealFrom:
                    return Phase == Phase.Steal && _stealCandidates.Contains(a.Arg);
                case ActionType.ConfirmTrade:
                    return Phase == Phase.TradeConfirm && a.Arg >= 0 && a.Arg < N && TradeAccepted[a.Arg];
                case ActionType.RollDice: return Phase == Phase.PreRoll;
                case ActionType.EndTurn: return Phase == Phase.Main;
                case ActionType.BuyDevCard: return Phase == Phase.Main && DevDeckRemaining > 0 && CanAfford(p, Costs.DevCard);
                case ActionType.PlayKnight: return CanPlayDev(p) && HasPlayableDevCard(p, DevCard.Knight);
                case ActionType.PlayRoadBuilding: return CanPlayDev(p) && HasPlayableDevCard(p, DevCard.RoadBuilding) && RoadsLeft[p] > 0 && HasAnyRoadSpot(p);
                case ActionType.PlayYearOfPlenty: return CanPlayDev(p) && HasPlayableDevCard(p, DevCard.YearOfPlenty) && BankTotal() > 0;
                case ActionType.RejectTrade: return Phase == Phase.TradeResponse;
                case ActionType.CancelTrade: return Phase == Phase.TradeConfirm;
                default: return false;
            }
        }

        private bool Holds(int p, int bundle)
        {
            for (int r = 0; r < Res.Count; r++) if (Hand[p][r] < Bundle.Count(bundle, r)) return false;
            return true;
        }

        // ================================================================ Applying actions

        /// <summary>Apply an action for the current decider. Returns false (state unchanged) if illegal.</summary>
        public bool Apply(GameAction a)
        {
            if (!IsLegal(a)) { RejectedActionCount++; return false; }
            ActionCount++;
            Execute(a);
            if (Phase != Phase.GameOver) CheckWin();
            if (Phase != Phase.GameOver && ActionCount >= Config.MaxActions) Truncate(1);
            return true;
        }

        /// <summary>Apply on behalf of a specific player; rejected if that player is not the one to decide.</summary>
        public bool Apply(int player, GameAction a)
        {
            if (player != CurrentPlayer) { RejectedActionCount++; return false; }
            return Apply(a);
        }

        private void Execute(GameAction a)
        {
            int p = CurrentPlayer;
            switch (a.Type)
            {
                case ActionType.PlaceSettlement:
                    if (Phase == Phase.SetupSettlement)
                    {
                        PutSettlement(p, a.Arg, true);
                        LastSetupVertex = a.Arg;
                        if (SetupIndex >= N)
                        {
                            // Second settlement: one resource per adjacent producing hex.
                            foreach (int h in Topo.VertexHexes[a.Arg])
                            {
                                int r = Res.Produces(Board.HexTerrain[h]);
                                if (r < 0 || Bank[r] == 0) continue;
                                Bank[r]--; Hand[p][r]++;
                                Emit(EventType.StartingResources, p, r, 1);
                            }
                        }
                        Phase = Phase.SetupRoad;
                    }
                    else
                    {
                        Pay(p, Costs.Settlement);
                        PutSettlement(p, a.Arg, false);
                    }
                    break;

                case ActionType.PlaceRoad:
                    if (Phase == Phase.SetupRoad)
                    {
                        PutRoad(p, a.Arg, true, setup: true);
                        SetupIndex++;
                        if (SetupIndex >= _setupOrder.Length) StartTurn(FirstPlayer);
                        else Phase = Phase.SetupSettlement;
                    }
                    else if (Phase == Phase.RoadBuilding)
                    {
                        PutRoad(p, a.Arg, true);
                        FreeRoadsLeft--;
                        if (FreeRoadsLeft <= 0 || RoadsLeft[p] == 0 || !HasAnyRoadSpot(p)) { FreeRoadsLeft = 0; Phase = _resumePhase; }
                    }
                    else
                    {
                        Pay(p, Costs.Road);
                        PutRoad(p, a.Arg, false);
                    }
                    break;

                case ActionType.BuildCity:
                    Pay(p, Costs.City);
                    VertexCity[a.Arg] = true;
                    CitiesLeft[p]--; SettlementsLeft[p]++;
                    Stats[p].CitiesBuilt++;
                    Emit(EventType.CityBuilt, p, a.Arg);
                    break;

                case ActionType.BuyDevCard:
                {
                    Pay(p, Costs.DevCard);
                    var card = _deck[_deckPos++];
                    DevHand[p].Add(new OwnedDevCard { Card = card, BoughtTurn = Turn });
                    Stats[p].DevCardsBought++;
                    Emit(EventType.DevCardBought, p, (int)card);
                    break;
                }

                case ActionType.RollDice:
                    if (_forcedDie1 > 0) { Die1 = _forcedDie1; Die2 = _forcedDie2; _forcedDie1 = _forcedDie2 = 0; }
                    else { Die1 = _rng.Next(6) + 1; Die2 = _rng.Next(6) + 1; }
                    HasRolled = true;
                    Emit(EventType.DiceRolled, p, Die1, Die2);
                    if (Die1 + Die2 == 7) StartSevenResolution();
                    else { Produce(Die1 + Die2); Phase = Phase.Main; }
                    break;

                case ActionType.EndTurn:
                    Emit(EventType.TurnEnded, p);
                    if (Config.PairedPlayers && !InPairedPhase)
                    {
                        InPairedPhase = true;
                        TurnOwner = Player2;
                        DevCardPlayedThisPhase = false;
                        Phase = Phase.Main;
                        Emit(EventType.PairedPhaseStarted, Player2);
                    }
                    else StartTurn((Player1 + 1) % N);
                    break;

                case ActionType.PlayKnight:
                    UseDevCard(p, DevCard.Knight);
                    UpdateLargestArmy(p);
                    _resumePhase = Phase;
                    Phase = Phase.MoveRobber;
                    break;

                case ActionType.PlayRoadBuilding:
                    UseDevCard(p, DevCard.RoadBuilding);
                    _resumePhase = Phase;
                    FreeRoadsLeft = Math.Min(2, RoadsLeft[p]);
                    Phase = Phase.RoadBuilding;
                    break;

                case ActionType.PlayYearOfPlenty:
                    UseDevCard(p, DevCard.YearOfPlenty);
                    _resumePhase = Phase;
                    FreeResourcesLeft = 2;
                    Phase = Phase.YearOfPlenty;
                    break;

                case ActionType.PlayMonopoly:
                {
                    UseDevCard(p, DevCard.Monopoly);
                    int r = a.Arg, total = 0;
                    for (int q = 0; q < N; q++)
                    {
                        if (q == p) continue;
                        total += Hand[q][r]; Hand[q][r] = 0;
                    }
                    Hand[p][r] += total;
                    Emit(EventType.MonopolyTaken, p, r, total);
                    break;
                }

                case ActionType.TakeResource:
                    Bank[a.Arg]--; Hand[p][a.Arg]++;
                    FreeResourcesLeft--;
                    Emit(EventType.YearOfPlentyTaken, p, a.Arg);
                    if (FreeResourcesLeft <= 0 || BankTotal() == 0) { FreeResourcesLeft = 0; Phase = _resumePhase; }
                    break;

                case ActionType.Discard:
                    Hand[p][a.Arg]--; Bank[a.Arg]++;
                    PendingDiscard[p]--;
                    Stats[p].ResourcesDiscarded++;
                    Emit(EventType.Discarded, p, a.Arg);
                    if (CurrentPlayer == -1) Phase = Phase.MoveRobber;
                    break;

                case ActionType.MoveRobber:
                    RobberHex = a.Arg;
                    Stats[p].RobberMoves++;
                    Emit(EventType.RobberMoved, p, a.Arg);
                    _stealCandidates.Clear();
                    foreach (int v in Topo.HexVertices[a.Arg])
                    {
                        int o = VertexOwner[v];
                        if (o >= 0 && o != p && HandSize(o) > 0 && !_stealCandidates.Contains(o)) _stealCandidates.Add(o);
                    }
                    _stealCandidates.Sort();
                    if (_stealCandidates.Count == 0) Phase = _resumePhase;
                    else if (_stealCandidates.Count == 1) { StealFrom(p, _stealCandidates[0]); Phase = _resumePhase; }
                    else Phase = Phase.Steal;
                    break;

                case ActionType.StealFrom:
                    StealFrom(p, a.Arg);
                    Phase = _resumePhase;
                    break;

                case ActionType.MaritimeTrade:
                {
                    int rate = MaritimeRate(p, a.Arg);
                    Hand[p][a.Arg] -= rate; Bank[a.Arg] += rate;
                    Bank[a.Arg2]--; Hand[p][a.Arg2]++;
                    Stats[p].MaritimeTrades++;
                    Emit(EventType.MaritimeTrade, p, a.Arg, a.Arg2, rate);
                    break;
                }

                case ActionType.ProposeTrade:
                    TradeGive = a.Give; TradeGet = a.Get;
                    Stats[p].TradesProposed++;
                    Emit(EventType.TradeProposed, p, a.Give, a.Get);
                    _tradeResponders.Clear();
                    for (int i = 1; i < N; i++)
                    {
                        int q = (p + i) % N;
                        TradeAccepted[q] = false;
                        // Players who do not hold the requested cards cannot accept; holdings are public in this variant.
                        if (Holds(q, a.Get)) _tradeResponders.Add(q);
                    }
                    TradeAccepted[p] = false;
                    _tradeResponderIdx = 0;
                    if (_tradeResponders.Count == 0) EndTradeNoDeal(p);
                    else Phase = Phase.TradeResponse;
                    break;

                case ActionType.AcceptTrade:
                case ActionType.RejectTrade:
                    TradeAccepted[p] = a.Type == ActionType.AcceptTrade;
                    Emit(a.Type == ActionType.AcceptTrade ? EventType.TradeAccepted : EventType.TradeRejected, p);
                    _tradeResponderIdx++;
                    if (_tradeResponderIdx >= _tradeResponders.Count)
                    {
                        bool any = false;
                        for (int q = 0; q < N; q++) any |= TradeAccepted[q];
                        if (any) Phase = Phase.TradeConfirm;
                        else EndTradeNoDeal(TurnOwner);
                    }
                    break;

                case ActionType.ConfirmTrade:
                {
                    int q = a.Arg;
                    for (int r = 0; r < Res.Count; r++)
                    {
                        int g = Bundle.Count(TradeGive, r), w = Bundle.Count(TradeGet, r);
                        Hand[p][r] += w - g; Hand[q][r] += g - w;
                    }
                    Stats[p].TradesCompleted++; Stats[q].TradesCompleted++;
                    Emit(EventType.TradeCompleted, p, q, TradeGive, TradeGet);
                    ClearTrade();
                    break;
                }

                case ActionType.CancelTrade:
                    Emit(EventType.TradeCancelled, p);
                    ClearTrade();
                    break;
            }
        }

        private void EndTradeNoDeal(int proposer)
        {
            Emit(EventType.TradeCancelled, proposer);
            ClearTrade();
        }

        private void ClearTrade()
        {
            TradeGive = 0; TradeGet = 0; _tradeResponders.Clear(); _tradeResponderIdx = 0;
            for (int q = 0; q < N; q++) TradeAccepted[q] = false;
            Phase = Phase.Main;
        }

        private void StartTurn(int p1)
        {
            Turn++;
            if (Turn > Config.MaxTurns) { Truncate(0); return; }
            Player1 = p1;
            Player2 = Config.PairedPlayers ? (p1 + 3) % N : -1;
            TurnOwner = p1;
            InPairedPhase = false;
            HasRolled = false;
            DevCardPlayedThisPhase = false;
            Die1 = Die2 = 0;
            Phase = Phase.PreRoll;
            Emit(EventType.TurnStarted, p1, Player2, Turn);
        }

        private void StartSevenResolution()
        {
            bool any = false;
            for (int q = 0; q < N; q++)
            {
                int n = HandSize(q);
                PendingDiscard[q] = n > 7 ? n / 2 : 0;
                any |= PendingDiscard[q] > 0;
            }
            _resumePhase = Phase.Main;
            Phase = any ? Phase.Discard : Phase.MoveRobber;
        }

        private void StealFrom(int thief, int victim)
        {
            int n = HandSize(victim);
            int k = _rng.Next(n);
            int r = 0;
            for (; r < Res.Count; r++) { if (k < Hand[victim][r]) break; k -= Hand[victim][r]; }
            Hand[victim][r]--; Hand[thief][r]++;
            Stats[thief].ResourcesStolen++; Stats[victim].ResourcesLostToRobber++;
            Emit(EventType.Stole, thief, victim, r);
        }

        private void UseDevCard(int p, DevCard c)
        {
            var hand = DevHand[p];
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].Card == c && hand[i].BoughtTurn < Turn) { hand.RemoveAt(i); break; }
            }
            DevPlayed[p][(int)c]++;
            DevCardPlayedThisPhase = true;
            Stats[p].DevCardsPlayed++;
            Emit(EventType.DevCardPlayed, p, (int)c);
        }

        private void Pay(int p, int[] cost)
        {
            for (int r = 0; r < Res.Count; r++)
            {
                Hand[p][r] -= cost[r]; Bank[r] += cost[r];
                Stats[p].ResourcesSpent += cost[r];
            }
        }

        private void PutSettlement(int p, int v, bool setup)
        {
            VertexOwner[v] = p;
            SettlementsLeft[p]--;
            Stats[p].SettlementsBuilt++;
            Emit(EventType.SettlementBuilt, p, v, setup ? 1 : 0);
            // A new settlement may cut an opponent's road.
            bool touchesOpponentRoad = false;
            foreach (int e in Topo.VertexEdges[v]) if (EdgeOwner[e] >= 0 && EdgeOwner[e] != p) touchesOpponentRoad = true;
            if (touchesOpponentRoad)
            {
                for (int q = 0; q < N; q++) RoadLength[q] = ComputeLongestRoad(q);
                UpdateLongestRoad();
            }
        }

        private void PutRoad(int p, int e, bool free, bool setup = false)
        {
            EdgeOwner[e] = p;
            RoadsLeft[p]--;
            Stats[p].RoadsBuilt++;
            Emit(EventType.RoadBuilt, p, e, setup ? 2 : free ? 1 : 0);
            RoadLength[p] = ComputeLongestRoad(p);
            UpdateLongestRoad();
        }

        private void Produce(int roll)
        {
            for (int r = 0; r < Res.Count; r++)
            {
                int total = 0, claimants = 0;
                for (int q = 0; q < N; q++) _demand[q] = 0;
                for (int h = 0; h < Topo.HexCount; h++)
                {
                    if (Board.HexNumber[h] != roll || h == RobberHex || Res.Produces(Board.HexTerrain[h]) != r) continue;
                    bool hexBlocked = HexProductionBlocked != null && HexProductionBlocked(h);
                    foreach (int v in Topo.HexVertices[h])
                    {
                        int o = VertexOwner[v];
                        if (o < 0) continue;
                        if (hexBlocked || (ProductionBlocked != null && ProductionBlocked(v)))
                        {
                            int lost = VertexCity[v] ? 2 : 1;
                            Stats[o].ResourcesLostToInfection += lost;
                            Emit(EventType.ProductionInfected, o, r, lost, v);
                            continue;
                        }
                        _demand[o] += VertexCity[v] ? 2 : 1;
                    }
                }
                for (int q = 0; q < N; q++) { total += _demand[q]; if (_demand[q] > 0) claimants++; }
                if (total == 0) continue;
                if (total <= Bank[r])
                {
                    for (int q = 0; q < N; q++) if (_demand[q] > 0) Give(q, r, _demand[q]);
                }
                else if (claimants == 1)
                {
                    // Only one player affected: they receive whatever remains in the supply.
                    for (int q = 0; q < N; q++) if (_demand[q] > 0) { Emit(EventType.ProductionBlocked, q, r, _demand[q] - Bank[r]); if (Bank[r] > 0) Give(q, r, Bank[r]); }
                }
                else Emit(EventType.ProductionBlocked, -1, r, total);
            }
        }
        private readonly int[] _demand = new int[6];

        private void Give(int q, int r, int n)
        {
            Bank[r] -= n; Hand[q][r] += n;
            Stats[q].ResourcesProduced += n;
            Emit(EventType.Produced, q, r, n);
        }

        // ================================================================ Longest Road / Largest Army

        private readonly bool[] _visited = new bool[256];

        /// <summary>Longest trail (no edge reused) through the player's roads; opponents' buildings break it.</summary>
        public int ComputeLongestRoad(int p)
        {
            int best = 0;
            for (int e = 0; e < Topo.EdgeCount; e++)
            {
                if (EdgeOwner[e] != p) continue;
                best = Math.Max(best, Dfs(p, Topo.EdgeA[e], 0));
                best = Math.Max(best, Dfs(p, Topo.EdgeB[e], 0));
            }
            return best;
        }

        private int Dfs(int p, int v, int len)
        {
            int best = len;
            if (len > 0 && VertexOwner[v] != -1 && VertexOwner[v] != p) return best;
            foreach (int e in Topo.VertexEdges[v])
            {
                if (EdgeOwner[e] != p || _visited[e]) continue;
                _visited[e] = true;
                best = Math.Max(best, Dfs(p, Topo.OtherEnd(e, v), len + 1));
                _visited[e] = false;
            }
            return best;
        }

        private void UpdateLongestRoad()
        {
            int max = 0;
            for (int q = 0; q < N; q++) max = Math.Max(max, RoadLength[q]);
            int h = LongestRoadHolder;
            if (h >= 0 && RoadLength[h] == max && max >= 5) return; // holder keeps it on a tie
            int newHolder = -1, count = 0;
            if (max >= 5) for (int q = 0; q < N; q++) if (RoadLength[q] == max) { newHolder = q; count++; }
            if (count != 1) newHolder = -1;  // tied (or nobody qualifies): the tile goes back to the supply
            if (newHolder != h)
            {
                LongestRoadHolder = newHolder;
                Emit(EventType.LongestRoadChanged, newHolder, newHolder >= 0 ? RoadLength[newHolder] : max);
            }
        }

        private void UpdateLargestArmy(int p)
        {
            int k = KnightsPlayed(p);
            if (k < 3 || LargestArmyHolder == p) return;
            if (LargestArmyHolder < 0 || k > KnightsPlayed(LargestArmyHolder))
            {
                LargestArmyHolder = p;
                Emit(EventType.LargestArmyChanged, p, k);
            }
        }

        // ================================================================ End of game

        private void CheckWin()
        {
            int p = TurnOwner;
            if (p < 0 || Phase == Phase.SetupSettlement || Phase == Phase.SetupRoad) return;
            if (TotalVictoryPoints(p) >= GameConfig.VictoryPointsToWin && (VictoryGate == null || VictoryGate(p)))
            {
                Winner = p;
                Phase = Phase.GameOver;
                Emit(EventType.GameWon, p, TotalVictoryPoints(p));
            }
        }

        private void Truncate(int reason)
        {
            Truncated = true;
            Phase = Phase.GameOver;
            Emit(EventType.GameTruncated, -1, reason);
        }

        /// <summary>
        /// Combined game: plays a Knight as the medical option. It counts as a played Knight (Largest Army, one
        /// development card per turn) but does not move the robber or steal. The caller applies the medical effect.
        /// False (nothing changes) when a Knight could not be played now.
        /// </summary>
        public bool PlayKnightWithoutRobber()
        {
            if (!IsLegal(GameAction.Simple(ActionType.PlayKnight))) { RejectedActionCount++; return false; }
            int p = CurrentPlayer;
            ActionCount++;
            UseDevCard(p, DevCard.Knight);
            UpdateLargestArmy(p);
            if (Phase != Phase.GameOver) CheckWin();
            if (Phase != Phase.GameOver && ActionCount >= Config.MaxActions) Truncate(1);
            return true;
        }

        /// <summary>Re-runs the win check for the player whose turn it is (combined game: after a gate opens).</summary>
        public void RecheckWin() { if (Phase != Phase.GameOver) CheckWin(); }

        /// <summary>Ends the game as truncated (used by runners enforcing their own safety limits).</summary>
        public void ForceTruncate(int reason) { if (!IsOver) Truncate(reason); }

        private void Emit(EventType t, int player, int a = 0, int b = 0, int c = 0)
        {
            if (Config.RecordEvents) Log.Add(new GameEvent(t, player, a, b, c, Turn));
        }

        // ================================================================ Integrity helpers

        /// <summary>Deterministic hash of the full authoritative state, for replay and illegal-action checks.</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            void Add(long x) { unchecked { h ^= (ulong)x; h *= 1099511628211UL; } }
            Add((int)Phase); Add(Turn); Add(Player1); Add(Player2); Add(TurnOwner); Add(InPairedPhase ? 1 : 0);
            Add(HasRolled ? 1 : 0); Add(DevCardPlayedThisPhase ? 1 : 0); Add(Die1); Add(Die2); Add(RobberHex);
            Add(LongestRoadHolder); Add(LargestArmyHolder); Add(Winner); Add(_deckPos); Add(SetupIndex);
            Add(FreeRoadsLeft); Add(FreeResourcesLeft); Add(TradeGive); Add(TradeGet); Add(_tradeResponderIdx);
            Add((long)_rng.State);
            for (int r = 0; r < Res.Count; r++) Add(Bank[r]);
            for (int p = 0; p < N; p++)
            {
                for (int r = 0; r < Res.Count; r++) Add(Hand[p][r]);
                foreach (var d in DevHand[p]) { Add((int)d.Card); Add(d.BoughtTurn); }
                for (int t = 0; t < 5; t++) Add(DevPlayed[p][t]);
                Add(RoadsLeft[p]); Add(SettlementsLeft[p]); Add(CitiesLeft[p]); Add(PendingDiscard[p]); Add(TradeAccepted[p] ? 1 : 0);
            }
            for (int v = 0; v < VertexOwner.Length; v++) { Add(VertexOwner[v]); Add(VertexCity[v] ? 1 : 0); }
            for (int e = 0; e < EdgeOwner.Length; e++) Add(EdgeOwner[e]);
            return h;
        }

        /// <summary>Hidden deck order: exposed only for tests and the spectator. Never put this in an observation.</summary>
        public DevCard SpectatorPeekDeck(int i) => _deck[_deckPos + i];

        /// <summary>Test-only: set a player's hand directly (keeps resource conservation by moving cards to/from the bank).</summary>
        public void DebugSetHand(int p, int[] counts)
        {
            for (int r = 0; r < Res.Count; r++)
            {
                int delta = counts[r] - Hand[p][r];
                if (delta > Bank[r]) throw new InvalidOperationException("Bank cannot supply that hand.");
                Bank[r] -= delta; Hand[p][r] = counts[r];
            }
        }

        /// <summary>Test-only: give a player a development card from the deck top (as if bought on the given turn).</summary>
        public void DebugGiveDevCard(int p, DevCard c, int boughtTurn)
        {
            int idx = _deck.IndexOf(c, _deckPos);
            if (idx < 0) throw new InvalidOperationException("No such card left in the deck.");
            _deck[idx] = _deck[_deckPos];
            _deck[_deckPos] = c;
            _deckPos++;
            DevHand[p].Add(new OwnedDevCard { Card = c, BoughtTurn = boughtTurn });
        }

        /// <summary>Test-only: place pieces directly without costs or turn checks.</summary>
        public void DebugPlaceSettlement(int p, int v, bool city = false)
        {
            VertexOwner[v] = p; SettlementsLeft[p]--;
            if (city) { VertexCity[v] = true; SettlementsLeft[p]++; CitiesLeft[p]--; }
            for (int q = 0; q < N; q++) RoadLength[q] = ComputeLongestRoad(q);
            UpdateLongestRoad();
        }
        public void DebugPlaceRoad(int p, int e)
        {
            EdgeOwner[e] = p; RoadsLeft[p]--;
            RoadLength[p] = ComputeLongestRoad(p);
            UpdateLongestRoad();
        }
        public void DebugSetRobber(int h) { RobberHex = h; }

        /// <summary>Test-only: remove every piece from the board and return all cards to the supply.</summary>
        public void DebugClearBoard()
        {
            for (int v = 0; v < VertexOwner.Length; v++) { VertexOwner[v] = -1; VertexCity[v] = false; }
            for (int e = 0; e < EdgeOwner.Length; e++) EdgeOwner[e] = -1;
            for (int p = 0; p < N; p++)
            {
                RoadsLeft[p] = RoadPieces; SettlementsLeft[p] = SettlementPieces; CitiesLeft[p] = CityPieces; RoadLength[p] = 0;
                DebugSetHand(p, new int[Res.Count]);
            }
            LongestRoadHolder = -1; LargestArmyHolder = -1;
        }

        private int _forcedDie1, _forcedDie2;
        /// <summary>Test-only: the next RollDice uses these dice instead of the generator.</summary>
        public void DebugForceNextRoll(int d1, int d2) { _forcedDie1 = d1; _forcedDie2 = d2; }

        /// <summary>Test-only: jump straight to a turn for the given player (setup must be finished).</summary>
        public void DebugStartTurn(int p1) { StartTurn(p1); }
    }
}
