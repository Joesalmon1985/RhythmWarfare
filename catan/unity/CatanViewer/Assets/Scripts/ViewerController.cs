using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using UnityEngine;

public enum ViewerMode { Start, Table, Lab }

/// <summary>How fast the AIs take their turns in Table mode.</summary>
public enum TablePace { Normal, Fast, Instant }

/// <summary>
/// Owns the mode, the running session and the settings for the next game: new game, restart, replays, speed,
/// pause, and applying the person's picked move. All rules live in the engine; this only calls
/// PlaybackSession.Step() / ApplyHuman(), so it cannot influence the outcome. No drawing here.
/// </summary>
public sealed class ViewerController
{
    public static readonly float[] Speeds = { 1, 2, 4, 8, 15, 30, 60, 120, 250, 500, 1000, 5000, 20000 };
    /// <summary>Actions per second for each Table pace. Instant still stops whenever the person must decide.</summary>
    public static readonly float[] PaceSpeeds = { 15, 60, 20000 };

    public ViewerMode Mode { get; private set; } = ViewerMode.Start;

    // Table settings (applied by starting a Table game).
    // Default: you (advised by the trained network) against three copies of the strongest heuristic.
    public int TablePlayers = 4;
    public int TableSeat;
    public string TableOpponents = "development";
    public bool AdvisorOn = true;
    public TablePace Pace = TablePace.Normal;

    // Lab settings (applied by starting a Lab game).
    public int LabPlayers = 4;
    public readonly string[] LabSeats = { "balanced", "expansionist", "development", "balanced", "expansionist", "development" };
    public int Speed = 4;

    public string SeedText = "";
    public string ReplayPath = "";

    public PlaybackSession Session { get; private set; }
    /// <summary>The person's controls; their Picked move is applied by Advance().</summary>
    public HumanControls Human { get; private set; } = new HumanControls();
    public ulong Seed { get; private set; }
    public bool Paused;
    public string Status = "";
    /// <summary>Engine actions taken this frame (including the person's and the Step button's).</summary>
    public int StepsThisFrame { get; private set; }
    /// <summary>Moves of the person the engine refused (should stay 0).</summary>
    public int Refused { get; private set; }

    /// <summary>Raised synchronously when a session starts or ends (null: back to the start screen).</summary>
    public event Action<PlaybackSession> SessionChanged;

    private float _due;
    private Replay _replay;   // the replay the current Lab replay session plays, for Restart

