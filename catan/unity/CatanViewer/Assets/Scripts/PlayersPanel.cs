using System.Text;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// The left column: one card per player, drawn from a GameView only. In Table mode the view is the person's
/// seat view, so opponents show card counts, not their cards; AI explanations are Lab-only.
/// </summary>
public static class PlayersPanel
{
    public static void Draw(Rect area, PlaybackSession session, GameView v, ViewerStyles st, bool showExplanations)
    {
        int n = v.N;
        float ui = st.Ui;
        float h = (area.height - (n - 1) * 4) / n;
        int deciding = v.IsOver ? -1 : v.DecisionPlayer;
        var body = n > 4 ? st.Small : st.Label;
        for (int p = 0; p < n; p++)
        {
            var r = new Rect(area.x, area.y + p * (h + 4), area.width, h);
            Color pc = BoardRenderer.PlayerColours[p];
            // Highlight the player who is deciding now.
            st.Swatch(r, p == deciding ? new Color(1f, 0.92f, 0.3f) : new Color(0.25f, 0.25f, 0.28f));
            st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.17f, 0.17f, 0.19f));
            st.Swatch(new Rect(r.x + 3, r.y + 3, 10 * ui, r.height - 6), pc);

            GUILayout.BeginArea(new Rect(r.x + 18 * ui, r.y + 4, r.width - 24 * ui, r.height - 8));
            var sb = new StringBuilder();
            string tag = "";
            if (v.PairedPlayers && !v.IsOver)
            {
                if (p == v.Player1) tag = "  <color=#ffd84a>[P1]</color>";
                else if (p == v.Player2) tag = "  <color=#7fd7ff>[P2]</color>";
            }
            if (p == v.Winner) tag += "  <color=#7dff7d>WINNER</color>";
            GUILayout.Label($"{session.Names[p]} — {ViewerController.Short(session.Policies[p])}{tag}", n > 4 ? st.Label : st.Bold);

            int hidden = v.HiddenVictoryPoints[p];
            sb.Append($"<b>VP {v.ShownVictoryPoints(p)}</b>");
            if (hidden > 0) sb.Append($" ({hidden} hidden)");
            if (v.LongestRoadHolder == p) sb.Append("  <color=#ffd84a>Longest Road</color>");
            if (v.LargestArmyHolder == p) sb.Append("  <color=#ffd84a>Largest Army</color>");
            GUILayout.Label(sb.ToString(), body);

            var hand = v.Hand[p];
            GUILayout.Label(hand != null
                ? $"Brick {hand[0]}  Wood {hand[1]}  Wool {hand[2]}  Wheat {hand[3]}  Ore {hand[4]}  (= {v.HandSize[p]})"
                : $"Cards in hand: {v.HandSize[p]}", body);

            sb.Clear();
            var cards = v.DevCards[p];
            sb.Append($"Dev cards {v.DevCardCount[p]}");
            if (cards != null && v.DevCardCount[p] > 0)
            {
                sb.Append(" (");
                bool first = true;
                for (int c = 0; c < 5; c++) if (cards[c] > 0) { sb.Append(first ? "" : ", ").Append(cards[c]).Append(' ').Append(EventText.CardNames[c]); first = false; }
                sb.Append(')');
            }
            sb.Append($"   Knights {v.Knights[p]}");
            GUILayout.Label(sb.ToString(), st.Small);
            GUILayout.Label($"Left: {v.RoadsLeft[p]} roads, {v.SettlementsLeft[p]} settlements, {v.CitiesLeft[p]} cities   Road length {v.RoadLength[p]}", st.Small);
            string why = showExplanations ? session.SeatExplanation[p] : null;
            if (!string.IsNullOrEmpty(why)) GUILayout.Label("<i>" + why + "</i>", n > 4 ? st.TinyText : st.Small);
            GUILayout.EndArea();
        }
    }
}
