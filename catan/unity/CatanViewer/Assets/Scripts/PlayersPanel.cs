using System.Text;
using Catan.Runner;
using UnityEngine;

/// <summary>The left column: one card per player. With a person playing, others' secrets stay hidden.</summary>
public static class PlayersPanel
{
    public static void Draw(Rect area, PlaybackSession session, ViewerStyles st)
    {
        var g = session.Game;
        int n = g.N;
        float ui = st.Ui;
        float h = (area.height - (n - 1) * 4) / n;
        int deciding = g.IsOver ? -1 : g.CurrentPlayer;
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
            if (g.Config.PairedPlayers && !g.IsOver)
            {
                if (p == g.Player1) tag = "  <color=#ffd84a>[P1]</color>";
                else if (p == g.Player2) tag = "  <color=#7fd7ff>[P2]</color>";
            }
            if (p == g.Winner) tag += "  <color=#7dff7d>WINNER</color>";
            GUILayout.Label($"{session.Names[p]} — {ViewerController.Short(session.Policies[p])}{tag}", n > 4 ? st.Label : st.Bold);

            // With a person playing, show only what that person may know about the others.
            bool secret = session.HumanSeat >= 0 && p != session.HumanSeat && !g.IsOver;
            int pub = g.PublicVictoryPoints(p), hidden = secret ? 0 : g.HiddenVictoryPoints(p);
            sb.Append($"<b>VP {pub + hidden}</b>");
            if (hidden > 0) sb.Append($" ({hidden} hidden)");
            if (g.LongestRoadHolder == p) sb.Append("  <color=#ffd84a>Longest Road</color>");
            if (g.LargestArmyHolder == p) sb.Append("  <color=#ffd84a>Largest Army</color>");
            GUILayout.Label(sb.ToString(), body);

            var hand = g.Hand[p];
            GUILayout.Label($"Brick {hand[0]}  Wood {hand[1]}  Wool {hand[2]}  Wheat {hand[3]}  Ore {hand[4]}  (= {g.HandSize(p)})", body);

            sb.Clear();
            var counts = new int[5];
            foreach (var c in g.DevHand[p]) counts[(int)c.Card]++;
            sb.Append($"Dev cards {g.DevHand[p].Count}");
            if (g.DevHand[p].Count > 0 && !secret)
            {
                sb.Append(" (");
                bool first = true;
                for (int c = 0; c < 5; c++) if (counts[c] > 0) { sb.Append(first ? "" : ", ").Append(counts[c]).Append(' ').Append(EventText.CardNames[c]); first = false; }
                sb.Append(')');
            }
            sb.Append($"   Knights {g.KnightsPlayed(p)}");
            GUILayout.Label(sb.ToString(), st.Small);
            GUILayout.Label($"Left: {g.RoadsLeft[p]} roads, {g.SettlementsLeft[p]} settlements, {g.CitiesLeft[p]} cities   Road length {g.RoadLength[p]}", st.Small);
            string why = session.SeatExplanation[p];
            if (!string.IsNullOrEmpty(why)) GUILayout.Label("<i>" + why + "</i>", n > 4 ? st.TinyText : st.Small);
            GUILayout.EndArea();
        }
    }
}
