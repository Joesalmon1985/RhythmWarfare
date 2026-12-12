using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CatanOutbreak;
using CatanOutbreak.World;
using Trio;
using UnityEngine;

/// <summary>
/// Watch mode (docs/world/WORLD_V2_DESIGN.md): a three-game match played out on the 3D island. Sources: a saved replay
/// or a live match of AI seats (trained network when installed), which is saved as a replay when it ends. The director
/// chooses what to show; a free camera and a follow camera are a key away. Public information only, with a reveal
/// toggle. All rules stay in the engine: this class steps a TrioSession and draws what the world library derives.
///
/// Keys: Space pause, + / - speed, Right step, Left back, Home start, End finish, Tab director, F free camera,
/// 1-6 follow a player, R reveal, P players panel, S save replay, H help, Esc menu.
/// Free camera: W A S D move, Q E turn, mouse wheel zoom, right mouse drag look.
/// Command line: -game watch [-replay file | -live players] [-seed n] [-replays folder] [-selftest folder]
/// </summary>
public sealed class WatchViewer : MonoBehaviour
{
    private enum CamMode { Director, Free, Follow }

    private TrioSession _session;
    private WorldPlan _plan;
    private WatchTerrain _terrain;
    private WatchObjects _objects;
    private WatchMoments _moments;
    private WorldStory _story;
    private WorldDirector _director;
    private Camera _cam;
    private Light _sun;
    private ViewerStyles _st;
    private string _source = "", _status = "", _replayDir, _testDir, _lastSaved = "";
    private bool _menu = true, _paused, _reveal, _panel = true, _help, _saved;
    private float _speed = 4f, _carry, _flash;
    private CamMode _mode = CamMode.Director;
    private int _follow;
    private Vector3 _camTarget, _targetGoal;
    private float _dist = 900, _distGoal = 900, _pitch = 55, _pitchGoal = 55, _yaw = 30;
    private Shot _shot;
    private int _livePlayers = 4;
    private ulong _seed = 2026121301;
    private string _seedText = "2026121301";
    private List<string> _replays = new List<string>();
    private Vector2 _scroll;
    private Vector3 _lastMouse;
    private readonly Queue<string> _ticker = new Queue<string>();

