using System;
using System.Collections.Generic;
using Catan.Core;

namespace Outbreak.Core
{
    /// <summary>
    /// The only authoritative Outbreak state (rules: docs/outbreak/RULES.md). The game is a sequence of discrete
    /// decisions: at each point exactly one player decides (<see cref="CurrentPlayer"/>) in a <see cref="Phase"/>.
    /// <see cref="Apply"/> validates against <see cref="GetLegalActions"/> and returns false (state untouched) for an
    /// illegal action. Everything between decisions (drawing, surges, spreading, outbreaks) runs automatically.
    /// </summary>
    public sealed class OutbreakGame
    {
        private enum Step { Actions, AfterActions, Draw, Recycle, PreSpread, SpreadWindow, SpreadCard, EndTurn }

        public readonly OutbreakConfig Config;
        public readonly Network Net = Network.World;
        public readonly int N;
        private readonly Rng _rng;

        // ---- public state (read-only by convention; copies are made for observations)
        public readonly int[] Role, Location;
        public readonly List<int>[] Hand;
        public readonly int[,] Cubes;              // [city, strain]
        /// <summary>Strain of the city's latest outbreak while the city is still "in outbreak" (it has not been treated
        /// below 3 cubes of that strain since), else -1. Derived from play; not part of the state hash.</summary>
        public readonly int[] OutbreakStrain;
        public bool InOutbreak(int city) => OutbreakStrain[city] >= 0;
        public readonly int[] Supply = new int[Strain.Count];
        public readonly bool[] Cured = new bool[Strain.Count], Eradicated = new bool[Strain.Count];
        public readonly bool[] Hospital;                // any hospital: standalone or (combined game) a CATAN city
        /// <summary>Combined game: a CATAN city stands in this district and serves as its hospital.</summary>
        public readonly bool[] CityHospital;
        /// <summary>Combined game: the CATAN city in this district replaced a standalone hospital (sent back to the supply).</summary>
        private readonly bool[] _replacedStandalone;
        /// <summary>Standalone hospitals on the board (the supply limit counts only these).</summary>
        public int HospitalsPlaced { get; private set; }
        public readonly List<int> PlayerDeck = new List<int>(64), PlayerDiscard = new List<int>(64);       // top = end
        public readonly List<int> InfectionDeck = new List<int>(48), InfectionDiscard = new List<int>(48); // top = end
        public readonly bool[] Quarantined;
        public int SpreadIndex { get; private set; }
        public int SpreadRate => Config.SpreadTrack[Math.Min(SpreadIndex, Config.SpreadTrack.Length - 1)];
        public int Outbreaks { get; private set; }
        public int SurgesDrawn { get; private set; }
        public int Turn { get; private set; } = 1;
        public int Active { get; private set; }
        public int FirstPlayer { get; private set; }
        public int ActionsLeft { get; private set; }
        public Phase Phase { get; private set; }
        public int CurrentPlayer { get; private set; }
        public bool Won { get; private set; }
        public Defeat Defeat { get; private set; }
        public bool Truncated { get; private set; }
        public bool IsOver => Won || Defeat != Defeat.None || Truncated;
        public int ActionCount { get; private set; }
        /// <summary>Lockdowns played for the next spread step that has not started yet.</summary>
        public int LockdownPending { get; private set; }
        /// <summary>
        /// How many cards on top of the infection deck are publicly known as a set: after a surge recycles the
        /// discard pile on top, everyone knows which cities those are (not their order). Drawn from the top first.
        /// </summary>
        public int InfectionKnownTop { get; private set; }
        /// <summary>The intervention point of the current event window (None outside windows).</summary>
        public WindowPoint Window => Phase != Phase.EventWindow || _window == null ? WindowPoint.None
            : _afterWindow == Step.Recycle ? WindowPoint.Recycle
            : _afterWindow == Step.SpreadCard ? WindowPoint.BeforeSpread
            : _drawsLeft >= 2 ? WindowPoint.AfterActions : WindowPoint.BetweenDraws;
        /// <summary>Spread cards still to come this turn (during the spread step), else -1.</summary>
        public int SpreadsLeftThisTurn => _step == Step.SpreadWindow || _step == Step.SpreadCard ? _spreadsLeft : -1;
        public readonly List<OEvent> Log = new List<OEvent>();
        /// <summary>
        /// Planning copies only: stop when the action step ends instead of drawing (Phase becomes GameOver while
        /// <see cref="IsOver"/> stays false). Never set on a real game.
        /// </summary>
        public bool HaltAfterActions;

        // ---- statistics (for the laboratory)
        public int CubesTreated, Shares, HospitalsBuilt, EventsPlayed, CuresDiscovered, CubesPrevented;
        public readonly int[] ActionsByType = new int[OAction.TypeCount];

        // ---- turn machinery
        private Step _step;
        private int _drawsLeft, _spreadsLeft;
        private List<int> _window;
        private int _windowPos;
        private Step _afterWindow;
        private List<OAction> _scratch;   // created on first use (planning copies rarely need it)

