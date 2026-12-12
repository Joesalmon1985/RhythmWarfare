using System.Collections.Generic;

namespace Cradle.Core
{
    /// <summary>
    /// The public part of one seat's position (everything on the table): built cards, coins, monument progress,
    /// shields, conflict tokens and the derived production, prices, science counts and abilities. Hands, the card
    /// tucked under each monument stage and this round's hidden choice are NOT here (see <see cref="CradleGame"/>), so a
    /// copy of every City is safe to give to any seat.
    /// </summary>
    public sealed class City
    {
        public readonly Catalogue Cat;
        public readonly List<int> Built = new List<int>(24);
        public readonly bool[] HasName;
        public readonly int[] ColourCount = new int[Colours.Count];
        /// <summary>Science symbols: Stars, Healing, Mechanics, then wildcards (index 3).</summary>
        public readonly int[] Science = new int[4];
        public int Coins, Shields;
        public int Monument = -1, Side, Stages;
        public int Victories, Defeats, ConflictPoints;
        /// <summary>Eras (bit e) in which this seat won both of its conflicts.</summary>
        public int DominantEras;
        public bool FreeBuildUsed;

        // ---- production: fixed units per good plus either/or units (masks); "Sell" = what neighbours may buy
        public readonly int[] OwnFixed = new int[Res.Count];
        public readonly List<byte> OwnChoice = new List<byte>(8);
        public readonly int[] SellFixed = new int[Res.Count];
        public readonly List<byte> SellChoice = new List<byte>(8);
        /// <summary>Price of one good bought from the left neighbour [0..6] and from the right [7..13].</summary>
        public readonly int[] Price = new int[2 * Res.Count];

        // ---- abilities from monument stages
        public bool HasFreeBuild, HasLastCard, HasCopyGuild;

        // ---- leaders module: recruited leaders (public) and their lasting abilities
        public readonly List<int> Leaders = new List<int>(4);
        public int CheapMask, Toll, ChainCoins, StageCoins, SellPlus, LeaderDiscount;
        /// <summary>Goods of the owner's choice taken off a card of this colour (leaders' "cheap" ability): 0 or 1.</summary>
        public int CheapFor(Colour col) => (CheapMask >> (int)col) & 1;
        public int CheapStage => (CheapMask >> Effects.CheapStageBit) & 1;
        /// <summary>What recruiting this leader costs this city in coins.</summary>
        public int LeaderCost(LeaderDef l) => System.Math.Max(0, l.Cost - LeaderDiscount);

        // ---- statistics (public, for the laboratory)
        public int TradeSpent, TradeIncome, Sold, CoinsFromSales, CoinsFromEffects, CoinsFromConflicts, ChainBuilds, FreeBuilds, DiscardBuilds;
        public int LeaderCoinsSpent, CoinsFromLeaders;
        public readonly int[] ByEra = new int[4];

        public City(Catalogue cat, int rawPrice, int craftedPrice)
        {
            Cat = cat;
            HasName = new bool[cat.NameCount];
            for (int r = 0; r < Res.Count; r++) Price[r] = Price[Res.Count + r] = Res.IsRaw(r) ? rawPrice : craftedPrice;
        }

        /// <summary>A deep copy (observations and planning work on copies).</summary>
        public City Clone() => new City(this);

        private City(City o)
        {
            Cat = o.Cat;
            Built = new List<int>(o.Built); HasName = (bool[])o.HasName.Clone(); ColourCount = (int[])o.ColourCount.Clone();
            Science = (int[])o.Science.Clone();
            Coins = o.Coins; Shields = o.Shields; Monument = o.Monument; Side = o.Side; Stages = o.Stages;
            Victories = o.Victories; Defeats = o.Defeats; ConflictPoints = o.ConflictPoints; DominantEras = o.DominantEras;
            FreeBuildUsed = o.FreeBuildUsed;
            OwnFixed = (int[])o.OwnFixed.Clone(); OwnChoice = new List<byte>(o.OwnChoice);
            SellFixed = (int[])o.SellFixed.Clone(); SellChoice = new List<byte>(o.SellChoice);
            Price = (int[])o.Price.Clone();
            HasFreeBuild = o.HasFreeBuild; HasLastCard = o.HasLastCard; HasCopyGuild = o.HasCopyGuild;
            Leaders = new List<int>(o.Leaders);
            CheapMask = o.CheapMask; Toll = o.Toll; ChainCoins = o.ChainCoins; StageCoins = o.StageCoins; SellPlus = o.SellPlus; LeaderDiscount = o.LeaderDiscount;
            LeaderCoinsSpent = o.LeaderCoinsSpent; CoinsFromLeaders = o.CoinsFromLeaders;
            TradeSpent = o.TradeSpent; TradeIncome = o.TradeIncome; Sold = o.Sold; CoinsFromSales = o.CoinsFromSales;
            CoinsFromEffects = o.CoinsFromEffects; CoinsFromConflicts = o.CoinsFromConflicts; ChainBuilds = o.ChainBuilds;
            FreeBuilds = o.FreeBuilds; DiscardBuilds = o.DiscardBuilds; ByEra = (int[])o.ByEra.Clone();
        }

