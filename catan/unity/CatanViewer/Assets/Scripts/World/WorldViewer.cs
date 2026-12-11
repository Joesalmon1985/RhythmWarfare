using System;
using System.IO;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using UnityEngine;

/// <summary>
/// The 3D world viewer (docs/world/WORLD_DESIGN.md): a CATAN + Outbreak game as one walkable prehistoric world.
/// W1: the geography (cities, their camps and the resource patches they gather from, trails and spirit routes).
/// W2: a game between AI seats plays in it (play / pause / step / speed) and its pieces are drawn from the current
/// state by WorldPiecesView: camps and villages, trails, the cave bear, shamans, spirits, stone circles, shrines,
/// totems and cure stones; the sky darkens as outbreaks and the spread rate rise.
/// W3: each action is animated from the action history (WorldAnimation): shamans walk the spirit routes, buildings
/// rise, spirits come down, burst from outbreaks and dissolve when banished. Animations never change the game, are
/// sped up to fit the play speed, can be switched off (N) and are skipped by Back (B), which rewinds one action.
/// W4: goods lie in stashes at the camps that gathered them (WorldGoods ledger, equal to every hand) and porters carry
/// them to where they are used or traded (WorldGoodsView).
/// A spectator walks the ground (WASD, right mouse to look, Shift to run), M toggles the overview, Tab steps through
/// the cities. All rules stay in the engine: this class only calls CombinedSession.Step and reads the game.
/// Command line: -game world [-players 3-6] [-seed N] [-worldshots folder] (geography screenshots, then quit)
/// [-selftest folder] (plays full games checking every piece against the engine after every action, every animation
/// against the un-animated picture, and Back against the recorded states, then quits).
/// </summary>
public sealed class WorldViewer : MonoBehaviour
{
    private Camera _cam;
    private ViewerStyles _st;
    private WorldBuilder _world;
    private CombinedGame _game;
    private CombinedSession _session;
    private WorldPiecesView _pieces;
    private WorldGoodsView _goods;
    private int _synced = -1, _logSeen;
    private bool _animate = true;
    private bool _paused;
    private int _speed = 2;
    private float _carry;
    public static readonly float[] Speeds = { 1, 3, 8, 25, 80, 100000 };
    public static readonly string[] SpeedNames = { "1/s", "3/s", "8/s", "25/s", "80/s", "max" };
    private static readonly string[] AiSeats = { "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic", "opportunistic" };
    private static readonly Color ClearSky = new Color(0.62f, 0.76f, 0.88f), StormSky = new Color(0.33f, 0.35f, 0.42f);
    private int _players = 4;
    private ulong _seed = 1;
    private string _seedText = "1";
    private bool _overview, _help = true;
    private int _cityIndex;
    private float _yaw, _pitch, _eye = 1.7f;
    private Vector3 _walkPos;
    private Light _sun;
    private static readonly Network Net = Network.World;

    // Screenshot run (-worldshots).
    private string _shotDir;
    private int _shotStep = -1, _shotWait;
    private string _report = "";

