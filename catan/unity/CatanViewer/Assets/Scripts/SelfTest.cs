using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Built player only: CatanVsAI.exe -selftest &lt;folder&gt; [-seed N] plays the human seat by always taking
/// suggestion 1, saves screenshots and a result file to the folder, then quits. Used to check a build without a person.
/// </summary>
public sealed class SelfTest
{
    private readonly string _dir;
    private int _hold, _shots, _humanMoves;
    private bool _done;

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
        ctl.Speed = 8;
        Application.runInBackground = true;
        return new SelfTest(dir);
    }

    /// <summary>Call each frame after ViewerController.BeginFrame() and before Advance().</summary>
    public void Tick(ViewerController ctl)
    {
        var session = ctl.Session;
        if (_hold > 0) { _hold--; return; }
        if (session.IsOver)
        {
            if (_done) { Application.Quit(); return; }
            var g = session.Game;
            Shot("3_game_over");
            File.WriteAllText(Path.Combine(_dir, "result.txt"),
                $"seed {ctl.Seed}\nplayers {string.Join(",", session.Policies)}\nadvisor {session.HasAdvisor}\nwinner {g.Winner}\nturns {g.Turn}\nhuman moves {_humanMoves}\nrefused {ctl.Refused}\ntruncated {g.Truncated}\n");
            _done = true; _hold = 10;
            return;
        }
        if (!session.IsHumanTurn) return;
        var advice = session.Advice(3, out _);
        if (advice.Count == 3 && (_shots == 0 || (_shots == 1 && session.Game.Turn >= 12)))
        {
            Shot(_shots == 0 ? "1_setup_advice" : "2_midgame_advice");
            _shots++; _hold = 5;
            return;
        }
        if (advice.Count > 0) { ctl.Human.Picked = advice[0].Action; _humanMoves++; }
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
}
