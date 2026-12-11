using System;
using System.IO;
using System.Linq;
using CatanOutbreak;
using UnityEngine;
using CAT = Catan.Core;

/// <summary>
/// Built player only: CatanVsAI.exe -game combined -selftest &lt;folder&gt; [-seed N] checks the CATAN + Outbreak viewer
/// without a person. It photographs the start screen, plays a 4-player game in which seat 1 is "human" (the test
/// clicks the pragmatic AI's suggestion, or End turn, through the same ApplyHuman path a person uses, and once tries an
/// illegal action in each game), photographs the three overlays on one position and a human Outbreak decision, saves
/// the replay, loads it through the Load Replay path, plays it to the end and checks the final state, then checks Back
/// and that a rewind reproduces a recorded state. Screenshots and result.txt go to the folder, then the player quits.
/// </summary>
public sealed class CombinedSelfTest
{
    private enum Stage { StartScreen, Play, Replay, Rewind, Done }
    private readonly string _dir;
    private Stage _stage = Stage.StartScreen;
    private int _hold = 10, _shots, _humanCatan, _humanOutbreak, _refused, _overlayShot;
    private bool _overShot, _illegalCatan, _illegalOutbreak, _refusedCatan, _refusedOutbreak;
    private ulong _hash, _midHash;
    private int _midCount = -1, _overlayAt = -1;
    private string _result = "";

    private CombinedSelfTest(string dir) { _dir = dir; }

    public static CombinedSelfTest FromCommandLine(CombinedViewer v)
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
        return new CombinedSelfTest(dir);
    }

    public void Tick(CombinedViewer v)
    {
        if (_hold > 0) { _hold--; return; }
        var s = v.Session;
        switch (_stage)
        {
            case Stage.StartScreen:
                if (_shots == 0) { Shot("0_combined_start"); _shots++; _hold = 5; return; }
                v.Players = 4; v.Surges = 0;
                v.Seats[0] = CombinedSession.Human; v.Seats[1] = "pragmatic"; v.Seats[2] = CombinedViewer.HasNetwork ? "nn@opportunistic" : "opportunistic"; v.Seats[3] = "altruistic";
                v.NewGame(newSeed: true);
                v.Speed = CombinedViewer.Speeds.Length - 1;
                if (v.Session == null) { _result += "start failed: " + v.Status + "\n"; _stage = Stage.Done; }
                else _stage = Stage.Play;
                return;

            case Stage.Play:
                if (s.IsOver && !_overShot)
                {
                    v.Mode = CombinedViewer.Overlay.Combined;
                    Shot("5_combined_game_over");
                    _overShot = true; _hold = 3;
                    return;
                }
                if (s.IsOver)
                {
                    _hash = s.Game.StateHash();
                    string path = v.SaveReplay(_dir);
                    var g = s.Game;
                    _result += $"seed {v.Seed}\nseats {string.Join(",", s.Policies.Select(CombinedViewer.Short))}\nresult {g.ResultText}\ncatan turns {g.Catan.Turn}\ncures {g.Outbreak.CuredCount}\n" +
                               $"medical knights {g.MedicalKnights}\ncity hospitals {g.CityHospitals}\nhuman CATAN moves {_humanCatan}\nhuman Outbreak moves {_humanOutbreak}\n" +
                               $"illegal CATAN action refused {_refusedCatan}\nillegal Outbreak action refused {_refusedOutbreak}\nhuman refusals {_refused}\n";
                    v.LoadReplay(path);
                    v.Paused = false;
                    _stage = Stage.Replay; _hold = 5;
                    return;
                }
                if (!s.WaitingForHuman) return;
                var stage = s.Game.Stage;
                // Three overlays on one human CATAN decision in mid-game.
                if (_overlayShot < 3 && stage == CStage.Catan && s.Game.Catan.Turn >= 12)
                {
                    if (_overlayShot > 0 && s.Actions.Count != _overlayAt) { _overlayShot = 0; }   // must stay on one position
                    _overlayAt = s.Actions.Count;
                    v.Mode = (CombinedViewer.Overlay)((_overlayShot + 2) % 3);   // Combined, CATAN, Outbreak
                    if (_overlayShot == 0) { v.Suggest(); v.SelectedDistrict = s.Game.Outbreak.Location[0]; }
                    Shot(new[] { "1_overlay_combined", "2_overlay_catan", "3_overlay_outbreak" }[_overlayShot]);
                    _overlayShot++; _hold = 3;
                    return;
                }
                if (_overlayShot == 3) { v.Mode = CombinedViewer.Overlay.Combined; v.SelectedDistrict = -1; _overlayShot++; return; }
                if (_shots == 1 && stage == CStage.Outbreak && s.Game.Catan.Turn >= 8)
                {
                    v.Suggest(); Shot("4_human_outbreak_turn"); _shots++; _hold = 3; return;
                }
                if (stage == CStage.Catan && !_illegalCatan)
                {
                    _illegalCatan = true;
                    ulong h = s.Game.StateHash();
                    _refusedCatan = !v.ApplyHuman(CAction.Knight(0, 0)) && !v.ApplyHuman(CAction.Outbreak(default)) && s.Game.StateHash() == h;
                    return;
                }
                if (stage == CStage.Outbreak && !_illegalOutbreak)
                {
                    _illegalOutbreak = true;
                    ulong h = s.Game.StateHash();
                    _refusedOutbreak = !v.ApplyHuman(CAction.Catan(CAT.GameAction.Simple(CAT.ActionType.RollDice))) && s.Game.StateHash() == h;
                    return;
                }
                if (_midCount < 0 && s.Game.Catan.Turn >= 20) { _midCount = s.Actions.Count; _midHash = s.Game.StateHash(); }
                var legal = s.Legal();
                var pick = s.Suggest("pragmatic", out _) ?? legal.FirstOrDefault(a => a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.EndTurn);
                if (!legal.Contains(pick)) pick = legal[0];
                if (v.ApplyHuman(pick)) { if (stage == CStage.Catan) _humanCatan++; else _humanOutbreak++; }
                else _refused++;
                return;

            case Stage.Replay:
                if (!v.Session.IsReplay) { _result += "replay load failed: " + v.Status + "\n"; _stage = Stage.Done; return; }
                if (!v.Session.IsOver) return;
                Shot("6_combined_replay_end");
                _result += $"replay same final state {v.Session.Game.StateHash() == _hash}\n";
                _stage = Stage.Rewind;
                return;

            case Stage.Rewind:
                int n = v.Session.Actions.Count;
                v.StepBack(); v.StepBack();
                bool back = v.Session.Actions.Count == n - 2;
                v.StepOnce(); v.StepOnce();
                _result += $"back and step restore the state {back && v.Session.Game.StateHash() == _hash}\n";
                if (_midCount >= 0)
                {
                    v.Session.Rewind(_midCount);
                    _result += $"rewind to action {_midCount} reproduces the recorded state {v.Session.Game.StateHash() == _midHash}\n";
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
