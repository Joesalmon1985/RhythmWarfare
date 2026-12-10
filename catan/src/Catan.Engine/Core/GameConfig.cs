using System;

namespace Catan.Core
{
    public sealed class GameConfig
    {
        /// <summary>3 to 6. Five and six players use the 30-hex board, the 5-6 component counts and Paired Players.</summary>
        public int Players = 4;
        public ulong Seed = 1;
        public BoardLayout Layout = BoardLayout.Random;

        // Safety limits: a game that reaches one is recorded as truncated, never given a winner.
        public int MaxTurns = 1000;
        public int MaxActions = 200000;

        /// <summary>Keep the structured event log. Turn off for maximum throughput.</summary>
        public bool RecordEvents = true;

        public const int VictoryPointsToWin = 10;

        public bool Extended => Players >= 5;
        public bool PairedPlayers => Players >= 5;

        public void Validate()
        {
            if (Players < 3 || Players > 6) throw new ArgumentException("Players must be 3 to 6.");
            if (Layout == BoardLayout.Beginner && Extended) throw new ArgumentException("The beginner layout exists only for the base board.");
        }

        public GameConfig Clone() => (GameConfig)MemberwiseClone();
    }
}
