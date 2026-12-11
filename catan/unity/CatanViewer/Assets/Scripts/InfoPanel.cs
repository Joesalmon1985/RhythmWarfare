using System;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// The right column: game information and recent events (from the GameView and the session's event text,
/// which is masked for the person in Table mode), then the controls for the current mode.
/// </summary>
public sealed class InfoPanel
{
    private static readonly string[] PaceNames = { "Normal", "Fast", "Instant" };

    private Vector2 _eventScroll = new Vector2(0, float.MaxValue);

    /// <summary>Call when a new session starts, so the event list starts at the bottom.</summary>
    public void Reset() => _eventScroll = new Vector2(0, float.MaxValue);

    /// <param name="afterStep">Called after the Step button took an action, so the board can redraw at once.</param>
    public void Draw(Rect area, ViewerController ctl, GameView v, ViewerStyles st, Action afterStep)
    {
        var session = ctl.Session;
        bool table = ctl.Mode == ViewerMode.Table;
        float ui = st.Ui;
        GUILayout.BeginArea(area);
        GUILayout.Label(table ? "CATAN — you vs the AIs" : session.IsReplay ? "CATAN Lab — replay" : "CATAN Lab — AI game", st.Title);
        string phase = v.IsOver ? "Game over" : v.Phase.ToString();
        if (v.InPairedPhase && !v.IsOver) phase += " (paired player action phase)";
        GUILayout.Label($"Seed {ctl.Seed}   Players {v.N}   Turn {v.Turn}   Actions {v.ActionCount}", st.Label);
        GUILayout.Label($"Phase: {phase}", st.Label);
        GUILayout.Label(v.Die1 > 0 ? $"Last roll: {v.Die1} + {v.Die2} = {v.LastRoll}" : "Last roll: —", st.Label);
        GUILayout.Label($"Bank: Brick {v.Bank[0]}  Wood {v.Bank[1]}  Wool {v.Bank[2]}  Wheat {v.Bank[3]}  Ore {v.Bank[4]}", st.Label);
        GUILayout.Label($"Development cards left: {v.DevDeckRemaining}", st.Label);
        int leader = v.Leader();
        GUILayout.Label($"Leader (public VP): {session.Names[leader]} with {v.PublicVictoryPoints[leader]}", st.Label);
        if (v.Winner >= 0) GUILayout.Label($"<color=#7dff7d><b>Winner: {session.Names[v.Winner]} ({ViewerController.Short(session.Policies[v.Winner])}) with {v.ShownVictoryPoints(v.Winner)} VP</b></color>", st.Bold);
        else if (v.Truncated) GUILayout.Label("<color=#ff9a9a><b>Truncated (safety limit) — no winner</b></color>", st.Bold);

        if (!table)
        {
            // AI reasoning is a Lab tool: at the table it would hint at what the AIs hold.
            GUILayout.Space(4 * ui);
            GUILayout.Label("Last decision:", st.Bold);
            string lastWhy = session.LastExplanation ?? "(no explanation)";
            GUILayout.Label(session.LastActor >= 0 ? $"{session.Names[session.LastActor]}: {lastWhy}" : "—", st.Small);
        }

        GUILayout.Label("Recent events:", st.Bold);
        _eventScroll = GUILayout.BeginScrollView(_eventScroll, GUILayout.Height(area.height * (table ? 0.32f : 0.25f)));
        foreach (var line in session.RecentEvents(40)) GUILayout.Label(line, st.Small);
        GUILayout.EndScrollView();
        if (ctl.StepsThisFrame > 0) _eventScroll.y = float.MaxValue;

        GUILayout.Space(6 * ui);
        if (table) TableControls(ctl, st);
        else LabControls(ctl, st, afterStep);
        if (ctl.Status.Length > 0) GUILayout.Label(ctl.Status, st.Small);
        GUILayout.EndArea();
    }

    private static void TableControls(ViewerController ctl, ViewerStyles st)
    {
        float ui = st.Ui;
        GUILayout.Label("Controls", st.Bold);
        GUILayout.BeginHorizontal();
        GUILayout.Label("AI turns:", st.Label, GUILayout.Width(80 * ui));
        ctl.Pace = (TablePace)GUILayout.Toolbar((int)ctl.Pace, PaceNames);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game")) ctl.NewGame(newSeed: true);
        if (GUILayout.Button("Restart")) ctl.Restart();
        if (GUILayout.Button("Save Replay")) ctl.SaveReplay();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUI.enabled = ctl.Session.IsOver;
        if (GUILayout.Button(ctl.Session.IsOver ? "Open in Lab" : "Open in Lab (after the game)")) ctl.OpenInLab();
        GUI.enabled = true;
        if (GUILayout.Button("Menu")) ctl.ToStartScreen();
        GUILayout.EndHorizontal();
        GUILayout.Label("New Game uses the settings from the start screen (Menu).", st.Small);
    }

    private static void LabControls(ViewerController ctl, ViewerStyles st, Action afterStep)
    {
        float ui = st.Ui;
        GUILayout.Label("Controls", st.Bold);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game")) ctl.NewGame(newSeed: true);
        if (GUILayout.Button("Restart")) ctl.Restart();
        if (GUILayout.Button(ctl.Paused ? "Resume" : "Pause")) ctl.Paused = !ctl.Paused;
        if (GUILayout.Button("Step")) { ctl.StepByHand(); afterStep(); }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Slower")) ctl.Slower();
        GUILayout.Label($"{ViewerController.Speeds[ctl.Speed]:0} actions/s", st.Label, GUILayout.Width(130 * ui));
        if (GUILayout.Button("Faster")) ctl.Faster();
        GUILayout.EndHorizontal();

        GUILayout.Label("Next game (applied by New Game):", st.Small);
        StartScreen.LabSettings(ctl, st);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Replay file:", st.Small, GUILayout.Width(90 * ui));
        ctl.ReplayPath = GUILayout.TextField(ctl.ReplayPath);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Load Replay")) ctl.LoadReplay();
        if (GUILayout.Button("Save Replay")) ctl.SaveReplay();
        if (GUILayout.Button("Menu")) ctl.ToStartScreen();
        GUILayout.EndHorizontal();
    }
}