        public OutbreakGame(OutbreakConfig config)
        {
            Config = config.Clone();
            if (Config.Players < 2 || Config.Players > 6) throw new ArgumentException("Outbreak supports 2-6 players.");
            if (Config.Surges < 1 || Config.Surges > 8) throw new ArgumentException("Surges must be 1-8.");
            N = Config.Players;
            _rng = new Rng(Rng.Mix(Config.Seed, 0x0B7B4EAAUL));
            int cities = Net.CityCount;
            Role = new int[N]; Location = new int[N];
            Hand = new List<int>[N];
            for (int p = 0; p < N; p++) Hand[p] = new List<int>(10);
            Cubes = new int[cities, Strain.Count];
            Hospital = new bool[cities];
            CityHospital = new bool[cities];
            _replacedStandalone = new bool[cities];
            Quarantined = new bool[cities];
            OutbreakStrain = new int[cities];
            for (int c = 0; c < cities; c++) OutbreakStrain[c] = -1;
            for (int s = 0; s < Strain.Count; s++) Supply[s] = Config.CubesPerStrain;
            Setup();
        }

        /// <summary>Deep copy. The copy's generator continues from <paramref name="rngState"/>.</summary>
        private OutbreakGame(OutbreakGame g, ulong rngState)
        {
            Config = g.Config; N = g.N; _rng = new Rng(rngState);
            Role = (int[])g.Role.Clone(); Location = (int[])g.Location.Clone();
            Hand = new List<int>[N];
            for (int p = 0; p < N; p++) Hand[p] = new List<int>(g.Hand[p]);
            Cubes = (int[,])g.Cubes.Clone();
            OutbreakStrain = (int[])g.OutbreakStrain.Clone();
            Array.Copy(g.Supply, Supply, Supply.Length); Array.Copy(g.Cured, Cured, Cured.Length); Array.Copy(g.Eradicated, Eradicated, Eradicated.Length);
            Hospital = (bool[])g.Hospital.Clone(); CityHospital = (bool[])g.CityHospital.Clone(); _replacedStandalone = (bool[])g._replacedStandalone.Clone(); Quarantined = (bool[])g.Quarantined.Clone();
            HospitalsPlaced = g.HospitalsPlaced;
            PlayerDeck.AddRange(g.PlayerDeck); PlayerDiscard.AddRange(g.PlayerDiscard);
            InfectionDeck.AddRange(g.InfectionDeck); InfectionDiscard.AddRange(g.InfectionDiscard);
            InfectionKnownTop = g.InfectionKnownTop;
            SpreadIndex = g.SpreadIndex; Outbreaks = g.Outbreaks; SurgesDrawn = g.SurgesDrawn; Turn = g.Turn; Active = g.Active;
            FirstPlayer = g.FirstPlayer; ActionsLeft = g.ActionsLeft; Phase = g.Phase; CurrentPlayer = g.CurrentPlayer;
            Won = g.Won; Defeat = g.Defeat; Truncated = g.Truncated; ActionCount = g.ActionCount; LockdownPending = g.LockdownPending;
            CubesTreated = g.CubesTreated; Shares = g.Shares; HospitalsBuilt = g.HospitalsBuilt; EventsPlayed = g.EventsPlayed;
            CuresDiscovered = g.CuresDiscovered; CubesPrevented = g.CubesPrevented;
            Array.Copy(g.ActionsByType, ActionsByType, ActionsByType.Length);
            _step = g._step; _drawsLeft = g._drawsLeft; _spreadsLeft = g._spreadsLeft;
            _window = g._window == null ? null : new List<int>(g._window);
            _windowPos = g._windowPos; _afterWindow = g._afterWindow;
            HaltAfterActions = g.HaltAfterActions;
        }

        /// <summary>
        /// A copy for planning in which everything hidden is re-randomised: the player deck and the unknown part of the
        /// infection deck are shuffled (the publicly known top set is shuffled among itself), and the generator is
        /// reseeded. Nothing about the real hidden order can be learnt from it. The copy records no events.
        /// </summary>
        public OutbreakGame Sandbox(ulong seed)
        {
            var cfg = Config.Clone(); cfg.RecordEvents = false;
            var c = new OutbreakGame(this, Rng.Mix(seed, 0x5A4DB0UL), cfg);
            var r = new Rng(Rng.Mix(seed, 77));
            // Sort first, so the copy depends only on which cards are where, never on their real order.
            c.PlayerDeck.Sort(); r.Shuffle(c.PlayerDeck);
            int known = c.InfectionKnownTop, n = c.InfectionDeck.Count;
            var unknown = c.InfectionDeck.GetRange(0, n - known);
            var top = c.InfectionDeck.GetRange(n - known, known);
            unknown.Sort(); top.Sort();
            r.Shuffle(unknown); r.Shuffle(top);
            c.InfectionDeck.Clear(); c.InfectionDeck.AddRange(unknown); c.InfectionDeck.AddRange(top);
            return c;
        }

        private OutbreakGame(OutbreakGame g, ulong rngState, OutbreakConfig cfg) : this(g, rngState) { Config = cfg; }

        /// <summary>An exact copy, hidden order and generator included (tests and the runner's own bookkeeping only).</summary>
        public OutbreakGame Clone() => new OutbreakGame(this, _rng.State, Config.Clone());

