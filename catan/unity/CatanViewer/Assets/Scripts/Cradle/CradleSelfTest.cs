using System;
using System.IO;
using System.Linq;
using Cradle.Core;
using Cradle.Runner;
using UnityEngine;

/// <summary>
/// Built player only: CatanVsAI.exe -game cradle -selftest &lt;folder&gt; [-seed N] checks the Cradle viewer without a
/// person. It photographs the start screen, plays a 4-player game in which the first seat is "human" (the test picks
/// the industrial AI's choice and clicks it through the viewer's button path (Click), and once tries
/// an illegal action), checks other hands are hidden while the person plays, saves the replay, loads it through the
/// Load Replay path, plays it to the end in spectator mode and checks the final state matches, then checks Back
/// (rewind) and Step, and writes the cross-runtime determinism list. Screenshots and result.txt go to the folder.
/// </summary>
public sealed class CradleSelfTest
{
    private enum Stage { StartScreen, Play, Replay, Rewind, Done }
    private readonly string _dir;
    private Stage _stage = Stage.StartScreen;
    private int _hold = 10, _shots, _humanMoves, _top = -1, _replayShot;
    private bool _illegalTried, _illegalRefused, _hiddenOk = true, _hiddenChecked;
    private ulong _hash;
    private string _result = "";

    private CradleSelfTest(string dir) { _dir = dir; }

    public static CradleSelfTest FromCommandLine(CradleViewer v)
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
        return new CradleSelfTest(dir);
    }

    public void Tick(CradleViewer v)
    {
        if (_hold > 0) { _hold--; return; }
        var s = v.Session;
        switch (_stage)
        {
            case Stage.StartScreen:
                if (_shots == 0) { Shot("0_cradle_start"); _shots++; _hold = 5; return; }
                v.Players = 4; v.Sides = -1;
                v.Seats[0] = CradleSession.Human; v.Seats[1] = "balanced"; v.Seats[2] = CradleViewer.HasNetwork ? "nn" : "scientific"; v.Seats[3] = "militaristic";
                v.NewGame(newSeed: true);
                v.Speed = CradleViewer.Speeds.Length - 1;
                if (v.Session == null) { _result += "start failed: " + v.Status + "\n"; _stage = Stage.Done; }
                else _stage = Stage.Play;
                return;

            case Stage.Play:
                if (s.IsOver)
                {
                    Shot("3_cradle_game_over");
                    _hash = s.Game.StateHash();
                    string path = v.SaveReplay(_dir);
                    var g = s.Game;
                    _result += $"seed {v.Seed}\nseats {string.Join(",", s.Policies.Select(CradleViewer.Short))}\n" +
                               $"winners {string.Join(",", g.Winners.Select(w => CradleText.Seat(g, w)))}\n" +
                               $"scores {string.Join(" ", Enumerable.Range(0, g.N).Select(p => $"{CradleText.Seat(g, p)}={g.Final[p].Total}"))}\n" +
                               $"human seat breakdown {g.Final[0]}\nactions {s.Actions.Count}\nhuman clicks {_humanMoves}, applied as the person's moves {s.Explanations.Count(x => x == "you")}\nillegal action refused {_illegalRefused}\n" +
                               $"other hands hidden while the person plays {_hiddenOk && _hiddenChecked}\n" +
                               $"network installed {CradleViewer.HasNetwork}\nnetwork top suggestions shown {_top}\n";
                    v.LoadReplay(path);
                    v.Paused = true;   // stepped by hand to era II for a spectator photo, then played on
                    _stage = Stage.Replay; _hold = 5;
                    return;
                }
                if (!s.WaitingForHuman) return;
                // Hidden information: while a person plays, only their own hand is face up.
                _hiddenChecked = true;
                for (int p = 0; p < s.Game.N; p++) if (v.ShowsHand(p) != (p == 0)) _hiddenOk = false;
                if (v.Spectator) _hiddenOk = false;
                if (_shots == 1) { Shot("1_cradle_human_choice"); _shots++; _hold = 3; return; }
                if (_shots == 2 && s.Game.Era == 2 && s.Game.Round >= 3)
                {
                    v.Suggest(); _top = v.Top.Count;
                    v.SelectedCard = s.Game.Hands[0][0];
                    Shot("2_cradle_era2_suggestion"); _shots++; _hold = 3; return;
                }
                if (!_illegalTried)
                {
                    _illegalTried = true;
                    _illegalRefused = !v.ApplyHuman(new CAction(ActionType.Build, s.Game.Hands[1][0], 0, 0));
                    return;
                }
                if (v.ClickPending) return;
                var advice = s.Suggest("industrial", out _);
                var pick = advice ?? s.Legal()[0];
                v.Click(pick); _humanMoves++;   // the button path: applied by the viewer's next Update
                return;

            case Stage.Replay:
                if (!v.Session.IsReplay) { _result += "replay load failed: " + v.Status + "\n"; _stage = Stage.Done; return; }
                if (_replayShot == 0)
                {
                    while (!v.Session.IsOver && (v.Session.Game.Era < 2 || v.Session.Game.Round < 4)) v.StepOnce();
                    Shot("4_cradle_replay_spectator_era2"); _replayShot = 1; _hold = 3;
                    _result += $"spectator shows every hand in the replay {Enumerable.Range(0, v.Session.Game.N).All(v.ShowsHand)}\n";
                    return;
                }
                if (_replayShot == 1) { v.Paused = false; _replayShot = 2; }
                if (!v.Session.IsOver) return;
                Shot("5_cradle_replay_end");
                _result += $"replay same final state {v.Session.Game.StateHash() == _hash}\n";
                _stage = Stage.Rewind; _hold = 3;
                return;

            case Stage.Rewind:
                int n = v.Session.Actions.Count;
                v.StepBack(); v.StepBack();
                bool back = v.Session.Actions.Count == n - 2;
                v.StepOnce(); v.StepOnce();
                _result += $"back and step restore the state {back && v.Session.Game.StateHash() == _hash}\n";
                File.WriteAllText(Path.Combine(_dir, "determinism_cradle_unity.txt"), CradleLab.DeterminismReport(25, 20261210));
                _result += "determinism list written (compare with catan cradle-hashes --games 25)\n";
                if (CradleViewer.HasNetwork)
                {
                    File.WriteAllText(Path.Combine(_dir, "determinism_cradle_nn_unity.txt"), CradleLab.DeterminismReport(5, 20261210, "nn:" + CradleViewer.NetworkPath));
                    _result += "network determinism list written (compare with catan cradle-hashes --games 5 --network cradle_nn.bin)\n";
                }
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
