using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// Owns the running session and the settings for the next game: new game, restart, replays, speed, pause,
/// and applying the person's picked move. All rules live in the engine; this only calls
/// PlaybackSession.Step() / ApplyHuman(), so it cannot influence the outcome. No drawing here.
/// </summary>
public sealed class ViewerController
{
    public static readonly float[] Speeds = { 1, 2, 4, 8, 15, 30, 60, 120, 250, 500, 1000, 5000, 20000 };

    // Settings applied by New Game.
    // Default game: you (advised by the trained network) against three copies of the strongest heuristic.
    public int Players = 4;
    public readonly string[] SeatPolicy = { "human", "development", "development", "development", "development", "development" };
    public bool AdvisorOn = true;
    public string SeedText = "";
    public string ReplayPath = "";

    public PlaybackSession Session { get; private set; }
    /// <summary>The person's controls; their Picked move is applied by Advance().</summary>
    public HumanControls Human { get; private set; } = new HumanControls();
    public ulong Seed { get; private set; }
    public int Speed = 4;
    public bool Paused;
    public string Status = "";
    /// <summary>Engine actions taken this frame (including the person's and the Step button's).</summary>
    public int StepsThisFrame { get; private set; }
    /// <summary>Moves of the person the engine refused (should stay 0).</summary>
    public int Refused { get; private set; }

    /// <summary>Raised synchronously whenever a new session starts, so views rebuild before the next draw.</summary>
    public event Action<PlaybackSession> SessionStarted;

    private float _due;

    /// <summary>The trained network shipped with the viewer (copied by unity/sync_engine).</summary>
    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "catan_nn.bin");

    public static string Short(string policy) => policy.StartsWith("nn:") ? "neural net" : policy == "human" ? "you" : policy;

    // ---------------------------------------------------------------- sessions

    public void NewGame(bool newSeed)
    {
        GUIUtility.keyboardControl = 0;   // so keys 1-3 go to the game, not the seed box
        if (newSeed)
        {
            if (!ulong.TryParse(SeedText.Trim(), out var seed))
                seed = (ulong)DateTime.Now.Ticks;   // the seed is shown on screen, so any game can be replayed
            Seed = seed;
        }
        var pols = new string[Players];
        for (int p = 0; p < Players; p++) pols[p] = SeatPolicy[p] == "nn" ? "nn:" + NetworkPath : SeatPolicy[p];
        var s = PlaybackSession.Live(new GameConfig { Players = Players, Seed = Seed }, pols);
        Begin(s);
        Status = "New game, seed " + Seed;
        if (AdvisorOn && s.HumanSeat >= 0)
        {
            try { s.SetHumanAdvisor(NeuralPolicy.LoadShared(NetworkPath)); }
            catch (Exception e) { Status = "No advice: could not load the network (" + e.Message + ")"; }
        }
    }

    public void Restart()
    {
        if (Session.IsReplay) LoadReplay(); else NewGame(newSeed: false);
    }

    public void LoadReplay()
    {
        try
        {
            var rep = Replay.Load(ReplayPath.Trim());
            Seed = rep.Config.Seed;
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

    private void Begin(PlaybackSession s)
    {
        Session = s;
        Human = new HumanControls();
        _due = 0;
        SessionStarted?.Invoke(s);
    }

    // ---------------------------------------------------------------- settings

    public void Slower() => Speed = Mathf.Max(0, Speed - 1);
    public void Faster() => Speed = Mathf.Min(Speeds.Length - 1, Speed + 1);
    public void FewerPlayers() => Players = Mathf.Max(3, Players - 1);
    public void MorePlayers() => Players = Mathf.Min(6, Players + 1);

    public void CycleSeat(int p)
    {
        SeatPolicy[p] = NextPolicy(SeatPolicy[p]);
        // One person at a time: choosing "human" for this seat makes any other human seat an AI.
        if (SeatPolicy[p] == "human") for (int q = 0; q < SeatPolicy.Length; q++) if (q != p && SeatPolicy[q] == "human") SeatPolicy[q] = "balanced";
    }

    private static string NextPolicy(string current)
    {
        var list = new List<string>(PolicyFactory.Known);
        if (File.Exists(NetworkPath)) list.Add("nn");
        list.Add("human");
        var known = list.ToArray();
        int i = Array.IndexOf(known, current);
        return known[(i + 1) % known.Length];
    }

    // ---------------------------------------------------------------- advancing

    /// <summary>Call first in each frame, before anything may pick a move.</summary>
    public void BeginFrame() => StepsThisFrame = 0;

    /// <summary>Applies the person's picked move, then runs engine actions for this frame at the chosen speed.</summary>
    public void Advance(float deltaTime)
    {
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
            _due += deltaTime * Speeds[Speed];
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