    /// <summary>The trained network shipped with the viewer (copied by unity/sync_engine).</summary>
    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "catan_nn.bin");
    public static bool HasNetwork => File.Exists(NetworkPath);

    public static string Short(string policy) => policy.StartsWith("nn:") ? "neural net" : policy == "nn" ? "neural net" : policy == "human" ? "you" : policy;

    /// <summary>The current game's speed in actions per second.</summary>
    public float ActionsPerSecond => Mode == ViewerMode.Table ? PaceSpeeds[(int)Pace] : Speeds[Speed];

    // ---------------------------------------------------------------- sessions

    public void StartTable(bool newSeed) { Mode = ViewerMode.Table; NewGame(newSeed); }
    public void StartLab(bool newSeed) { Mode = ViewerMode.Lab; NewGame(newSeed); }

    /// <summary>A live game in the current mode, with that mode's settings.</summary>
    public void NewGame(bool newSeed)
    {
        GUIUtility.keyboardControl = 0;   // so keys 1-3 go to the game, not the seed box
        if (newSeed)
        {
            if (!ulong.TryParse(SeedText.Trim(), out var seed))
                seed = (ulong)DateTime.Now.Ticks;   // the seed is shown on screen, so any game can be replayed
            Seed = seed;
        }
        bool table = Mode == ViewerMode.Table;
        int n = table ? TablePlayers : LabPlayers;
        var pols = new string[n];
        for (int p = 0; p < n; p++)
        {
            string pol = table ? (p == TableSeat ? "human" : TableOpponents) : LabSeats[p];
            pols[p] = pol == "nn" ? "nn:" + NetworkPath : pol;
        }
        var s = PlaybackSession.Live(new GameConfig { Players = n, Seed = Seed }, pols);
        Paused = false;
        Begin(s);
        Status = "New game, seed " + Seed;
        if (table && AdvisorOn)
        {
            try { s.SetHumanAdvisor(NeuralPolicy.LoadShared(NetworkPath)); }
            catch (Exception e) { Status = "No advice: could not load the network (" + e.Message + ")"; }
        }
    }

    public void Restart()
    {
        if (Session.IsReplay && _replay != null) { Paused = false; Begin(PlaybackSession.FromReplay(_replay)); Status = "Replay restarted"; }
        else NewGame(newSeed: false);
    }

    /// <summary>Loads the replay file into Lab mode.</summary>
    public void LoadReplay()
    {
        try
        {
            var rep = Replay.Load(ReplayPath.Trim());
            Mode = ViewerMode.Lab;
            Seed = rep.Config.Seed;
            Paused = false;
            _replay = rep;
            Begin(PlaybackSession.FromReplay(rep));
            Status = "Loaded replay (" + rep.Actions.Count + " actions)";
        }
        catch (Exception e) { Status = "Could not load replay: " + e.Message; }
    }

    public void SaveReplay()
    {
        if (Session == null || Session.IsReplay) { Status = "Only live games can be saved."; return; }
        string path = ReplayPath.Trim().Length > 0 ? ReplayPath.Trim() : Path.Combine(Application.persistentDataPath, "catan_" + Seed + ".txt");
        try
        {
            File.WriteAllText(path, Session.ToReplay().ToText());
            ReplayPath = path;
            Status = "Saved replay to " + path;
        }
        catch (Exception e) { Status = "Could not save replay: " + e.Message; }
    }

    /// <summary>A finished Table game, opened in Lab mode as a replay from the start (everything visible).</summary>
    public void OpenInLab()
    {
        if (Session == null || !Session.IsOver || Mode != ViewerMode.Table) return;
        var rep = Session.ToReplay();
        Mode = ViewerMode.Lab;
        Paused = true;
        _replay = rep;
        Begin(PlaybackSession.FromReplay(rep));
        Status = "Your game as a replay: press Resume or Step";
    }

    public void ToStartScreen()
    {
        Mode = ViewerMode.Start;
        Session = null;
        Human = new HumanControls();
        SessionChanged?.Invoke(null);
    }

    private void Begin(PlaybackSession s)
    {
        Session = s;
        Human = new HumanControls();
        _due = 0;
        SessionChanged?.Invoke(s);
    }

    // ---------------------------------------------------------------- settings

    public void Slower() => Speed = Mathf.Max(0, Speed - 1);
    public void Faster() => Speed = Mathf.Min(Speeds.Length - 1, Speed + 1);

    public void ChangeTablePlayers(int delta)
    {
        TablePlayers = Mathf.Clamp(TablePlayers + delta, 3, 6);
        TableSeat = Mathf.Min(TableSeat, TablePlayers - 1);
    }

    public void ChangeLabPlayers(int delta) => LabPlayers = Mathf.Clamp(LabPlayers + delta, 3, 6);

    public void CycleTableSeat() => TableSeat = (TableSeat + 1) % TablePlayers;

    public void CycleOpponents() => TableOpponents = Next(AiPolicies(), TableOpponents);

    public void CycleLabSeat(int p) => LabSeats[p] = Next(AiPolicies(), LabSeats[p]);

    private static string[] AiPolicies()
    {
        var list = new List<string>(PolicyFactory.Known);
        if (HasNetwork) list.Add("nn");
        return list.ToArray();
    }

    private static string Next(string[] known, string current) => known[(Array.IndexOf(known, current) + 1) % known.Length];

    // ---------------------------------------------------------------- advancing

    /// <summary>Call first in each frame, before anything may pick a move.</summary>
    public void BeginFrame() => StepsThisFrame = 0;

    /// <summary>Applies the person's picked move, then runs engine actions for this frame at the chosen speed.</summary>
    public void Advance(float deltaTime)
    {
        if (Session == null) return;
        if (Session.HumanSeat >= 0)
        {
            // The person's choice from the last OnGUI: the engine checks it like any other action.
            if (Human.Picked.HasValue)
            {
                var a = Human.Picked.Value;
                Human.Picked = null;
                if (Session.ApplyHuman(a)) { StepsThisFrame++; UnityEngine.Debug.Log("Human move: " + a); }
                else { Status = "Not allowed: " + a; Refused++; }
            }
        }
        if (!Paused && !Session.IsOver)
        {
            _due += deltaTime * ActionsPerSecond;
            int n = Mathf.Min((int)_due, 200000);
            _due -= n;
            var sw = Stopwatch.StartNew();
            // Several engine actions per frame at high speed, within a frame-time budget.
            for (int i = 0; i < n; i++)
            {
                if (!StepOnce()) break;
                if ((i & 63) == 63 && sw.ElapsedMilliseconds > 12) { _due = 0; break; }
            }
        }
    }

    /// <summary>The Step button: pause and take exactly one engine action.</summary>
    public void StepByHand()
    {
        Paused = true;
        StepOnce();
    }

    private bool StepOnce()
    {
        try
        {
            if (!Session.Step()) return false;
            StepsThisFrame++;
            return true;
        }
        catch (Exception e)
        {
            Paused = true;
            Status = "Stopped: " + e.Message;
            return false;
        }
    }
}
