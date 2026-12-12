using Catan.Runner;
using UnityEngine;

/// <summary>
/// The first screen: choose Table mode (play one seat against the AIs, seeing only what that seat may know) or
/// Lab mode (watch and study AI games and replays with everything visible), with each mode's settings.
/// </summary>
public static class StartScreen
{
    private static readonly string[] PaceNames = { "Normal", "Fast", "Instant" };

    public static void Draw(ViewerController ctl, ViewerStyles st)
    {
        float ui = st.Ui;
        st.Background(new Rect(0, 0, Screen.width, Screen.height));
        float w = Mathf.Min(Screen.width - 40, 1100 * ui), h = Mathf.Min(Screen.height - 40, 640 * ui);
        var area = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
        GUILayout.BeginArea(area);
        GUILayout.BeginHorizontal();
        GUILayout.Label("CATAN", st.Title);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Switch to Outbreak", GUILayout.Width(200 * ui))) GameSwitch.Show(GameSwitch.Outbreak);
        if (GUILayout.Button("CATAN + Outbreak", GUILayout.Width(200 * ui))) GameSwitch.Show(GameSwitch.Combined);
        if (GUILayout.Button("3D world", GUILayout.Width(140 * ui))) GameSwitch.Show(GameSwitch.World);
        if (GUILayout.Button("Cradle", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Cradle);
        if (GUILayout.Button("All three", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Trio);
        if (GUILayout.Button("Watch (3D)", GUILayout.Width(120 * ui))) { WatchViewer.OpenAsFaction = false; GameSwitch.Show(GameSwitch.Watch); }
        if (GUILayout.Button("Play in the world", GUILayout.Width(150 * ui))) { WatchViewer.OpenAsFaction = true; GameSwitch.Show(GameSwitch.Watch); }
        GUILayout.EndHorizontal();
        GUILayout.Label("Choose how to use the viewer.", st.Label);
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();

        // ---- Table
        GUILayout.BeginVertical(st.Box, GUILayout.Width(w / 2 - 10 * ui));
        GUILayout.Label("Table — play against the AIs", st.Bold);
        GUILayout.Label("You play one seat. You see your own cards; for the others you see how many cards they hold, not which.", st.Small);
        GUILayout.Space(6 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {ctl.TablePlayers}", st.Label, GUILayout.Width(120 * ui));
        if (GUILayout.Button("−")) ctl.ChangeTablePlayers(-1);
        if (GUILayout.Button("+")) ctl.ChangeTablePlayers(+1);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("You play:", st.Label, GUILayout.Width(120 * ui));
        if (GUILayout.Button(PlaybackSession.Colours[ctl.TableSeat])) ctl.CycleTableSeat();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Opponents:", st.Label, GUILayout.Width(120 * ui));
        if (GUILayout.Button(ViewerController.Short(ctl.TableOpponents))) ctl.CycleOpponents();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("AI turns:", st.Label, GUILayout.Width(120 * ui));
        ctl.Pace = (TablePace)GUILayout.Toolbar((int)ctl.Pace, PaceNames);
        GUILayout.EndHorizontal();
        if (ViewerController.HasNetwork)
        {
            ctl.AdvisorOn = GUILayout.Toggle(ctl.AdvisorOn, " Neural network suggests moves (keys 1–3)", st.Small);
            GUILayout.Label("The network sees every player's hand, so its advice can reflect cards you cannot see.", st.Small);
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Play", GUILayout.Height(40 * ui))) ctl.StartTable(newSeed: true);
        GUILayout.EndVertical();

        GUILayout.Space(20 * ui);

        // ---- Lab
        GUILayout.BeginVertical(st.Box, GUILayout.Width(w / 2 - 10 * ui));
        GUILayout.Label("Lab — watch and study", st.Bold);
        GUILayout.Label("AI games and replays with everything visible: every hand, development card and AI explanation.", st.Small);
        GUILayout.Space(6 * ui);
        LabSettings(ctl, st);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Replay file:", st.Small, GUILayout.Width(90 * ui));
        ctl.ReplayPath = GUILayout.TextField(ctl.ReplayPath);
        if (GUILayout.Button("Load Replay", GUILayout.Width(120 * ui))) ctl.LoadReplay();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Watch", GUILayout.Height(40 * ui))) ctl.StartLab(newSeed: true);
        GUILayout.EndVertical();

        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", st.Small, GUILayout.Width(150 * ui));
        ctl.SeedText = GUILayout.TextField(ctl.SeedText, GUILayout.Width(260 * ui));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        if (ctl.Status.Length > 0) GUILayout.Label(ctl.Status, st.Small);
        GUILayout.EndArea();
    }

    /// <summary>Players and each seat's AI for Lab games (shared by the start screen and the Lab panel).</summary>
    public static void LabSettings(ViewerController ctl, ViewerStyles st)
    {
        float ui = st.Ui;
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {ctl.LabPlayers}", st.Label, GUILayout.Width(110 * ui));
        if (GUILayout.Button("−")) ctl.ChangeLabPlayers(-1);
        if (GUILayout.Button("+")) ctl.ChangeLabPlayers(+1);
        GUILayout.EndHorizontal();
        for (int p = 0; p < ctl.LabPlayers; p++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(PlaybackSession.Colours[p], st.Small, GUILayout.Width(70 * ui));
            if (GUILayout.Button(ViewerController.Short(ctl.LabSeats[p]))) ctl.CycleLabSeat(p);
            GUILayout.EndHorizontal();
        }
    }
}