        private void Setup()
        {
            // 1. Roles.
            if (Config.Roles != null)
            {
                if (Config.Roles.Length != N) throw new ArgumentException("Roles must name one role per player.");
                for (int p = 0; p < N; p++) Role[p] = Config.Roles[p];
                for (int p = 0; p < N; p++) for (int q = p + 1; q < N; q++)
                    if (Role[p] == Role[q]) throw new ArgumentException("Roles must be different.");
            }
            else
            {
                var roles = new List<int>(); for (int r = 0; r < Roles.Count; r++) roles.Add(r);
                _rng.Shuffle(roles);
                for (int p = 0; p < N; p++) Role[p] = roles[p];
            }
            // 2. Pawns and the first hospital.
            int start = Net.StartCity;
            for (int p = 0; p < N; p++) Location[p] = start;
            Hospital[start] = true; HospitalsPlaced = 1;
            FirstPlayer = Config.FirstPlayer >= 0 ? Config.FirstPlayer % N : _rng.Next(N);
            Active = FirstPlayer;
            Record(OEventType.GameStarted, -1, FirstPlayer, 0, 0);
            for (int p = 0; p < N; p++) Record(OEventType.RoleAssigned, p, Role[p], 0, 0);
            // 3. Setup infections.
            for (int c = 0; c < Net.CityCount; c++) InfectionDeck.Add(c);
            _rng.Shuffle(InfectionDeck);
            for (int k = 3; k >= 1; k--)
                for (int i = 0; i < 3; i++)
                {
                    int city = Pop(InfectionDeck);
                    InfectionDiscard.Add(city);
                    Place(city, Net.Region[city], k);
                }
            // 4. Player deck and starting hands.
            var deck = new List<int>(Cards.Count);
            for (int c = 0; c < Cards.Count; c++) deck.Add(c);
            _rng.Shuffle(deck);
            int hand = Config.StartingHand[N];
            for (int p = 0; p < N; p++)
                for (int i = 0; i < hand; i++) Hand[p].Add(Pop(deck));
            // 5. Surge piles: pile 0 is the top of the deck; larger piles on top.
            int piles = Config.Surges, rest = deck.Count;
            var built = new List<int>(rest + piles);
            int taken = 0;
            var pileList = new List<List<int>>();
            for (int i = 0; i < piles; i++)
            {
                int size = rest / piles + (i < rest % piles ? 1 : 0);
                var pile = new List<int>(size + 1);
                for (int k = 0; k < size; k++) pile.Add(deck[taken++]);
                pile.Add(Cards.Surge);
                _rng.Shuffle(pile);
                pileList.Add(pile);
            }
            for (int i = piles - 1; i >= 0; i--) built.AddRange(pileList[i]);   // last pile at the bottom (start of list)
            PlayerDeck.AddRange(built);
            // 6. First turn.
            ActionsLeft = Config.ActionsPerTurn;
            _step = Step.Actions;
            Record(OEventType.TurnStarted, Active, Turn, 0, 0);
            Advance();
        }

        private static int Pop(List<int> list) { int v = list[list.Count - 1]; list.RemoveAt(list.Count - 1); return v; }

        private void Record(OEventType t, int player, int a, int b, int c)
        {
            if (Config.RecordEvents) Log.Add(new OEvent(t, player, a, b, c, Turn));
        }

        // ---------------------------------------------------------------- queries

        public bool Holds(int p, int card) => Hand[p].Contains(card);
        public bool HoldsEvent(int p) { foreach (var c in Hand[p]) if (Cards.IsEvent(c)) return true; return false; }
        public int CubesOn(int city) { int t = 0; for (int s = 0; s < Strain.Count; s++) t += Cubes[city, s]; return t; }
        public int CubesOnBoard(int s) => Config.CubesPerStrain - Supply[s];
        public bool AllCured => CuredCount == Strain.Count;
        public int CuredCount { get { int n = 0; for (int s = 0; s < Strain.Count; s++) if (Cured[s]) n++; return n; } }

        /// <summary>A city where cubes cannot be placed: the Sentinel stands there, or a Quarantine Order covers it.</summary>
        public bool Protected(int city)
        {
            if (Quarantined[city]) return true;
            for (int p = 0; p < N; p++) if (Role[p] == (int)Core.Role.Sentinel && Location[p] == city) return true;
            return false;
        }

        // ---------------------------------------------------------------- cubes

        /// <summary>Add n cubes of a strain to a city, with outbreaks and chain reactions (RULES section 5).</summary>
        private void Place(int city, int s, int n)
        {
            if (Eradicated[s] || IsOver) return;
            var outbroke = new bool[Net.CityCount];
            PlaceInto(city, s, n, outbroke);
        }

