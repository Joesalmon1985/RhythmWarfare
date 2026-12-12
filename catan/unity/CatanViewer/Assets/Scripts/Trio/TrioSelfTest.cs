using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CatanOutbreak;
using Trio;
using UnityEngine;
using CAT = Catan.Core;

/// <summary>
/// Built player only: CatanVsAI.exe -game trio -selftest &lt;folder&gt; [-seed N] checks the CATAN + Outbreak + Cradle
/// viewer without a person. It photographs the start screen, then plays a 4-player match under the match rules in which
/// seat 1 is "human". The test follows the pragmatic AI's suggestion when it is an offered action (else it ends the turn),
/// through the same ApplyHuman path a person's click uses, and once per stage tries an action of the wrong kind. It
/// photographs a human CATAN, Outbreak, Cradle and (if one comes up) industry or science-cure decision, the first
/// decision of the second CATAN game and the end. Then it saves the replay, loads it through the Load Replay path,
/// plays it to the end and checks the final state, and checks Back and a rewind into the second CATAN game.
/// Screenshots and result.txt go to the folder, then the player quits.
/// </summary>
public sealed class TrioSelfTest
{
    private enum Stage { StartScreen, Play, Replay, Rewind, Done }
    private readonly string _dir;
    private Stage _stage = Stage.StartScreen;
    private int _hold = 10, _refused;
    private readonly Dictionary<string, int> _moves = new Dictionary<string, int>();
    private readonly HashSet<string> _shots = new HashSet<string>(), _probed = new HashSet<string>();
    private readonly List<string> _probeFailures = new List<string>();
    private ulong _hash, _midHash;
    private int _midCount = -1, _feedRestart = -1;
    private string _result = "";
    private bool _cardShown;

    private TrioSelfTest(string dir) { _dir = dir; }

