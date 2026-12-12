using System.Collections.Generic;
using System.Linq;

namespace Cradle.Core
{
    /// <summary>
    /// What one seat may know when deciding (RULES.md section 11): the whole table (copies of every city: built
    /// cards, coins, monument progress, shields, conflict tokens), its own hand, the cards it passed on last, which
    /// seats have already chosen this round (not what), hand sizes and the discard pile's size. Hidden: other hands,
    /// this round's choices of other seats, the cards under monument stages, the undealt decks and which guilds are in
    /// play, and the discard pile's contents, except for a seat choosing a discard-pile build, which sees the pile.
    /// The observation holds copies only, never a reference to the real game.
    /// </summary>
    public sealed class CradleObservation
    {
        public readonly int Me, N, Players, Neutral, Era, Round;
        public readonly Phase Phase;
        public readonly CradleConfig Config;
        public readonly Catalogue Cat;
        public readonly City[] Cities;
        public readonly List<int> Hand, Passed;
        public readonly int[] HandCounts;
        public readonly bool[] Chosen;
        public readonly int DiscardCount;
        /// <summary>The discard pile, only while this seat chooses a discard-pile build; otherwise empty.</summary>
        public readonly List<int> DiscardVisible;
        /// <summary>Leaders module: this seat's own leader hand while drafting, the leaders it kept and has not played,
        /// and the leader hand it passed on last. Others' leaders are hidden until recruited (then in City.Leaders);
        /// only the sizes of their reserves are public.</summary>
        public readonly List<int> LeaderHand, LeaderReserve, LeaderPassed;
        public readonly int[] LeaderReserveCounts;
        public readonly bool Leaders;

        public CradleObservation(CradleGame g, int me)
        {
            Me = me; N = g.N; Players = g.Players; Neutral = g.Neutral; Era = g.Era; Round = g.Round; Phase = g.Phase;
            Config = g.Config.Clone(); Cat = g.Cat;
            Cities = g.Cities.Select(c => c.Clone()).ToArray();
            Hand = new List<int>(g.Hands[me]);
            Passed = new List<int>(g.Passed[me]);
            HandCounts = g.Hands.Select(h => h.Count).ToArray();
            Chosen = (bool[])g.HasPending.Clone();
            DiscardCount = g.Discard.Count;
            DiscardVisible = g.Phase == Phase.DiscardBuild && g.CurrentPlayer == me ? new List<int>(g.Discard) : new List<int>();
            Leaders = g.Config.Leaders;
            LeaderHand = new List<int>(g.LeaderHands[me]);
            LeaderReserve = new List<int>(g.LeaderReserve[me]);
            LeaderPassed = new List<int>(g.LeaderPassed[me]);
            LeaderReserveCounts = g.LeaderReserve.Select(r => r.Count).ToArray();
        }

        public City MyCity => Cities[Me];
        public int Left(int seat) => Scoring.Left(seat, N);
        public int Right(int seat) => Scoring.Right(seat, N);
        public ScoreSheet Score(int seat) => Scoring.Score(Cities, seat, Config.CoinsPerPoint);
        /// <summary>Rounds left in this era after the current one (0 in round 6), and whole eras after this one.</summary>
        public int RoundsLeftThisEra => System.Math.Max(0, CradleGame.Rounds - Round);
        public int ErasLeft => 3 - Era;
    }
}
