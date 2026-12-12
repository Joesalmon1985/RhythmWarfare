using System;

namespace Cradle.Core
{
    /// <summary>
    /// The seven goods (docs/cradle/RULES.md section 2). 0-3 are raw materials (brown cards), 4-6 manufactured goods
    /// (grey cards). A set of goods is a bit mask (bit i = good i).
    /// </summary>
    public static class Res
    {
        public const int Clay = 0, Timber = 1, Ore = 2, Grain = 3, Bronze = 4, Dye = 5, Ink = 6;
        public const int Count = 7, RawCount = 4;
        public const int RawMask = 0x0F, CraftedMask = 0x70, AllMask = 0x7F;
        public static readonly string[] Names = { "Clay", "Timber", "Ore", "Grain", "Bronze", "Dye", "Ink" };
        public static readonly string[] Codes = { "Cl", "Ti", "Or", "Gr", "Br", "Dy", "In" };
        public static bool IsRaw(int r) => r < RawCount;
        public static int Parse(string code)
        {
            int i = Array.IndexOf(Codes, code);
            if (i < 0) throw new FormatException("Unknown good: " + code);
            return i;
        }
    }

    /// <summary>Card colours (categories).</summary>
    public enum Colour { Raw = 0, Crafted = 1, Civic = 2, Commerce = 3, Military = 4, Science = 5, Guild = 6 }

    public static class Colours
    {
        public const int Count = 7;
        public static readonly string[] Names = { "Raw", "Crafted", "Civic", "Commerce", "Military", "Science", "Guild" };
        public static readonly string[] Codes = { "raw", "crafted", "civic", "commerce", "military", "science", "guild" };
    }

    /// <summary>The three science symbols. <see cref="Any"/> is a wildcard chosen at final scoring.</summary>
    public static class Sci
    {
        public const int Stars = 0, Healing = 1, Mechanics = 2, Count = 3, Any = 3, None = -1;
        public static readonly string[] Names = { "Stars", "Healing", "Mechanics", "Any" };
        public static readonly string[] Codes = { "stars", "healing", "mechanics", "any" };
    }

    /// <summary>Who must decide now, and what kind of decision it is.</summary>
    public enum Phase
    {
        Choose,        // a seat picks this round's card play (build, monument stage, sell); hidden until every seat has chosen
        DiscardBuild,  // a seat that just completed a "build from the discard pile" stage picks a discarded card (or skips)
        GameOver,
        LeaderDraft,   // leaders module: a seat keeps one leader from the leader hand it holds; the rest are passed on
        LeaderPlay,    // leaders module, start of each era: a seat recruits, stages or sells one leader from its reserve
    }

    public enum ActionType : byte
    {
        Build,         // Card = card in hand, PayLeft/PayRight = coins paid to the neighbours for goods
        BuildFree,     // Card = card in hand, built at no cost with the once-per-era monument ability
        Stage,         // Card = card in hand used (face down) for the next monument stage, PayLeft/PayRight as for Build
        Sell,          // Card = card in hand discarded for coins
        DiscardBuild,  // Card = a card in the discard pile, built for free
        Skip,          // decline a discard-pile build
        LeaderPick,    // leaders module: Card = leader id kept from the draft hand
        Recruit,       // Card = leader id from the reserve, paid in coins to the bank
        LeaderStage,   // Card = leader id used (face down) for the next monument stage, PayLeft/PayRight as for Stage
        LeaderSell,    // Card = leader id discarded for coins
    }

    /// <summary>One decision. Small value type.</summary>
    public readonly struct CAction : IEquatable<CAction>
    {
        public const int TypeCount = (int)ActionType.LeaderSell + 1;
        /// <summary>Action types of the base game (before the leaders module).</summary>
        public const int BaseTypeCount = (int)ActionType.Skip + 1;
        public readonly ActionType Type;
        public readonly int Card, PayLeft, PayRight;

        public CAction(ActionType type, int card, int payLeft = 0, int payRight = 0)
        { Type = type; Card = card; PayLeft = payLeft; PayRight = payRight; }

        public int Trade => PayLeft + PayRight;
        /// <summary>True for the leaders module's actions: their Card is a leader id (Catalogue.Leaders), not a card id.</summary>
        public bool IsLeader => Type >= ActionType.LeaderPick;
        public bool Equals(CAction o) => Type == o.Type && Card == o.Card && PayLeft == o.PayLeft && PayRight == o.PayRight;
        public override bool Equals(object obj) => obj is CAction o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Type, Card, PayLeft, PayRight);
        public static bool operator ==(CAction a, CAction b) => a.Equals(b);
        public static bool operator !=(CAction a, CAction b) => !a.Equals(b);
        public override string ToString() => $"{Type} {Card} {PayLeft} {PayRight}";

        public static CAction Parse(string s)
        {
            var p = s.Trim().Split(' ');
            return new CAction((ActionType)Enum.Parse(typeof(ActionType), p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
        }
    }

    public enum CEventType : byte
    {
        GameStarted,       // A = players, B = seats
        MonumentDealt,     // Player, A = monument, B = side (0 A, 1 B)
        EraStarted,        // A = era
        RoundStarted,      // A = era, B = round
        Committed,         // Player (the choice itself stays hidden until the reveal)
        Built,             // Player, A = card, B = paid left, C = paid right, D = how (0 paid, 1 chain, 2 free ability, 3 discard pile)
        StageBuilt,        // Player, A = stage number (1-based), B = paid left, C = paid right
        Sold,              // Player, A = card, B = coins gained
        CoinsGained,       // Player, A = amount, B = source card (-1 monument stage)
        TradeIncome,       // Player, A = coins received from neighbours this round
        ScienceSet,        // Player, A = complete sets now
        LastCardDiscarded, // Player, A = card
        Conflict,          // Player, A = neighbour, B = +1 win / 0 tie / -1 loss, C = token points
        EraEnded,          // A = era
        GameEnded,         // A = winner (-1 shared, see Winners)
        Truncated,
        LeaderDealt,       // Player, A = leader (leaders module; the seat's own leader hand)
        LeaderKept,        // Player, A = leader kept in the draft (hidden from others in observations)
        LeaderRecruited,   // Player, A = leader, B = coins paid
        LeaderStaged,      // Player, A = stage number (1-based), B = paid left, C = paid right
        LeaderSold,        // Player, A = leader, B = coins gained
        LeaderLost,        // Player, A = leader left unrecruited at the end of the game
    }

    public readonly struct CEvent
    {
        public readonly CEventType Type;
        public readonly int Player, A, B, C, D, Era, Round;
        public CEvent(CEventType t, int player, int a, int b, int c, int d, int era, int round)
        { Type = t; Player = player; A = a; B = b; C = c; D = d; Era = era; Round = round; }
        public override string ToString() => $"[e{Era} r{Round}] {Type} p{Player} {A} {B} {C} {D}";
    }
}
