namespace Outbreak.Core
{
    /// <summary>Game settings. The defaults are the rules in docs/outbreak/RULES.md.</summary>
    public sealed class OutbreakConfig
    {
        public int Players = 4;                 // 2-4 standard; 5-6 supported (adaptation: hand size 2, roles still distinct)
        public ulong Seed = 1;
        public int Surges = 5;                  // difficulty: 4 introductory, 5 standard, 6 heroic
        public int ActionsPerTurn = 4;
        public int HandLimit = 7;
        public int CubesPerStrain = 24;
        public int Hospitals = 6;
        /// <summary>-1: drawn at random. Set by the combined game so both games share one turn order.</summary>
        public int FirstPlayer = -1;
        /// <summary>True (standalone): the fourth cure wins. False (combined game): play continues with no player-card draws
        /// and no infections once every strain is cured.</summary>
        public bool EndOnAllCures = true;
        /// <summary>Combined game only (EndOnAllCures false): after all cures, keep spreading disease each turn (no player
        /// cards are drawn). False: after all cures there are no draws and no infections.</summary>
        public bool SpreadAfterAllCures;
        /// <summary>Player cards drawn per turn (2; fewer draws make the player deck last longer).</summary>
        public int DrawsPerTurn = 2;
        public int CureCards = 4;              // rules version 2 (version 1: 5); see docs/outbreak/BALANCE.md
        public int OutbreakLimit = 8;
        public int[] SpreadTrack = { 2, 2, 2, 3, 3, 4, 4 };   // rules version 2 (version 1: 2,2,3,3,3,4,4)
        /// <summary>Starting hand size by player count (index = players). 5-6 players are an adaptation.</summary>
        public int[] StartingHand = { 0, 0, 4, 3, 2, 2, 2 };
        /// <summary>Optional fixed roles, one per player (Role values). Null: dealt at random from the seed.</summary>
        public int[] Roles;
        public int MaxTurns = 400;              // safety limit: the game is truncated, never won
        public bool RecordEvents = true;

        public OutbreakConfig Clone()
        {
            var c = (OutbreakConfig)MemberwiseClone();
            c.SpreadTrack = (int[])SpreadTrack.Clone();
            c.StartingHand = (int[])StartingHand.Clone();
            c.Roles = Roles == null ? null : (int[])Roles.Clone();
            return c;
        }
    }
}