        private void PlaceInto(int city, int s, int n, bool[] outbroke)
        {
            if (IsOver) return;
            if (Protected(city)) { CubesPrevented += n; Record(OEventType.PlacementPrevented, -1, city, s, 0); return; }
            int room = 3 - Cubes[city, s];
            int add = Math.Min(n, room);
            for (int i = 0; i < add; i++)
            {
                if (Supply[s] == 0) { Lose(Defeat.Cubes); return; }
                Supply[s]--; Cubes[city, s]++;
            }
            if (add > 0) Record(OEventType.Infected, -1, city, s, add);
            if (add < n)
            {
                if (outbroke[city]) return;
                outbroke[city] = true;
                OutbreakStrain[city] = s;
                Outbreaks++;
                Record(OEventType.Outbreak, -1, city, s, Outbreaks);
                if (Outbreaks >= Config.OutbreakLimit) { Lose(Defeat.Outbreaks); return; }
                foreach (int nb in Net.Neighbours[city])
                {
                    PlaceInto(nb, s, 1, outbroke);
                    if (IsOver) return;
                }
            }
        }

        private void RemoveCubes(int city, int s, int n)
        {
            int k = Math.Min(n, Cubes[city, s]);
            Cubes[city, s] -= k; Supply[s] += k;
            if (OutbreakStrain[city] == s && Cubes[city, s] < 3) OutbreakStrain[city] = -1;
            CheckEradication(s);
        }

        private void CheckEradication(int s)
        {
            if (Cured[s] && !Eradicated[s] && Supply[s] == Config.CubesPerStrain)
            {
                Eradicated[s] = true;
                Record(OEventType.Eradicated, -1, s, 0, 0);
            }
        }

        private void Lose(Defeat why)
        {
            if (IsOver) return;
            Defeat = why;
            Record(OEventType.Lost, -1, (int)why, 0, 0);
        }

        // ---------------------------------------------------------------- the turn machine

        /// <summary>Runs every automatic step until a player must decide or the game ends.</summary>
        private void Advance()
        {
            while (true)
            {
                if (IsOver) { Phase = Phase.GameOver; CurrentPlayer = -1; return; }
                int over = FirstOverLimit();
                if (over >= 0) { Phase = Phase.Discard; CurrentPlayer = over; return; }
                if (_window != null)
                {
                    while (_windowPos < _window.Count && !HoldsEvent(_window[_windowPos])) _windowPos++;
                    if (_windowPos < _window.Count) { Phase = Phase.EventWindow; CurrentPlayer = _window[_windowPos]; return; }
                    _window = null;
                    _step = _afterWindow;
                    continue;
                }
                switch (_step)
                {
                    case Step.Actions:
                        if (ActionsLeft > 0) { Phase = Phase.Actions; CurrentPlayer = Active; return; }
                        _step = Step.AfterActions;
                        break;
                    case Step.AfterActions:
                        if (HaltAfterActions) { Phase = Phase.GameOver; CurrentPlayer = -1; return; }   // planning copies only
                        if (AllCured && !Config.EndOnAllCures) { _step = Config.SpreadAfterAllCures ? Step.PreSpread : Step.EndTurn; break; }   // combined game: no draws (and, unless set, no infections)
                        _drawsLeft = Config.DrawsPerTurn;
                        if (PlayerDeck.Count < Config.DrawsPerTurn) { Lose(Defeat.PlayerDeck); break; }
                        OpenWindow(Step.Draw);
                        break;
                    case Step.Draw:
                        if (_drawsLeft == 0) { _step = Step.PreSpread; break; }
                        if (PlayerDeck.Count == 0) { Lose(Defeat.PlayerDeck); break; }
                        int card = Pop(PlayerDeck);
                        _drawsLeft--;
                        Record(OEventType.CardDrawn, Active, card, 0, 0);
                        if (card == Cards.Surge)
                        {
                            ResolveSurgeStart();
                            if (!IsOver) OpenWindow(Step.Recycle);
                            break;
                        }
                        Hand[Active].Add(card);
                        if (_drawsLeft > 0) OpenWindow(Step.Draw);
                        break;
                    case Step.Recycle:
                        _rng.Shuffle(InfectionDiscard);
                        InfectionDeck.AddRange(InfectionDiscard);   // on top
                        InfectionKnownTop = InfectionDiscard.Count;
                        InfectionDiscard.Clear();
                        if (_drawsLeft > 0) OpenWindow(Step.Draw); else _step = Step.Draw;
                        break;
                    case Step.PreSpread:
                        _spreadsLeft = Math.Max(0, SpreadRate - LockdownPending);
                        if (LockdownPending > 0) Record(OEventType.SpreadSkipped, -1, Math.Min(LockdownPending, SpreadRate), 0, 0);
                        LockdownPending = 0;
                        _step = Step.SpreadWindow;
                        break;
                    case Step.SpreadWindow:
                        if (_spreadsLeft <= 0) { _step = Step.EndTurn; break; }
                        OpenWindow(Step.SpreadCard);
                        break;
                    case Step.SpreadCard:
                        if (_spreadsLeft > 0)
                        {
                            RefillInfectionDeck();
                            int city = Pop(InfectionDeck);
                            if (InfectionKnownTop > 0) InfectionKnownTop--;
                            InfectionDiscard.Add(city);
                            _spreadsLeft--;
                            Place(city, Net.Region[city], 1);
                        }
                        _step = Step.SpreadWindow;
                        break;
                    case Step.EndTurn:
                        Record(OEventType.TurnEnded, Active, 0, 0, 0);
                        Array.Clear(Quarantined, 0, Quarantined.Length);
                        Turn++;
                        if (Turn > Config.MaxTurns) { Truncated = true; Record(OEventType.Truncated, -1, 0, 0, 0); break; }
                        Active = (Active + 1) % N;
                        ActionsLeft = Config.ActionsPerTurn;
                        _step = Step.Actions;
                        Record(OEventType.TurnStarted, Active, Turn, 0, 0);
                        break;
                }
            }
        }

