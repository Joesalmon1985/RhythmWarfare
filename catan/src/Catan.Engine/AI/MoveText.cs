using System.Collections.Generic;
using System.Text;
using Catan.Core;

namespace Catan.AI
{
    /// <summary>
    /// Plain-language text for an action, written to the player who would make it ("Build a settlement ...").
    /// Uses only that player's Observation. Used to show a person the network's suggested moves.
    /// </summary>
    public static class MoveText
    {
        public static string ForPlayer(Observation obs, GameAction a, IReadOnlyList<string> names)
        {
            switch (a.Type)
            {
                case ActionType.RollDice: return "Roll the dice";
                case ActionType.EndTurn: return "End your turn";
                case ActionType.PlaceSettlement: return "Build a settlement on " + Corner(obs, a.Arg);
                case ActionType.BuildCity: return "Upgrade your settlement on " + Corner(obs, a.Arg) + " to a city";
                case ActionType.PlaceRoad: return "Build a road" + RoadEnds(obs, a.Arg);
                case ActionType.BuyDevCard: return "Buy a development card";
                case ActionType.PlayKnight: return "Play a Knight (move the robber)";
                case ActionType.PlayRoadBuilding: return "Play Road Building (two free roads)";
                case ActionType.PlayYearOfPlenty: return "Play Year of Plenty (two free resources)";
                case ActionType.PlayMonopoly: return "Play Monopoly on " + Res.Names[a.Arg];
                case ActionType.TakeResource: return "Take " + Res.Names[a.Arg] + " from the supply";
                case ActionType.Discard: return "Discard one " + Res.Names[a.Arg];
                case ActionType.MoveRobber: return "Move the robber to " + Hex(obs, a.Arg) + Victims(obs, a.Arg, names);
                case ActionType.StealFrom: return "Steal from " + Name(names, a.Arg) + $" ({obs.Hand[a.Arg].Sum()} cards)";
                case ActionType.MaritimeTrade:
                    return $"Trade {MaritimeRatio(obs, a.Arg)} {Res.Names[a.Arg]} to the supply for 1 {Res.Names[a.Arg2]}";
                case ActionType.ProposeTrade:
                    return $"Offer the other players {Bundle.ToText(a.Give)} for {Bundle.ToText(a.Get)}";
                case ActionType.AcceptTrade:
                    // The proposer gives TradeGive and asks for TradeGet, so the responder gets Give and pays Get.
                    return $"Accept {Name(names, obs.TradeProposer)}'s offer (you give {Bundle.ToText(obs.TradeGet)}, get {Bundle.ToText(obs.TradeGive)})";
                case ActionType.RejectTrade: return $"Decline {Name(names, obs.TradeProposer)}'s offer";
                case ActionType.ConfirmTrade: return "Trade with " + Name(names, a.Arg);
                case ActionType.CancelTrade: return "Withdraw your offer";
                default: return a.ToString();
            }
        }

        private static string Name(IReadOnlyList<string> names, int p) => names != null && p >= 0 && p < names.Count ? names[p] : "player " + p;

        private static int Sum(this int[] hand) { int t = 0; foreach (var c in hand) t += c; return t; }

        /// <summary>"the wheat 8 / ore 6 / wool 3 corner".</summary>
        private static string Corner(Observation obs, int v)
        {
            var sb = new StringBuilder("the ");
            bool first = true;
            foreach (int h in obs.Topo.VertexHexes[v])
            {
                int r = Res.Produces(obs.Board.HexTerrain[h]);
                if (r < 0) continue;
                if (!first) sb.Append(" / ");
                sb.Append(Res.Names[r]).Append(' ').Append(obs.Board.HexNumber[h]);
                first = false;
            }
            if (first) sb.Append("coast");
            sb.Append(" corner");
            int hb = obs.Board.VertexHarbour[v];
            if (hb == Harbour.Generic) sb.Append(" (3:1 harbour)"); else if (hb >= 0 && hb < Res.Count) sb.Append($" (2:1 {Res.Names[hb]} harbour)");
            return sb.ToString();
        }

        private static string RoadEnds(Observation obs, int e)
        {
            int a = obs.Topo.EdgeA[e], b = obs.Topo.EdgeB[e];
            // Name the end that is not already ours, which is where the road leads.
            int to = Touches(obs, a) ? b : a;
            return " towards " + Corner(obs, to);
        }

        private static bool Touches(Observation obs, int v)
        {
            if (obs.VertexOwner[v] == obs.Me) return true;
            foreach (int e in obs.Topo.VertexEdges[v]) if (obs.EdgeOwner[e] == obs.Me) return true;
            return false;
        }

        private static string Hex(Observation obs, int h)
        {
            int r = Res.Produces(obs.Board.HexTerrain[h]);
            return r < 0 ? "the desert" : $"the {Res.Names[r]} {obs.Board.HexNumber[h]}";
        }

        private static string Victims(Observation obs, int h, IReadOnlyList<string> names)
        {
            var who = new List<string>();
            foreach (int v in obs.Topo.HexVertices[h])
            {
                int o = obs.VertexOwner[v];
                if (o >= 0 && o != obs.Me && !who.Contains(Name(names, o))) who.Add(Name(names, o));
            }
            return who.Count == 0 ? "" : " (blocks " + string.Join(", ", who) + ")";
        }

        /// <summary>The supply rate the player has for a resource: 2 with its harbour, 3 with a generic one, else 4.</summary>
        public static int MaritimeRatio(Observation obs, int res)
        {
            int best = 4;
            for (int v = 0; v < obs.VertexOwner.Length; v++)
            {
                if (obs.VertexOwner[v] != obs.Me) continue;
                int hb = obs.Board.VertexHarbour[v];
                if (hb == res) best = 2;
                else if (hb == Harbour.Generic && best > 3) best = 3;
            }
            return best;
        }
    }
}
