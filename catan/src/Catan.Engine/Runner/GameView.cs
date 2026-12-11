using System;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>
    /// What a viewer may draw: a read-only copy of the game for one audience.
    /// <list type="bullet">
    /// <item><see cref="Spectator"/> (Lab mode) shows everything, including hidden victory points, every
    /// development card and every hand.</item>
    /// <item><see cref="ForSeat"/> (Table mode) is built from <see cref="Observation.For"/> for that seat, plus a few
    /// public facts listed there. Opponents' hands are given as card counts only (the per-type breakdown is
    /// null), their development cards as a count, and their hidden victory points as unknown (-1).</item>
    /// </list>
    /// A view is a copy: changing it cannot change the game.
    /// </summary>
    public sealed class GameView
    {
        /// <summary>The seat this view is for, or -1 for a spectator.</summary>
        public int Viewer = -1;
        public bool IsSpectator => Viewer < 0;

        public int N;
        public Board Board;   // public layout: terrain, numbers, harbours
        public Phase Phase;
        public int DecisionPlayer, Turn, TurnOwner, Player1, Player2;
        public bool PairedPlayers, InPairedPhase;
        public int Die1, Die2;
        public int[] Bank;
        public int DevDeckRemaining;
        public int RobberHex, LongestRoadHolder, LargestArmyHolder;
        public int[] VertexOwner, EdgeOwner;
        public bool[] VertexCity;
        public int TradeGive, TradeGet;
        public int FreeRoadsLeft, FreeResourcesLeft;
        public int ActionCount, Winner;
        public bool IsOver, Truncated;

        // Per player.
        public int[] PublicVictoryPoints, HandSize, DevCardCount, Knights, RoadsLeft, SettlementsLeft, CitiesLeft, RoadLength, PendingDiscard;
        /// <summary>Hidden victory points (VP cards); -1 where the viewer may not know them.</summary>
        public int[] HiddenVictoryPoints;
        /// <summary>Resources by type; a null entry means the viewer sees only <see cref="HandSize"/>.</summary>
        public int[][] Hand;
        /// <summary>Unplayed development cards by type; a null entry means the viewer sees only <see cref="DevCardCount"/>.</summary>
        public int[][] DevCards;
        /// <summary>The viewer's own supply-trade rate per resource (seat views only; null for a spectator).</summary>
        public int[] MyMaritimeRate;

        public int LastRoll => Die1 + Die2;
        public bool KnowsHand(int p) => Hand[p] != null;
        /// <summary>Victory points as this viewer may know them: public points plus hidden ones where known.</summary>
        public int ShownVictoryPoints(int p) => PublicVictoryPoints[p] + Math.Max(0, HiddenVictoryPoints[p]);

        /// <summary>Leader by public victory points (ties: lowest seat), the same for every audience.</summary>
        public int Leader()
        {
            int best = 0;
            for (int p = 1; p < N; p++) if (PublicVictoryPoints[p] > PublicVictoryPoints[best]) best = p;
            return best;
        }

        private GameView() { }

        /// <summary>Everything, for watching and studying games.</summary>
        public static GameView Spectator(Game g)
        {
            var v = new GameView();
            v.CopyPublicFacts(g);
            var o = Observation.For(g, 0);   // public parts are the same for every seat
            v.CopyCommon(o);
            for (int p = 0; p < v.N; p++)
            {
                v.Hand[p] = (int[])g.Hand[p].Clone();
                v.DevCards[p] = new int[5];
                foreach (var c in g.DevHand[p]) v.DevCards[p][(int)c.Card]++;
                v.HiddenVictoryPoints[p] = g.HiddenVictoryPoints(p);
            }
            return v;
        }

        /// <summary>Only what <paramref name="seat"/> may know, with opponents' hands as counts only.</summary>
        public static GameView ForSeat(Game g, int seat)
        {
            if (seat < 0 || seat >= g.N) throw new ArgumentOutOfRangeException(nameof(seat));
            var v = new GameView { Viewer = seat };
            v.CopyPublicFacts(g);
            var o = Observation.For(g, seat);
            v.CopyCommon(o);
            for (int p = 0; p < v.N; p++) v.HiddenVictoryPoints[p] = -1;
            v.Hand[seat] = (int[])o.Hand[seat].Clone();
            v.DevCards[seat] = (int[])o.MyDevCards.Clone();
            v.HiddenVictoryPoints[seat] = o.MyVictoryPoints - o.PublicVictoryPoints[seat];
            v.MyMaritimeRate = new int[Res.Count];
            for (int r = 0; r < Res.Count; r++) v.MyMaritimeRate[r] = g.MaritimeRate(seat, r);   // from own harbours: own knowledge
            return v;
        }

        /// <summary>
        /// The only facts read from Game directly besides the Observation: all public at a real table
        /// (the configuration, how many actions were taken, who won, whether the game was cut short).
        /// </summary>
        private void CopyPublicFacts(Game g)
        {
            PairedPlayers = g.Config.PairedPlayers;
            ActionCount = g.ActionCount;
            Winner = g.Winner;
            Truncated = g.Truncated;
            IsOver = g.IsOver;
        }

        private void CopyCommon(Observation o)
        {
            int n = o.N;
            N = n; Board = o.Board; Phase = o.Phase;
            DecisionPlayer = IsOver ? -1 : o.DecisionPlayer;
            Turn = o.Turn; TurnOwner = o.TurnOwner; Player1 = o.Player1; Player2 = o.Player2; InPairedPhase = o.InPairedPhase;
            Die1 = o.Die1; Die2 = o.Die2;
            Bank = (int[])o.Bank.Clone();
            DevDeckRemaining = o.DevDeckRemaining;
            RobberHex = o.RobberHex; LongestRoadHolder = o.LongestRoadHolder; LargestArmyHolder = o.LargestArmyHolder;
            VertexOwner = (int[])o.VertexOwner.Clone(); EdgeOwner = (int[])o.EdgeOwner.Clone(); VertexCity = (bool[])o.VertexCity.Clone();
            TradeGive = o.TradeGive; TradeGet = o.TradeGet;
            FreeRoadsLeft = o.FreeRoadsLeft; FreeResourcesLeft = o.FreeResourcesLeft;
            PublicVictoryPoints = (int[])o.PublicVictoryPoints.Clone();
            DevCardCount = (int[])o.DevCardCount.Clone();
            RoadsLeft = (int[])o.RoadsLeft.Clone(); SettlementsLeft = (int[])o.SettlementsLeft.Clone(); CitiesLeft = (int[])o.CitiesLeft.Clone();
            RoadLength = (int[])o.RoadLength.Clone(); PendingDiscard = (int[])o.PendingDiscard.Clone();
            HandSize = new int[n]; Knights = new int[n];
            for (int p = 0; p < n; p++) { HandSize[p] = o.HandSize(p); Knights[p] = o.DevPlayed[p][(int)DevCard.Knight]; }
            Hand = new int[n][]; DevCards = new int[n][]; HiddenVictoryPoints = new int[n];
        }
    }
}