        private void ResolveSurgeStart()
        {
            SurgesDrawn++;
            SpreadIndex = Math.Min(SpreadIndex + 1, Config.SpreadTrack.Length - 1);
            RefillInfectionDeck();
            int city = InfectionDeck[0];   // bottom card
            InfectionDeck.RemoveAt(0);
            if (InfectionKnownTop > InfectionDeck.Count) InfectionKnownTop = InfectionDeck.Count;
            InfectionDiscard.Add(city);
            Record(OEventType.Surge, Active, city, SpreadRate, 0);
            Place(city, Net.Region[city], 3);
        }

        /// <summary>An empty infection deck is re-formed by shuffling the infection discard pile (RULES section 4).</summary>
        private void RefillInfectionDeck()
        {
            if (InfectionDeck.Count > 0) return;
            _rng.Shuffle(InfectionDiscard);
            InfectionDeck.AddRange(InfectionDiscard);
            InfectionKnownTop = InfectionDeck.Count;
            InfectionDiscard.Clear();
        }

        /// <summary>Opens an event window (every player holding an event, in turn order from the active player).</summary>
        private void OpenWindow(Step next)
        {
            _afterWindow = next;
            bool any = false;
            for (int p = 0; p < N; p++) if (HoldsEvent(p)) { any = true; break; }
            if (!any) { _step = next; return; }
            _window = new List<int>(N);
            for (int i = 0; i < N; i++) _window.Add((Active + i) % N);
            _windowPos = 0;
        }

        private int FirstOverLimit()
        {
            for (int i = 0; i < N; i++)
            {
                int p = (Active + i) % N;
                if (Hand[p].Count > Config.HandLimit) return p;
            }
            return -1;
        }

        // ---------------------------------------------------------------- legal actions

        /// <summary>Every legal action for <see cref="CurrentPlayer"/> (empty when the game is over).</summary>
        public void GetLegalActions(List<OAction> list)
        {
            list.Clear();
            if (IsOver) return;
            int p = CurrentPlayer;
            switch (Phase)
            {
                case Phase.Actions: ActionMoves(p, list); EventMoves(p, list); list.Add(new OAction(ActionType.Pass)); break;
                case Phase.Discard:
                    foreach (int c in Hand[p]) if (!ContainsDiscard(list, c)) list.Add(new OAction(ActionType.Discard, c));
                    EventMoves(p, list);
                    break;
                case Phase.EventWindow: EventMoves(p, list); list.Add(new OAction(ActionType.Pass)); break;
            }
        }

        private static bool ContainsDiscard(List<OAction> list, int c)
        {
            foreach (var a in list) if (a.Type == ActionType.Discard && a.Arg == c) return true;
            return false;
        }

        private void ActionMoves(int p, List<OAction> list)
        {
            int loc = Location[p];
            var role = (Role)Role[p];
            var hand = Hand[p];
            int cities = Net.CityCount;

            foreach (int nb in Net.Neighbours[loc]) list.Add(new OAction(ActionType.Move, nb));

            foreach (int c in hand)
            {
                if (Cards.IsEvent(c)) continue;
                if (role == Core.Role.Navigator)
                {
                    for (int d = 0; d < cities; d++)
                        if (d != loc && Net.Region[d] == Net.Region[c]) list.Add(new OAction(ActionType.DirectFlight, d, c));
                }
                else if (c != loc) list.Add(new OAction(ActionType.DirectFlight, c, c));
            }

            if (hand.Contains(loc))
                for (int d = 0; d < cities; d++) if (d != loc) list.Add(new OAction(ActionType.OpenFlight, d));

            if (Hospital[loc])
                for (int d = 0; d < cities; d++) if (d != loc && Hospital[d]) list.Add(new OAction(ActionType.HospitalHop, d));

            if (!Hospital[loc])
            {
                foreach (int c in hand)
                {
                    if (Cards.IsEvent(c)) continue;
                    bool ok = c == loc || (role == Core.Role.Builder && Net.Region[c] == Net.Region[loc]);
                    if (!ok) continue;
                    if (HospitalsPlaced < Config.Hospitals) list.Add(new OAction(ActionType.BuildHospital, c, -1));
                    else for (int r = 0; r < cities; r++) if (Hospital[r] && !CityHospital[r]) list.Add(new OAction(ActionType.BuildHospital, c, r));
                }
            }

            for (int s = 0; s < Strain.Count; s++) if (Cubes[loc, s] > 0) list.Add(new OAction(ActionType.Treat, s));

            for (int q = 0; q < N; q++)
            {
                if (q == p || !CanShare(p, q)) continue;
                if (hand.Contains(loc)) list.Add(new OAction(ActionType.Give, loc, q));
                if (Hand[q].Contains(loc)) list.Add(new OAction(ActionType.Take, loc, q));
            }

            if (Hospital[loc]) CureMoves(p, list);

            if (role == Core.Role.Coordinator)
            {
                for (int q = 0; q < N; q++)
                {
                    if (q == p) continue;
                    foreach (int nb in Net.Neighbours[Location[q]]) list.Add(new OAction(ActionType.CoordinatorMove, q, nb));
                    if (Location[q] != loc) list.Add(new OAction(ActionType.CoordinatorSwap, q));
                }
            }
        }

