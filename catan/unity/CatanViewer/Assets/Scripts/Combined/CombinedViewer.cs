using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catan.Core;
using Catan.Runner;
using CatanOutbreak;
using Outbreak.Core;
using Outbreak.Runner;
using UnityEngine;
using CAT = Catan.Core;
using OB = Outbreak.Core;

/// <summary>
/// The CATAN + Outbreak viewer. The island is the CATAN board (BoardRenderer); Outbreak is drawn over it with IMGUI:
/// each Outbreak city is a district of one or two intersections (docs/outbreak/ISLAND_MAPPING.md). Three overlays:
/// CATAN (board, pieces, numbers, harbours), Outbreak (districts, network links, cubes, hospitals, pawns; the board
/// dimmed) and Combined (both, plus buildings whose district is infected and so produces nothing).
/// Seats are combined AIs or people ("human"); a person chooses from the engine's legal actions in both games.
/// All rules live in CatanOutbreak.Engine.dll; this class only calls CombinedSession.Step / ApplyHuman / Rewind.
/// </summary>
public sealed class CombinedViewer : MonoBehaviour
{
    public enum Overlay { Catan, Outbreak, Combined }
    public static readonly float[] Speeds = { 2, 6, 20, 60, 200, 100000 };
    public static readonly string[] SpeedNames = { "2/s", "6/s", "20/s", "60/s", "200/s", "max" };
    private static readonly string[] BaseSeats = { CombinedSession.Human, "pragmatic", "altruistic", "self-interested", "opportunistic", "balanced+containment", "random" };
    /// <summary>The trained combined network (sync_engine installs it); its seats are "nn@tendency".</summary>
    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "combined_nn.bin");
    public static bool HasNetwork => File.Exists(NetworkPath);
    public static string[] SeatChoices => HasNetwork ? BaseSeats.Concat(Tendency.Names.Select(t => "nn@" + t)).ToArray() : BaseSeats;
    public static string PolicyName(string seat) => seat.StartsWith("nn@") ? "nn:" + NetworkPath + seat.Substring(2) : seat;
    public static string Short(string policy) => policy.StartsWith("nn:") ? "network " + (policy.Contains("@") ? policy.Substring(policy.LastIndexOf('@') + 1) : "pragmatic") : policy;

    // ---- setup
    public bool OnStartScreen = true;
    public int Players = 4, Surges = 0;
    public readonly string[] Seats = { CombinedSession.Human, "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic" };
    public string SeedText = "", ReplayPath = "", Status = "";

    // ---- running
    public CombinedSession Session;
    public ulong Seed;
    public bool Paused;
    public int Speed = 2;
    public Overlay Mode = Overlay.Combined;
    public int SelectedDistrict = -1;
    public CAction? Advice;
    public string AdviceText;
    private float _carry;
    private string _tab;
    private Vector2 _actScroll, _logScroll, _playersScroll;
    private Camera _cam, _clear;
    private ViewerStyles _st;
    private BoardRenderer _board;
    private GameView _view;
    private Texture2D _dot, _white;
    private Rect _boardRect;
    private CombinedSelfTest _selfTest;

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = true;
        _cam.cullingMask = ~0;
        _cam.transform.SetPositionAndRotation(new Vector3(0, 30, 0), Quaternion.Euler(90, 0, 0));
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.18f, 0.42f, 0.66f);
        _cam.nearClipPlane = 0.1f; _cam.farClipPlane = 100f;
        _cam.depth = 0;
        // The board camera only clears the board area; this one clears the whole window first (no ghosting under panels).
        _clear = new GameObject("Clear Camera").AddComponent<Camera>();
        _clear.clearFlags = CameraClearFlags.SolidColor;
        _clear.backgroundColor = new Color(0.12f, 0.12f, 0.14f);
        _clear.cullingMask = 0;
        _clear.depth = -10;
        _st = new ViewerStyles();
        _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply();
        const int n = 64;
        _dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                _dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(n / 2f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)))));
        _dot.Apply();
        Application.targetFrameRate = 60;
        _selfTest = CombinedSelfTest.FromCommandLine(this);
    }

    private void OnDestroy()
    {
        _board?.Destroy();
        if (_clear != null) Destroy(_clear.gameObject);
        if (_dot != null) Destroy(_dot);
        if (_white != null) Destroy(_white);
    }

    // ---------------------------------------------------------------- session control

    public void NewGame(bool newSeed)
    {
        try
        {
            if (newSeed || Seed == 0)
                Seed = ulong.TryParse(SeedText.Trim(), out var s) && SeedText.Trim().Length > 0 ? s : (ulong)DateTime.Now.Ticks % 1000000007UL;
            var cfg = new CombinedConfig { Players = Players, Seed = Seed, Surges = Surges };
            Begin(new CombinedSession(cfg, Seats.Take(Players).Select(PolicyName).ToArray()));
            Paused = false;
            Status = "";
        }
        catch (Exception e) { Status = e.Message; }
    }

    public void Restart() => NewGame(newSeed: false);

    private void Begin(CombinedSession s)
    {
        Session = s;
        OnStartScreen = false; SelectedDistrict = -1; Advice = null; AdviceText = null;
        _board?.Destroy();
        _view = GameView.Spectator(s.Game.Catan);
        _board = new BoardRenderer(_view);
    }

    public void LoadReplay(string path)
    {
        try
        {
            var r = CombinedReplay.Parse(File.ReadAllText(path.Trim().Trim('"')));
            Begin(CombinedSession.FromReplay(r));
            Seed = r.Config.Seed; Players = r.Config.Players;
            Paused = true;
            Status = $"Replay loaded: {r.Actions.Count} actions. Press Resume or Step.";
        }
        catch (Exception e) { Status = "Could not load replay: " + e.Message; }
    }

    public string SaveReplay(string dir = null)
    {
        dir = dir ?? Path.Combine(Application.persistentDataPath, "replays");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"catan_outbreak_{Seed}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        File.WriteAllText(path, Session.ToReplay().ToText());
        ReplayPath = path;
        Status = "Replay saved: " + path;
        return path;
    }

    public void StepOnce()
    {
        try { if (Session != null && !Session.WaitingForHuman) Session.Step(); Advice = null; }
        catch (Exception e) { Status = "Error: " + e.Message; Paused = true; }
    }

    public void StepBack()
    {
        if (Session == null || Session.Actions.Count == 0) return;
        int target = Session.Actions.Count - 1;
        if (Session.HasHuman)
            while (target > 0 && Session.Policies[Session.Actors[target]] != CombinedSession.Human) target--;
        Session.Rewind(target);
        Paused = true; Advice = null;
    }

    public bool ApplyHuman(CAction a)
    {
        bool ok = Session != null && Session.ApplyHuman(a);
        if (!ok) Status = "That action is not legal now.";
        else { Advice = null; AdviceText = null; Status = ""; }
        return ok;
    }

    public void Suggest()
    {
        if (Session == null || Session.Game.IsOver) return;
        try
        {
            Advice = Session.Suggest("pragmatic", out string why);
            AdviceText = Advice.HasValue ? $"The pragmatic AI suggests: {Session.ActionText(Advice.Value)}" + (why != null ? $"  ({Format(why)})" : "")
                                         : "The pragmatic AI would propose a trade to another player, which this viewer does not offer; choose yourself.";
        }
        catch (Exception e) { AdviceText = "No suggestion: " + e.Message; }
    }

    private string Format(string text) => GameRunner.Format(text, Session.Names);

    private void Update()
    {
        _selfTest?.Tick(this);
        if (Session == null || OnStartScreen || Paused || Session.IsOver || Session.WaitingForHuman) return;
        _carry += Time.deltaTime * Speeds[Speed];
        float budget = Time.realtimeSinceStartup + 0.03f;
        while (_carry >= 1f && !Session.IsOver && !Session.WaitingForHuman && Time.realtimeSinceStartup < budget)
        {
            StepOnce(); _carry -= 1f;
            if (Paused) break;
        }
        if (_carry > 5) _carry = 5;
    }

    // ---------------------------------------------------------------- GUI

    private float Ui => _st.Ui;

    private void OnGUI()
    {
        _st.Ensure();
        if (OnStartScreen || Session == null)
        {
            _cam.pixelRect = new Rect(0, 0, 1, 1);
            DrawStart();
            return;
        }
        var g = Session.Game;
        int seat = Session.ViewSeat;
        _view = seat >= 0 ? GameView.ForSeat(g.Catan, seat) : GameView.Spectator(g.Catan);
        if (Event.current.type == UnityEngine.EventType.Layout) _board.Sync(_view);

        float left = 330 * Ui, right = 390 * Ui;
        bool human = Session.WaitingForHuman;
        float bottom = human ? 250 * Ui : 0;
        _boardRect = new Rect(left, 0, Screen.width - left - right, Screen.height - bottom);
        FitCamera(_boardRect);

        if (Mode != Overlay.Outbreak) _board.DrawLabels(_cam, _st.Number, _st.RedNumber, _st.Pips, _st.Harbour);
        if (Mode == Overlay.Outbreak) _st.Swatch(new Rect(_boardRect.x, 0, _boardRect.width, _boardRect.height), new Color(0.05f, 0.07f, 0.12f, 0.72f));
        if (Mode != Overlay.Catan) DrawOutbreakOverlay();
        if (Mode == Overlay.Combined) DrawBlocked();
        DrawAdviceMarker();
        HandleBoardClick();

        _st.Background(new Rect(0, 0, left, Screen.height));
        _st.Background(new Rect(Screen.width - right, 0, right, Screen.height));
        DrawPlayers(new Rect(6, 6, left - 12, Screen.height - 12));
        DrawStatus(new Rect(Screen.width - right + 6, 6, right - 12, Screen.height - 12));
        if (human) DrawHuman(new Rect(left + 6, Screen.height - bottom, Screen.width - left - right - 12, bottom - 6));
    }

    private void FitCamera(Rect gui)
    {
        // GUI y runs down, camera pixel rects run up.
        _cam.pixelRect = new Rect(gui.x, Screen.height - gui.yMax, Mathf.Max(1, gui.width), Mathf.Max(1, gui.height));
        float aspect = gui.width / Mathf.Max(1f, gui.height);
        var half = _board.HalfExtents;
        _cam.orthographicSize = Mathf.Max(half.y, half.x / aspect) * 1.04f;
    }

    // ---- drawing helpers

    private void Line(Vector2 a, Vector2 b, float width, Color c)
    {
        var old = GUI.matrix; var oc = GUI.color;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg, a);
        GUI.color = c;
        GUI.DrawTexture(new Rect(a.x, a.y - width / 2, Vector2.Distance(a, b), width), _white);
        GUI.matrix = old; GUI.color = oc;
    }

    private void Dot(Vector2 p, float radius, Color c)
    {
        var oc = GUI.color; GUI.color = c;
        GUI.DrawTexture(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), _dot);
        GUI.color = oc;
    }

    private void Ring(Vector2 p, float radius, float width, Color c)
    {
        const int seg = 20;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
            Line(p + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius, p + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius, width, c);
        }
    }

    /// <summary>Screen (GUI) position of a district: the middle of its one or two intersections.</summary>
    public Vector2 DistrictPos(int d)
    {
        var vs = Session.Game.Map.Vertices[d];
        var p = _board.VertexScreen(_cam, vs[0]);
        if (vs.Length == 2) p = (p + _board.VertexScreen(_cam, vs[1])) / 2;
        return p;
    }

    private void DrawOutbreakOverlay()
    {
        var g = Session.Game; var ob = g.Outbreak; var map = g.Map; float ui = Ui;
        var linkCol = new Color(1f, 1f, 1f, Mode == Overlay.Outbreak ? 0.45f : 0.25f);
        var transCol = new Color(1f, 0.9f, 0.4f, Mode == Overlay.Outbreak ? 0.55f : 0.35f);
        foreach (var (a, b) in map.Realised) Line(DistrictPos(a), DistrictPos(b), 2 * ui, linkCol);
        foreach (var (a, b) in map.Transport)
        {
            // Transport links (cities linked but not neighbours on the island): dashed.
            Vector2 pa = DistrictPos(a), pb = DistrictPos(b);
            int dashes = Mathf.Max(3, (int)(Vector2.Distance(pa, pb) / (14 * ui)));
            for (int k = 0; k < dashes; k += 2) Line(Vector2.Lerp(pa, pb, k / (float)dashes), Vector2.Lerp(pa, pb, (k + 1) / (float)dashes), 1.6f * ui, transCol);
        }
        for (int d = 0; d < OB.Cards.Cities; d++)
        {
            var p = DistrictPos(d);
            var region = OutbreakViewer.StrainColours[Network.World.Region[d]];
            Dot(p, 8 * ui, new Color(0, 0, 0, 0.85f));
            Dot(p, 6 * ui, region);
            if (ob.Hospital[d])
            {
                Color hc = ob.CityHospital[d] ? new Color(1f, 0.85f, 0.3f) : Color.white;
                _st.Swatch(new Rect(p.x - 7 * ui, p.y - 2 * ui, 14 * ui, 4 * ui), hc);
                _st.Swatch(new Rect(p.x - 2 * ui, p.y - 7 * ui, 4 * ui, 14 * ui), hc);
            }
            if (ob.Quarantined[d]) Ring(p, 11 * ui, 2 * ui, new Color(1f, 0.55f, 0.1f));
            // Cubes: one small square per cube, a row per strain, above the district.
            int row = 0;
            for (int s = 0; s < OB.Strain.Count; s++)
            {
                int k = ob.Cubes[d, s];
                if (k == 0) continue;
                for (int i = 0; i < k; i++)
                {
                    var r = new Rect(p.x - 16 * ui + i * 11 * ui, p.y - 22 * ui - row * 11 * ui, 10 * ui, 10 * ui);
                    _st.Swatch(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), Color.black);
                    _st.Swatch(r, OutbreakViewer.StrainColours[s]);
                }
                row++;
            }
            if (Mode == Overlay.Outbreak || d == SelectedDistrict)
                GUI.Label(new Rect(p.x - 60 * ui, p.y + 5 * ui, 120 * ui, 18 * ui), Network.World.Names[d], _st.Tiny);
            if (d == SelectedDistrict) Ring(p, 15 * ui, 2.5f * ui, Color.white);
        }
        // Pawns: numbered dots in the player's CATAN colour, beside their city.
        for (int pl = 0; pl < g.N; pl++)
        {
            int here = Enumerable.Range(0, pl).Count(q => ob.Location[q] == ob.Location[pl]);
            var p = DistrictPos(ob.Location[pl]) + new Vector2((13 + 12 * here) * ui, 8 * ui);
            Dot(p, 10 * ui, Color.black);
            Dot(p, 8 * ui, BoardRenderer.PlayerColours[pl]);
            GUI.Label(new Rect(p.x - 10 * ui, p.y - 9 * ui, 20 * ui, 18 * ui), "<color=black><b>" + (pl + 1) + "</b></color>", _st.Tiny);
        }
    }

    /// <summary>Combined overlay: buildings in infected districts (they produce nothing).</summary>
    private void DrawBlocked()
    {
        var g = Session.Game; float ui = Ui;
        if (!g.Config.InfectionBlocksProduction) return;
        for (int v = 0; v < g.Catan.Topo.VertexCount; v++)
        {
            if (g.Catan.VertexOwner[v] < 0 || !g.Infected(v)) continue;
            var p = _board.VertexScreen(_cam, v);
            Ring(p, 13 * ui, 3 * ui, new Color(0.95f, 0.1f, 0.1f, 0.95f));
            Line(p + new Vector2(-9, -9) * ui, p + new Vector2(9, 9) * ui, 3 * ui, new Color(0.95f, 0.1f, 0.1f, 0.95f));
        }
    }

    private void DrawAdviceMarker()
    {
        if (!Advice.HasValue) return;
        var a = Advice.Value; float ui = Ui;
        Vector2? p = null;
        if (a.Kind == CKind.MedicalKnight) p = DistrictPos(a.City);
        else if (a.Kind == CKind.Outbreak) { int c = OutbreakTarget(a.O); if (c >= 0) p = DistrictPos(c); }
        else
            switch (a.C.Type)
            {
                case CAT.ActionType.PlaceSettlement: case CAT.ActionType.BuildCity: p = _board.VertexScreen(_cam, a.C.Arg); break;
                case CAT.ActionType.PlaceRoad: p = _board.EdgeScreen(_cam, a.C.Arg); break;
                case CAT.ActionType.MoveRobber: p = _board.HexScreen(_cam, a.C.Arg); break;
            }
        if (p.HasValue) { Ring(p.Value, 20 * ui, 3 * ui, new Color(1f, 0.85f, 0.2f)); Ring(p.Value, 24 * ui, 1.5f * ui, Color.black); }
    }

    private void HandleBoardClick()
    {
        var ev = Event.current;
        if (ev.type != UnityEngine.EventType.MouseDown || ev.button != 0 || !_boardRect.Contains(ev.mousePosition)) return;
        int best = -1; float bd = 26 * Ui;
        for (int d = 0; d < OB.Cards.Cities; d++)
        {
            float dist = Vector2.Distance(DistrictPos(d), ev.mousePosition);
            if (dist < bd) { bd = dist; best = d; }
        }
        SelectedDistrict = best == SelectedDistrict ? -1 : best;
        ev.Use();
    }

    // ---- start screen

    private void DrawStart()
    {
        var st = _st; float ui = Ui;
        st.Background(new Rect(0, 0, Screen.width, Screen.height));
        float w = Mathf.Min(Screen.width - 40, 960 * ui), h = Mathf.Min(Screen.height - 40, 760 * ui);
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h));
        GUILayout.BeginHorizontal();
        GUILayout.Label("CATAN + OUTBREAK", st.Title);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Switch to CATAN", GUILayout.Width(170 * ui))) GameSwitch.Show(GameSwitch.Catan);
        if (GUILayout.Button("Switch to Outbreak", GUILayout.Width(170 * ui))) GameSwitch.Show(GameSwitch.Outbreak);
        if (GUILayout.Button("3D world", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.World);
        if (GUILayout.Button("+ Cradle", GUILayout.Width(110 * ui))) GameSwitch.Show(GameSwitch.Trio);
        GUILayout.EndHorizontal();
        GUILayout.Label("One island, two games. Each turn is your CATAN turn, then your Outbreak turn. Infected districts produce nothing; " +
                        "CATAN cities are hospitals; a Knight can clear a district instead of moving the robber. 10 points win only once all " +
                        "four cures are found, and if the disease wins, everyone loses. Rules: docs/combined/RULES.md (version 2).", st.Small);
        GUILayout.Space(8 * ui);
        GUILayout.BeginVertical(st.Box);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {Players}", st.Label, GUILayout.Width(140 * ui));
        if (GUILayout.Button("−", GUILayout.Width(40 * ui))) Players = Math.Max(3, Players - 1);
        if (GUILayout.Button("+", GUILayout.Width(40 * ui))) Players = Math.Min(6, Players + 1);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Surges:", st.Label, GUILayout.Width(140 * ui));
        int sel = GUILayout.Toolbar(Surges == 0 ? 0 : Surges - 3, new[] { "by player count (rules)", "4 easier", "5", "6 harder" });
        Surges = sel == 0 ? 0 : sel + 3;
        GUILayout.EndHorizontal();
        GUILayout.Space(6 * ui);
        for (int p = 0; p < Players; p++)
        {
            GUILayout.BeginHorizontal();
            var sw = GUILayoutUtility.GetRect(16 * ui, 16 * ui, GUILayout.Width(16 * ui));
            st.Swatch(new Rect(sw.x, sw.y + 3 * ui, 14 * ui, 14 * ui), BoardRenderer.PlayerColours[p]);
            GUILayout.Label($"Seat {p + 1}", st.Label, GUILayout.Width(70 * ui));
            if (GUILayout.Button(Seats[p], GUILayout.Width(220 * ui))) Seats[p] = SeatChoices[(Array.IndexOf(SeatChoices, Seats[p]) + 1) % SeatChoices.Length];
            GUILayout.EndHorizontal();
        }
        GUILayout.Label("Click a seat to cycle: human (you choose every action in both games), the four AI tendencies (pragmatic, altruistic, " +
                        "self-interested, opportunistic: docs/combined/AI.md), the two heuristics side by side, random.", st.Small);
        GUILayout.EndVertical();
        GUILayout.Space(6 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", st.Small, GUILayout.Width(150 * ui));
        SeedText = GUILayout.TextField(SeedText, GUILayout.Width(220 * ui));
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game", GUILayout.Height(44 * ui))) NewGame(newSeed: true);
        if (GUILayout.Button("Watch AI table", GUILayout.Height(44 * ui)))
        {
            for (int p = 0; p < 6; p++) if (Seats[p] == CombinedSession.Human) Seats[p] = "pragmatic";
            NewGame(newSeed: true);
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Replay file:", st.Small, GUILayout.Width(90 * ui));
        ReplayPath = GUILayout.TextField(ReplayPath);
        if (GUILayout.Button("Load Replay", GUILayout.Width(130 * ui))) LoadReplay(ReplayPath);
        GUILayout.EndHorizontal();
        if (Status.Length > 0) GUILayout.Label(Status, st.Small);
        GUILayout.EndArea();
    }

    // ---- side panels

    private void DrawPlayers(Rect r)
    {
        var g = Session.Game; var ob = g.Outbreak; var st = _st; float ui = Ui; var v = _view;
        GUILayout.BeginArea(r);
        GUILayout.Label(Session.IsReplay ? "Replay" : "Players", st.Title);
        _playersScroll = GUILayout.BeginScrollView(_playersScroll);
        for (int p = 0; p < g.N; p++)
        {
            GUILayout.BeginVertical(st.Box);
            var head = GUILayoutUtility.GetRect(10, 22 * ui);
            st.Swatch(new Rect(head.x, head.y + 3 * ui, 16 * ui, 16 * ui), BoardRenderer.PlayerColours[p]);
            bool deciding = !g.IsOver && g.CurrentPlayer == p, turn = g.TurnPlayer == p;
            GUI.Label(new Rect(head.x + 22 * ui, head.y, head.width, head.height),
                $"<b>P{p + 1}</b> <size={Mathf.RoundToInt(12 * ui)}>{Short(Session.Policies[p])}</size>" + (deciding ? "  <color=#ffd84a>◀ deciding</color>" : turn ? "  <color=#aaa>(turn)</color>" : ""), st.Label);
            string vp = v.HiddenVictoryPoints[p] > 0 ? $"{v.ShownVictoryPoints(p)} VP ({v.PublicVictoryPoints[p]} public)" : $"{v.PublicVictoryPoints[p]} VP";
            string extra = (v.LongestRoadHolder == p ? " · Longest Road" : "") + (v.LargestArmyHolder == p ? " · Largest Army" : "");
            GUILayout.Label($"<b>CATAN</b> {vp}{extra} · knights {v.Knights[p]}" + (g.MedicalKnightsBy[p] > 0 ? $" ({g.MedicalKnightsBy[p]} medical)" : ""), st.TinyText);
            if (v.KnowsHand(p))
            {
                var parts = Enumerable.Range(0, 5).Where(c => v.Hand[p][c] > 0).Select(c => $"{v.Hand[p][c]} {Res.Names[c]}").ToList();
                GUILayout.Label("cards: " + (parts.Count > 0 ? string.Join(", ", parts) : "none") + $" · development {v.DevCardCount[p]}", st.TinyText);
            }
            else GUILayout.Label($"cards: {v.HandSize[p]} · development {v.DevCardCount[p]}", st.TinyText);
            GUILayout.Label($"lost to infection: {g.Catan.Stats[p].ResourcesLostToInfection}", st.TinyText);
            GUILayout.Label($"<b>Outbreak</b> {Roles.Names[ob.Role[p]]} in {Network.World.Names[ob.Location[p]]}", st.TinyText);
            foreach (int c in ob.Hand[p].OrderBy(c => OB.Cards.IsEvent(c) ? 9 : Network.World.Region[c]).ThenBy(c => c))
            {
                var cr = GUILayoutUtility.GetRect(10, 15 * ui);
                st.Swatch(new Rect(cr.x, cr.y + 2 * ui, 9 * ui, 11 * ui), OB.Cards.IsEvent(c) ? new Color(1f, 0.85f, 0.3f) : OutbreakViewer.StrainColours[Network.World.Region[c]]);
                GUI.Label(new Rect(cr.x + 14 * ui, cr.y - 2, cr.width, cr.height + 2), OutbreakText.Card(c) + (OB.Cards.IsEvent(c) ? " (event)" : ""), st.TinyText);
            }
            GUILayout.EndVertical();
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawStatus(Rect r)
    {
        var g = Session.Game; var ob = g.Outbreak; var st = _st; float ui = Ui;
        GUILayout.BeginArea(r);
        string state = g.IsOver ? (g.Winner >= 0 ? $"<color=#7f7>P{g.Winner + 1} WINS</color>" : g.CollectiveDefeat ? $"<color=#f77>EVERYONE LOSES ({ob.Defeat})</color>" : "Stopped (turn limit)")
                     : g.Stage == CStage.Catan ? $"CATAN turn {g.Catan.Turn}: P{g.Catan.CurrentPlayer + 1} ({g.Catan.Phase})"
                     : $"Outbreak turn of P{ob.Active + 1}: " + (ob.Phase == OB.Phase.Actions ? $"{ob.ActionsLeft} actions left" : ob.Phase.ToString());
        GUILayout.Label(state, st.Bold);
        if (g.Catan.Turn > 0 && g.Catan.Die1 > 0) GUILayout.Label($"Last roll {g.Catan.Die1 + g.Catan.Die2}", st.Small);
        GUILayout.Label($"Cures {ob.CuredCount} / {g.Config.CuresToWin} needed to win" + (ob.CuredCount >= g.Config.CuresToWin ? " <color=#7f7>(victory open)</color>" : " (no one can win yet)"), st.Small);
        GUILayout.Label($"Outbreaks <b>{ob.Outbreaks}</b> / {ob.Config.OutbreakLimit} · spread rate {ob.SpreadRate} · player deck {ob.PlayerDeck.Count}" + (ob.AllCured ? " (no more draws)" : ""), st.Small);
        var bar = GUILayoutUtility.GetRect(10, 8 * ui);
        st.Swatch(bar, new Color(0.25f, 0.25f, 0.28f));
        st.Swatch(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(ob.Outbreaks / (float)ob.Config.OutbreakLimit), bar.height), new Color(0.9f, 0.3f, 0.25f));
        for (int s = 0; s < OB.Strain.Count; s++)
        {
            var row = GUILayoutUtility.GetRect(10, 17 * ui);
            st.Swatch(new Rect(row.x, row.y + 3 * ui, 11 * ui, 11 * ui), OutbreakViewer.StrainColours[s]);
            string cure = ob.Eradicated[s] ? "<color=#7f7>eradicated</color>" : ob.Cured[s] ? "<color=#7f7>cured</color>" : "not cured";
            GUI.Label(new Rect(row.x + 16 * ui, row.y, row.width, row.height), $"{OB.Strain.Names[s]}: {ob.Supply[s]} cubes left · {cure}", st.TinyText);
        }
        GUILayout.Label($"Hospitals: {ob.HospitalsPlaced} ({g.CityHospitals} CATAN cities) · medical Knights {g.MedicalKnights}", st.TinyText);
        GUILayout.Space(4 * ui);
        GUILayout.Label("Overlay", st.Small);
        Mode = (Overlay)GUILayout.Toolbar((int)Mode, new[] { "CATAN", "Outbreak", "Combined" });
        GUILayout.Label(Mode == Overlay.Catan ? "Board, pieces, numbers and harbours." : Mode == Overlay.Outbreak
            ? "Districts (city dots by region), links (solid: neighbours on the island; dashed: transport), cubes, hospitals (gold = CATAN city), pawns."
            : "Both games; red rings mark buildings in infected districts (they produce nothing).", st.TinyText);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game")) { OnStartScreen = true; }
        if (GUILayout.Button("Restart")) Restart();
        if (GUILayout.Button(Paused ? "Resume" : "Pause")) Paused = !Paused;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Step")) { Paused = true; StepOnce(); }
        if (GUILayout.Button("Back")) StepBack();
        if (GUILayout.Button("Save replay")) SaveReplay();
        GUILayout.EndHorizontal();
        Speed = GUILayout.Toolbar(Speed, SpeedNames);
        if (Session.IsReplay) GUILayout.Label($"Replay: action {Session.Actions.Count} / {Session.ReplayLength}", st.Small);
        if (Status.Length > 0) GUILayout.Label(Status, st.Small);
        if (Session.Explanations.Count > 0 && Session.Explanations[^1] != null && Session.Explanations[^1] != "you")
            GUILayout.Label($"<b>Last AI decision</b> (P{Session.Actors[^1] + 1}): {Format(Session.Explanations[^1])}", st.TinyText);
        if (SelectedDistrict >= 0) DrawDistrict(SelectedDistrict);
        GUILayout.Label("Recent events", st.Bold);
        _logScroll = GUILayout.BeginScrollView(_logScroll);
        for (int i = Session.Feed.Count - 1, shown = 0; i >= 0 && shown < 40; i--, shown++)
            GUILayout.Label(Session.Feed[i], st.TinyText);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawDistrict(int d)
    {
        var g = Session.Game; var ob = g.Outbreak; var net = Network.World;
        var cubes = string.Join(", ", Enumerable.Range(0, 4).Where(s => ob.Cubes[d, s] > 0).Select(s => $"{ob.Cubes[d, s]} {OB.Strain.Names[s]}"));
        var buildings = g.Map.Vertices[d].Where(v => g.Catan.VertexOwner[v] >= 0).Select(v => $"P{g.Catan.VertexOwner[v] + 1} {(g.Catan.VertexCity[v] ? "city" : "settlement")}").ToList();
        GUILayout.BeginVertical(_st.Box);
        GUILayout.Label($"<b>{net.Names[d]}</b> district ({OB.Strain.Names[net.Region[d]]})" + (ob.Hospital[d] ? (ob.CityHospital[d] ? " · city hospital" : " · hospital") : ""), _st.Small);
        GUILayout.Label($"cubes: {(cubes.Length > 0 ? cubes : "none")}" + (cubes.Length > 0 && buildings.Count > 0 ? " — <color=#f77>produces nothing</color>" : ""), _st.TinyText);
        GUILayout.Label("buildings: " + (buildings.Count > 0 ? string.Join(", ", buildings) : "none"), _st.TinyText);
        GUILayout.Label("links: " + string.Join(", ", net.Neighbours[d].Select(n => net.Names[n] + (g.Map.Adjacent[d, n] ? "" : " (transport)"))), _st.TinyText);
        GUILayout.EndVertical();
    }

    // ---- human decisions

    private static int OutbreakTarget(OAction a)
    {
        switch (a.Type)
        {
            case OB.ActionType.Move: case OB.ActionType.DirectFlight: case OB.ActionType.OpenFlight: case OB.ActionType.HospitalHop: return a.Arg;
            case OB.ActionType.CoordinatorMove: return a.Arg2;
            case OB.ActionType.PlayEvent: return a.Arg == OB.Cards.EmergencyFlight ? a.Arg3 : a.Arg == OB.Cards.Lockdown ? -1 : a.Arg2;
            default: return -1;
        }
    }

    /// <summary>Districts an action concerns (for the map filter).</summary>
    private IEnumerable<int> Districts(CAction a)
    {
        var g = Session.Game;
        if (a.Kind == CKind.MedicalKnight) { yield return a.City; yield break; }
        if (a.Kind == CKind.Outbreak)
        {
            int c = OutbreakTarget(a.O);
            if (c < 0 && (a.O.Type == OB.ActionType.Treat || a.O.Type == OB.ActionType.BuildHospital)) c = g.Outbreak.Location[g.Outbreak.CurrentPlayer];
            if (c >= 0) yield return c;
            yield break;
        }
        switch (a.C.Type)
        {
            case CAT.ActionType.PlaceSettlement: case CAT.ActionType.BuildCity: yield return g.Map.DistrictOfVertex[a.C.Arg]; break;
            case CAT.ActionType.PlaceRoad:
                yield return g.Map.DistrictOfVertex[g.Catan.Topo.EdgeA[a.C.Arg]];
                yield return g.Map.DistrictOfVertex[g.Catan.Topo.EdgeB[a.C.Arg]];
                break;
            case CAT.ActionType.MoveRobber:
                foreach (int v in g.Catan.Topo.HexVertices[a.C.Arg]) yield return g.Map.DistrictOfVertex[v];
                break;
        }
    }

    private static string Group(CAction a) =>
        a.Kind == CKind.MedicalKnight ? "Medical Knight" : a.Kind == CKind.Outbreak ? a.O.Type.ToString() : a.C.Type.ToString();

    private void DrawHuman(Rect r)
    {
        var g = Session.Game; var st = _st; float ui = Ui;
        st.Swatch(r, new Color(1f, 0.85f, 0.3f));
        st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        int p = g.CurrentPlayer;
        var legal = Session.Legal().ToList();
        GUILayout.BeginHorizontal();
        string what = g.Stage == CStage.Catan ? $"CATAN, {g.Catan.Phase}" : g.Outbreak.Phase == OB.Phase.Actions ? $"Outbreak, {g.Outbreak.ActionsLeft} actions left" : $"Outbreak, {g.Outbreak.Phase}";
        GUILayout.Label($"<b>Your decision: P{p + 1}</b> — {what}", st.Label);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Suggest", GUILayout.Width(100 * ui))) Suggest();
        if (Advice.HasValue && GUILayout.Button("Do suggestion", GUILayout.Width(140 * ui))) ApplyHuman(Advice.Value);
        GUILayout.EndHorizontal();
        if (AdviceText != null) GUILayout.Label(AdviceText, st.TinyText);
        var groups = legal.Select(Group).Distinct().ToList();
        if (_tab == null || !groups.Contains(_tab)) _tab = groups.FirstOrDefault();
        int sel = GUILayout.Toolbar(Math.Max(0, groups.IndexOf(_tab)), groups.Select(x => $"{x} ({legal.Count(a => Group(a) == x)})").ToArray());
        if (sel >= 0 && sel < groups.Count) _tab = groups[sel];
        var list = legal.Where(a => Group(a) == _tab).ToList();
        if (SelectedDistrict >= 0)
        {
            var filtered = list.Where(a => Districts(a).Contains(SelectedDistrict)).ToList();
            GUILayout.Label(filtered.Count > 0 ? $"Showing actions for {Network.World.Names[SelectedDistrict]} (click it again to show all)" : $"Nothing here concerns {Network.World.Names[SelectedDistrict]}; showing all.", st.TinyText);
            if (filtered.Count > 0) list = filtered;
        }
        else GUILayout.Label("Click a district on the island to filter by place.", st.TinyText);
        _actScroll = GUILayout.BeginScrollView(_actScroll);
        int cols = Mathf.Max(1, (int)(r.width / (320 * ui)));
        for (int i = 0; i < list.Count; i += cols)
        {
            GUILayout.BeginHorizontal();
            for (int j = i; j < Math.Min(list.Count, i + cols); j++)
            {
                var a = list[j];
                string label = Session.ActionText(a);
                if (Advice.HasValue && Advice.Value.Equals(a)) label = "★ " + label;
                if (GUILayout.Button(label, GUILayout.Width(r.width / cols - 12 * ui))) ApplyHuman(a);
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
