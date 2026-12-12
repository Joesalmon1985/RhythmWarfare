using System;
using System.Collections.Generic;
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
        public static string Leader(Catalogue cat, int id) => id >= 0 && id < cat.Leaders.Count ? cat.Leaders[id].Name : "?";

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
                case ActionType.LeaderPick: return $"keep leader {Leader(cat, a.Card)}";
                case ActionType.Recruit: return $"recruit {Leader(cat, a.Card)} ({(a.Card >= 0 && a.Card < cat.Leaders.Count ? cat.Leaders[a.Card].Cost : 0)} coins)";
                case ActionType.LeaderStage: return $"monument stage with leader {Leader(cat, a.Card)}" + Pay(a.PayLeft, a.PayRight);
                case ActionType.LeaderSell: return $"sell leader {Leader(cat, a.Card)}";
                default: return "skip the discard-pile build";
            }
        }

        /// <summary>Plain words for an effect string of the catalogue (e.g. "prod:Cl/Ti vp:2" -> "makes Clay or Timber, 2 points").</summary>
        public static string Describe(string effects)
        {
            var parts = new List<string>();
            foreach (var tok in effects.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = tok.IndexOf(':');
                string key = c < 0 ? tok : tok.Substring(0, c), v = c < 0 ? "" : tok.Substring(c + 1);
                switch (key)
                {
                    case "prod":
                        if (v.Length > 0 && char.IsDigit(v[0])) parts.Add($"makes {v[0]} {Good(v.Substring(1))}");
                        else parts.Add("makes " + string.Join(" or ", v.Split('/').Select(Good)));
                        break;
                    case "vp": parts.Add($"{v} points"); break;
                    case "shield": parts.Add(v == "1" ? "1 shield" : $"{v} shields"); break;
                    case "sci": parts.Add(v == "any" ? "science symbol of your choice" : $"{v} science symbol"); break;
                    case "coins": parts.Add(v.Contains("*") ? Per(v) + " coins" : $"{v} coins"); break;
                    case "end": parts.Add("at the end " + Per(v) + " points"); break;
                    case "trade":
                    {
                        var at = v.Split('@'); var side = at[1].Split('=');
                        parts.Add($"buy {at[0]} goods for {side[1]} from {(side[0] == "LR" ? "both neighbours" : side[0] == "L" ? "the left" : "the right")}");
                        break;
                    }
                    case "freebuild": parts.Add("once per era build a card free"); break;
                    case "discardbuild": parts.Add("build a card from the discard pile free"); break;
                    case "lastcard": parts.Add("play the era's last card too"); break;
                    case "copyguild": parts.Add("copy a neighbour's guild at the end"); break;
                    case "cheap": parts.Add(v == "stage" ? "monument stages cost one good less" : $"{v} cards cost one good less"); break;
                    case "toll": parts.Add($"{v} extra coin when neighbours buy your goods (once a round)"); break;
                    case "chaincoins": parts.Add($"{v} coins for each chain build"); break;
                    case "stagecoins": parts.Add($"{v} coins for each monument stage"); break;
                    case "sellplus": parts.Add($"{v} extra coins for each card sold"); break;
                    case "leaderdisc": parts.Add($"later leaders cost {v} coins less"); break;
                    default: parts.Add(tok); break;
                }
            }
            return string.Join(", ", parts);
        }

        private static string Good(string code) { int i = Array.IndexOf(Res.Codes, code); return i >= 0 ? Res.Names[i] : code; }

        private static string Per(string v)
        {
            // n*THING@SCOPE[/d]
            var star = v.Split('*'); var at = star[1].Split('@'); string scope = at[1], div = "";
            int slash = scope.IndexOf('/');
            if (slash >= 0) { div = scope.Substring(slash + 1); scope = scope.Substring(0, slash); }
            string whose = scope == "S" ? "yours" : scope == "LR" ? "neighbours'" : scope == "SLR" ? "yours and neighbours'" : scope;
            return $"{star[0]} per {(div.Length > 0 ? div + " " : "")}{at[0]} ({whose})";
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
                case CEventType.CoinsGained: return $"{P()} gains {e.A} coins" + (e.B >= 0 ? $" ({Card(cat, e.B)})" : e.B == -1 ? " (monument)" : e.B == -2 ? " (leader ability)" : " (leader)");
                case CEventType.LeaderDealt: return null;
                case CEventType.LeaderKept: return null;
                case CEventType.LeaderRecruited: return $"{P()} recruits {Leader(cat, e.A)} for {e.B} coins";
                case CEventType.LeaderStaged: return $"{P()} builds monument stage {e.A} with a leader" + Pay(e.B, e.C);
                case CEventType.LeaderSold: return $"{P()} sells a leader for {e.B} coins";
                case CEventType.LeaderLost: return null;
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