        /// <summary>Share needs both pawns in the active player's city, or a neighbouring city when either is the Courier.</summary>
        private bool CanShare(int p, int q)
        {
            int a = Location[p], b = Location[q];
            if (a == b) return true;
            bool courier = Role[p] == (int)Core.Role.Courier || Role[q] == (int)Core.Role.Courier;
            return courier && Net.Linked(a, b);
        }

        private void CureMoves(int p, List<OAction> list)
        {
            int need = Config.CureCards;
            bool geneticist = Role[p] == (int)Core.Role.Geneticist;
            for (int s = 0; s < Strain.Count; s++)
            {
                if (Cured[s]) continue;
                var same = new List<int>(); var other = new List<int>();
                foreach (int c in Hand[p])
                {
                    if (Cards.IsEvent(c)) continue;
                    if (Net.Region[c] == s) same.Add(c); else other.Add(c);
                }
                if (same.Count >= need) Subsets(same, need, 0, 0UL, mask => list.Add(new OAction(ActionType.Cure, s, mask: mask)));
                if (geneticist && same.Count >= need - 1 && other.Count > 0)
                    Subsets(same, need - 1, 0, 0UL, mask =>
                    {
                        foreach (int o in other) list.Add(new OAction(ActionType.Cure, s, mask: mask | (1UL << o)));
                    });
            }
        }

        private static void Subsets(List<int> items, int k, int from, ulong mask, Action<ulong> emit)
        {
            if (k == 0) { emit(mask); return; }
            for (int i = from; i <= items.Count - k; i++) Subsets(items, k - 1, i + 1, mask | (1UL << items[i]), emit);
        }

        private void EventMoves(int p, List<OAction> list)
        {
            int cities = Net.CityCount;
            foreach (int c in Hand[p])
            {
                switch (c)
                {
                    case Cards.EmergencyFlight:
                        for (int q = 0; q < N; q++)
                            for (int h = 0; h < cities; h++)
                                if (Hospital[h] && h != Location[q]) list.Add(new OAction(ActionType.PlayEvent, c, q, h));
                        break;
                    case Cards.FieldClinic:
                        for (int city = 0; city < cities; city++)
                        {
                            if (Hospital[city] || !HasPawn(city)) continue;
                            if (HospitalsPlaced < Config.Hospitals) list.Add(new OAction(ActionType.PlayEvent, c, city, -1));
                            else for (int r = 0; r < cities; r++) if (Hospital[r] && !CityHospital[r]) list.Add(new OAction(ActionType.PlayEvent, c, city, r));
                        }
                        break;
                    case Cards.Lockdown:
                        list.Add(new OAction(ActionType.PlayEvent, c));
                        break;
                    case Cards.QuarantineOrder:
                        for (int city = 0; city < cities; city++) if (!Quarantined[city]) list.Add(new OAction(ActionType.PlayEvent, c, city));
                        break;
                    case Cards.RapidResponse:
                        for (int city = 0; city < cities; city++)
                            for (int s1 = 0; s1 < Strain.Count; s1++)
                            {
                                if (Cubes[city, s1] == 0) continue;
                                list.Add(new OAction(ActionType.PlayEvent, c, city, s1, -1));
                                for (int s2 = s1; s2 < Strain.Count; s2++)
                                    if (Cubes[city, s2] - (s2 == s1 ? 1 : 0) > 0) list.Add(new OAction(ActionType.PlayEvent, c, city, s1, s2));
                            }
                        break;
                }
            }
        }

        private bool HasPawn(int city) { for (int p = 0; p < N; p++) if (Location[p] == city) return true; return false; }

        public bool IsLegal(OAction a)
        {
            if (_scratch == null) _scratch = new List<OAction>(64);
            GetLegalActions(_scratch);
            foreach (var x in _scratch) if (x.Equals(a)) return true;
            return false;
        }

        // ---------------------------------------------------------------- applying actions

        /// <summary>Applies the current player's action. Returns false and changes nothing if it is not legal.</summary>
        public bool Apply(OAction a)
        {
            if (!IsLegal(a)) return false;
            ApplyTrusted(a);
            return true;
        }

