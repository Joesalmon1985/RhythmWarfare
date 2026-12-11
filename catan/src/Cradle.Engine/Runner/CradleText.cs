using System.Linq;
using Cradle.Core;

namespace Cradle.Runner
{
    /// <summary>Readable text for actions and events (CLI, viewer).</summary>
    public static class CradleText
    {
        public static readonly string[] SeatNames = { "Red", "Blue", "Gold", "Green", "Violet", "Teal", "White" };

        public static string Seat(CradleGame g, int s) => g.IsNeutral(s) ? "Neutral" : SeatNames[s];
        public static string Card(Catalogue cat, int id) => id >= 0 && id < cat.Cards.Count ? cat[id].Name : "?";

        public static string Pay(int l, int r) => l + r == 0 ? "" : $" (paying {(l > 0 ? $"{l} left" : "")}{(l > 0 && r > 0 ? ", " : "")}{(r > 0 ? $"{r} right" : "")})";

        public static string Action(CAction a, Catalogue cat)
        {
            switch (a.Type)
            {
                case ActionType.Build: return $"build {Card(cat, a.Card)}" + Pay(a.PayLeft, a.PayRight);
                case ActionType.BuildFree: return $"build {Card(cat, a.Card)} free (monument ability)";
                case ActionType.Stage: return $"monument stage with {Card(cat, a.Card)}" + Pay(a.PayLeft, a.PayRight);
                case ActionType.Sell: return $"sell {Card(cat, a.Card)}";
                case ActionType.DiscardBuild: return $"build {Card(cat, a.Card)} from the discard pile";
                default: return "skip the discard-pile build";
            }
        }

        public static string Event(CEvent e, CradleGame g)
        {
            var cat = g.Cat;
            string P() => e.Player >= 0 ? Seat(g, e.Player) : "";
            switch (e.Type)
            {
                case CEventType.GameStarted: return $"Game: {e.A} players, {e.B} seats";
                case CEventType.MonumentDealt: return $"{P()} has {cat.Monuments[e.A].Name} (side {"AB"[e.B]}, starting good {Res.Names[cat.Monuments[e.A].StartGood]})";
                case CEventType.EraStarted: return $"--- Era {new[] { "", "I", "II", "III" }[e.A]} ---";
                case CEventType.RoundStarted: return null;
                case CEventType.Committed: return null;
                case CEventType.Built:
                    return $"{P()} builds {Card(cat, e.A)}" + (e.D == 1 ? " (chain, free)" : e.D == 2 ? " free (monument ability)" : e.D == 3 ? " from the discard pile" : Pay(e.B, e.C));
                case CEventType.StageBuilt: return $"{P()} builds monument stage {e.A}" + Pay(e.B, e.C);
                case CEventType.Sold: return $"{P()} sells a card for {e.B} coins";
                case CEventType.CoinsGained: return $"{P()} gains {e.A} coins" + (e.B >= 0 ? $" ({Card(cat, e.B)})" : " (monument)");
                case CEventType.TradeIncome: return $"{P()} receives {e.A} coins from neighbours";
                case CEventType.ScienceSet: return $"{P()} completes science set {e.A}";
                case CEventType.LastCardDiscarded: return $"{P()} discards the era's last card";
                case CEventType.Conflict: return e.B > 0 ? $"{P()} beats {Seat(g, e.A)}: +{e.C}" : e.B < 0 ? $"{P()} loses to {Seat(g, e.A)}: {e.C}" : null;
                case CEventType.EraEnded: return $"Era {e.A} ends";
                case CEventType.GameEnded: return "Game over: " + string.Join(", ", g.Winners.Select(w => Seat(g, w))) + $" win{(g.Winners.Length == 1 ? "s" : "")} with {e.B}";
            }
            return e.ToString();
        }
    }
}
