namespace Catan.Core
{
    /// <summary>The five resource types. Order is stable and used by every array indexed by resource.</summary>
    public enum Resource { Brick = 0, Wood = 1, Wool = 2, Wheat = 3, Ore = 4 }

    public enum Terrain { Hills = 0, Forest = 1, Pasture = 2, Fields = 3, Mountains = 4, Desert = 5 }

    public enum DevCard { Knight = 0, VictoryPoint = 1, RoadBuilding = 2, YearOfPlenty = 3, Monopoly = 4 }

    /// <summary>Who must decide next and what kind of decision it is.</summary>
    public enum Phase
    {
        SetupSettlement,
        SetupRoad,
        PreRoll,          // player 1: roll dice or play one development card first
        Discard,          // a 7 was rolled: players with more than 7 cards discard half, one card per action
        MoveRobber,
        Steal,            // choose which adjacent player to rob
        Main,             // action phase of player 1 (or of player 2 in a paired turn)
        RoadBuilding,     // placing free roads from a Road Building card
        YearOfPlenty,     // choosing free resources from the supply
        TradeResponse,    // a domestic offer is waiting for each other player's answer
        TradeConfirm,     // the proposer picks one accepting partner or cancels
        GameOver
    }

    public static class Res
    {
        public const int Count = 5;
        public static readonly string[] Names = { "brick", "wood", "wool", "wheat", "ore" };

        /// <summary>Resource produced by a terrain, or -1 for desert.</summary>
        public static int Produces(Terrain t) => t == Terrain.Desert ? -1 : (int)t;
    }

    public static class Costs
    {
        // Indexed by resource: brick, wood, wool, wheat, ore.
        public static readonly int[] Road = { 1, 1, 0, 0, 0 };
        public static readonly int[] Settlement = { 1, 1, 1, 1, 0 };
        public static readonly int[] City = { 0, 0, 0, 2, 3 };
        public static readonly int[] DevCard = { 0, 0, 1, 1, 1 };
    }

    /// <summary>Harbour kinds: 0-4 are 2:1 harbours for that resource, 5 is the generic 3:1 harbour.</summary>
    public static class Harbour
    {
        public const int None = -1;
        public const int Generic = 5;
    }
}