        /// <summary>
        /// Applies an action already known to be legal (taken from <see cref="GetLegalActions"/> in this state),
        /// skipping the check. For planners working on a <see cref="Sandbox"/>; anything else should call Apply.
        /// </summary>
        public void ApplyTrusted(OAction a)
        {
            int p = CurrentPlayer;
            ActionCount++;
            ActionsByType[(int)a.Type]++;
            switch (a.Type)
            {
                case ActionType.Move: MovePawn(p, a.Arg, a.Type); ActionsLeft--; break;
                case ActionType.DirectFlight: DiscardCard(p, a.Arg2, false); MovePawn(p, a.Arg, a.Type); ActionsLeft--; break;
                case ActionType.OpenFlight: DiscardCard(p, Location[p], false); MovePawn(p, a.Arg, a.Type); ActionsLeft--; break;
                case ActionType.HospitalHop: MovePawn(p, a.Arg, a.Type); ActionsLeft--; break;
                case ActionType.BuildHospital:
                    DiscardCard(p, a.Arg, false);
                    PlaceHospital(p, Location[p], a.Arg2);
                    ActionsLeft--;
                    break;
                case ActionType.Treat:
                {
                    int loc = Location[p], s = a.Arg;
                    int n = Cured[s] ? Cubes[loc, s] : Role[p] == (int)Core.Role.FieldSurgeon ? 2 : 1;
                    n = Math.Min(n, Cubes[loc, s]);
                    RemoveCubes(loc, s, n);
                    CubesTreated += n;
                    Record(OEventType.Treated, p, loc, s, n);
                    ActionsLeft--;
                    break;
                }
                case ActionType.Give: Transfer(p, a.Arg2, a.Arg); Shares++; ActionsLeft--; break;
                case ActionType.Take: Transfer(a.Arg2, p, a.Arg); Shares++; ActionsLeft--; break;
                case ActionType.Cure:
                    for (int c = 0; c < Cards.Cities; c++) if ((a.Mask & (1UL << c)) != 0) DiscardCard(p, c, false);
                    Cured[a.Arg] = true;
                    CuresDiscovered++;
                    Record(OEventType.Cured, p, a.Arg, 0, 0);
                    CheckEradication(a.Arg);
                    if (CuredCount == Strain.Count && Config.EndOnAllCures) { Won = true; Record(OEventType.Won, -1, 0, 0, 0); }
                    ActionsLeft--;
                    break;
                case ActionType.CoordinatorMove: MovePawn(a.Arg, a.Arg2, a.Type); ActionsLeft--; break;
                case ActionType.CoordinatorSwap:
                {
                    int mine = Location[p], theirs = Location[a.Arg];
                    MovePawn(p, theirs, a.Type); MovePawn(a.Arg, mine, a.Type);
                    ActionsLeft--;
                    break;
                }
                case ActionType.Pass:
                    if (Phase == Phase.Actions) ActionsLeft = 0;
                    else _windowPos++;
                    break;
                case ActionType.PlayEvent: PlayEvent(p, a); break;
                case ActionType.Discard: DiscardCard(p, a.Arg, true); break;
            }
            Advance();
        }

        private void MovePawn(int p, int to, ActionType how)
        {
            int from = Location[p];
            Location[p] = to;
            Record(OEventType.Moved, p, from, to, (int)how);
        }

        private void DiscardCard(int p, int card, bool log)
        {
            Hand[p].Remove(card);
            PlayerDiscard.Add(card);
            if (log) Record(OEventType.Discarded, p, card, 0, 0);
        }

        private void Transfer(int from, int to, int card)
        {
            Hand[from].Remove(card);
            Hand[to].Add(card);
            Record(OEventType.Shared, from, to, card, 0);
        }

        private void PlaceHospital(int p, int city, int movedFrom)
        {
            if (movedFrom >= 0) Hospital[movedFrom] = CityHospital[movedFrom]; else HospitalsPlaced++;
            Hospital[city] = true;
            HospitalsBuilt++;
            Record(OEventType.HospitalBuilt, p, city, movedFrom, 0);
        }

