using System;
using System.Collections;
using System.Collections.Generic;

namespace Catan.Core
{
    /// <summary>
    /// Everything one player is entitled to know (the privileged-information variant: all resource hands are
    /// public). It is a copy, never a live view of <see cref="Game"/>, so a policy cannot read the deck order,
    /// opponents' development cards, hidden VP or future random outcomes. The board layout reference is shared
    /// and must be treated as read-only.
    /// </summary>
    public sealed class Observation
    {
        public int Me;                 // the observing player
        public int N;
        public Board Board;            // public layout (terrain, numbers, harbours); read-only
        public BoardTopology Topo => Board.Topo;

        public Phase Phase;
        public int DecisionPlayer;
        public int Turn, Player1, Player2, TurnOwner, FirstPlayer;
        public bool InPairedPhase, HasRolled, DevCardPlayedThisPhase, CanProposeTrade;
        public int Die1, Die2;
        public int RobberHex, LongestRoadHolder, LargestArmyHolder;

        public int[] Bank = new int[Res.Count];
        public int DevDeckRemaining;
        public int ResourcesPerType;

        public int[][] Hand;               // exact holdings of every player
        public int[] DevCardCount;         // unplayed development cards held by each player (identities hidden)
        public int[][] DevPlayed;          // face-up played cards by type
        public int[] PublicVictoryPoints;  // excludes hidden VP cards, for everyone including me
        public int MyVictoryPoints;        // includes my own VP cards
        public int[] RoadsLeft, SettlementsLeft, CitiesLeft, RoadLength, PendingDiscard;
        public int[] MyDevCards = new int[5];          // by type
        public int[] MyPlayableDevCards = new int[5];  // by type, bought before this turn

        public int[] VertexOwner, EdgeOwner;
        public bool[] VertexCity;

        public int TradeProposer = -1, TradeGive, TradeGet;
        public bool[] TradeAccepted;
        public List<int> StealCandidates = new List<int>();
        public int FreeRoadsLeft, FreeResourcesLeft;

        public PublicEventLog History;

        public static Observation For(Game g, int player)
        {
            var o = new Observation();
            o.Fill(g, player);
            return o;
        }

        public void Fill(Game g, int me)
        {
            int n = g.N;
            if (Hand == null || Hand.Length != n || VertexOwner == null || VertexOwner.Length != g.Topo.VertexCount)
            {
                Hand = new int[n][]; DevPlayed = new int[n][];
                for (int p = 0; p < n; p++) { Hand[p] = new int[Res.Count]; DevPlayed[p] = new int[5]; }
                DevCardCount = new int[n]; PublicVictoryPoints = new int[n];
                RoadsLeft = new int[n]; SettlementsLeft = new int[n]; CitiesLeft = new int[n]; RoadLength = new int[n]; PendingDiscard = new int[n];
                TradeAccepted = new bool[n];
                VertexOwner = new int[g.Topo.VertexCount]; VertexCity = new bool[g.Topo.VertexCount]; EdgeOwner = new int[g.Topo.EdgeCount];
            }
            Me = me; N = n; Board = g.Board;
            Phase = g.Phase; DecisionPlayer = g.CurrentPlayer;
            Turn = g.Turn; Player1 = g.Player1; Player2 = g.Player2; TurnOwner = g.TurnOwner; FirstPlayer = g.FirstPlayer;
            InPairedPhase = g.InPairedPhase; HasRolled = g.HasRolled; DevCardPlayedThisPhase = g.DevCardPlayedThisPhase;
            CanProposeTrade = g.CanProposeTrade(me);
            Die1 = g.Die1; Die2 = g.Die2;
            RobberHex = g.RobberHex; LongestRoadHolder = g.LongestRoadHolder; LargestArmyHolder = g.LargestArmyHolder;
            Array.Copy(g.Bank, Bank, Res.Count);
            DevDeckRemaining = g.DevDeckRemaining;
            ResourcesPerType = g.ResourcesPerType;
            for (int p = 0; p < n; p++)
            {
                Array.Copy(g.Hand[p], Hand[p], Res.Count);
                Array.Copy(g.DevPlayed[p], DevPlayed[p], 5);
                DevCardCount[p] = g.DevHand[p].Count;
                PublicVictoryPoints[p] = g.PublicVictoryPoints(p);
                RoadsLeft[p] = g.RoadsLeft[p]; SettlementsLeft[p] = g.SettlementsLeft[p]; CitiesLeft[p] = g.CitiesLeft[p];
                RoadLength[p] = g.RoadLength[p]; PendingDiscard[p] = g.PendingDiscard[p];
                TradeAccepted[p] = g.TradeAccepted[p];
            }
            MyVictoryPoints = g.TotalVictoryPoints(me);
            Array.Clear(MyDevCards, 0, 5); Array.Clear(MyPlayableDevCards, 0, 5);
            foreach (var d in g.DevHand[me])
            {
                MyDevCards[(int)d.Card]++;
                if (d.BoughtTurn < g.Turn) MyPlayableDevCards[(int)d.Card]++;
            }
            Array.Copy(g.VertexOwner, VertexOwner, VertexOwner.Length);
            Array.Copy(g.VertexCity, VertexCity, VertexCity.Length);
            Array.Copy(g.EdgeOwner, EdgeOwner, EdgeOwner.Length);
            bool trading = g.Phase == Phase.TradeResponse || g.Phase == Phase.TradeConfirm;
            TradeProposer = trading ? g.TurnOwner : -1;
            TradeGive = g.TradeGive; TradeGet = g.TradeGet;
            StealCandidates.Clear();
            if (g.Phase == Phase.Steal) StealCandidates.AddRange(g.StealCandidates);
            FreeRoadsLeft = g.FreeRoadsLeft; FreeResourcesLeft = g.FreeResourcesLeft;
            History = new PublicEventLog(g.Log, me);
        }

        public int HandSize(int p) { int t = 0; for (int r = 0; r < Res.Count; r++) t += Hand[p][r]; return t; }
        public int MyRoll => Die1 + Die2;
    }

    /// <summary>
    /// Read-only view of the event log as one player may see it: the identity of a development card bought by
    /// someone else is replaced with -1. Everything else in the log is public in this variant.
    /// </summary>
    public sealed class PublicEventLog : IReadOnlyList<GameEvent>
    {
        private readonly List<GameEvent> _log;
        private readonly int _viewer;
        private readonly int _count;

        public PublicEventLog(List<GameEvent> log, int viewer) { _log = log; _viewer = viewer; _count = log.Count; }

        public int Count => _count;

        public GameEvent this[int i]
        {
            get
            {
                if (i < 0 || i >= _count) throw new ArgumentOutOfRangeException(nameof(i));
                return Mask(_log[i], _viewer);
            }
        }

        public static GameEvent Mask(GameEvent e, int viewer)
        {
            if (e.Type == EventType.DevCardBought && e.Player != viewer)
                return new GameEvent(e.Type, e.Player, -1, 0, 0, e.Turn);
            return e;
        }

        public IEnumerator<GameEvent> GetEnumerator() { for (int i = 0; i < _count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
