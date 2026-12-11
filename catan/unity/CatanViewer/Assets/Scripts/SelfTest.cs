using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Built player only: CatanVsAI.exe -selftest &lt;folder&gt; [-seed N] checks a build without a person.
/// It photographs the start screen, starts a Table game and plays the human seat by always taking suggestion 1,
/// then opens the finished game in Lab mode, replays it to the end and checks it ends in the same state.
/// Screenshots and result.txt go to the folder, then the player quits.
/// </summary>
public sealed class SelfTest
{
    private enum Stage { StartScreen, Table, Lab, Done }

    private readonly string _dir;
    private Stage _stage = Stage.StartScreen;
    private int _hold = 10, _shots, _humanMoves;
    private ulong _tableHash;
    private string _result;

    private SelfTest(string dir) { _dir = dir; }

    /// <summary>Reads -selftest and -seed from the command line. Returns null when not self-testing.</summary>
    public static SelfTest FromCommandLine(ViewerController ctl)
    {
        string dir = null;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-selftest") dir = args[i + 1];
            if (args[i] == "-seed") ctl.SeedText = args[i + 1];
        }
        if (dir == null) return null;
        Directory.CreateDirectory(dir);
        ctl.Pace = TablePace.Fast;
        Application.runInBackground = true;
        return new SelfTest(dir);
    }

    /// <summary>Call each frame after ViewerController.BeginFrame() and before Advance().</summary>
    public void Tick(ViewerController ctl)
    {
        if (_hold > 0) { _hold--; return; }
        var session = ctl.Session;
        switch (_stage)
        {
            case Stage.StartScreen:
                if (_shots == 0) { Shot("0_start_screen"); _shots++; _hold = 5; return; }
                ctl.StartTable(newSeed: true);
                _stage = Stage.Table;
                return;

            case Stage.Table:
                if (session.IsOver)
                {
                    var g = session.Game;
                    Shot("3_game_over");
                    _tableHash = g.StateHash();
                    _result = $"seed {ctl.Seed}\nplayers {string.Join(",", session.Policies)}\nadvisor {session.HasAdvisor}\nwinner {g.Winner}\nturns {g.Turn}\nhuman moves {_humanMoves}\nrefused {ctl.Refused}\ntruncated {g.Truncated}\n";
                    _stage = Stage.Lab; _hold = 10;
                    return;
                }
                if (!session.IsHumanTurn) return;
                var advice = session.Advice(3, out _);
                if (advice.Count == 3 && (_shots == 1 || (_shots == 2 && session.Game.Turn >= 12)))
                {
                    Shot(_shots == 1 ? "1_setup_advice" : "2_midgame_advice");
                    _shots++; _hold = 5;
                    return;
                }
                if (advice.Count > 0) { ctl.Human.Picked = advice[0].Action; _humanMoves++; }
                return;

            case Stage.Lab:
                if (ctl.Mode != ViewerMode.Lab)
                {
                    ctl.OpenInLab();
                    ctl.Speed = ViewerController.Speeds.Length - 1;
                    ctl.Paused = false;
                    return;
                }
                if (!session.IsOver) return;
                Shot("4_lab_replay_end");
                bool same = session.IsReplay && session.Game.StateHash() == _tableHash;
                File.WriteAllText(Path.Combine(_dir, "result.txt"), _result + $"lab replay same final state {same}\n");
                _stage = Stage.Done; _hold = 10;
                return;

            case Stage.Done:
                Application.Quit();
                return;
        }
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
}