        private void PlayEvent(int p, OAction a)
        {
            int card = a.Arg;
            DiscardCard(p, card, false);
            EventsPlayed++;
            Record(OEventType.EventPlayed, p, card, a.Arg2, a.Arg3);
            switch (card)
            {
                case Cards.EmergencyFlight: MovePawn(a.Arg2, a.Arg3, ActionType.PlayEvent); break;
                case Cards.FieldClinic: PlaceHospital(p, a.Arg2, a.Arg3); break;
                case Cards.Lockdown:
                    if (_step == Step.SpreadWindow || _step == Step.SpreadCard)   // during a spread step: this one draws one fewer
                    {
                        if (_spreadsLeft > 0) { _spreadsLeft--; Record(OEventType.SpreadSkipped, -1, 1, 0, 0); }
                    }
                    else LockdownPending++;
                    break;
                case Cards.QuarantineOrder: Quarantined[a.Arg2] = true; break;
                case Cards.RapidResponse:
                {
                    int removed = 0;
                    if (Cubes[a.Arg2, a.Arg3] > 0) { RemoveCubes(a.Arg2, a.Arg3, 1); removed++; }
                    if (a.Arg4 >= 0 && Cubes[a.Arg2, a.Arg4] > 0) { RemoveCubes(a.Arg2, a.Arg4, 1); removed++; }
                    CubesTreated += removed;
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- determinism

        /// <summary>Hash of the whole state (including hidden deck orders and the generator), for replays.</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            void M(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
            M(Turn); M(Active); M(ActionsLeft); M((int)Phase); M(CurrentPlayer); M(Outbreaks); M(SpreadIndex); M(SurgesDrawn);
            M(HospitalsPlaced); M(Won ? 1 : 0); M((int)Defeat); M(Truncated ? 1 : 0); M(LockdownPending); M(InfectionKnownTop); M((long)_rng.State);
            for (int p = 0; p < N; p++) { M(Role[p]); M(Location[p]); M(-1); foreach (int c in Hand[p]) M(c); }
            for (int c = 0; c < Net.CityCount; c++) { M(Hospital[c] ? 1 : 0); if (CityHospital[c]) M(7000 + c);   // only mixed when set: standalone hashes unchanged
                M(Quarantined[c] ? 1 : 0); for (int s = 0; s < Strain.Count; s++) M(Cubes[c, s]); }
            for (int s = 0; s < Strain.Count; s++) { M(Supply[s]); M(Cured[s] ? 1 : 0); M(Eradicated[s] ? 1 : 0); }
            M(-2); foreach (int c in PlayerDeck) M(c);
            M(-3); foreach (int c in PlayerDiscard) M(c);
            M(-4); foreach (int c in InfectionDeck) M(c);
            M(-5); foreach (int c in InfectionDiscard) M(c);
            return h;
        }

        // ---------------------------------------------------------------- test hooks

        /// <summary>Tests only: set a city's cubes of a strain directly (adjusting the supply).</summary>
        public void DebugSetCubes(int city, int s, int n) { Supply[s] += Cubes[city, s] - n; Cubes[city, s] = n; if (OutbreakStrain[city] == s && n < 3) OutbreakStrain[city] = -1; }

        /// <summary>Three-game match hook: adds actions to the active player's turn that has just begun (no action taken
        /// yet). Called by the combined game when an Outbreak turn starts.</summary>
        public void AddTurnActions(int k)
        {
            if (k <= 0 || IsOver || _step != Step.Actions) return;
            ActionsLeft += k;   // the turn's base actions are at least 1, so the phase is already set for it
        }
        /// <summary>Tests only: replace a player's hand (cards are taken from wherever they are and returned to the deck bottom).</summary>
        public void DebugSetHand(int p, params int[] cards)
        {
            foreach (int c in Hand[p]) PlayerDeck.Insert(0, c);
            Hand[p].Clear();
            foreach (int c in cards)
            {
                for (int q = 0; q < N; q++) Hand[q].Remove(c);
                PlayerDeck.Remove(c); PlayerDiscard.Remove(c);
                Hand[p].Add(c);
            }
            Advance();
        }
        public void DebugSetLocation(int p, int city) { Location[p] = city; }
        // ---------------------------------------------------------------- combined game (CATAN + Outbreak)

        /// <summary>A CATAN city was built in this district: it serves as a hospital from now on. A standalone hospital
        /// already there goes back to the supply. Returns true if one was returned.</summary>
        public bool AddCityHospital(int city)
        {
            if (CityHospital[city]) return false;
            CityHospital[city] = true;
            bool returned = Hospital[city];
            if (returned) HospitalsPlaced--;
            _replacedStandalone[city] = returned;
            Hospital[city] = true;
            Record(OEventType.CityHospital, -1, city, returned ? 1 : 0, 0);
            return returned;
        }

        /// <summary>Three-game match: a new CATAN game begins, so every CATAN city stops being a hospital. Standalone
        /// hospitals stay; one that a city had replaced comes back from the supply if the supply still has it. If no
        /// hospital is left at all, a standalone one goes back to the start city (the game always has one).
        /// Additive: not called by any existing mode.</summary>
        public int RemoveCityHospitals()
        {
            int n = 0;
            for (int c = 0; c < CityHospital.Length; c++)
            {
                if (!CityHospital[c]) continue;
                CityHospital[c] = false; n++;
                bool back = _replacedStandalone[c] && HospitalsPlaced < Config.Hospitals;
                _replacedStandalone[c] = false;
                Hospital[c] = back;
                if (back) HospitalsPlaced++;
                Record(OEventType.CityHospitalRemoved, -1, c, back ? 1 : 0, 0);
            }
            bool any = false;
            for (int c = 0; c < Hospital.Length; c++) any |= Hospital[c];
            if (!any) { Hospital[Net.StartCity] = true; HospitalsPlaced++; Record(OEventType.CityHospitalRemoved, -1, Net.StartCity, 2, 0); }
            return n;
        }

        /// <summary>The medical Knight (combined game): removes every cube of one strain from one district.</summary>
        public int MedicalKnight(int p, int city, int s)
        {
            int n = Cubes[city, s];
            if (n == 0) return 0;
            RemoveCubes(city, s, n);
            CubesTreated += n;
            Record(OEventType.Treated, p, city, s, n);
            return n;
        }

        public void DebugSetHospital(int city, bool on) { if (Hospital[city] != on) { Hospital[city] = on; HospitalsPlaced += on ? 1 : -1; } }
        public void DebugSetOutbreaks(int n) { Outbreaks = n; }
        /// <summary>Tests: the city holds 3 cubes of strain s and is in outbreak for it.</summary>
        public void DebugSetOutbreak(int city, int s) { DebugSetCubes(city, s, 3); OutbreakStrain[city] = s; }
        public void DebugSetCured(int s) { Cured[s] = true; CheckEradication(s); }
    }
}