    public static TrioSelfTest FromCommandLine(TrioViewer v)
    {
        string dir = null;
        var args = Environment.GetCommandLineArgs();
        v.SeedText = "31";
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-selftest") dir = args[i + 1];
            if (args[i] == "-seed") v.SeedText = args[i + 1];
        }
        if (dir == null) { v.SeedText = ""; return null; }
        Directory.CreateDirectory(dir);
        Application.runInBackground = true;
        return new TrioSelfTest(dir);
    }

    private static string Kind(TrioGame g) =>
        g.Stage == TStage.Combined ? (g.Combined.Stage == CStage.Catan ? "catan" : "outbreak") : g.Stage == TStage.Cradle ? "cradle" : g.Stage == TStage.Cure ? "cure" : "industry";

    private bool ShootOnce(string name)
    {
        if (_shots.Contains(name)) return false;
        _shots.Add(name);
        ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
        _hold = 4;
        return true;
    }

    public void Tick(TrioViewer v)
    {
        if (_hold > 0) { _hold--; return; }
        var s = v.Session;
        switch (_stage)
        {
            case Stage.StartScreen:
                if (ShootOnce("0_trio_start")) return;
                v.Players = 4; v.MatchRules = true;
                v.Seats[0] = TrioSession.Human; v.Seats[1] = TrioViewer.HasNetwork ? TrioViewer.Trained : "pragmatic"; v.Seats[2] = "opportunistic"; v.Seats[3] = TrioViewer.HasNetwork ? TrioViewer.Trained : "altruistic";
                v.NewGame(newSeed: true);
                v.Speed = TrioViewer.Speeds.Length - 1;
                if (v.Session == null) { _result += "start failed: " + v.Status + "\n"; _stage = Stage.Done; }
                else _stage = Stage.Play;
                return;

            case Stage.Play:
            {
                var g = s.Game;
                if (s.IsOver)
                {
                    v.Mode = TrioViewer.Overlay.Combined;
                    if (ShootOnce("6_trio_game_over")) return;
                    _hash = g.StateHash();
                    string path = v.SaveReplay(_dir);
                    _result += $"seed {v.Seed}\nseats {string.Join(",", s.Policies)}\nresult {g.ResultText}\nmatch turns {g.MatchTurn}\nCATAN games {g.CatanGamesStarted}\n" +
                               $"CATAN wins {string.Join(",", g.CatanWins)}\ncures {g.Outbreak.CuredCount} ({g.ScienceCures} by science)\nCradle complete {g.Cradle.IsOver}\n" +
                               $"human decisions {string.Join(", ", _moves.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value))}\n" +
                               $"wrong-kind actions refused {_probed.Count - _probeFailures.Count} of {_probed.Count}" + (_probeFailures.Count > 0 ? " (failed: " + string.Join(",", _probeFailures) + ")" : "") + "\n" +
                               $"human refusals {_refused}\nfeed lines {s.Feed.Count}, CATAN game 2 announced in the feed {_feedRestart >= 0}\nscreenshots {string.Join(",", _shots.OrderBy(x => x))}\n";
                    v.LoadReplay(path);
                    v.Paused = false;
                    _stage = Stage.Replay; _hold = 5;
                    return;
                }
                if (_feedRestart < 0) _feedRestart = s.Feed.FindIndex(l => l.Contains("CATAN game 2 begins"));
                if (!s.WaitingForHuman || v.ClickPending) return;
                string kind = Kind(g);
                // Screenshots of each kind of decision (the overlay the viewer picks; Cradle switches to the Cradle overlay).
                if (kind == "catan" && g.MatchTurn >= 8 && !_shots.Contains("1_trio_catan_decision")) { v.Mode = TrioViewer.Overlay.Combined; v.Suggest(); ShootOnce("1_trio_catan_decision"); return; }
                if (kind == "outbreak" && !_shots.Contains("2_trio_outbreak_decision")) { v.Suggest(); ShootOnce("2_trio_outbreak_decision"); return; }
                if (kind == "cradle" && g.Cradle.Era >= 2 && !_shots.Contains("3_trio_cradle_decision"))
                {
                    if (!_cardShown) { v.Suggest(); if (v.Advice.HasValue) v.SelectedCard = v.Advice.Value.D.Card; _cardShown = true; _hold = 3; return; }
                    ShootOnce("3_trio_cradle_decision"); return;
                }
                if ((kind == "cure" || kind == "industry") && !_shots.Contains("4_trio_link_decision")) { v.Suggest(); ShootOnce("4_trio_link_decision"); return; }
                if (kind == "catan" && g.CatanGamesStarted == 2 && g.Catan.Turn >= 2 && !_shots.Contains("5_trio_second_catan_game"))
                {
                    v.Mode = TrioViewer.Overlay.Combined; v.Suggest(); ShootOnce("5_trio_second_catan_game"); return;
                }
                // Once per kind: an action of the wrong kind must be refused and change nothing.
                if (!_probed.Contains(kind))
                {
                    _probed.Add(kind);
                    ulong h = g.StateHash();
                    var wrong = kind == "cradle" ? TAction.Combined(CAction.Catan(CAT.GameAction.Simple(CAT.ActionType.EndTurn))) : TAction.Allocate(-7);
                    if (v.ApplyHuman(wrong) || g.StateHash() != h) _probeFailures.Add(kind);
                    return;
                }
                if (_midCount < 0 && g.CatanGamesStarted == 2 && g.Catan.Turn >= 6) { _midCount = s.Actions.Count; _midHash = g.StateHash(); }
                var legal = s.Legal().ToList();
                var sug = s.Suggest("pragmatic", out _);
                var pick = sug.HasValue && legal.Contains(sug.Value) ? sug.Value
                         : legal.FirstOrDefault(a => a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.EndTurn);
                if (!legal.Contains(pick)) pick = legal[0];
                if (v.ApplyHuman(pick)) _moves[kind] = _moves.TryGetValue(kind, out int k) ? k + 1 : 1;
                else _refused++;
                return;
            }

            case Stage.Replay:
                if (!v.Session.IsReplay) { _result += "replay load failed: " + v.Status + "\n"; _stage = Stage.Done; return; }
                if (!v.Session.IsOver) return;
                ShootOnce("7_trio_replay_end");
                _result += $"replay same final state {v.Session.Game.StateHash() == _hash}\n";
                _stage = Stage.Rewind;
                return;

            case Stage.Rewind:
            {
                int n = v.Session.Actions.Count;
                v.StepBack(); v.StepBack();
                bool back = v.Session.Actions.Count == n - 2;
                v.StepOnce(); v.StepOnce();
                _result += $"back and step restore the state {back && v.Session.Game.StateHash() == _hash}\n";
                if (_midCount >= 0)
                {
                    v.Session.Rewind(_midCount);
                    _result += $"rewind to action {_midCount} (second CATAN game) reproduces the recorded state {v.Session.Game.StateHash() == _midHash}\n";
                }
                else _result += "the match did not reach turn 6 of a second CATAN game, so the rewind into it was not checked\n";
                File.WriteAllText(Path.Combine(_dir, "result.txt"), _result);
                _stage = Stage.Done; _hold = 10;
                return;
            }

            case Stage.Done:
                if (!File.Exists(Path.Combine(_dir, "result.txt"))) File.WriteAllText(Path.Combine(_dir, "result.txt"), _result);
                Application.Quit();
                return;
        }
    }
}