        /// <summary>Sets the monument and its starting good (which neighbours may buy).</summary>
        public void SetMonument(MonumentDef m, int side)
        {
            Monument = m.Id; Side = side;
            OwnFixed[m.StartGood]++; SellFixed[m.StartGood]++;
        }

        /// <summary>Adds a built card's lasting effects (production, prices, shields, science). Coins are not paid here.</summary>
        public void AddCard(CardDef d)
        {
            Built.Add(d.Id);
            HasName[d.NameId] = true;
            ColourCount[(int)d.Colour]++;
            ByEra[d.Era]++;
            AddLasting(d.E, d.Tradeable);
        }

        /// <summary>Adds a completed monument stage's lasting effects.</summary>
        public void AddStage(StageDef s)
        {
            Stages++;
            AddLasting(s.E, false);
            if (s.E.FreeBuild) HasFreeBuild = true;
            if (s.E.LastCard) HasLastCard = true;
            if (s.E.CopyGuild) HasCopyGuild = true;
        }

        /// <summary>Adds a recruited leader's lasting effects (leaders module). Coins are not paid here.</summary>
        public void AddLeader(LeaderDef l)
        {
            Leaders.Add(l.Id);
            AddLasting(l.E, false);
            CheapMask |= l.E.CheapMask; Toll += l.E.Toll; ChainCoins += l.E.ChainCoins; StageCoins += l.E.StageCoins;
            SellPlus += l.E.SellPlus; LeaderDiscount += l.E.LeaderDiscount;
        }

        private void AddLasting(Effects e, bool tradeable)
        {
            foreach (var p in e.Produces)
            {
                if (p.IsChoice) { for (int k = 0; k < p.Amount; k++) { OwnChoice.Add(p.Mask); if (tradeable) SellChoice.Add(p.Mask); } }
                else { int r = p.Single; OwnFixed[r] += p.Amount; if (tradeable) SellFixed[r] += p.Amount; }
            }
            Shields += e.Shields;
            if (e.Science >= 0) Science[e.Science]++;
            foreach (var t in e.Trades)
                for (int r = 0; r < Res.Count; r++)
                    if ((t.Mask & (1 << r)) != 0)
                    {
                        if ((t.Sides & 1) != 0 && t.Price < Price[r]) Price[r] = t.Price;
                        if ((t.Sides & 2) != 0 && t.Price < Price[Res.Count + r]) Price[Res.Count + r] = t.Price;
                    }
        }

        public MonumentDef MonumentDef => Monument >= 0 ? Cat.Monuments[Monument] : null;
        public StageDef[] StageDefs => Monument >= 0 ? Cat.Monuments[Monument].Sides[Side] : new StageDef[0];
        public int StageCount => StageDefs.Length;
        public StageDef NextStage => Stages < StageCount ? StageDefs[Stages] : null;
        public int DistinctColours { get { int k = 0; foreach (var c in ColourCount) if (c > 0) k++; return k; } }

        /// <summary>Production symbols of good r: fixed units plus either/or units that can give r (for the combined game).</summary>
        public int ProductionSymbols(int r)
        {
            int k = OwnFixed[r];
            foreach (var m in OwnChoice) if ((m & (1 << r)) != 0) k++;
            return k;
        }

        /// <summary>Complete science sets (one of each symbol), wildcards placed for the best score.</summary>
        public int ScienceSets { get { Scoring.BestScience(Science, out int sets); return sets; } }
    }
}