    private void Start()
    {
        var args = Environment.GetCommandLineArgs();
        string replay = null; int live = 0;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-replay") replay = args[i + 1];
            if (args[i] == "-live" && int.TryParse(args[i + 1], out var lp)) live = Mathf.Clamp(lp, 3, 6);
            if (args[i] == "-seed" && ulong.TryParse(args[i + 1], out var s)) { _seed = s; _seedText = args[i + 1]; }
            if (args[i] == "-replays") _replayDir = args[i + 1];
            if (args[i] == "-selftest") _testDir = args[i + 1];
        }
        if (_replayDir == null) _replayDir = DefaultReplayDir();
        SetupScene();
        _st = new ViewerStyles();
        FindReplays();
        if (_testDir != null) { Directory.CreateDirectory(_testDir); Application.runInBackground = true; StartCoroutine(SelfTest(replay, live)); return; }
        if (replay != null) LoadReplay(replay);
        else if (live > 0) { _livePlayers = live; StartLive(); }
    }

    /// <summary>out/replays when run from the built player (out/player) or the editor; StreamingAssets/replays otherwise.</summary>
    private static string DefaultReplayDir()
    {
        foreach (var d in new[] { Path.Combine(Application.dataPath, "..", "..", "replays"), Path.Combine(Application.dataPath, "..", "..", "..", "out", "replays"), Path.Combine(Application.streamingAssetsPath, "replays") })
            if (Directory.Exists(d)) return Path.GetFullPath(d);
        return Path.Combine(Application.persistentDataPath, "replays");
    }

    private void FindReplays()
    {
        _replays = Directory.Exists(_replayDir)
            ? Directory.GetFiles(_replayDir, "*.replay", SearchOption.AllDirectories).Where(f => IsTrioReplay(f)).OrderBy(f => f).ToList()
            : new List<string>();
    }

    private static bool IsTrioReplay(string f)
    {
        try { using (var r = new StreamReader(f)) return (r.ReadLine() ?? "").StartsWith(TrioReplay.Magic); } catch { return false; }
    }

    private void SetupScene()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = false; _cam.fieldOfView = 50; _cam.cullingMask = ~0;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.62f, 0.76f, 0.88f);
        _cam.nearClipPlane = 0.5f; _cam.farClipPlane = 9000f; _cam.rect = new Rect(0, 0, 1, 1);
        _sun = new GameObject("Sun").AddComponent<Light>();
        _sun.type = LightType.Directional;
        _sun.transform.rotation = Quaternion.Euler(50, -35, 0);
        _sun.color = new Color(1f, 0.95f, 0.85f); _sun.intensity = 0.8f; _sun.shadows = LightShadows.Soft;
        QualitySettings.shadowDistance = 600;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.32f, 0.38f);
        Shader.SetGlobalVector("_WorldAmbient", new Vector4(0.42f, 0.44f, 0.50f, 1));
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = _cam.backgroundColor; RenderSettings.fogStartDistance = 1500; RenderSettings.fogEndDistance = 6000;
    }

    private void OnDestroy()
    {
        Teardown();
        if (_sun != null) Destroy(_sun.gameObject);
        RenderSettings.fog = false;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
    }

    private void Teardown()
    {
        if (_terrain != null) Destroy(_terrain.Root.gameObject);
        if (_objects != null) Destroy(_objects.Root.gameObject);
        if (_moments != null) Destroy(_moments.Root.gameObject);
        _terrain = null; _objects = null; _moments = null;
    }

    // ------------------------------------------------------------------ sources

    private void LoadReplay(string path)
    {
        try
        {
            var rep = TrioReplay.Parse(File.ReadAllText(path));
            Begin(TrioSession.FromReplay(rep), "replay " + Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception e) { _status = "Could not load " + path + ": " + e.Message; _menu = true; }
    }

    private void StartLive()
    {
        var policies = Enumerable.Range(0, _livePlayers).Select(p => TrioViewer.HasNetwork ? TrioViewer.PolicyFor(TrioViewer.Trained, p) : TrioViewer.Tendencies[p % 4]).ToArray();
        var cfg = new TrioConfig { Players = _livePlayers, Seed = _seed }.WithMatchRules(3);
        Begin(new TrioSession(cfg, policies), $"live match, {_livePlayers} players, seed {_seed}" + (TrioViewer.HasNetwork ? ", trained AI" : ", tendency AIs"));
        _saved = false;
    }

    private void Begin(TrioSession session, string source)
    {
        Teardown();
        _session = session; _source = source; _status = ""; _menu = false; _paused = false; _carry = 0; _ticker.Clear();
        var g = session.Game;
        var t0 = Time.realtimeSinceStartup;
        _plan = new WorldPlan(Geography.Default, g.Combined.Map, g.Catan.Board);
        _terrain = new WatchTerrain(_plan, transform);
        _objects = new WatchObjects(_terrain, transform);
        _moments = new WatchMoments(_terrain, _objects, transform);
        _director = new WorldDirector(_plan);
        RebuildStory();
        _shot = _director.Overview();
        _camTarget = _targetGoal = WatchTerrain.V(_shot.Target, 0);
        _dist = _distGoal = (float)_shot.Distance; _pitch = _pitchGoal = (float)_shot.Pitch;
        Debug.Log($"Watch: {source}; island built in {Time.realtimeSinceStartup - t0:0.0} s (terrain {_terrain.BuildSeconds:0.0} s)");
    }

    /// <summary>A story for the session's current position (after a load, rewind or jump): the history replayed, no moments.</summary>
    private void RebuildStory()
    {
        var g = _session.Game;
        var history = WorldHistory.Replay(_session.Config, _session.Actions, _session.Actions.Count);
        _story = new WorldStory(_plan, history);
        _story.Reset(g);
        _moments.Finish();
        SyncView();
    }

    private void SyncView()
    {
        _objects.Reveal = _reveal; _moments.Reveal = _reveal;
        _objects.Sync(_story.Objects.Values.ToList(), _session.Game);
        _moments.SyncStashes(_story.Goods);
    }

    // ------------------------------------------------------------------ playing

    private void Update()
    {
        if (_session == null || _menu) { Keys(); return; }
        Keys();
        if (!_paused && !_session.IsOver)
        {
            _carry += Time.deltaTime * _speed;
            int steps = 0;
            var all = new List<Moment>();
            while (_carry >= 1 && steps < 40 && !_session.IsOver)
            {
                _carry -= 1; steps++;
                if (!_session.Step()) { _paused = true; break; }
                all.AddRange(_story.Step(_session.Game));
            }
            if (steps > 0) AfterSteps(all, steps);
            if (_carry > 3) _carry = 0;   // never fall far behind
        }
        if (_session.IsOver && !_session.IsReplay && !_saved) { SaveReplay(); _saved = true; }
        _moments.Update(Time.time);
        MoveCamera();
        if (_flash > 0) { _flash -= Time.deltaTime; _cam.backgroundColor = Color.Lerp(new Color(0.62f, 0.76f, 0.88f), new Color(1f, 0.92f, 0.70f), Mathf.Clamp01(_flash)); }
    }

    private void AfterSteps(List<Moment> moments, int steps)
    {
        SyncView();
        float pace = 1f / Mathf.Max(0.25f, _speed) * Mathf.Max(1, steps);
        _moments.Play(moments, Time.time, Mathf.Min(3f, pace * 1.6f));
        _shot = _director.Direct(moments, Time.time);
        foreach (var m in moments)
        {
            if (m.Kind == MomentKind.Reset || m.Kind == MomentKind.EraDawn || m.Kind == MomentKind.Cleansing) _flash = 1.5f;
            int pr = WorldDirector.Priority(m);
            if (pr >= 50) Tick(Describe(m));
        }
    }

    private void StepOnce()
    {
        if (_session.IsOver) return;
        if (_session.Step()) AfterSteps(_story.Step(_session.Game), 1);
    }

    private void Back(int count)
    {
        int n = Math.Max(0, _session.Actions.Count - count);
        _session.Rewind(n);
        RebuildStory();
    }

    private void ToEnd()
    {
        int guard = 0;
        while (!_session.IsOver && guard++ < 200000) if (!_session.Step()) break;
        RebuildStory();
    }

    private void SaveReplay()
    {
        try
        {
            var dir = Path.Combine(_replayDir, "live");
            Directory.CreateDirectory(dir);
            var g = _session.Game;
            var path = Path.Combine(dir, $"live_{DateTime.Now:yyyyMMdd_HHmmss}_{g.N}p_seed{_session.Config.Seed}.replay");
            File.WriteAllText(path, _session.ToReplay().ToText());
            _lastSaved = path; Tick("replay saved: " + Path.GetFileName(path));
        }
        catch (Exception e) { _status = "Could not save the replay: " + e.Message; }
    }

    private void Tick(string s)
    {
        _ticker.Enqueue(s);
        while (_ticker.Count > 6) _ticker.Dequeue();
    }

    private static string Describe(Moment m)
    {
        string who = m.Player >= 0 ? $"P{m.Player + 1} " : "";
        switch (m.Kind)
        {
            case MomentKind.Construct: return who + "builds a " + (m.Text ?? "").ToLowerInvariant();
            case MomentKind.MilitaryClash: return $"P{m.Player + 1} and P{m.ToPlayer + 1} clash" + (m.Variant > 0 ? $": P{m.Player + 1} wins" : ": a draw");
            case MomentKind.OutbreakBurst: return "an outbreak spills along every trail";
            case MomentKind.InvasionWave: return "a great wave of demons strikes";
            case MomentKind.CureRitual: return who + "finds a cure";
            case MomentKind.Cleansing: return "a strain is eradicated";
            case MomentKind.EraDawn: return $"Cradle era {m.Variant} dawns";
            case MomentKind.Reset: return $"CATAN game {m.Variant} begins: roads and lost buildings fall to ruin";
            case MomentKind.Breakthrough: return who + "makes a science breakthrough";
            case MomentKind.Teleport: return who + "is carried by a rite";
            default: return who + m.Kind;
        }
    }

    // ------------------------------------------------------------------ camera

    private void MoveCamera()
    {
        float dt = Time.deltaTime;
        if (_mode == CamMode.Director)
        {
            _targetGoal = WatchTerrain.V(_shot.Target, _terrain.HeightAt(_shot.Target));
            _distGoal = (float)_shot.Distance; _pitchGoal = (float)_shot.Pitch;
            _yaw += dt * 4f;   // a slow turn around the subject
        }
        else if (_mode == CamMode.Follow)
        {
            var tr = _objects.Get("shaman p" + _follow);
            if (tr != null) _targetGoal = tr.position;
        }
        if (_mode != CamMode.Director)
        {
            var fwd = Quaternion.Euler(0, _yaw, 0) * Vector3.forward; var right = Quaternion.Euler(0, _yaw, 0) * Vector3.right;
            float pan = _distGoal * 0.8f * dt;
            if (_mode == CamMode.Free)
            {
                if (Input.GetKey(KeyCode.W)) _targetGoal += fwd * pan;
                if (Input.GetKey(KeyCode.S) && !Input.GetKey(KeyCode.LeftControl)) _targetGoal -= fwd * pan;
                if (Input.GetKey(KeyCode.D)) _targetGoal += right * pan;
                if (Input.GetKey(KeyCode.A)) _targetGoal -= right * pan;
            }
            if (Input.GetKey(KeyCode.Q)) _yaw -= 60 * dt;
            if (Input.GetKey(KeyCode.E)) _yaw += 60 * dt;
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f) _distGoal = Mathf.Clamp(_distGoal * Mathf.Pow(0.88f, wheel), 25, 4000);
            if (Input.GetMouseButton(1))
            {
                var d = Input.mousePosition - _lastMouse;
                _yaw += d.x * 0.25f; _pitchGoal = Mathf.Clamp(_pitchGoal - d.y * 0.2f, 12, 88);
            }
            if (_mode == CamMode.Free) _targetGoal.y = _terrain.HeightAt(new P2(_targetGoal.x, _targetGoal.z));
        }
        _lastMouse = Input.mousePosition;
        float k = 1 - Mathf.Exp(-dt * 2.2f);
        _camTarget = Vector3.Lerp(_camTarget, _targetGoal, k);
        _dist = Mathf.Lerp(_dist, _distGoal, k); _pitch = Mathf.Lerp(_pitch, _pitchGoal, k);
        var rot = Quaternion.Euler(_pitch, _yaw, 0);
        var pos = _camTarget - rot * Vector3.forward * _dist;
        float floor = _terrain.HeightAt(new P2(pos.x, pos.z)) + 6;
        if (pos.y < floor) pos.y = floor;
        _cam.transform.position = pos;
        _cam.transform.LookAt(_camTarget);
    }

    private void Keys()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { _menu = !_menu || _session == null; FindReplays(); }
        if (_session == null || _menu) return;
        if (Input.GetKeyDown(KeyCode.Space)) _paused = !_paused;
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) _speed = Mathf.Min(200, _speed * 2);
        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) _speed = Mathf.Max(0.25f, _speed / 2);
        if (Input.GetKeyDown(KeyCode.RightArrow)) { _paused = true; StepOnce(); }
        if (Input.GetKeyDown(KeyCode.LeftArrow)) { _paused = true; Back(1); }
        if (Input.GetKeyDown(KeyCode.Home)) { _paused = true; Back(_session.Actions.Count); }
        if (Input.GetKeyDown(KeyCode.End)) { _paused = true; ToEnd(); }
        if (Input.GetKeyDown(KeyCode.Tab)) _mode = CamMode.Director;
        if (Input.GetKeyDown(KeyCode.F)) _mode = CamMode.Free;
        for (int p = 0; p < _session.Game.N; p++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + p)) { _mode = CamMode.Follow; _follow = p; _distGoal = 120; _pitchGoal = 40; }
        if (Input.GetKeyDown(KeyCode.R)) { _reveal = !_reveal; SyncView(); }
        if (Input.GetKeyDown(KeyCode.P)) _panel = !_panel;
        if (Input.GetKeyDown(KeyCode.H)) _help = !_help;
        if (Input.GetKeyDown(KeyCode.S) && _mode != CamMode.Free) SaveReplay();
        if (Input.GetKeyDown(KeyCode.S) && Input.GetKey(KeyCode.LeftControl)) SaveReplay();
    }

    // ------------------------------------------------------------------ screen

    private void OnGUI()
    {
        _st.Ensure();
        float ui = _st.Ui;
        if (_menu || _session == null) { Menu(ui); return; }
        var g = _session.Game;
        GUILayout.BeginArea(new Rect(10 * ui, 10 * ui, 560 * ui, 140 * ui), _st.Box);
        GUILayout.Label("Watch: the three games on one island", _st.Bold);
        GUILayout.Label($"{_source}", _st.Small);
        string where = _session.IsReplay ? $"{_session.Actions.Count}/{_session.ReplayLength}" : $"{_session.Actions.Count}";
        GUILayout.Label($"action {where}  ·  speed {_speed:0.##}/s{(_paused ? "  ·  paused" : "")}  ·  camera: {(_mode == CamMode.Follow ? "follow P" + (_follow + 1) : _mode.ToString().ToLowerInvariant())}  ·  {(_reveal ? "REVEALED (hidden cards shown)" : "public view")}", _st.Small);
        GUILayout.Label($"CATAN game {g.CatanGamesStarted}  ·  Cradle era {(g.Cradle.IsOver ? "complete" : g.Cradle.Era.ToString())}  ·  outbreaks {g.Outbreak.Outbreaks}  ·  cures {g.Outbreak.CuredCount}/4" + (g.IsOver ? "  ·  " + g.ResultText : ""), _st.Small);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(_paused ? "Play" : "Pause")) _paused = !_paused;
        if (GUILayout.Button("Back")) { _paused = true; Back(1); }
        if (GUILayout.Button("Step")) { _paused = true; StepOnce(); }
        if (GUILayout.Button("−")) _speed = Mathf.Max(0.25f, _speed / 2);
        if (GUILayout.Button("+")) _speed = Mathf.Min(200, _speed * 2);
        if (GUILayout.Button(_reveal ? "Hide" : "Reveal")) { _reveal = !_reveal; SyncView(); }
        if (GUILayout.Button("Menu")) { _menu = true; FindReplays(); }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

        if (_shot.Caption != null && _mode == CamMode.Director)
            GUI.Label(new Rect(Screen.width / 2 - 300 * ui, Screen.height - 60 * ui, 600 * ui, 40 * ui), _shot.Caption, _st.Title);
        GUILayout.BeginArea(new Rect(10 * ui, Screen.height - 150 * ui, 560 * ui, 140 * ui));
        foreach (var t in _ticker) GUILayout.Label(t, _st.Small);
        GUILayout.EndArea();

        if (_panel)
        {
            float w = 470 * ui;
            GUILayout.BeginArea(new Rect(Screen.width - w - 10 * ui, 10 * ui, w, Screen.height - 20 * ui), _st.Box);
            for (int p = 0; p < g.N; p++)
            {
                var old = GUI.contentColor;
                GUI.contentColor = Color.Lerp(WatchTerrain.PlayerColour[p], Color.white, 0.35f);
                GUILayout.Label($"P{p + 1}  {Short(_session.Policies[p])}", _st.Bold);
                GUI.contentColor = old;
                foreach (var line in WorldHud.Lines(g, p, _reveal)) GUILayout.Label(line, _st.Tiny);
                GUILayout.Space(4 * ui);
            }
            GUILayout.EndArea();
        }
        if (_help)
            GUI.Label(new Rect(10 * ui, 160 * ui, 560 * ui, 220 * ui),
                "Space pause · + / − speed · → step · ← back · Home start · End finish\nTab director · F free camera (W A S D, Q E, wheel, right drag) · 1-6 follow a player\nR reveal hidden cards · P players panel · S save replay · Esc menu", _st.Box);
        if (_status.Length > 0) GUI.Label(new Rect(10 * ui, 380 * ui, 700 * ui, 40 * ui), _status, _st.Small);
    }

    private static string Short(string policy)
    {
        if (policy.StartsWith("nn:")) { int at = policy.LastIndexOf('@'); return "trained AI" + (at > 0 ? " (" + policy.Substring(at + 1) + ")" : ""); }
        return policy;
    }

    private void Menu(float ui)
    {
        float w = 760 * ui, h = 560 * ui;
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), _st.Box);
        GUILayout.Label("Watch: CATAN, Outbreak and Cradle on one 3D island", _st.Title);
        GUILayout.Label("The director follows the most important happenings; F for a free camera, 1-6 to follow a player. Public information only, R to reveal hidden cards.", _st.Small);
        GUILayout.Space(8 * ui);
        GUILayout.Label("Live AI match" + (TrioViewer.HasNetwork ? " (trained network in every seat)" : " (tendency AIs)") + " – saved as a replay when it ends", _st.Bold);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Players", _st.Small, GUILayout.Width(70 * ui));
        if (GUILayout.Button("−", GUILayout.Width(36 * ui))) _livePlayers = Math.Max(3, _livePlayers - 1);
        GUILayout.Label(_livePlayers.ToString(), _st.Bold, GUILayout.Width(30 * ui));
        if (GUILayout.Button("+", GUILayout.Width(36 * ui))) _livePlayers = Math.Min(6, _livePlayers + 1);
        GUILayout.Label("Seed", _st.Small, GUILayout.Width(50 * ui));
        _seedText = GUILayout.TextField(_seedText, GUILayout.Width(150 * ui));
        if (GUILayout.Button("Start live match", GUILayout.Height(34 * ui)))
        {
            _seed = ulong.TryParse(_seedText, out var s) ? s : (ulong)DateTime.Now.Ticks;
            StartLive();
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.Label($"Replays in {_replayDir}", _st.Bold);
        _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(300 * ui));
        foreach (var f in _replays)
            if (GUILayout.Button(f.Substring(Math.Min(f.Length, _replayDir.Length)).TrimStart('/', '\\'), _st.Small)) LoadReplay(f);
        if (_replays.Count == 0) GUILayout.Label("(none found: run out/replays/trio_v4_2026-12-12/make.sh, or start with -replays <folder>)", _st.Small);
        GUILayout.EndScrollView();
        GUILayout.BeginHorizontal();
        if (_session != null && GUILayout.Button("Back to the match")) _menu = false;
        if (GUILayout.Button("Play mode (three boards)")) GameSwitch.Show(GameSwitch.Trio);
        GUILayout.EndHorizontal();
        if (_status.Length > 0) GUILayout.Label(_status, _st.Small);
        GUILayout.EndArea();
    }

    // ------------------------------------------------------------------ self-test

    /// <summary>
    /// Plays a replay (or a live match) to the end, checking at sampled steps that the view shows exactly the objects
    /// the world library derives (every demon a cube, every Cradle card a building), and saves director shots.
    /// Writes report.txt ending in "WATCH SELFTEST PASS" or "FAIL".
    /// </summary>
    private System.Collections.IEnumerator SelfTest(string replay, int live)
    {
        var report = new StringBuilder();
        bool ok = true;
        void Check(bool c, string what) { if (!c) { ok = false; report.AppendLine("FAIL " + what); } }
        yield return null;
        if (replay == null && live == 0) replay = _replays.FirstOrDefault();
        if (replay != null) LoadReplay(replay); else { _livePlayers = live; StartLive(); }
        if (_session == null) { File.WriteAllText(Path.Combine(_testDir, "report.txt"), "no source\nWATCH SELFTEST FAIL\n"); Application.Quit(1); yield break; }
        report.AppendLine("source: " + _source);
        _paused = true;
        int total = _session.IsReplay ? _session.ReplayLength : 4000;
        int shots = 0, checks = 0;
        var marks = new[] { 0, total / 4, total / 2, 3 * total / 4, total - 1 };
        ScreenCapture.CaptureScreenshot(Path.Combine(_testDir, $"watch_{shots++:00}_overview.png"));
        yield return new WaitForSeconds(1.5f);
        for (int i = 0; i < total && !_session.IsOver; i++)
        {
            if (!_session.Step()) break;
            var ms = _story.Step(_session.Game);
            AfterSteps(ms, 1);
            if (i % 250 == 0 || marks.Contains(i))
            {
                var g = _session.Game;
                var expect = TrioPieces.From(g, _plan, _story.History);
                Check(expect.Count == _objects.Count, $"step {i}: view shows {_objects.Count} objects, the world {expect.Count}");
                int cubes = 0; for (int c = 0; c < 48; c++) cubes += g.Outbreak.CubesOn(c);
                Check(_objects.Shown.Count(o => o.Kind == ObjectKind.Demon) == cubes, $"step {i}: demons != cubes");
                int cards = 0; for (int p = 0; p < g.N; p++) if (_story.History.Anchor[p] >= 0) cards += g.Cradle.Cities[p].Built.Count;
                Check(_objects.Shown.Count(o => o.Kind == ObjectKind.CradleBuilding) == cards, $"step {i}: Cradle buildings != cards built");
                checks++;
            }
            if (marks.Contains(i))
            {
                for (int f = 0; f < 90; f++) { _moments.Update(Time.time); MoveCamera(); yield return null; }
                ScreenCapture.CaptureScreenshot(Path.Combine(_testDir, $"watch_{shots++:00}_step{i}.png"));
                yield return new WaitForSeconds(0.5f);
            }
            if (i % 50 == 0) yield return null;
        }
        // rewind and jump: the rebuilt world equals the world reached step by step
        int n = _session.Actions.Count;
        var before = string.Join("|", _objects.Shown.Select(o => o.ToString()).OrderBy(x => x));
        Back(n / 2); ToEnd();
        var after = string.Join("|", _objects.Shown.Select(o => o.ToString()).OrderBy(x => x));
        Check(before == after || !_session.IsReplay, "rewind and jump to the end gives a different world");
        report.AppendLine($"steps {n}, checks {checks}, screenshots {shots}, objects at the end {_objects.Count}");
        report.AppendLine(ok ? "WATCH SELFTEST PASS" : "WATCH SELFTEST FAIL");
        File.WriteAllText(Path.Combine(_testDir, "report.txt"), report.ToString());
        yield return new WaitForSeconds(1f);
        Application.Quit(ok ? 0 : 1);
    }
}
