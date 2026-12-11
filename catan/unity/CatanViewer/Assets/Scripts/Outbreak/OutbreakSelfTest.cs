using System;
using System.IO;
using System.Linq;
using Outbreak.Core;
using Outbreak.Runner;
using UnityEngine;

/// <summary>
/// Built player only: CatanVsAI.exe -game outbreak -selftest &lt;folder&gt; [-seed N] checks the Outbreak viewer without a
/// person. It photographs the start screen, plays a 3-player game in which seat 1 is "human" (the test clicks the
/// containment AI's suggestion through the same ApplyHuman path a person uses, and once tries an illegal action),
/// saves the replay, loads it through the Load Replay path, plays it to the end and checks the final state matches,
/// then checks Back (rewind) and Step. Screenshots and result.txt go to the folder, then the player quits.
/// </summary>
public sealed class OutbreakSelfTest
{
    private enum Stage { StartScreen, Play, Replay, Rewind, Done }
    private readonly string _dir;
    private Stage _stage = Stage.StartScreen;
    private int _hold = 10, _shots, _humanMoves, _refused, _top = -1;
    private bool _illegalTried, _illegalRefused;
    private ulong _hash;
    private string _result = "";

    private OutbreakSelfTest(string dir) { _dir = dir; }

    public static OutbreakSelfTest FromCommandLine(OutbreakViewer v)
    {
        string dir = null;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-selftest") dir = args[i + 1];
            if (args[i] == "-seed") v.SeedText = args[i + 1];
        }
        if (dir == null) return null;
        Directory.CreateDirectory(dir);
        Application.runInBackground = true;
        return new OutbreakSelfTest(dir);
    }

    public void Tick(OutbreakViewer v)
    {
        if (_hold > 0) { _hold--; return; }
        var s = v.Session;
        switch (_stage)
        {
            case Stage.StartScreen:
                if (_shots == 0) { Shot("0_outbreak_start"); _shots++; _hold = 5; return; }
                v.Players = 3; v.Surges = 5;
                v.Seats[0] = OutbreakSession.Human; v.Seats[1] = "containment"; v.Seats[2] = OutbreakViewer.HasNetwork ? "nn" : "balanced";
                v.NewGame(newSeed: true);
                v.Speed = OutbreakViewer.Speeds.Length - 1;
                if (v.Session == null) { _result += "start failed: " + v.Status + "\n"; _stage = Stage.Done; }
                else _stage = Stage.Play;
                return;

            case Stage.Play:
                if (s.IsOver)
                {
                    Shot("3_outbreak_game_over");
                    _hash = s.Game.StateHash();
                    string path = v.SaveReplay(_dir);
                    _result += $"seed {v.Seed}\nseats {string.Join(",", s.Policies.Select(OutbreakViewer.Short))}\nwon {s.Game.Won} defeat {s.Game.Defeat}\nturns {s.Game.Turn}\ncures {s.Game.CuredCount}\nhuman moves {_humanMoves}\nillegal action refused {_illegalRefused}\nhuman refusals {_refused}\nnetwork installed {OutbreakViewer.HasNetwork}\nnetwork top suggestions shown {_top}\n";
                    v.LoadReplay(path);
                    v.Paused = false;
                    _stage = Stage.Replay; _hold = 5;
                    return;
                }
                if (!s.WaitingForHuman) return;
                if (_shots == 1) { Shot("1_outbreak_human_turn"); _shots++; _hold = 3; return; }
                if (_shots == 2 && s.Game.Turn >= 8) { v.SelectedCity = s.Game.Location[s.Game.CurrentPlayer]; v.Suggest(); _top = v.Top.Count; Shot("2_outbreak_midgame_suggestion"); _shots++; _hold = 3; return; }
                if (!_illegalTried)
                {
                    _illegalTried = true;
                    _illegalRefused = !v.ApplyHuman(new OAction(ActionType.Cure, 3, mask: 1));
                    return;
                }
                var advice = s.Suggest("containment", out _);
                var pick = advice ?? s.Legal()[0];
                if (v.ApplyHuman(pick)) _humanMoves++; else _refused++;
                return;

            case Stage.Replay:
                if (!v.Session.IsReplay) { _result += "replay load failed: " + v.Status + "\n"; _stage = Stage.Done; return; }
                if (!v.Session.IsOver) return;
                Shot("4_outbreak_replay_end");
                _result += $"replay same final state {v.Session.Game.StateHash() == _hash}\n";
                _stage = Stage.Rewind;
                return;

            case Stage.Rewind:
                int n = v.Session.Actions.Count;
                v.StepBack(); v.StepBack();
                bool back = v.Session.Actions.Count == n - 2;
                v.StepOnce(); v.StepOnce();
                _result += $"back and step restore the state {back && v.Session.Game.StateHash() == _hash}\n";
                File.WriteAllText(Path.Combine(_dir, "result.txt"), _result);
                _stage = Stage.Done; _hold = 10;
                return;

            case Stage.Done:
                if (!File.Exists(Path.Combine(_dir, "result.txt"))) File.WriteAllText(Path.Combine(_dir, "result.txt"), _result);
                Application.Quit();
                return;
        }
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
}
