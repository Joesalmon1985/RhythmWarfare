using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// The viewer. All rules and state live in the engine (Catan.Engine.dll); this class only calls
/// PlaybackSession.Step() and reads state to draw it, so it cannot influence the outcome.
/// </summary>
public sealed class CatanViewer : MonoBehaviour
{
    private static readonly float[] Speeds = { 1, 2, 4, 8, 15, 30, 60, 120, 250, 500, 1000, 5000, 20000 };

    // Settings applied by New Game.
    // Default game: you (advised by the trained network) against three copies of the strongest heuristic.
    private int _players = 4;
    private readonly string[] _seatPolicy = { "human", "development", "development", "development", "development", "development" };
    private bool _advisorOn = true;
    private string _seedText = "";
    private string _replayPath = "";

    private PlaybackSession _session;
    private BoardRenderer _board;
    private HumanControls _human = new HumanControls();
    private Camera _cam;
    private ulong _seed;
    private int _speed = 4;
    private bool _paused;
    private float _due;
    private string _status = "";
    private int _stepsLastFrame;

    // GUI
    private Texture2D _white;
    private GUIStyle _box, _label, _bold, _small, _number, _redNumber, _tiny, _title, _pips, _harbour, _tinyText;
    private float _ui = 1f;
    private Vector2 _eventScroll;

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = true;
        _cam.transform.SetPositionAndRotation(new Vector3(0, 30, 0), Quaternion.Euler(90, 0, 0));
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.18f, 0.42f, 0.66f);   // sea
        _cam.nearClipPlane = 0.1f; _cam.farClipPlane = 100f;
        _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply();
        Application.targetFrameRate = 60;
        ReadSelfTestArgs();
        NewGame(newSeed: true);
    }

    // ---------------------------------------------------------------- game control

    private void NewGame(bool newSeed)
    {
        GUIUtility.keyboardControl = 0;   // so keys 1-3 go to the game, not the seed box
        if (newSeed)
        {
            if (!ulong.TryParse(_seedText.Trim(), out _seed))
                _seed = (ulong)DateTime.Now.Ticks;   // the seed is shown on screen, so any game can be replayed
        }
        var pols = new string[_players];
        for (int p = 0; p < _players; p++) pols[p] = _seatPolicy[p] == "nn" ? "nn:" + NetworkPath : _seatPolicy[p];
        var s = PlaybackSession.Live(new GameConfig { Players = _players, Seed = _seed }, pols);
        Begin(s);
        _status = "New game, seed " + _seed;
        if (_advisorOn && s.HumanSeat >= 0)
        {
            try { s.SetHumanAdvisor(NeuralPolicy.LoadShared(NetworkPath)); }
            catch (Exception e) { _status = "No advice: could not load the network (" + e.Message + ")"; }
        }
    }

    private void LoadReplay()
    {
        try
        {
            var rep = Replay.Load(_replayPath.Trim());
            _seed = rep.Config.Seed;
            Begin(PlaybackSession.FromReplay(rep));
            _status = "Loaded replay (" + rep.Actions.Count + " actions)";
        }
        catch (Exception e) { _status = "Could not load replay: " + e.Message; }
    }

    private void SaveReplay()
    {
        if (_session == null || _session.IsReplay) { _status = "Only live games can be saved."; return; }
        string path = _replayPath.Trim().Length > 0 ? _replayPath.Trim() : Path.Combine(Application.persistentDataPath, "catan_" + _seed + ".txt");
        try
        {
            File.WriteAllText(path, _session.ToReplay().ToText());
            _replayPath = path;
            _status = "Saved replay to " + path;
        }
        catch (Exception e) { _status = "Could not save replay: " + e.Message; }
    }

    private void Begin(PlaybackSession s)
    {
        _board?.Destroy();
        _session = s;
        _board = new BoardRenderer(s.Game);
        _human = new HumanControls();
        _due = 0;
        _eventScroll = new Vector2(0, float.MaxValue);
    }

    private void Update()
    {
        if (_session == null) return;
        _stepsLastFrame = 0;
        if (_selfTestDir != null) SelfTestTick();
        if (_session.HumanSeat >= 0)
        {
            // The person's choice from the last OnGUI: the engine checks it like any other action.
            if (_human.Picked.HasValue)
            {
                var a = _human.Picked.Value;
                _human.Picked = null;
                if (_session.ApplyHuman(a)) { _stepsLastFrame++; UnityEngine.Debug.Log("Human move: " + a); }
                else { _status = "Not allowed: " + a; _refused++; }
            }
        }
        if (!_paused && !_session.IsOver)
        {
            _due += Time.deltaTime * Speeds[_speed];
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
        _board.Sync();
        if (_session.HumanSeat >= 0) _human.Refresh(_session);
        FitCamera();
    }

    private bool StepOnce()
    {
        try
        {
            if (!_session.Step()) return false;
            _stepsLastFrame++;
            return true;
        }
        catch (Exception e)
        {
            _paused = true;
            _status = "Stopped: " + e.Message;
            return false;
        }
    }

    // ---------------------------------------------------------------- self-test (built player only)

    // CatanVsAI.exe -selftest <folder> [-seed N]: plays the human seat by always taking suggestion 1, saves
    // screenshots and a result file to the folder, then quits. Used to check a build without a person.
    private string _selfTestDir;
    private int _selfTestHold, _shots, _refused, _humanMoves;
    private bool _selfTestDone;

    private void ReadSelfTestArgs()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-selftest") _selfTestDir = args[i + 1];
            if (args[i] == "-seed") _seedText = args[i + 1];
        }
        if (_selfTestDir == null) return;
        Directory.CreateDirectory(_selfTestDir);
        _speed = 8;
        Application.runInBackground = true;
    }

    private void SelfTestTick()
    {
        if (_selfTestHold > 0) { _selfTestHold--; return; }
        if (_session.IsOver)
        {
            if (_selfTestDone) { Application.Quit(); return; }
            var g = _session.Game;
            Shot("3_game_over");
            File.WriteAllText(Path.Combine(_selfTestDir, "result.txt"),
                $"seed {_seed}\nplayers {string.Join(",", _session.Policies)}\nadvisor {_session.HasAdvisor}\nwinner {g.Winner}\nturns {g.Turn}\nhuman moves {_humanMoves}\nrefused {_refused}\ntruncated {g.Truncated}\n");
            _selfTestDone = true; _selfTestHold = 10;
            return;
        }
        if (!_session.IsHumanTurn) return;
        var advice = _session.Advice(3, out _);
        if (advice.Count == 3 && (_shots == 0 || (_shots == 1 && _session.Game.Turn >= 12)))
        {
            Shot(_shots == 0 ? "1_setup_advice" : "2_midgame_advice");
            _shots++; _selfTestHold = 5;
            return;
        }
        if (advice.Count > 0) { _human.Picked = advice[0].Action; _humanMoves++; }
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_selfTestDir, name + ".png"));

    // ---------------------------------------------------------------- layout

    private float LeftW => 360 * _ui;
    private float RightW => 400 * _ui;
    private float HumanH => _session != null && _session.HumanSeat >= 0 ? 200 * _ui : 0;
    private float AdviceH => _session != null && _session.HasAdvisor ? 150 * _ui : 0;

    private void FitCamera()
    {
        float w = Mathf.Max(100, Screen.width - LeftW - RightW);
        float h = Mathf.Max(100, Screen.height - HumanH - AdviceH);
        _cam.pixelRect = new Rect(LeftW, HumanH, w, h);
        Vector2 half = _board.HalfExtents;
        float aspect = w / h;
        _cam.orthographicSize = Mathf.Max(half.y, half.x / aspect) * 1.03f;
    }

    private void EnsureStyles()
    {
        float ui = Mathf.Clamp(Screen.height / 1000f, 0.7f, 2.5f);
        if (_box != null && Mathf.Approximately(ui, _ui)) return;
        _ui = ui;
        int F(float px) => Mathf.RoundToInt(px * _ui);
        _box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(F(8), F(8), F(6), F(6)), alignment = TextAnchor.UpperLeft };
        _label = new GUIStyle(GUI.skin.label) { fontSize = F(15), wordWrap = true, richText = true };
        _bold = new GUIStyle(_label) { fontStyle = FontStyle.Bold, fontSize = F(17) };
        _title = new GUIStyle(_label) { fontStyle = FontStyle.Bold, fontSize = F(20) };
        _small = new GUIStyle(_label) { fontSize = F(13) };
        _tiny = new GUIStyle(_label) { fontSize = F(12), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        _tiny.normal.textColor = Color.white;
        _tinyText = new GUIStyle(_small) { fontSize = F(12) };
        _pips = new GUIStyle(_tiny) { fontSize = F(13) };
        _pips.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
        _harbour = new GUIStyle(_tiny) { fontStyle = FontStyle.Bold, fontSize = F(13) };
        _number = new GUIStyle(_label) { fontSize = F(26), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        _number.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
        _redNumber = new GUIStyle(_number);
        _redNumber.normal.textColor = new Color(0.8f, 0.05f, 0.05f);
        GUI.skin.button.fontSize = F(14);
        GUI.skin.textField.fontSize = F(14);
    }

    // ---------------------------------------------------------------- GUI

    private void OnGUI()
    {
        if (_session == null) return;
        EnsureStyles();
        _board.DrawLabels(_cam, _number, _redNumber, _pips, _harbour);
        if (_session.HumanSeat >= 0)
        {
            _human.DrawBoardSpots(_session, _board, _cam, _ui);
            var r = new Rect(LeftW, Screen.height - HumanH, Screen.width - LeftW - RightW, HumanH);
            Swatch(r, _session.IsHumanTurn ? new Color(1f, 0.92f, 0.3f) : new Color(0.3f, 0.3f, 0.33f));
            Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.97f));
            _human.DrawPanel(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12), _session, _label, _bold, _small, _ui);
        }
        if (_session.HasAdvisor) DrawAdvice(new Rect(LeftW, 0, Screen.width - LeftW - RightW, AdviceH));

        DrawBackground(new Rect(0, 0, LeftW, Screen.height));
        DrawBackground(new Rect(Screen.width - RightW, 0, RightW, Screen.height));
        DrawPlayers(new Rect(4, 4, LeftW - 8, Screen.height - 8));
        DrawInfoAndControls(new Rect(Screen.width - RightW + 4, 4, RightW - 8, Screen.height - 8));
    }

    // ---------------------------------------------------------------- network advice

    private GUIStyle _adviceButton, _marker;
    private static readonly Color[] AdviceColours = { new Color(0.2f, 0.85f, 1f), new Color(0.75f, 0.55f, 1f), new Color(1f, 0.6f, 0.75f) };

    /// <summary>
    /// The network's top three moves for the person's decision. Keys 1, 2, 3 (or a click) pick one; the
    /// choice goes to the engine like any other move. The network only suggests: it never moves for you.
    /// </summary>
    private void DrawAdvice(Rect r)
    {
        var advice = _session.Advice(3, out var text);
        Swatch(r, _session.IsHumanTurn ? AdviceColours[0] : new Color(0.3f, 0.3f, 0.33f));
        Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.1f, 0.12f, 0.16f, 0.97f));
        if (_adviceButton == null)
        {
            _adviceButton = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(15 * _ui), richText = true, wordWrap = false, clipping = TextClipping.Clip };
            _marker = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(16 * _ui) };
            _marker.normal.textColor = Color.black;
        }
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        if (_session.IsOver) GUILayout.Label("Game over.", _bold);
        else if (!_session.IsHumanTurn) GUILayout.Label("<b>Neural network advisor</b> — waiting for the other players…", _label);
        else
        {
            GUILayout.Label($"<b>Neural network's top moves</b>  (it rates your win chance at {_session.AdviceWinChance * 100:0}%) — press <b>1</b>, <b>2</b> or <b>3</b>, or use the controls below", _label);
            for (int k = 0; k < advice.Count; k++)
            {
                var c = AdviceColours[k];
                string hex = ColorUtility.ToHtmlStringRGB(c);
                if (GUILayout.Button($"<color=#{hex}><b>{k + 1}</b></color>   {text[k]}   <color=#aaaaaa>({advice[k].Probability * 100:0}%)</color>", _adviceButton, GUILayout.Height(30 * _ui)))
                    _human.Picked = advice[k].Action;
            }
        }
        GUILayout.EndArea();

        if (!_session.IsHumanTurn) return;
        // Number the suggested places on the board.
        for (int k = advice.Count - 1; k >= 0; k--)
        {
            var a = advice[k].Action;
            Vector2 p;
            switch (a.Type)
            {
                case ActionType.PlaceSettlement:
                case ActionType.BuildCity: p = _board.VertexScreen(_cam, a.Arg); break;
                case ActionType.PlaceRoad: p = _board.EdgeScreen(_cam, a.Arg); break;
                case ActionType.MoveRobber: p = _board.HexScreen(_cam, a.Arg) - new Vector2(0, 34 * _ui); break;
                default: continue;
            }
            float d = 26 * _ui;
            var box = new Rect(p.x - d / 2, p.y - d / 2, d, d);
            Swatch(new Rect(box.x - 2, box.y - 2, box.width + 4, box.height + 4), Color.black);
            Swatch(box, AdviceColours[k]);
            if (GUI.Button(box, (k + 1).ToString(), _marker)) _human.Picked = a;
        }

        // Keys 1-3 choose a suggestion.
        var e = Event.current;
        if (e.type == UnityEngine.EventType.KeyDown)
        {
            int idx = -1;
            if (e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.Keypad1) idx = 0;
            else if (e.keyCode == KeyCode.Alpha2 || e.keyCode == KeyCode.Keypad2) idx = 1;
            else if (e.keyCode == KeyCode.Alpha3 || e.keyCode == KeyCode.Keypad3) idx = 2;
            if (idx >= 0 && idx < advice.Count && GUIUtility.keyboardControl == 0) { _human.Picked = advice[idx].Action; e.Use(); }
        }
    }

    private void DrawBackground(Rect r)
    {
        var c = GUI.color; GUI.color = new Color(0.12f, 0.12f, 0.14f, 0.96f);
        GUI.DrawTexture(r, _white); GUI.color = c;
    }

    private void Swatch(Rect r, Color c)
    {
        var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, _white); GUI.color = old;
    }

    private void DrawPlayers(Rect area)
    {
        var g = _session.Game;
        int n = g.N;
        float h = (area.height - (n - 1) * 4) / n;
        int deciding = g.IsOver ? -1 : g.CurrentPlayer;
        var body = n > 4 ? _small : _label;
        for (int p = 0; p < n; p++)
        {
            var r = new Rect(area.x, area.y + p * (h + 4), area.width, h);
            Color pc = BoardRenderer.PlayerColours[p];
            // Highlight the player who is deciding now.
            Swatch(r, p == deciding ? new Color(1f, 0.92f, 0.3f) : new Color(0.25f, 0.25f, 0.28f));
            Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.17f, 0.17f, 0.19f));
            Swatch(new Rect(r.x + 3, r.y + 3, 10 * _ui, r.height - 6), pc);

            GUILayout.BeginArea(new Rect(r.x + 18 * _ui, r.y + 4, r.width - 24 * _ui, r.height - 8));
            var sb = new StringBuilder();
            string tag = "";
            if (g.Config.PairedPlayers && !g.IsOver)
            {
                if (p == g.Player1) tag = "  <color=#ffd84a>[P1]</color>";
                else if (p == g.Player2) tag = "  <color=#7fd7ff>[P2]</color>";
            }
            if (p == g.Winner) tag += "  <color=#7dff7d>WINNER</color>";
            GUILayout.Label($"{_session.Names[p]} — {Short(_session.Policies[p])}{tag}", n > 4 ? _label : _bold);

            // With a person playing, show only what that person may know about the others.
            bool secret = _session.HumanSeat >= 0 && p != _session.HumanSeat && !g.IsOver;
            int pub = g.PublicVictoryPoints(p), hidden = secret ? 0 : g.HiddenVictoryPoints(p);
            sb.Append($"<b>VP {pub + hidden}</b>");
            if (hidden > 0) sb.Append($" ({hidden} hidden)");
            if (g.LongestRoadHolder == p) sb.Append("  <color=#ffd84a>Longest Road</color>");
            if (g.LargestArmyHolder == p) sb.Append("  <color=#ffd84a>Largest Army</color>");
            GUILayout.Label(sb.ToString(), body);

            var hand = g.Hand[p];
            GUILayout.Label($"Brick {hand[0]}  Wood {hand[1]}  Wool {hand[2]}  Wheat {hand[3]}  Ore {hand[4]}  (= {g.HandSize(p)})", body);

            sb.Clear();
            var counts = new int[5];
            foreach (var c in g.DevHand[p]) counts[(int)c.Card]++;
            sb.Append($"Dev cards {g.DevHand[p].Count}");
            if (g.DevHand[p].Count > 0 && !secret)
            {
                sb.Append(" (");
                bool first = true;
                for (int c = 0; c < 5; c++) if (counts[c] > 0) { sb.Append(first ? "" : ", ").Append(counts[c]).Append(' ').Append(EventText.CardNames[c]); first = false; }
                sb.Append(')');
            }
            sb.Append($"   Knights {g.KnightsPlayed(p)}");
            GUILayout.Label(sb.ToString(), _small);
            GUILayout.Label($"Left: {g.RoadsLeft[p]} roads, {g.SettlementsLeft[p]} settlements, {g.CitiesLeft[p]} cities   Road length {g.RoadLength[p]}", _small);
            string why = _session.SeatExplanation[p];
            if (!string.IsNullOrEmpty(why)) GUILayout.Label("<i>" + why + "</i>", n > 4 ? _tinyText : _small);
            GUILayout.EndArea();
        }
    }

    private void DrawInfoAndControls(Rect area)
    {
        var g = _session.Game;
        GUILayout.BeginArea(area);
        GUILayout.Label(_session.IsReplay ? "CATAN — replay" : _session.HumanSeat >= 0 ? "CATAN — you vs the AIs" : "CATAN — live AI game", _title);
        string phase = g.IsOver ? "Game over" : g.Phase.ToString();
        if (g.InPairedPhase && !g.IsOver) phase += " (paired player action phase)";
        GUILayout.Label($"Seed {_seed}   Players {g.N}   Turn {g.Turn}   Actions {g.ActionCount}", _label);
        GUILayout.Label($"Phase: {phase}", _label);
        GUILayout.Label(g.Die1 > 0 ? $"Last roll: {g.Die1} + {g.Die2} = {g.LastRoll}" : "Last roll: —", _label);
        GUILayout.Label($"Bank: Brick {g.Bank[0]}  Wood {g.Bank[1]}  Wool {g.Bank[2]}  Wheat {g.Bank[3]}  Ore {g.Bank[4]}", _label);
        GUILayout.Label($"Development cards left: {g.DevDeckRemaining}", _label);
        int leader = _session.Leader();
        GUILayout.Label($"Leader (public VP): {_session.Names[leader]} with {g.PublicVictoryPoints(leader)}", _label);
        if (g.Winner >= 0) GUILayout.Label($"<color=#7dff7d><b>Winner: {_session.Names[g.Winner]} ({Short(_session.Policies[g.Winner])}) with {g.TotalVictoryPoints(g.Winner)} VP</b></color>", _bold);
        else if (g.Truncated) GUILayout.Label("<color=#ff9a9a><b>Truncated (safety limit) — no winner</b></color>", _bold);

        GUILayout.Space(4 * _ui);
        GUILayout.Label("Last decision:", _bold);
        string lastWhy = _session.LastActor >= 0 && _session.LastActor == _session.HumanSeat ? "(your move)" : _session.LastExplanation ?? "(no explanation)";
        GUILayout.Label(_session.LastActor >= 0 ? $"{_session.Names[_session.LastActor]}: {lastWhy}" : "—", _small);

        GUILayout.Label("Recent events:", _bold);
        _eventScroll = GUILayout.BeginScrollView(_eventScroll, GUILayout.Height(area.height * 0.25f));
        foreach (var line in _session.RecentEvents(40)) GUILayout.Label(line, _small);
        GUILayout.EndScrollView();
        if (_stepsLastFrame > 0) _eventScroll.y = float.MaxValue;

        GUILayout.Space(6 * _ui);
        GUILayout.Label("Controls", _bold);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game")) NewGame(newSeed: true);
        if (GUILayout.Button("Restart")) { if (_session.IsReplay) LoadReplay(); else NewGame(newSeed: false); }
        if (GUILayout.Button(_paused ? "Resume" : "Pause")) _paused = !_paused;
        if (GUILayout.Button("Step")) { _paused = true; StepOnce(); _board.Sync(); }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Slower")) _speed = Mathf.Max(0, _speed - 1);
        GUILayout.Label($"{Speeds[_speed]:0} actions/s", _label, GUILayout.Width(130 * _ui));
        if (GUILayout.Button("Faster")) _speed = Mathf.Min(Speeds.Length - 1, _speed + 1);
        GUILayout.EndHorizontal();

        GUILayout.Label("Next game (applied by New Game):", _small);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {_players}", _label, GUILayout.Width(110 * _ui));
        if (GUILayout.Button("−")) _players = Mathf.Max(3, _players - 1);
        if (GUILayout.Button("+")) _players = Mathf.Min(6, _players + 1);
        GUILayout.EndHorizontal();
        for (int p = 0; p < _players; p++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(PlaybackSession.Colours[p], _small, GUILayout.Width(70 * _ui));
            if (GUILayout.Button(_seatPolicy[p]))
            {
                _seatPolicy[p] = NextPolicy(_seatPolicy[p]);
                // One person at a time: choosing "human" for this seat makes any other human seat an AI.
                if (_seatPolicy[p] == "human") for (int q = 0; q < _seatPolicy.Length; q++) if (q != p && _seatPolicy[q] == "human") _seatPolicy[q] = "balanced";
            }
            GUILayout.EndHorizontal();
        }
        if (File.Exists(NetworkPath)) _advisorOn = GUILayout.Toggle(_advisorOn, " Neural network advises the human seat", _small);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", _small, GUILayout.Width(150 * _ui));
        _seedText = GUILayout.TextField(_seedText);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Replay file:", _small, GUILayout.Width(90 * _ui));
        _replayPath = GUILayout.TextField(_replayPath);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Load Replay")) LoadReplay();
        if (GUILayout.Button("Save Replay")) SaveReplay();
        GUILayout.EndHorizontal();
        if (_status.Length > 0) GUILayout.Label(_status, _small);
        GUILayout.EndArea();
    }

    /// <summary>The trained network shipped with the viewer (copied by unity/sync_engine).</summary>
    private static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "catan_nn.bin");

    private static string Short(string policy) => policy.StartsWith("nn:") ? "neural net" : policy == "human" ? "you" : policy;

    private static string NextPolicy(string current)
    {
        var list = new System.Collections.Generic.List<string>(PolicyFactory.Known);
        if (File.Exists(NetworkPath)) list.Add("nn");
        list.Add("human");
        var known = list.ToArray();
        int i = Array.IndexOf(known, current);
        return known[(i + 1) % known.Length];
    }
}
