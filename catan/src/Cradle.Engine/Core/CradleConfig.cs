namespace Cradle.Core
{
    /// <summary>Game settings. The defaults are the rules in docs/cradle/RULES.md.</summary>
    public sealed class CradleConfig
    {
        /// <summary>2-7. Two players use a third, neutral seat run by a fixed rule (RULES.md section 12).</summary>
        public int Players = 4;
        public ulong Seed = 1;
        /// <summary>Monument side: -1 drawn per seat from the seed, 0 all side A, 1 all side B.</summary>
        public int Sides = -1;
        /// <summary>Optional fixed monument per seat (ids 0-6, all different). Null: dealt from the seed.</summary>
        public int[] Monuments;
        public int StartCoins = 4;
        public int RawPrice = 2, CraftedPrice = 3;
        /// <summary>Selling a card gives SellBase + era coins (3, 4, 5).</summary>
        public int SellBase = 2;
        public int CoinsPerPoint = 3;
        /// <summary>Conflict tokens by era (index 1-3): a win and a loss against one neighbour.</summary>
        public int[] WinPoints = { 0, 2, 3, 5 };
        public int[] LossPoints = { 0, -1, -1, -2 };
        /// <summary>Coins taken from the bank for each conflict won.</summary>
        public int ConflictCoins = 1;
        public bool RecordEvents = true;

        // ---- leaders module (docs/cradle/LEADERS.md); on by default since 12 Dec 2026 (owner decision)
        /// <summary>Leader draft at the start and a leader round at the start of each era.</summary>
        public bool Leaders = true;
        /// <summary>Extra starting coins when leaders are in play.</summary>
        public int LeaderCoins = 3;
        /// <summary>Leaders each seat drafts.</summary>
        public int LeadersPerSeat = 4;
        /// <summary>Coins for selling a leader.</summary>
        public int LeaderSellCoins = 3;

        /// <summary>The base rules without the leaders module (the rules before 12 Dec 2026).</summary>
        public CradleConfig WithoutLeaders() { var c = Clone(); c.Leaders = false; return c; }

        public int Seats => Players == 2 ? 3 : Players;

        public CradleConfig Clone()
        {
            var c = (CradleConfig)MemberwiseClone();
            c.WinPoints = (int[])WinPoints.Clone();
            c.LossPoints = (int[])LossPoints.Clone();
            c.Monuments = Monuments == null ? null : (int[])Monuments.Clone();
            return c;
        }
    }
}
