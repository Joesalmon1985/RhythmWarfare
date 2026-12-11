namespace Catan.Core
{
    public enum EventType : byte
    {
        GameStarted,       // A = first player
        TurnStarted,       // Player = player 1, A = player 2 (or -1), B = turn number
        PairedPhaseStarted,// Player = player 2
        SettlementBuilt,   // Player, A = vertex, B = 1 if setup
        CityBuilt,         // Player, A = vertex
        RoadBuilt,         // Player, A = edge, B = 0 paid, 1 free (Road Building), 2 setup
        DiceRolled,        // Player, A = die 1, B = die 2
        Produced,          // Player, A = resource, B = amount
        ProductionBlocked, // A = resource, B = demand that the supply could not meet
        StartingResources, // Player, A = resource, B = amount
        Discarded,         // Player, A = resource
        RobberMoved,       // Player, A = hex
        Stole,             // Player (thief), A = victim, B = resource
        DevCardBought,     // Player, A = card type (hidden in the public log: -1)
        DevCardPlayed,     // Player, A = card type
        MonopolyTaken,     // Player, A = resource, B = amount
        YearOfPlentyTaken, // Player, A = resource
        MaritimeTrade,     // Player, A = give resource, B = get resource, C = give count
        TradeProposed,     // Player, A = give bundle, B = get bundle
        TradeAccepted,     // Player (responder)
        TradeRejected,     // Player (responder)
        TradeCompleted,    // Player (proposer), A = partner, B = give bundle, C = get bundle
        TradeCancelled,    // Player (proposer)
        LongestRoadChanged,// Player = new holder or -1, A = length
        LargestArmyChanged,// Player = new holder, A = knights
        TurnEnded,         // Player
        GameWon,           // Player, A = victory points
        GameTruncated,     // A = reason code
        ProductionInfected // combined game only: Player lost A = resource x B = count to infection at vertex C
    }

    /// <summary>A structured log entry. Plain fields, so the log is cheap to record and easy to inspect.</summary>
    public readonly struct GameEvent
    {
        public readonly EventType Type;
        public readonly int Player;
        public readonly int A, B, C;
        public readonly int Turn;

        public GameEvent(EventType type, int player, int a, int b, int c, int turn)
        { Type = type; Player = player; A = a; B = b; C = c; Turn = turn; }

        public override string ToString() => $"[t{Turn}] {Type} p{Player} {A} {B} {C}";
    }
}
