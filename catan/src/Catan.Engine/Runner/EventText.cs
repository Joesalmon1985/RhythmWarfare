using System.Collections.Generic;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>Human-readable descriptions of log events, shared by the CLI and the Unity viewer.</summary>
    public static class EventText
    {
        public static readonly string[] CardNames = { "Knight", "Victory Point", "Road Building", "Year of Plenty", "Monopoly" };

        public static string Describe(GameEvent e, Board board, IReadOnlyList<string> names, bool spectator = true)
        {
            string P(int p) => p >= 0 && p < names.Count ? names[p] : "nobody";
            string R(int r) => r >= 0 && r < Res.Count ? Res.Names[r] : "?";
            switch (e.Type)
            {
                case EventType.GameStarted: return $"Game starts. {P(e.A)} goes first.";
                case EventType.TurnStarted: return e.A >= 0 ? $"Turn {e.B}: {P(e.Player)} (player 2: {P(e.A)})" : $"Turn {e.B}: {P(e.Player)}";
                case EventType.PairedPhaseStarted: return $"{P(e.Player)} takes the paired action phase";
                case EventType.SettlementBuilt: return e.B == 1 ? $"{P(e.Player)} places a starting settlement" : $"{P(e.Player)} builds a settlement";
                case EventType.CityBuilt: return $"{P(e.Player)} builds a city";
                case EventType.RoadBuilt: return e.B == 2 ? $"{P(e.Player)} places a starting road" : e.B == 1 ? $"{P(e.Player)} places a free road" : $"{P(e.Player)} builds a road";
                case EventType.ProductionInfected: return $"{P(e.Player)} loses {e.B} {R(e.A)} to infection (an infected district produces nothing)";
                case EventType.DiceRolled: return $"{P(e.Player)} rolls {e.A}+{e.B} = {e.A + e.B}";
                case EventType.Produced: return $"{P(e.Player)} receives {e.B} {R(e.A)}";
                case EventType.ProductionBlocked: return $"Supply short: {R(e.A)} not produced{(e.Player >= 0 ? " in full for " + P(e.Player) : "")}";
                case EventType.StartingResources: return $"{P(e.Player)} takes 1 {R(e.A)} (starting resources)";
                case EventType.Discarded: return $"{P(e.Player)} discards 1 {R(e.A)}";
                case EventType.RobberMoved:
                    return $"{P(e.Player)} moves the robber to the {board.HexTerrain[e.A]}{(board.HexNumber[e.A] > 0 ? " " + board.HexNumber[e.A] : "")}";
                case EventType.Stole: return e.B >= 0 ? $"{P(e.Player)} steals 1 {R(e.B)} from {P(e.A)}" : $"{P(e.Player)} steals a card from {P(e.A)}";
                case EventType.DevCardBought:
                    return spectator && e.A >= 0 ? $"{P(e.Player)} buys a development card ({CardNames[e.A]})" : $"{P(e.Player)} buys a development card";
                case EventType.DevCardPlayed: return $"{P(e.Player)} plays {CardNames[e.A]}";
                case EventType.MonopolyTaken: return $"{P(e.Player)} collects {e.B} {R(e.A)} by Monopoly";
                case EventType.YearOfPlentyTaken: return $"{P(e.Player)} takes 1 {R(e.A)} (Year of Plenty)";
                case EventType.MaritimeTrade: return $"{P(e.Player)} trades {e.C} {R(e.A)} for 1 {R(e.B)} with the supply";
                case EventType.TradeProposed: return $"{P(e.Player)} offers {Bundle.ToText(e.A)} for {Bundle.ToText(e.B)}";
                case EventType.TradeAccepted: return $"{P(e.Player)} accepts the offer";
                case EventType.TradeRejected: return $"{P(e.Player)} rejects the offer";
                case EventType.TradeCompleted: return $"{P(e.Player)} trades {Bundle.ToText(e.B)} to {P(e.A)} for {Bundle.ToText(e.C)}";
                case EventType.TradeCancelled: return $"{P(e.Player)}'s offer is withdrawn";
                case EventType.LongestRoadChanged: return e.Player >= 0 ? $"{P(e.Player)} takes Longest Road ({e.A})" : "Longest Road returns to the supply";
                case EventType.LargestArmyChanged: return $"{P(e.Player)} takes Largest Army ({e.A} knights)";
                case EventType.TurnEnded: return $"{P(e.Player)} ends the turn";
                case EventType.GameWon: return $"{P(e.Player)} WINS with {e.A} victory points!";
                case EventType.GameTruncated: return $"Game stopped by a safety limit ({(e.A == 0 ? "max turns" : e.A == 1 ? "max actions" : "max actions per turn")}) - no winner";
                default: return e.ToString();
            }
        }
    }
}