    private void Start()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-players" && int.TryParse(args[i + 1], out var p)) _players = Mathf.Clamp(p, 3, 6);
            if (args[i] == "-seed" && ulong.TryParse(args[i + 1], out var s)) { _seed = s; _seedText = args[i + 1]; }
            if (args[i] == "-worldshots") _shotDir = args[i + 1];
            if (args[i] == "-selftest") _testDir = args[i + 1];
        }
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = false;
        _cam.fieldOfView = 60;
        _cam.cullingMask = ~0;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.62f, 0.76f, 0.88f);
        _cam.nearClipPlane = 0.2f; _cam.farClipPlane = 6000f;
        _cam.rect = new Rect(0, 0, 1, 1);
        _sun = new GameObject("Sun").AddComponent<Light>();
        _sun.type = LightType.Directional;
        _sun.transform.rotation = Quaternion.Euler(48, -35, 0);
        _sun.color = new Color(1f, 0.95f, 0.85f);
        _sun.intensity = 0.75f;
        _sun.shadows = LightShadows.Soft;
        QualitySettings.shadowDistance = 140;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.32f, 0.38f);
        Shader.SetGlobalVector("_WorldAmbient", new Vector4(0.42f, 0.44f, 0.50f, 1));
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = _cam.backgroundColor;
        _st = new ViewerStyles();
        if (_shotDir != null) { Directory.CreateDirectory(_shotDir); Application.runInBackground = true; _shotStep = 0; _shotWait = 5; _paused = true; }
        if (_testDir != null) { Directory.CreateDirectory(_testDir); Application.runInBackground = true; _testStage = 0; _testWait = 5; _paused = true; }
        Rebuild();
    }

    private void OnDestroy()
    {
        if (_world != null) Destroy(_world.Root.gameObject);
        if (_sun != null) Destroy(_sun.gameObject);
        RenderSettings.fog = false;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
    }

    private void Rebuild()
    {
        if (_world != null) Destroy(_world.Root.gameObject);
        _session = new CombinedSession(new CombinedConfig { Players = _players, Seed = _seed }, AiSeats.Take(_players).ToArray());
        _game = _session.Game;
        _world = new WorldBuilder(_game.Catan.Board.Topo.Extended, _game.Catan.Board, transform);
        _pieces = new WorldPiecesView(_world);
        if (_testDir != null) { _ref = new WorldPiecesView(_world, false); _ref.Root.gameObject.SetActive(false); }
        _goods = new WorldGoodsView(_world, _players);
        _synced = -1; _carry = 0;
        SyncPieces(false);
        _goods.Reset(_game);
        Debug.Log($"World built in {_world.BuildSeconds:0.0} s: {_world.L.Report()}");
        GoToCity(Net.StartCity);
    }

    // ------------------------------------------------------------------ the game

    /// <summary>
    /// Brings the pieces to the game's state. Animated only when exactly one action happened since the last sync (more
    /// than one, a rewind or a new game jump straight to the new picture).
    /// </summary>
    private void SyncPieces(bool animate)
    {
        int n = _session.Actions.Count;
        if (n == _synced) return;
        var log = _game.Outbreak.Log;
        animate &= _synced >= 0 && n == _synced + 1 && _logSeen <= log.Count;
        _pieces.Sync(_game, animate, animate ? log.Skip(_logSeen) : null);
        if (_goods != null) _goods.Sync(_game, animate);
        _logSeen = log.Count;
        _synced = n;
    }

    /// <summary>Animations play at normal pace, sped up when needed so each action's clips end before the next action.</summary>
    private float ClipRate() => _paused ? 1f : Mathf.Max(1f, Speeds[_speed] * (float)System.Math.Max(_pieces.StepLength, _goods.StepLength) / 0.9f);

    /// <summary>Back: rewinds one action (the session replays the rest) and shows the earlier state without animation.</summary>
    private void Back()
    {
        _paused = true;
        if (_session.Actions.Count == 0) return;
        _session.Rewind(_session.Actions.Count - 1);
        _game = _session.Game;              // Rewind builds a new game
        _synced = -1;
        _logSeen = int.MaxValue;
        _goods.Finish();
        SyncPieces(false);
        _goods.Reset(_game);               // the ledger is rebuilt from the replayed game's log
        _synced = _session.Actions.Count;
    }

    /// <summary>Plays AI decisions at the chosen speed (max: as many as fit in about 30 ms per frame).</summary>
    private void Advance()
    {
        if (_paused || _session.IsOver) { _carry = 0; return; }
        _carry += Time.deltaTime * Speeds[_speed];
        var start = Time.realtimeSinceStartup;
        while (_carry >= 1 && !_session.IsOver && Time.realtimeSinceStartup - start < 0.03f)
        {
            _carry -= 1;
            if (!_session.Step()) break;
        }
        if (_carry > 4) _carry = 4;
        SyncPieces(_animate && Speeds[_speed] <= 8);
    }

    private void StepOnce()
    {
        _paused = true;
        if (!_session.IsOver) _session.Step();
        SyncPieces(_animate);
    }

    /// <summary>Sky, sun and ambient darken as outbreaks and the spread rate rise (storm clouds gather).</summary>
    private void Sky()
    {
        float d = (float)WorldPieces.Darkness(_game);
        var sky = Color.Lerp(ClearSky, StormSky, d);
        _cam.backgroundColor = sky; RenderSettings.fogColor = sky;
        _sun.intensity = Mathf.Lerp(0.75f, 0.42f, d);
        var amb = Color.Lerp(new Color(0.42f, 0.44f, 0.50f), new Color(0.30f, 0.31f, 0.38f), d);
        Shader.SetGlobalVector("_WorldAmbient", new Vector4(amb.r, amb.g, amb.b, 1));
    }

    // ------------------------------------------------------------------ cameras

    private void GoToCity(int c)
    {
        _cityIndex = c;
        _overview = false;
        var centre = _world.L.City[c];
        float back = (float)_world.L.ClusterRadius[c] + 9f;
        _walkPos = new Vector3((float)centre.X, 0, (float)centre.Z - back);
        _yaw = 0;
        LookAtCity();
    }

    /// <summary>Tilt the view so the current city's camp sits in the middle of the screen.</summary>
    private void LookAtCity()
    {
        var centre = _world.L.City[_cityIndex];
        float ground = Mathf.Max(0, _world.HeightAt(_walkPos.x, _walkPos.z));
        float target = _world.HeightAt((float)centre.X, (float)centre.Z) + 1f;
        float dist = Vector2.Distance(new Vector2(_walkPos.x, _walkPos.z), new Vector2((float)centre.X, (float)centre.Z));
        _pitch = Mathf.Atan2(ground + _eye - target, dist) * Mathf.Rad2Deg;
    }

    private void Update()
    {
        if (_world == null) return;
        if (_testStage >= 0) { TestRun(); _pieces.Animate(Time.time); Sky(); return; }
        Advance();
        float rate = ClipRate();
        _pieces.Tick(Time.deltaTime * rate);
        _goods.Tick(Time.deltaTime * rate);
        _pieces.Animate(Time.time);
        Sky();
        if (_shotStep >= 0) { ShotRun(); return; }
        if (GUIUtility.hotControl != 0) return;
        if (Input.GetKeyDown(KeyCode.Space)) _paused = !_paused;
        if (Input.GetKeyDown(KeyCode.Period)) StepOnce();
        if (Input.GetKeyDown(KeyCode.B)) Back();
        if (Input.GetKeyDown(KeyCode.N)) { _animate = !_animate; if (!_animate) { _pieces.Finish(); _goods.Finish(); } }
        if (Input.GetKeyDown(KeyCode.M)) _overview = !_overview;
        if (Input.GetKeyDown(KeyCode.H)) _help = !_help;
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            int n = Net.CityCount, step = Input.GetKey(KeyCode.LeftShift) ? -1 : 1;
            GoToCity((_cityIndex + step + n) % n);
        }
        if (_overview) { if (Input.GetMouseButtonDown(0)) PickFromOverview(); return; }

        if (Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * 3f;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 3f, -80, 85);
        }
        float speed = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 40f : 7f;
        var fwd = Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
        var right = Quaternion.Euler(0, _yaw, 0) * Vector3.right;
        var move = Vector3.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move += fwd;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move -= fwd;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move += right;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move -= right;
        if (Input.GetKey(KeyCode.E)) _eye = Mathf.Min(120, _eye + 20 * Time.deltaTime);
        if (Input.GetKey(KeyCode.Q)) _eye = Mathf.Max(1.7f, _eye - 20 * Time.deltaTime);
        _walkPos += move.normalized * speed * Time.deltaTime;
        var b = _world.WorldBounds;
        _walkPos.x = _world.WrapX(_walkPos.x);              // walk off one side of the world, come in at the other
        _walkPos.z = Mathf.Clamp(_walkPos.z, b.min.z, b.max.z);
        _cityIndex = NearestCity(_walkPos);
    }

    private void LateUpdate()
    {
        if (_world == null) return;
        if (_overview)
        {
            // Fit the land (cities plus margin) on screen, looking down at 70 degrees.
            var b = _world.WorldBounds;
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height - 44 * _st.Ui);
            float vt = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad), ht = vt * aspect;
            // (the near, southern edge is closer to the camera, so the height needs more room than the 70-degree tilt suggests)
            float dist = Mathf.Max(b.size.x * 0.5f / ht, b.size.z * 0.5f / vt * 1.15f);
            var rotO = Quaternion.Euler(70, 0, 0);
            _cam.transform.SetPositionAndRotation(new Vector3(b.center.x, 0, b.center.z) - rotO * Vector3.forward * dist, rotO);
            RenderSettings.fogStartDistance = 5000; RenderSettings.fogEndDistance = 9000;
        }
        else
        {
            float ground = Mathf.Max(_world.HeightAt(_walkPos.x, _walkPos.z), 0f);
            _walkPos.y = ground + _eye;
            _cam.transform.SetPositionAndRotation(_walkPos, Quaternion.Euler(_pitch, _yaw, 0));
            RenderSettings.fogStartDistance = 150 + _eye * 4; RenderSettings.fogEndDistance = 650 + _eye * 12;
        }
        // Labels face the camera and stay readable from afar.
        var rot = _cam.transform.rotation;
        foreach (var tm in _world.Labels)
        {
            var t = tm.transform;
            bool city = _world.CityLabels.Contains(t);
            t.gameObject.SetActive(city || !_overview);      // the overview shows only city names
            t.rotation = rot;
            float d = Vector3.Distance(_cam.transform.position, t.position);
            t.localScale = Vector3.one * Mathf.Clamp(d / 40f, 1f, _overview ? 40f : 6f) * (_overview ? 0.6f : 1f);
        }
    }

    private int NearestCity(Vector3 p)
    {
        int best = 0; double bd = double.MaxValue;
        for (int c = 0; c < _world.L.City.Length; c++)
        {
            double d = _world.L.WrappedDistance(_world.L.City[c], new P2(p.x, p.z));
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    private void PickFromOverview()
    {
        var ray = _cam.ScreenPointToRay(Input.mousePosition);
        if (Mathf.Abs(ray.direction.y) < 1e-4f) return;
        float t = (1f - ray.origin.y) / ray.direction.y;
        var hit = ray.origin + ray.direction * t;
        int c = NearestCity(hit);
        if (_world.L.WrappedDistance(_world.L.City[c], new P2(hit.x, hit.z)) < 120) GoToCity(c);
    }

    // ------------------------------------------------------------------ panel

    private void OnGUI()
    {
        if (_world == null) return;
        _st.Ensure();
        float ui = _st.Ui;
        var bar = new Rect(0, 0, Screen.width, 44 * ui);
        _st.Background(bar);
        GUILayout.BeginArea(new Rect(8 * ui, 6 * ui, Screen.width - 16 * ui, 34 * ui));
        GUILayout.BeginHorizontal();
        GUILayout.Label("CATAN + Outbreak — 3D world", _st.Bold, GUILayout.Width(300 * ui));
        GUILayout.Label($"Players: {_players}", _st.Label, GUILayout.Width(90 * ui));
        if (GUILayout.Button("−", GUILayout.Width(28 * ui)) && _players > 3) { _players--; Rebuild(); }
        if (GUILayout.Button("+", GUILayout.Width(28 * ui)) && _players < 6) { _players++; Rebuild(); }
        GUILayout.Label("Seed", _st.Label, GUILayout.Width(40 * ui));
        _seedText = GUILayout.TextField(_seedText, GUILayout.Width(80 * ui));
        if (GUILayout.Button("New game", GUILayout.Width(100 * ui)) && ulong.TryParse(_seedText, out var s)) { _seed = s; Rebuild(); }
        if (GUILayout.Button(_paused ? "Play" : "Pause", GUILayout.Width(70 * ui))) _paused = !_paused;
        if (GUILayout.Button("Back", GUILayout.Width(60 * ui))) Back();
        if (GUILayout.Button("Step", GUILayout.Width(60 * ui))) StepOnce();
        if (GUILayout.Button("Speed " + SpeedNames[_speed], GUILayout.Width(110 * ui))) _speed = (_speed + 1) % Speeds.Length;
        if (GUILayout.Button(_animate ? "Anim on" : "Anim off", GUILayout.Width(90 * ui))) { _animate = !_animate; if (!_animate) { _pieces.Finish(); _goods.Finish(); } }
        if (GUILayout.Button(_overview ? "Walk (M)" : "Overview (M)", GUILayout.Width(120 * ui))) _overview = !_overview;
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Flat viewer", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Combined);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

        // Where am I: the nearest city, its camps and the patches they gather from.
        int c = _cityIndex;
        var lines = new System.Text.StringBuilder();
        lines.AppendLine($"{Net.Names[c]}  ({RegionName(Net.Region[c])})");
        int camps = _world.L.Map.Vertices[c].Length;
        lines.AppendLine(camps == 1 ? "1 camp site" : $"{camps} camp sites");
        foreach (var pa in _world.L.PatchesOf(c))
        {
            var t = _world.Board.HexTerrain[pa.Hex];
            int num = _world.Board.HexNumber[pa.Hex];
            lines.AppendLine($"  {WorldBuilder.ResourceName(t)}{(num > 0 ? $", stone {num}" : "")}  (hex {pa.Hex})");
        }
        lines.AppendLine("Spirit routes to: " + string.Join(", ", Net.Neighbours[c].Select(n => Net.Names[n])));
        int extra = 0;
        foreach (int v in _world.L.Map.Vertices[c])
        {
            int o = _game.Catan.VertexOwner[v];
            if (o < 0) continue;
            lines.AppendLine($"  {(_game.Catan.VertexCity[v] ? "Village" : "Camp")} of tribe P{o + 1}{(_game.Infected(v) ? " (spirits: no gathering)" : "")}");
            extra++;
            var store = string.Join(", ", Enumerable.Range(0, 5).Where(r => _goods.Ledger.At(o, v, r) > 0).Select(r => $"{_goods.Ledger.At(o, v, r)} {WorldGoodsView.GoodsNames[r]}"));
            if (store.Length > 0) { lines.AppendLine("    stores: " + store); extra++; }
        }
        var ob = _game.Outbreak;
        var spirits = string.Join(", ", Enumerable.Range(0, 4).Where(st => ob.Cubes[c, st] > 0).Select(st => $"{ob.Cubes[c, st]} {SpiritName(st)}"));
        if (spirits.Length > 0) { lines.AppendLine("Spirits: " + spirits); extra++; }
        var shamans = Enumerable.Range(0, ob.N).Where(p => ob.Location[p] == c).Select(p => $"P{p + 1} {Roles.Names[ob.Role[p]]}").ToList();
        if (shamans.Count > 0) { lines.AppendLine("Shamans: " + string.Join(", ", shamans)); extra++; }
        if (ob.Hospital[c] || ob.Quarantined[c]) { lines.AppendLine((ob.CityHospital[c] ? "Shrine (village hospital)" : ob.Hospital[c] ? "Stone circle (hospital)" : "") + (ob.Quarantined[c] ? (ob.Hospital[c] ? " · " : "") + "warding totems (quarantine)" : "")); extra++; }
        var info = new Rect(8 * ui, 52 * ui, 430 * ui, (22 + 18 * (camps + _world.L.PatchesOf(c).Count() + 3 + extra)) * ui);
        _st.Swatch(info, new Color(0.08f, 0.09f, 0.11f, 0.8f));
        GUI.Label(new Rect(info.x + 8 * ui, info.y + 6 * ui, info.width - 16 * ui, info.height), lines.ToString(), _st.Small);

        // The game: whose turn, cures, outbreaks; and the latest events.
        var g = _game;
        string state = g.IsOver ? "Game over: " + g.ResultText
            : $"CATAN turn {g.Catan.Turn} · {(g.Stage == CStage.Catan ? "CATAN" : "Outbreak")}: P{g.CurrentPlayer + 1} ({AiSeats[g.CurrentPlayer]}) deciding";
        state += $"\nCures {ob.CuredCount} / {g.Config.CuresToWin} · outbreaks {ob.Outbreaks} / {ob.Config.OutbreakLimit} · spread rate {ob.SpreadRate} · action {_session.Actions.Count}{(_paused ? " · paused (Space)" : "")}";
        var feed = _session.Feed.Skip(Math.Max(0, _session.Feed.Count - 7)).ToList();
        var fr = new Rect(8 * ui, Screen.height - (52 + 18 * feed.Count) * ui, 720 * ui, (44 + 18 * feed.Count) * ui);
        _st.Swatch(fr, new Color(0.08f, 0.09f, 0.11f, 0.8f));
        GUI.Label(new Rect(fr.x + 8 * ui, fr.y + 4 * ui, fr.width - 16 * ui, fr.height), "<b>" + state + "</b>\n" + string.Join("\n", feed), _st.Small);

        if (_help)
        {
            var help = new Rect(Screen.width - 420 * ui, 52 * ui, 412 * ui, 178 * ui);
            _st.Swatch(help, new Color(0.08f, 0.09f, 0.11f, 0.8f));
            GUI.Label(new Rect(help.x + 8 * ui, help.y + 6 * ui, help.width - 16 * ui, help.height),
                "WASD / arrows: walk    Shift: run\nRight mouse: look around\nE / Q: rise / back to the ground\nM: overview (click a city to go there)\nTab / Shift+Tab: next / previous city\nSpace: play / pause    . (full stop): one step\nB: back one step    N: animations on / off\nH: hide this help", _st.Small);
        }
    }

    public static string SpiritName(int s) => s == 0 ? "forest wraiths" : s == 1 ? "night shades" : s == 2 ? "fever sprites" : "drowned spirits";

    private static string RegionName(int r) => r == 0 ? "Americas" : r == 1 ? "Europe" : r == 2 ? "Africa & Middle East" : "Asia-Pacific";

    // ------------------------------------------------------------------ screenshot run

    private static readonly string[] ShotCities = { "New York", "Cairo", "Berlin", "Tokyo", "Sao Paulo" };

    private void ShotRun()
    {
        if (_shotWait-- > 0) return;
        int s = _shotStep;
        string world = _players >= 5 ? "extended" : "base";
        if (s == 0)
        {
            _report += $"world {world}: built in {_world.BuildSeconds:0.0} s; {_world.L.Report()}\n";
            _overview = true; _shotStep++; _shotWait = 6; return;
        }
        if (s == 1) { Shot($"world_{world}_overview"); _shotStep++; _shotWait = 3; return; }
        int k = s - 2;
        if (k < ShotCities.Length * 2)
        {
            int city = Net.City(ShotCities[k / 2]);
            if (k % 2 == 0)
            {
                GoToCity(city);
                _eye = k / 2 == 1 ? 22f : 1.7f;                  // one from higher up
                LookAtCity();
                _shotWait = 6; _shotStep++; return;
            }
            Shot($"world_{world}_{ShotCities[k / 2].Replace(' ', '_').ToLowerInvariant()}");   // captured at the end of this frame
            _shotStep++; _shotWait = 3; return;
        }
        int r = k - ShotCities.Length * 2;
        if (r < ShotRoutes.Length * 2)
        {
            var (from, to) = ShotRoutes[r / 2];
            if (r % 2 == 0) { StandOnRoute(Net.City(from), Net.City(to)); _shotWait = 6; _shotStep++; return; }
            Shot($"world_{world}_route_{from.Replace(' ', '_').ToLowerInvariant()}_{to.Replace(' ', '_').ToLowerInvariant()}");
            _shotStep++; _shotWait = 3; return;
        }
        if (_players < 5) { _players = 5; Rebuild(); _shotStep = 0; _shotWait = 6; return; }
        _report += "screenshots taken: overview, " + string.Join(", ", ShotCities) + " and the New York-Dublin and Los Angeles-Tokyo routes, for both boards\n";
        File.WriteAllText(Path.Combine(_shotDir, "result.txt"), _report);
        Application.Quit();
        _shotStep = -1;
    }

    // Walking a long link: across the Atlantic, and across the Pacific seam (the world wraps).
    private static readonly (string, string)[] ShotRoutes = { ("New York", "Dublin"), ("Los Angeles", "Tokyo") };

    /// <summary>Stand a little above the middle of the walkable route between two linked cities, looking along it.</summary>
    private void StandOnRoute(int a, int b)
    {
        var route = _world.L.Routes.First(x => x.Link && ((x.From == a && x.To == b) || (x.From == b && x.To == a)));
        var start = route.From == a ? route.A : route.B; var end = route.From == a ? route.B : route.A;
        var mid = start + (end - start) * 0.45;
        _overview = false;
        _walkPos = new Vector3(_world.WrapX((float)mid.X), 0, (float)mid.Z);
        _yaw = Mathf.Atan2((float)(end.X - start.X), (float)(end.Z - start.Z)) * Mathf.Rad2Deg;
        _eye = 6; _pitch = 12;
        _cityIndex = NearestCity(_walkPos);
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_shotDir ?? _testDir, name + ".png"));

    // ------------------------------------------------------------------ self-test (-selftest folder)

    private string _testDir;
    private int _testStage = -1, _testWait, _testGame, _checked, _bad, _shotsTaken, _midFlight, _poseChecks, _backChecks, _walkTries, _redoDiffers, _goodsChecks, _portersMidway;
    private string _testReport = "";
    private WorldPiecesView _ref;       // the same game drawn without animation, hidden, for comparison
    private readonly System.Collections.Generic.Dictionary<int, ulong> _hashAt = new System.Collections.Generic.Dictionary<int, ulong>();
    private readonly System.Collections.Generic.List<string> _problems = new System.Collections.Generic.List<string>();
    private static readonly (int players, ulong seed)[] TestGames = { (4, 4242), (5, 4243) };

    /// <summary>
    /// Plays one 4-player and one 5-player AI game. After every action: the pieces are synced with animation and the
    /// clips stopped half way; the scene's pieces are checked against the engine (WorldPieces.Check reads the engine
    /// directly) and the state hash must be unchanged by drawing. Then the clips are ended, on odd actions by playing
    /// them out and on even ones by skipping, and every piece's position and size must equal a hidden view of the
    /// same state drawn without animation. Mid-game, Back is pressed five times (each state must match the recorded
    /// state hash and the un-animated picture) and the five actions are stepped again (the same states must come back).
    /// Photographs a busy city, a shaman half way along a walk, and the overview mid-game and at the end.
    /// </summary>
    private void TestRun()
    {
        if (_testWait-- > 0) return;
        if (_testStage == 0)
        {
            if (_testGame >= TestGames.Length)
            {
                _testReport += $"total: {_checked} positions checked, {_bad} with a mismatch; {_poseChecks} animated pictures compared with the un-animated one ({_midFlight} caught mid-animation); {_backChecks} Back / step-again checks (after stepping again, {_redoDiffers} states differ from the first course because the AI decides afresh); goods: {_goodsChecks} ledger checks against every hand, {_portersMidway} steps caught with porters on the way\n";
                if (_problems.Count > 0) _testReport += "first problems: " + string.Join(" | ", _problems.Take(8)) + "\n";
                File.WriteAllText(Path.Combine(_testDir, "result.txt"), _testReport);
                Application.Quit();
                _testStage = -1;
                return;
            }
            (_players, _seed) = TestGames[_testGame];
            Rebuild();
            _hashAt.Clear(); _hashAt[0] = _game.StateHash();
            _shotsTaken = 0;
            _testStage = 1; _testWait = 3;
            return;
        }
        string tag = $"world_w4_{_players}p";
        if (_testStage == 1)
        {
            var t0 = Time.realtimeSinceStartup;
            while (!_session.IsOver && Time.realtimeSinceStartup - t0 < 0.05f)
            {
                TestStep(tag, out _);
                if (_shotsTaken == 0 && _game.Catan.Turn >= 30) break;
            }
            if (_shotsTaken == 0 && (_game.Catan.Turn >= 30 || _session.IsOver))
            {
                TestBack(tag);
                GoToCity(BusiestCity());
                var cc = _world.L.City[_cityIndex];
                _walkPos = new Vector3((float)cc.X, 0, (float)cc.Z - 16f);      // closer than the usual arrival spot
                _eye = 7; LookAtCity();
                _testStage = 2; _testWait = 6; return;
            }
            if (_session.IsOver) { _pieces.Finish(); _overview = true; _testStage = 4; _testWait = 6; }
            return;
        }
        // A screenshot is captured at the end of the frame, so the view changes only on a later frame.
        if (_testStage == 2) { Shot($"{tag}_city_midgame"); _testStage = 7; _testWait = 2; _shotsTaken = 1; _walkTries = 0; return; }
        if (_testStage == 7)
        {
            // Step until a shaman sets off on a walk of two or more hops, freeze it half way and stand behind it.
            bool found = false;
            while (!found && !_session.IsOver && _walkTries++ < 400)
            {
                TestStep(tag, out var walk);
                found = walk;
            }
            if (found && _pieces.FindWalk(out var walker, out var from, out var to))
            {
                var dir = new Vector3((float)(to.X - from.X), 0, (float)(to.Z - from.Z)).normalized;
                var at = walker.position;
                _overview = false;
                _walkPos = at - dir * 14f + Vector3.Cross(Vector3.up, dir) * 3f;      // above the trees, looking down at it
                _yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                _eye = 10f;
                float ground = Mathf.Max(0, _world.HeightAt(_walkPos.x, _walkPos.z));
                _pitch = Mathf.Atan2(ground + _eye - (at.y + 1f), 14f) * Mathf.Rad2Deg;
                _testStage = 8; _testWait = 6; return;
            }
            _problems.Add($"{tag}: no walking shaman found to photograph");
            _testStage = 5; return;
        }
        if (_testStage == 8) { Shot($"{tag}_shaman_walking"); _testStage = 9; _testWait = 2; return; }
        if (_testStage == 9) { EndStep(tag, true); _testStage = 10; _walkTries = 0; return; }
        if (_testStage == 10)
        {
            // Step until a porter sets off on a carry of 8 m or more, freeze it half way and look at it from the side.
            bool found = false;
            while (!found && !_session.IsOver && _walkTries++ < 600) TestStep(tag, out found, true);
            if (found && _goods.FindPorter(out var porter, out _, out _))
            {
                var at = porter.position;
                var dir = porter.forward;
                var side = Vector3.Cross(Vector3.up, dir);
                _overview = false;
                _walkPos = at - dir * 5f + side * 5f;
                var look = at - _walkPos;
                _yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                _eye = 3.5f;
                float ground = Mathf.Max(0, _world.HeightAt(_walkPos.x, _walkPos.z));
                _pitch = Mathf.Atan2(ground + _eye - (at.y + 0.8f), new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg;
                _testStage = 11; _testWait = 6; return;
            }
            _problems.Add($"{tag}: no porter found to photograph");
            _testStage = 5; return;
        }
        if (_testStage == 11) { Shot($"{tag}_porter"); _testStage = 12; _testWait = 2; return; }
        if (_testStage == 12)
        {
            EndStep(tag, true);
            // Close-up of the biggest stash: the camp, its pile of goods and the panel listing its stores.
            int best = -1, most = 0;
            foreach (var (p, v, c) in _goods.Ledger.Stashes()) { int n = c.Sum(); if (n > most) { most = n; best = v; } }
            if (best < 0) { _problems.Add($"{tag}: no stash to photograph"); _testStage = 5; return; }
            var pile = _goods.Ledger.PileAt(best);
            _cityIndex = _world.L.Map.DistrictOfVertex[best];
            _overview = false;
            _walkPos = new Vector3((float)pile.X + 1.5f, 0, (float)pile.Z - 7f);
            var look = new Vector3((float)pile.X, 0, (float)pile.Z) - _walkPos;
            _yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            _eye = 3.2f;
            float g0 = Mathf.Max(0, _world.HeightAt(_walkPos.x, _walkPos.z));
            _pitch = Mathf.Atan2(g0 + _eye - _world.HeightAt((float)pile.X, (float)pile.Z), look.magnitude) * Mathf.Rad2Deg;
            _testStage = 13; _testWait = 6; return;
        }
        if (_testStage == 13) { Shot($"{tag}_stash"); _testStage = 5; _testWait = 2; return; }
        if (_testStage == 5) { _overview = true; _testStage = 3; _testWait = 6; return; }
        if (_testStage == 3) { Shot($"{tag}_overview_midgame"); _testStage = 6; _testWait = 2; _shotsTaken = 2; return; }
        if (_testStage == 6) { _overview = false; _testStage = 1; return; }
        if (_testStage == 4)
        {
            Shot($"{tag}_overview_end");
            _testReport += $"{_players} players, seed {_seed}: {_session.Actions.Count} actions, {_game.ResultText}; pieces built {_pieces.Built}, removed {_pieces.Destroyed}, now {_pieces.Keys.Count()}; clips {_pieces.ClipsPlayed}\n";
            _testGame++; _testStage = 0; _testWait = 4;
        }
    }

    /// <summary>One action with animation, checked mid-animation. With walk set, a shaman walk of 2+ hops (or with
    /// wantPorter, a porter's carry of 8 m or more) started: the clips are left half way for a photograph (EndStep
    /// finishes them later); otherwise the step is ended and compared at once.</summary>
    private void TestStep(string tag, out bool walk, bool wantPorter = false)
    {
        walk = false;
        if (!_session.Step()) return;
        ulong h = _game.StateHash();
        _hashAt[_session.Actions.Count] = h;
        SyncPieces(true);
        _pieces.Tick(_pieces.StepLength * 0.5);
        _goods.Tick(_goods.StepLength * 0.5);
        if (_pieces.Moving() > 0) _midFlight++;
        if (_goods.FindPorter(out _, out _, out _)) _portersMidway++;
        var problems = WorldPieces.Check(_game, _world.L, _pieces.Keys);
        problems.AddRange(GoodsProblems());
        _checked++;
        if (problems.Count > 0 || _game.StateHash() != h)
        {
            _bad++;
            if (_game.StateHash() != h) _problems.Add($"{tag} action {_session.Actions.Count}: drawing changed the game");
            _problems.AddRange(problems.Take(3).Select(x => $"{tag} action {_session.Actions.Count}: {x}"));
        }
        if (wantPorter) walk = _goods.FindPorter(out _, out var pa, out var pb) && P2.Distance(pa, pb) >= 8;
        else walk = _pieces.FindWalk(out _, out var a, out var b) && _world.L.WrappedDistance(a, b) > 1.5 * new LayoutOptions().LinkLength * new LayoutOptions().MetresPerDegree;
        if (!walk) EndStep(tag, (_session.Actions.Count & 1) == 1);
    }

    /// <summary>The goods ledger must equal every hand and never have needed a correction.</summary>
    private System.Collections.Generic.List<string> GoodsProblems()
    {
        _goodsChecks++;
        var e = new System.Collections.Generic.List<string>();
        var l = _goods.Ledger;
        if (l.Corrections > 0) e.Add($"goods ledger corrected {l.Corrections} times: {string.Join("; ", l.CorrectionNotes.Take(2))}");
        for (int p = 0; p < _players; p++)
            for (int r = 0; r < 5; r++)
                if (l.Total(p, r) != _game.Catan.Hand[p][r]) e.Add($"P{p + 1} {WorldGoodsView.GoodsNames[r]}: ledger {l.Total(p, r)}, hand {_game.Catan.Hand[p][r]}");
        return e;
    }

    /// <summary>Ends the step's clips (played out, or skipped) and compares the picture with the un-animated view.</summary>
    private void EndStep(string tag, bool playOut)
    {
        if (playOut) { _pieces.Tick(_pieces.StepLength + 0.01); _goods.Tick(_goods.StepLength + 0.01); } else { _pieces.Finish(); _goods.Finish(); }
        if (_pieces.Animating) _pieces.Finish();
        if (_goods.Animating) { _problems.Add($"{tag} action {_session.Actions.Count}: goods still moving after their clips"); _goods.Finish(); }
        _ref.Sync(_game, false);
        _poseChecks++;
        var errors = _pieces.PoseErrors();
        errors.AddRange(ComparePictures(_pieces, _ref));
        errors.AddRange(_goods.Errors());
        if (errors.Count > 0) { _bad++; _problems.AddRange(errors.Take(3).Select(x => $"{tag} action {_session.Actions.Count}: {x}")); }
    }

    private static System.Collections.Generic.List<string> ComparePictures(WorldPiecesView a, WorldPiecesView b)
    {
        var errors = new System.Collections.Generic.List<string>();
        var pa = a.Poses(); var pb = b.Poses();
        foreach (var kv in pb)
        {
            if (!pa.TryGetValue(kv.Key, out var x)) { errors.Add($"{kv.Key} missing"); continue; }
            if ((x.pos - kv.Value.pos).sqrMagnitude > 1e-6f || (x.scale - kv.Value.scale).sqrMagnitude > 1e-6f) errors.Add($"{kv.Key} at {x.pos} not {kv.Value.pos}");
        }
        foreach (var k in pa.Keys) if (!pb.ContainsKey(k)) errors.Add($"{k} extra");
        return errors;
    }

    /// <summary>Back five times, then step five times: every state must match the recorded hash and picture.</summary>
    private void TestBack(string tag)
    {
        _pieces.Finish();
        int n = _session.Actions.Count, back = Math.Min(5, n);
        for (int i = 1; i <= back; i++)
        {
            Back();
            CheckState(tag, n - i, "after Back", true);
        }
        for (int i = back - 1; i >= 0; i--)
        {
            _session.Step();
            SyncPieces(true);
            _pieces.Finish();
            CheckState(tag, n - i, "stepping again after Back", false);
        }
        _paused = true;
    }

    /// <summary>The picture must match the un-animated view and the engine. After Back the state must be the recorded
    /// one; stepping again lets the AI decide afresh (the session resets its seats on a rewind, as in the flat viewer),
    /// so there it is only counted whether the old course came back.</summary>
    private void CheckState(string tag, int count, string when, bool mustMatch)
    {
        _backChecks++;
        _ref.Sync(_game, false);
        var errors = ComparePictures(_pieces, _ref);
        errors.AddRange(WorldPieces.Check(_game, _world.L, _pieces.Keys));
        errors.AddRange(GoodsProblems());
        errors.AddRange(_goods.Errors());
        if (_session.Actions.Count != count) errors.Add($"{_session.Actions.Count} actions, expected {count}");
        else if (_game.StateHash() != _hashAt[count]) { if (mustMatch) errors.Add("state differs from the recorded one"); else _redoDiffers++; }
        _hashAt[count] = _game.StateHash();
        if (errors.Count > 0) { _bad++; _problems.AddRange(errors.Take(3).Select(x => $"{tag} {when} to action {count}: {x}")); }
    }

    /// <summary>The city with the most going on (a village, spirits, shamans), for the mid-game photograph.</summary>
    private int BusiestCity()
    {
        var pieces = WorldPieces.From(_game, _world.L);
        int best = Net.StartCity, score = -1;
        for (int c = 0; c < Net.CityCount; c++)
        {
            int sc = 0;
            foreach (var p in pieces)
            {
                if ((p.Kind == PieceKind.Camp || p.Kind == PieceKind.Village) && _world.L.Map.DistrictOfVertex[p.Index] == c) sc += p.Kind == PieceKind.Village ? 4 : 2;
                if ((p.Kind == PieceKind.Spirit || p.Kind == PieceKind.Shaman || p.Kind == PieceKind.StoneCircle) && p.Index == c) sc += p.Kind == PieceKind.Shaman ? 3 : 2;
            }
            if (sc > score) { score = sc; best = c; }
        }
        return best;
    }
}
