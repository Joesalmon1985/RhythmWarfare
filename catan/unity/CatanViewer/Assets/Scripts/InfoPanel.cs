using System;
using System.IO;
using Catan.Runner;
using UnityEngine;

/// <summary>The right column: game information, recent events and the controls for this and the next game.</summary>
public sealed class InfoPanel
{
    private Vector2 _eventScroll = new Vector2(0, float.MaxValue);

    /// <summary>Call when a new session starts, so the event list starts at the bottom.</summary>
    public void Reset() => _eventScroll = new Vector2(0, float.MaxValue);

    /// <param name="afterStep">Called after the Step button took an action, so the board can redraw at once.</param>
    public void Draw(Rect area, ViewerController ctl, ViewerStyles st, Action afterStep)
    {
        var session = ctl.Session;
        var g = session.Game;
        float ui = st.Ui;
        GUILayout.BeginArea(area);
        GUILayout.Label(session.IsReplay ? "CATAN — replay" : session.HumanSeat >= 0 ? "CATAN — you vs the AIs" : "CATAN — live AI game", st.Title);
        string phase = g.IsOver ? "Game over" : g.Phase.ToString();
        if (g.InPairedPhase && !g.IsOver) phase += " (paired player action phase)";
        GUILayout.Label($"Seed {ctl.Seed}   Players {g.N}   Turn {g.Turn}   Actions {g.ActionCount}", st.Label);
        GUILayout.Label($"Phase: {phase}", st.Label);
        GUILayout.Label(g.Die1 > 0 ? $"Last roll: {g.Die1} + {g.Die2} = {g.LastRoll}" : "Last roll: —", st.Label);
        GUILayout.Label($"Bank: Brick {g.Bank[0]}  Wood {g.Bank[1]}  Wool {g.Bank[2]}  Wheat {g.Bank[3]}  Ore {g.Bank[4]}", st.Label);
        GUILayout.Label($"Development cards left: {g.DevDeckRemaining}", st.Label);
        int leader = session.Leader();
        GUILayout.Label($"Leader (public VP): {session.Names[leader]} with {g.PublicVictoryPoints(leader)}", st.Label);
        if (g.Winner >= 0) GUILayout.Label($"<color=#7dff7d><b>Winner: {session.Names[g.Winner]} ({ViewerController.Short(session.Policies[g.Winner])}) with {g.TotalVictoryPoints(g.Winner)} VP</b></color>", st.Bold);
        else if (g.Truncated) GUILayout.Label("<color=#ff9a9a><b>Truncated (safety limit) — no winner</b></color>", st.Bold);

        GUILayout.Space(4 * ui);
        GUILayout.Label("Last decision:", st.Bold);
        string lastWhy = session.LastActor >= 0 && session.LastActor == session.HumanSeat ? "(your move)" : session.LastExplanation ?? "(no explanation)";
        GUILayout.Label(session.LastActor >= 0 ? $"{session.Names[session.LastActor]}: {lastWhy}" : "—", st.Small);

        GUILayout.Label("Recent events:", st.Bold);
        _eventScroll = GUILayout.BeginScrollView(_eventScroll, GUILayout.Height(area.height * 0.25f));
        foreach (var line in session.RecentEvents(40)) GUILayout.Label(line, st.Small);
        GUILayout.EndScrollView();
        if (ctl.StepsThisFrame > 0) _eventScroll.y = float.MaxValue;

        GUILayout.Space(6 * ui);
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
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {ctl.Players}", st.Label, GUILayout.Width(110 * ui));
        if (GUILayout.Button("−")) ctl.FewerPlayers();
        if (GUILayout.Button("+")) ctl.MorePlayers();
        GUILayout.EndHorizontal();
        for (int p = 0; p < ctl.Players; p++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(PlaybackSession.Colours[p], st.Small, GUILayout.Width(70 * ui));
            if (GUILayout.Button(ctl.SeatPolicy[p])) ctl.CycleSeat(p);
            GUILayout.EndHorizontal();
        }
        if (File.Exists(ViewerController.NetworkPath)) ctl.AdvisorOn = GUILayout.Toggle(ctl.AdvisorOn, " Neural network advises the human seat", st.Small);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", st.Small, GUILayout.Width(150 * ui));
        ctl.SeedText = GUILayout.TextField(ctl.SeedText);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Replay file:", st.Small, GUILayout.Width(90 * ui));
        ctl.ReplayPath = GUILayout.TextField(ctl.ReplayPath);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Load Replay")) ctl.LoadReplay();
        if (GUILayout.Button("Save Replay")) ctl.SaveReplay();
        GUILayout.EndHorizontal();
        if (ctl.Status.Length > 0) GUILayout.Label(ctl.Status, st.Small);
        GUILayout.EndArea();
    }
}
