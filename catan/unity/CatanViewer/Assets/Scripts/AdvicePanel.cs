using Catan.Core;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// The network's top three moves for the person's decision. Keys 1, 2, 3 (or a click) pick one; the
/// choice goes to the engine like any other move. The network only suggests: it never moves for you.
/// </summary>
public sealed class AdvicePanel
{
    private static readonly Color[] AdviceColours = { new Color(0.2f, 0.85f, 1f), new Color(0.75f, 0.55f, 1f), new Color(1f, 0.6f, 0.75f) };

    private GUIStyle _adviceButton, _marker;

    public void Draw(Rect r, PlaybackSession session, HumanControls human, BoardRenderer board, Camera cam, ViewerStyles st)
    {
        float ui = st.Ui;
        var advice = session.Advice(3, out var text);
        st.Swatch(r, session.IsHumanTurn ? AdviceColours[0] : new Color(0.3f, 0.3f, 0.33f));
        st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.1f, 0.12f, 0.16f, 0.97f));
        if (_adviceButton == null)
        {
            _adviceButton = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(15 * ui), richText = true, wordWrap = false, clipping = TextClipping.Clip };
            _marker = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(16 * ui) };
            _marker.normal.textColor = Color.black;
        }
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        if (session.IsOver) GUILayout.Label("Game over.", st.Bold);
        else if (!session.IsHumanTurn) GUILayout.Label("<b>Neural network advisor</b> — waiting for the other players…", st.Label);
        else
        {
            GUILayout.Label($"<b>Neural network's top moves</b>  (win chance {session.AdviceWinChance * 100:0}%; it sees every hand) — press <b>1</b>, <b>2</b> or <b>3</b>, or use the controls below", st.Label);
            for (int k = 0; k < advice.Count; k++)
            {
                var c = AdviceColours[k];
                string hex = ColorUtility.ToHtmlStringRGB(c);
                if (GUILayout.Button($"<color=#{hex}><b>{k + 1}</b></color>   {text[k]}   <color=#aaaaaa>({advice[k].Probability * 100:0}%)</color>", _adviceButton, GUILayout.Height(30 * ui)))
                    human.Picked = advice[k].Action;
            }
        }
        GUILayout.EndArea();

        if (!session.IsHumanTurn) return;
        // Number the suggested places on the board.
        for (int k = advice.Count - 1; k >= 0; k--)
        {
            var a = advice[k].Action;
            Vector2 p;
            switch (a.Type)
            {
                case ActionType.PlaceSettlement:
                case ActionType.BuildCity: p = board.VertexScreen(cam, a.Arg); break;
                case ActionType.PlaceRoad: p = board.EdgeScreen(cam, a.Arg); break;
                case ActionType.MoveRobber: p = board.HexScreen(cam, a.Arg) - new Vector2(0, 34 * ui); break;
                default: continue;
            }
            float d = 26 * ui;
            var box = new Rect(p.x - d / 2, p.y - d / 2, d, d);
            st.Swatch(new Rect(box.x - 2, box.y - 2, box.width + 4, box.height + 4), Color.black);
            st.Swatch(box, AdviceColours[k]);
            if (GUI.Button(box, (k + 1).ToString(), _marker)) human.Picked = a;
        }

        // Keys 1-3 choose a suggestion.
        var e = Event.current;
        if (e.type == UnityEngine.EventType.KeyDown)
        {
            int idx = -1;
            if (e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.Keypad1) idx = 0;
            else if (e.keyCode == KeyCode.Alpha2 || e.keyCode == KeyCode.Keypad2) idx = 1;
            else if (e.keyCode == KeyCode.Alpha3 || e.keyCode == KeyCode.Keypad3) idx = 2;
            if (idx >= 0 && idx < advice.Count && GUIUtility.keyboardControl == 0) { human.Picked = advice[idx].Action; e.Use(); }
        }
    }
}
