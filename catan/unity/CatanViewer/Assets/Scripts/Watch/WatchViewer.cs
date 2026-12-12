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
/// A faction in the world (play mode 4, <see cref="TrioGuide"/>): one seat is yours; the adviser (the trained network)
/// plays its routine decisions, and now and then, when a decision matters, the world waits while you choose: the options
/// stand as numbered beams of light where they would happen, with the adviser's pick in gold.
///
/// Keys: Space pause, + / - speed, Right step, Left back, Home start, End finish (a faction: on to the next question),
/// Tab director, F free camera, 1-6 follow a player (a faction with a question open: 1-3 answer, Enter the adviser's
/// pick), R reveal, P players panel, S save replay, H help, Esc menu.
/// Free camera: W A S D move, Q E turn, mouse wheel zoom, right mouse drag look.
/// Command line: -game watch [-replay file | -live players | -faction players [-seat n] [-questions rare|some|often]]
/// [-seed n] [-replays folder] [-selftest folder]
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
    // a faction in the world
    private TrioGuide _guide;
    private WatchChoice _choice;
    private int _seat, _factionPlayers = 4;
    private GuideFrequency _questions = GuideFrequency.Some;
    private float _focusUntil;
    private Vector3 _focus;
    private float _focusDist;
    /// <summary>Set before switching to the watch viewer to open the faction section first (start screens).</summary>
    public static bool OpenAsFaction;

    private void Start()
    {
        var args = Environment.GetCommandLineArgs();
        string replay = null; int live = 0, faction = 0;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-replay") replay = args[i + 1];
            if (args[i] == "-live" && int.TryParse(args[i + 1], out var lp)) live = Mathf.Clamp(lp, 3, 6);
            if (args[i] == "-seed" && ulong.TryParse(args[i + 1], out var s)) { _seed = s; _seedText = args[i + 1]; }
            if (args[i] == "-replays") _replayDir = args[i + 1];
            if (args[i] == "-selftest") _testDir = args[i + 1];
            if (args[i] == "-faction" && int.TryParse(args[i + 1], out var fp)) faction = Mathf.Clamp(fp, 3, 6);
            if (args[i] == "-seat" && int.TryParse(args[i + 1], out var sp)) _seat = Mathf.Max(0, sp - 1);
            if (args[i] == "-questions" && Enum.TryParse(args[i + 1], true, out GuideFrequency qf)) _questions = qf;
        }
        if (_replayDir == null) _replayDir = DefaultReplayDir();
        SetupScene();
        _st = new ViewerStyles();
        FindReplays();
        if (_testDir != null)
        {
            Directory.CreateDirectory(_testDir); Application.runInBackground = true;
            if (faction > 0) { _factionPlayers = faction; StartCoroutine(FactionSelfTest()); }
            else StartCoroutine(SelfTest(replay, live));
            return;
        }
        if (replay != null) LoadReplay(replay);
        else if (live > 0) { _livePlayers = live; StartLive(); }
        else if (faction > 0) { _factionPlayers = faction; StartFaction(); }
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
        if (_choice != null) { _choice.Clear(); Destroy(_choice.Root.gameObject); }
        _terrain = null; _objects = null; _moments = null; _choice = null; _guide = null;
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

    /// <summary>Play mode 4: seat <see cref="_seat"/> is yours, the others are AI seats; the adviser plays your routine decisions.</summary>
    private void StartFaction()
    {
        int n = _factionPlayers; _seat = Mathf.Clamp(_seat, 0, n - 1);
        var policies = Enumerable.Range(0, n).Select(p => p == _seat ? TrioSession.Human : TrioViewer.HasNetwork ? TrioViewer.PolicyFor(TrioViewer.Trained, p) : TrioViewer.Tendencies[p % 4]).ToArray();
        var cfg = new TrioConfig { Players = n, Seed = _seed }.WithMatchRules(3);
        Begin(new TrioSession(cfg, policies), $"you lead P{_seat + 1} among {n} factions, seed {_seed}");
        string adviser = TrioViewer.HasNetwork ? TrioViewer.PolicyFor(TrioViewer.Trained, _seat) : "pragmatic";
        _guide = new TrioGuide(_session, _seat, adviser) { Frequency = _questions };
        _mode = CamMode.Free; _speed = 4; _saved = false;
        Tick($"You lead P{_seat + 1}. {(TrioViewer.HasNetwork ? "The trained AI" : "The pragmatic AI")} handles routine decisions; you are asked when it matters.");
    }

    /// <summary>One step of the match: an AI seat's decision, a replay action, or (a faction) the adviser's routine
    /// decision for you. False when a question waits for you, a person must act, or the match is over.</summary>
    private bool Advance1()
    {
        if (_guide != null && _session.WaitingForHuman)
        {
            if (_guide.Pending != null) return false;
            if (_guide.Advance()) return true;
            if (_guide.Pending != null) ShowChoice();
            return false;
        }
        return _session.Step();
    }

    private void ShowChoice()
    {
        var c = _guide.Pending; var g = _session.Game;
        var places = c.Options.Select(o => WorldChoices.Place(_story, g, _seat, o.Action)).ToList();
        _choice.Show(c, places, _seat);
        var (centre, spread) = WorldChoices.Frame(places);
        _focus = WatchTerrain.V(centre, _terrain.HeightAt(centre));
        _focusDist = Mathf.Clamp((float)spread * 2.8f + 70f, 70f, 1100f);
        _focusUntil = Time.time + 2.5f;
        Tick("Your decision: " + c.Question);
    }

    private void Answer(int option)
    {
        if (_guide?.Pending == null) return;
        if (!_guide.Answer(option)) { _status = "That choice is no longer possible."; return; }
        _choice.Clear(); _focusUntil = 0;
        AfterSteps(_story.Step(_session.Game), 1);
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
        _choice = new WatchChoice(_terrain, transform);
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
                if (!Advance1()) { if (_guide?.Pending == null) _paused = true; break; }
                all.AddRange(_story.Step(_session.Game));
            }
            if (steps > 0) AfterSteps(all, steps);
            if (_carry > 3) _carry = 0;   // never fall far behind
        }
        if (_session.IsOver && !_session.IsReplay && !_saved) { SaveReplay(); _saved = true; }
        _moments.Update(Time.time);
        if (_choice != null) _choice.Update(_cam, Time.time);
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
        if (Advance1()) AfterSteps(_story.Step(_session.Game), 1);
    }

    private void Back(int count)
    {
        int n = Math.Max(0, _session.Actions.Count - count);
        _session.Rewind(n);
        _choice?.Clear();
        _guide?.Reset();
        RebuildStory();
    }

    private void ToEnd()
    {
        int guard = 0;
        while (!_session.IsOver && guard++ < 200000) if (!Advance1()) break;
        RebuildStory();
        if (_guide?.Pending != null) ShowChoice();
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
        bool focus = _guide?.Pending != null && (_mode == CamMode.Director || Time.time < _focusUntil);
        if (focus) { _targetGoal = _focus; _distGoal = _focusDist; _pitchGoal = 52; }
        else if (_mode == CamMode.Director)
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
        bool asking = _guide?.Pending != null;
        if (asking)
        {
            for (int k = 0; k < _guide.Pending.Options.Count; k++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k)) { Answer(k); return; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { Answer(0); return; }
        }
        if (Input.GetKeyDown(KeyCode.Space)) _paused = !_paused;
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) _speed = Mathf.Min(200, _speed * 2);
        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) _speed = Mathf.Max(0.25f, _speed / 2);
        if (Input.GetKeyDown(KeyCode.RightArrow)) { _paused = true; StepOnce(); }
        if (Input.GetKeyDown(KeyCode.LeftArrow)) { _paused = true; Back(1); }
        if (Input.GetKeyDown(KeyCode.Home)) { _paused = true; Back(_session.Actions.Count); }
        if (Input.GetKeyDown(KeyCode.End)) { _paused = true; ToEnd(); }
        if (Input.GetKeyDown(KeyCode.Tab)) _mode = CamMode.Director;
        if (Input.GetKeyDown(KeyCode.F)) _mode = CamMode.Free;
        for (int p = 0; p < _session.Game.N && !asking; p++)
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
        GUILayout.BeginArea(new Rect(10 * ui, 10 * ui, 560 * ui, (_guide != null ? 162 : 140) * ui), _st.Box);
        GUILayout.Label(_guide != null ? $"Your faction: P{_seat + 1}" : "Watch: the three games on one island", _st.Bold);
        GUILayout.Label($"{_source}", _st.Small);
        if (_guide != null)
            GUILayout.Label($"questions {_guide.Offered} ({_guide.Frequency.ToString().ToLowerInvariant()})  ·  your own answers {_guide.AnsweredOwn}  ·  decisions the adviser made for you {_guide.AutoPlayed}", _st.Small);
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

        if (_guide?.Pending != null) DrawChoice(ui);
        else if (_shot.Caption != null && _mode == CamMode.Director)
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
                bool mine = _guide != null && p == _seat;
                GUILayout.Label($"P{p + 1}  {(mine ? "you (the adviser: " + Short(_guide.AdviserName) + ")" : Short(_session.Policies[p]))}", _st.Bold);
                GUI.contentColor = old;
                foreach (var line in WorldHud.Lines(g, p, _reveal || mine)) GUILayout.Label(line, _st.Tiny);
                GUILayout.Space(4 * ui);
            }
            GUILayout.EndArea();
        }
        if (_help)
            GUI.Label(new Rect(10 * ui, 160 * ui, 560 * ui, 220 * ui),
                "Space pause · + / − speed · → step · ← back · Home start · End finish (a faction: the next question)\nTab director · F free camera (W A S D, Q E, wheel, right drag) · 1-6 follow a player\nA question: 1-3 choose · Enter the adviser's pick\nR reveal hidden cards · P players panel · S save replay · Esc menu", _st.Box);
        if (_status.Length > 0) GUI.Label(new Rect(10 * ui, 380 * ui, 700 * ui, 40 * ui), _status, _st.Small);
    }

    private void DrawChoice(float ui)
    {
        var c = _guide.Pending;
        float w = 760 * ui, h = (118 + 46 * c.Options.Count) * ui;
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, Screen.height - h - 12 * ui, w, h), _st.Box);
        GUILayout.Label(c.Question, _st.Title);
        GUILayout.Label("The world waits for you. The options stand as numbered beams of light where they would happen." +
                        (double.IsNaN(c.Survival) ? "" : $"  The adviser rates the team's survival at {Math.Max(0, Math.Min(1, c.Survival)) * 100:0}%."), _st.Tiny);
        for (int i = 0; i < c.Options.Count; i++)
        {
            var o = c.Options[i];
            string tag = i == 0 ? "★ adviser's pick" : "";
            string pct = o.P > 0 ? $"{o.P * 100:0}%" : "";
            if (GUILayout.Button($"{i + 1}   {o.Text}      {pct}  {tag}", GUILayout.Height(40 * ui))) Answer(i);
        }
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Let the adviser decide (Enter)")) Answer(0);
        GUILayout.Label("Questions:", _st.Small, GUILayout.Width(90 * ui));
        int q = GUILayout.Toolbar((int)_guide.Frequency, new[] { "Rare", "Some", "Often" });
        if (q != (int)_guide.Frequency) { _guide.Frequency = (GuideFrequency)q; _questions = _guide.Frequency; }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    private static string Short(string policy)
    {
        if (policy.StartsWith("nn:")) { int at = policy.LastIndexOf('@'); return "trained AI" + (at > 0 ? " (" + policy.Substring(at + 1) + ")" : ""); }
        return policy;
    }

    private void Menu(float ui)
    {
        float w = 820 * ui, h = 640 * ui;
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), _st.Box);
        GUILayout.Label(OpenAsFaction ? "Play in the world: CATAN, Outbreak and Cradle on one 3D island" : "Watch: CATAN, Outbreak and Cradle on one 3D island", _st.Title);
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
        GUILayout.Label("Play a faction in the world: the AI runs your faction and asks you when a decision matters", _st.Bold);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Factions", _st.Small, GUILayout.Width(70 * ui));
        if (GUILayout.Button("−", GUILayout.Width(36 * ui))) _factionPlayers = Math.Max(3, _factionPlayers - 1);
        GUILayout.Label(_factionPlayers.ToString(), _st.Bold, GUILayout.Width(30 * ui));
        if (GUILayout.Button("+", GUILayout.Width(36 * ui))) _factionPlayers = Math.Min(6, _factionPlayers + 1);
        _seat = Math.Min(_seat, _factionPlayers - 1);
        var oldCol = GUI.contentColor; GUI.contentColor = Color.Lerp(WatchTerrain.PlayerColour[_seat], Color.white, 0.3f);
        if (GUILayout.Button($"You: P{_seat + 1}", GUILayout.Width(90 * ui))) _seat = (_seat + 1) % _factionPlayers;
        GUI.contentColor = oldCol;
        GUILayout.Label("Questions", _st.Small, GUILayout.Width(80 * ui));
        _questions = (GuideFrequency)GUILayout.Toolbar((int)_questions, new[] { "Rare", "Some", "Often" }, GUILayout.Width(210 * ui));
        if (GUILayout.Button("Play", GUILayout.Height(34 * ui)))
        {
            _seed = ulong.TryParse(_seedText, out var s2) ? s2 : (ulong)DateTime.Now.Ticks;
            StartFaction();
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.Label($"Replays in {_replayDir}", _st.Bold);
        _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(240 * ui));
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
    /// Plays a faction match to the end: at each question the markers must match the options, the first three are
    /// photographed once the camera arrives, and answers alternate between the adviser's pick and the last option.
    /// Writes report.txt ending in "FACTION SELFTEST PASS" or "FAIL".
    /// </summary>
    private System.Collections.IEnumerator FactionSelfTest()
    {
        var report = new StringBuilder();
        bool ok = true;
        void Check(bool c, string what) { if (!c) { ok = false; report.AppendLine("FAIL " + what); } }
        yield return null;
        StartFaction();
        report.AppendLine("source: " + _source + "; adviser " + _guide.AdviserName);
        _paused = true;
        int shots = 0, questions = 0, guard = 0;
        ScreenCapture.CaptureScreenshot(Path.Combine(_testDir, $"faction_{shots++:00}_start.png"));
        yield return new WaitForSeconds(1f);
        while (!_session.IsOver && guard++ < 200000)
        {
            if (Advance1()) { AfterSteps(_story.Step(_session.Game), 1); if (guard % 40 == 0) yield return null; continue; }
            if (_guide.Pending == null) { Check(_session.IsOver, "stopped with no question at action " + _session.Actions.Count); break; }
            var c = _guide.Pending;
            Check(_choice.Count == c.Options.Count, $"question {questions}: {_choice.Count} markers for {c.Options.Count} options");
            if (shots < 4)
            {
                for (int f = 0; f < 120; f++) { _moments.Update(Time.time); _choice.Update(_cam, Time.time); MoveCamera(); yield return null; }
                ScreenCapture.CaptureScreenshot(Path.Combine(_testDir, $"faction_{shots++:00}_{c.Topic}.png"));
                yield return new WaitForSeconds(0.5f);
            }
            report.AppendLine($"question {questions} at action {_session.Actions.Count}: {c.Topic} – {string.Join(" | ", c.Options.Select(o => $"{o.Text} {o.P * 100:0}%"))}");
            Answer(questions % 2 == 0 ? 0 : c.Options.Count - 1);
            Check(_choice.Count == 0, "markers stay after an answer");
            questions++;
        }
        Check(_session.Game.IsOver, "the match did not end");
        Check(questions > 0, "no question was asked");
        var expect = TrioPieces.From(_session.Game, _plan, _story.History);
        Check(expect.Count == _objects.Count, $"view shows {_objects.Count} objects, the world {expect.Count}");
        report.AppendLine($"actions {_session.Actions.Count}, questions {questions}, own answers {_guide.AnsweredOwn}, adviser's decisions {_guide.AutoPlayed}; {_session.Game.ResultText}");
        report.AppendLine(ok ? "FACTION SELFTEST PASS" : "FACTION SELFTEST FAIL");
        File.WriteAllText(Path.Combine(_testDir, "report.txt"), report.ToString());
        yield return new WaitForSeconds(1f);
        Application.Quit(ok ? 0 : 1);
    }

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
