using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catan.Core;
using Catan.Runner;
using CatanOutbreak;
using Outbreak.Core;
using Outbreak.Runner;
using Trio;
using UnityEngine;
using CAT = Catan.Core;
using CR = Cradle.Core;
using CRR = Cradle.Runner;
using OB = Outbreak.Core;

/// <summary>
/// CATAN + Outbreak + Cradle (docs/trio/RULES.md, match rules docs/match/RULES.md). The island is the CATAN board with
/// Outbreak drawn over it, as in the CATAN + Outbreak viewer; a fourth overlay, Cradle, shows every city's tableau in
/// the board's place. Seats are trio AIs or one person ("human"); the person chooses from the engine's legal actions
/// in all three games and the links (industry allocation, science cures). Hidden information follows the person's
/// seat: other CATAN hands, other Cradle hands and this round's Cradle choices stay hidden.
/// All rules live in Trio.Engine.dll; this class only calls TrioSession.Step / ApplyHuman / Rewind.
/// </summary>
public sealed class TrioViewer : MonoBehaviour
{
    public enum Overlay { Catan, Outbreak, Combined, Cradle }
    public static readonly float[] Speeds = { 2, 6, 20, 60, 200, 100000 };
    public static readonly string[] SpeedNames = { "2/s", "6/s", "20/s", "60/s", "200/s", "max" };
    /// <summary>"trained AI" seats play the trio network (StreamingAssets/trio_nn.bin), trained with match rules v4.</summary>
    public const string Trained = "trained AI";
    public static readonly string[] SeatChoices = { TrioSession.Human, Trained, "pragmatic", "altruistic", "self-interested", "opportunistic", "random" };
    public static readonly string[] Tendencies = { "pragmatic", "altruistic", "self-interested", "opportunistic" };
    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "trio_nn.bin");
    public static bool HasNetwork => File.Exists(NetworkPath);
    /// <summary>The policy a seat choice stands for: a trained-AI seat is the network with a tendency input that varies by seat.</summary>
    public static string PolicyFor(string seat, int p) => seat == Trained ? $"nn:{NetworkPath}@{Tendencies[p % 4]}" : seat;
    /// <summary>Short name of a seat's policy for the panels.</summary>
    public static string SeatLabel(string policy)
    {
        if (!policy.StartsWith("nn:")) return policy;
        int at = policy.LastIndexOf('@');
        return at > 0 ? $"trained AI ({policy.Substring(at + 1).Split('#')[0]})" : "trained AI";
    }

    // ---- setup
    public bool OnStartScreen = true;
    public int Players = 4;
    /// <summary>True: the match rules (up to three CATAN games, docs/match/RULES.md). False: the original rules (one CATAN game).</summary>
    public bool MatchRules = true;
    public readonly string[] Seats = { TrioSession.Human, "pragmatic", "opportunistic", "altruistic", "self-interested", "pragmatic" };
    public string SeedText = "", ReplayPath = "", Status = "";

    // ---- running
    public TrioSession Session;
    public ulong Seed;
    public bool Paused;
    public int Speed = 2;
    public Overlay Mode = Overlay.Combined;
    public int SelectedDistrict = -1, SelectedCard = -1;
    public TAction? Advice;
    public string AdviceText;
    /// <summary>The adviser's top three (best first) with probabilities, when the adviser is the trained network.</summary>
    public List<(TAction Action, double P)> AdviceRank = new List<(TAction, double)>();
    private TAction? _clicked;          // a person's click, applied in the next Update (the GUI layout must not change mid-pass)
    private Overlay? _autoFrom;         // the overlay to return to after a Cradle decision switched to the Cradle overlay
    private float _carry;
    private string _tab;
    private Vector2 _actScroll, _logScroll, _playersScroll, _tableScroll;
    private Camera _cam, _clear;
    private ViewerStyles _st;
    private BoardRenderer _board;
    private Game _boardGame;
    private GameView _view;
    private Texture2D _dot, _white;
    private Rect _boardRect;
    private TrioSelfTest _selfTest;

    private void Awake()
    {
        // with the trained network present, the default table is you against the trained AIs (StreamingAssets cannot be read in field initialisers)
        if (HasNetwork) for (int p = 1; p < 6; p++) Seats[p] = Trained;
    }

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
        _selfTest = TrioSelfTest.FromCommandLine(this);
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
            if (Seats.Take(Players).Count(x => x == TrioSession.Human) > 1)
                throw new InvalidOperationException("One person per match: the screen hides the other CATAN and Cradle hands from that seat's point of view.");
            if (Seats.Take(Players).Contains(Trained) && !HasNetwork)
                throw new InvalidOperationException("No trained network in StreamingAssets/trio_nn.bin.");
            var cfg = new TrioConfig { Players = Players, Seed = Seed };
            if (MatchRules) cfg = cfg.WithMatchRules();
            Begin(new TrioSession(cfg, Seats.Take(Players).Select(PolicyFor).ToArray()));
            Paused = false;
            Status = "";
        }
        catch (Exception e) { Status = e.Message; }
    }

    public void Restart() => NewGame(newSeed: false);

    private void Begin(TrioSession s)
    {
        Session = s;
        OnStartScreen = false; SelectedDistrict = -1; SelectedCard = -1; Advice = null; AdviceText = null; _clicked = null; _autoFrom = null;
        RebuildBoard();
    }

    private void RebuildBoard()
    {
        _board?.Destroy();
        _boardGame = Session.Game.Catan;
        _view = GameView.Spectator(_boardGame);
        _board = new BoardRenderer(_view);
    }

    public void LoadReplay(string path)
    {
        try
        {
            var r = TrioReplay.Parse(File.ReadAllText(path.Trim().Trim('"')));
            Begin(TrioSession.FromReplay(r));
            Seed = r.Config.Seed; Players = r.Config.Players; MatchRules = r.Config.CatanGames > 1;
            Paused = true;
            Status = $"Replay loaded: {r.Actions.Count} actions. Press Resume or Step.";
        }
        catch (Exception e) { Status = "Could not load replay: " + e.Message; }
    }

    public string SaveReplay(string dir = null)
    {
        dir = dir ?? Path.Combine(Application.persistentDataPath, "replays");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"trio_{Seed}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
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
            while (target > 0 && !Session.IsHuman(Session.Actors[target])) target--;
        Session.Rewind(target);
        Paused = true; Advice = null; AdviceText = null; AdviceRank.Clear(); SelectedCard = -1;
    }

    /// <summary>What a click on an action button does: the action is applied in the next Update.</summary>
    public void Click(TAction a) => _clicked = a;
    public bool ClickPending => _clicked.HasValue;

    public bool ApplyHuman(TAction a)
    {
        bool ok = Session != null && Session.ApplyHuman(a);
        if (!ok) Status = "That action is not legal now.";
        else { Advice = null; AdviceText = null; AdviceRank.Clear(); Status = ""; SelectedCard = -1; }
        return ok;
    }

    public void Suggest()
    {
        if (Session == null || Session.Game.IsOver) return;
        try
        {
            string who = HasNetwork ? "The trained AI" : "The pragmatic AI";
            AdviceRank = Session.Rank(HasNetwork ? PolicyFor(Trained, Session.Game.CurrentPlayer) : "pragmatic", 3, out string why);
            bool offered = AdviceRank.Count > 0;
            Advice = offered ? AdviceRank[0].Action : (TAction?)null;
            if (!offered) AdviceText = $"{who} would propose a trade to another player, which this screen does not offer; choose yourself.";
            else if (AdviceRank.Count == 1) AdviceText = $"{who} suggests: {Session.ActionText(AdviceRank[0].Action)}" + (why != null ? $"  ({Format(why)})" : "");
            else
            {
                AdviceText = $"{who} would pick: " + string.Join("   ", AdviceRank.Select((x, i) => $"{(i == 0 ? "★" : "★" + (i + 1))} {Session.ActionText(x.Action)} ({x.P * 100:0}%)"));
                int at = why?.IndexOf("survival estimate") ?? -1;
                if (at >= 0) AdviceText += "   ·  " + why.Substring(at).TrimEnd(']', ' ');
            }
        }
        catch (Exception e) { AdviceText = "No suggestion: " + e.Message; }
    }

    private string Format(string text) => GameRunner.Format(text, Session.Names);

    private void Update()
    {
        if (_clicked.HasValue) { var a = _clicked.Value; _clicked = null; ApplyHuman(a); }
        _selfTest?.Tick(this);
        if (Session == null || OnStartScreen) return;
        AutoOverlay();
        if (Paused || Session.IsOver || Session.WaitingForHuman) return;
        _carry += Time.deltaTime * Speeds[Speed];
        float budget = Time.realtimeSinceStartup + 0.03f;
        while (_carry >= 1f && !Session.IsOver && !Session.WaitingForHuman && Time.realtimeSinceStartup < budget)
        {
            StepOnce(); _carry -= 1f;
            if (Paused) break;
        }
        if (_carry > 5) _carry = 5;
    }

    /// <summary>A person's Cradle decision shows the Cradle overlay; the board overlay comes back afterwards.</summary>
    private void AutoOverlay()
    {
        bool cradleTurn = Session.WaitingForHuman && Session.Game.Stage == TStage.Cradle;
        if (cradleTurn && Mode != Overlay.Cradle && _autoFrom == null) { _autoFrom = Mode; Mode = Overlay.Cradle; }
        else if (!cradleTurn && _autoFrom != null && Session.WaitingForHuman) { if (Mode == Overlay.Cradle) Mode = _autoFrom.Value; _autoFrom = null; }
    }

    // ---------------------------------------------------------------- GUI

    private float Ui => _st.Ui;
    private TrioGame G => Session.Game;

    private void OnGUI()
    {
        _st.Ensure();
        if (OnStartScreen || Session == null)
        {
            _cam.pixelRect = new Rect(0, 0, 1, 1);
            DrawStart();
            return;
        }
        var g = G;
        if (_boardGame != g.Catan && Event.current.type == UnityEngine.EventType.Layout) RebuildBoard();   // a new CATAN game, or a rewind
        int seat = Session.ViewSeat;
        _view = seat >= 0 ? GameView.ForSeat(g.Catan, seat) : GameView.Spectator(g.Catan);
        if (Event.current.type == UnityEngine.EventType.Layout) _board.Sync(_view);

        float left = 340 * Ui, right = 390 * Ui;
        bool human = Session.WaitingForHuman;
        float bottom = BottomHeight();
        _boardRect = BoardRect();
        if (Mode == Overlay.Cradle)
        {
            _cam.pixelRect = new Rect(0, 0, 1, 1);
            _st.Background(_boardRect);
            DrawTable(new Rect(_boardRect.x + 6, 6, _boardRect.width - 12, _boardRect.height - 12));
        }
        else
        {
            FitCamera(_boardRect);
            if (Mode != Overlay.Outbreak) _board.DrawLabels(_cam, _st.Number, _st.RedNumber, _st.Pips, _st.Harbour);
            if (Mode == Overlay.Outbreak) _st.Swatch(new Rect(_boardRect.x, 0, _boardRect.width, _boardRect.height), new Color(0.05f, 0.07f, 0.12f, 0.72f));
            if (Mode != Overlay.Catan) DrawOutbreakOverlay();
            if (Mode == Overlay.Combined) DrawBlocked();
            DrawAdviceMarker();
            HandleBoardClick();
        }

        _st.Background(new Rect(0, 0, left, Screen.height));
        _st.Background(new Rect(Screen.width - right, 0, right, Screen.height));
        DrawPlayers(new Rect(6, 6, left - 12, Screen.height - 12));
        DrawStatus(new Rect(Screen.width - right + 6, 6, right - 12, Screen.height - 12));
        if (human) DrawHuman(new Rect(left + 6, Screen.height - bottom, Screen.width - left - right - 12, bottom - 6));
    }

    private float BottomHeight() => Session.WaitingForHuman ? (G.Stage == TStage.Cradle ? 300 : 250) * Ui : 0;
    private Rect BoardRect() => new Rect(340 * Ui, 0, Screen.width - 340 * Ui - 390 * Ui, Screen.height - BottomHeight());

    /// <summary>The board camera is placed before the frame renders, so a change of overlay or panel shows at once.</summary>
    private void LateUpdate()
    {
        if (Session == null || OnStartScreen || _board == null || _st == null) return;
        if (Mode == Overlay.Cradle) _cam.pixelRect = new Rect(0, 0, 1, 1);
        else FitCamera(BoardRect());
    }

    private void FitCamera(Rect gui)
    {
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

    public Vector2 DistrictPos(int d)
    {
        var vs = G.Combined.Map.Vertices[d];
        var p = _board.VertexScreen(_cam, vs[0]);
        if (vs.Length == 2) p = (p + _board.VertexScreen(_cam, vs[1])) / 2;
        return p;
    }

    private void DrawOutbreakOverlay()
    {
        var g = G; var ob = g.Outbreak; var map = g.Combined.Map; float ui = Ui;
        var linkCol = new Color(1f, 1f, 1f, Mode == Overlay.Outbreak ? 0.45f : 0.25f);
        var transCol = new Color(1f, 0.9f, 0.4f, Mode == Overlay.Outbreak ? 0.55f : 0.35f);
        foreach (var (a, b) in map.Realised) Line(DistrictPos(a), DistrictPos(b), 2 * ui, linkCol);
        foreach (var (a, b) in map.Transport)
        {
            Vector2 pa = DistrictPos(a), pb = DistrictPos(b);
            int dashes = Mathf.Max(3, (int)(Vector2.Distance(pa, pb) / (14 * ui)));
            for (int k = 0; k < dashes; k += 2) Line(Vector2.Lerp(pa, pb, k / (float)dashes), Vector2.Lerp(pa, pb, (k + 1) / (float)dashes), 1.6f * ui, transCol);
        }
        for (int d = 0; d < OB.Cards.Cities; d++)
        {
            var p = DistrictPos(d);
            Dot(p, 8 * ui, new Color(0, 0, 0, 0.85f));
            Dot(p, 6 * ui, OutbreakViewer.StrainColours[Network.World.Region[d]]);
            if (ob.Hospital[d])
            {
                Color hc = ob.CityHospital[d] ? new Color(1f, 0.85f, 0.3f) : Color.white;
                _st.Swatch(new Rect(p.x - 7 * ui, p.y - 2 * ui, 14 * ui, 4 * ui), hc);
                _st.Swatch(new Rect(p.x - 2 * ui, p.y - 7 * ui, 4 * ui, 14 * ui), hc);
            }
            if (ob.Quarantined[d]) Ring(p, 11 * ui, 2 * ui, new Color(1f, 0.55f, 0.1f));
            if (ob.InOutbreak(d)) Ring(p, 13 * ui + Mathf.PingPong(Time.time * 6, 3) * ui, 2.5f * ui, new Color(0.85f, 0.05f, 0.4f));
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
        for (int pl = 0; pl < g.N; pl++)
        {
            int here = Enumerable.Range(0, pl).Count(q => ob.Location[q] == ob.Location[pl]);
            var p = DistrictPos(ob.Location[pl]) + new Vector2((13 + 12 * here) * ui, 8 * ui);
            Dot(p, 10 * ui, Color.black);
            Dot(p, 8 * ui, BoardRenderer.PlayerColours[pl]);
            GUI.Label(new Rect(p.x - 10 * ui, p.y - 9 * ui, 20 * ui, 18 * ui), "<color=black><b>" + (pl + 1) + "</b></color>", _st.Tiny);
        }
    }

    private void DrawBlocked()
    {
        var g = G; float ui = Ui;
        if (g.Combined.Config.OutbreakBlocksHexes)
            for (int h = 0; h < g.Catan.Topo.HexCount; h++)
            {
                if (!g.Combined.HexInOutbreak(h)) continue;     // a city in outbreak touches this hex: it produces nothing
                var hp = _board.HexScreen(_cam, h);
                var col = new Color(0.75f, 0.05f, 0.35f, 0.9f);
                Ring(hp, 26 * ui, 4 * ui, col);
                Line(hp + new Vector2(-18, -18) * ui, hp + new Vector2(18, 18) * ui, 4 * ui, col);
                Line(hp + new Vector2(-18, 18) * ui, hp + new Vector2(18, -18) * ui, 4 * ui, col);
            }
        if (!g.Combined.Config.InfectionBlocksProduction) return;
        for (int v = 0; v < g.Catan.Topo.VertexCount; v++)
        {
            if (g.Catan.VertexOwner[v] < 0 || !g.Combined.Infected(v)) continue;
            var p = _board.VertexScreen(_cam, v);
            Ring(p, 13 * ui, 3 * ui, new Color(0.95f, 0.1f, 0.1f, 0.95f));
            Line(p + new Vector2(-9, -9) * ui, p + new Vector2(9, 9) * ui, 3 * ui, new Color(0.95f, 0.1f, 0.1f, 0.95f));
        }
    }

    private void DrawAdviceMarker()
    {
        if (!Advice.HasValue || Advice.Value.Kind != TKind.Combined) return;
        var a = Advice.Value.C; float ui = Ui;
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
        float w = Mathf.Min(Screen.width - 40, 1000 * ui), h = Mathf.Min(Screen.height - 40, 800 * ui);
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h));
        GUILayout.BeginHorizontal();
        GUILayout.Label("CATAN + OUTBREAK + CRADLE", st.Title);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("CATAN", GUILayout.Width(100 * ui))) GameSwitch.Show(GameSwitch.Catan);
        if (GUILayout.Button("CATAN + Outbreak", GUILayout.Width(160 * ui))) GameSwitch.Show(GameSwitch.Combined);
        if (GUILayout.Button("Cradle", GUILayout.Width(100 * ui))) GameSwitch.Show(GameSwitch.Cradle);
        if (GUILayout.Button("3D world", GUILayout.Width(110 * ui))) GameSwitch.Show(GameSwitch.World);
        if (GUILayout.Button("Watch (3D island)", GUILayout.Width(160 * ui))) { WatchViewer.OpenAsFaction = false; GameSwitch.Show(GameSwitch.Watch); }
        if (GUILayout.Button("Play in the world", GUILayout.Width(150 * ui))) { WatchViewer.OpenAsFaction = true; GameSwitch.Show(GameSwitch.Watch); }
        GUILayout.EndHorizontal();
        GUILayout.Label("Three games at one table. Each turn you play CATAN; between turns everyone drafts a Cradle card at the same time, " +
                        "and the healers take Outbreak turns. The links: your Cradle production rolls for extra CATAN cards each turn (industry), " +
                        "and every complete set of Cradle science symbols cures a disease. If the disease wins, everyone loses.", st.Small);
        GUILayout.Space(6 * ui);
        GUILayout.BeginVertical(st.Box);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Rules:", st.Label, GUILayout.Width(140 * ui));
        MatchRules = GUILayout.Toolbar(MatchRules ? 0 : 1, new[] { "Match: up to 3 CATAN games", "Original: one CATAN game" }) == 0;
        GUILayout.EndHorizontal();
        GUILayout.Label(MatchRules
            ? "Match rules: 10 points win a CATAN game, and a new one starts on the same board (everyone keeps two settlements on their best spots; " +
              "roads and cities go). The third game runs on. An Outbreak turn comes every 6th turn and a Cradle round every 6th turn; the match ends " +
              "when every disease is cured and Cradle's third era is scored. Most CATAN wins takes the match (ties: Cradle score). About 110 turns. " +
              "Every 2 Cradle shields give your healer an extra Outbreak action (at most 2). A city in outbreak (until treated below 3 cubes) stops " +
              "every CATAN hex around it (purple cross). The disease is hard: the trained AIs survive about half their matches."
            : "Original rules: one CATAN game; 10 points win only once all four cures are found and Cradle's three eras are complete. " +
              "Every turn has an Outbreak turn and a Cradle round. About 36 turns.", st.TinyText);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {Players}", st.Label, GUILayout.Width(140 * ui));
        if (GUILayout.Button("−", GUILayout.Width(40 * ui))) Players = Math.Max(3, Players - 1);
        if (GUILayout.Button("+", GUILayout.Width(40 * ui))) Players = Math.Min(6, Players + 1);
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
        GUILayout.Label("Click a seat to cycle: human (you choose every action in all three games; one person per match), the four AI tendencies " +
                        "(pragmatic, altruistic, self-interested, opportunistic), random; trained AI = the trio network trained on these rules." +
                        (HasNetwork ? "" : " (No trained network in StreamingAssets/trio_nn.bin.)"), st.Small);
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
            for (int p = 0; p < 6; p++) if (Seats[p] == TrioSession.Human) Seats[p] = HasNetwork ? Trained : "pragmatic";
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

    private bool ShowsCradleHand(int p) => Session.ViewSeat < 0 || p == Session.ViewSeat;

    private void DrawPlayers(Rect r)
    {
        var g = G; var ob = g.Outbreak; var st = _st; float ui = Ui; var v = _view;
        GUILayout.BeginArea(r);
        GUILayout.Label(Session.IsReplay ? "Replay" : "Players", st.Title);
        _playersScroll = GUILayout.BeginScrollView(_playersScroll);
        for (int p = 0; p < g.N; p++)
        {
            GUILayout.BeginVertical(st.Box);
            var head = GUILayoutUtility.GetRect(10, 22 * ui);
            st.Swatch(new Rect(head.x, head.y + 3 * ui, 16 * ui, 16 * ui), BoardRenderer.PlayerColours[p]);
            bool deciding = !g.IsOver && g.CurrentPlayer == p, turn = g.TurnPlayer == p;
            string wins = g.MatchRules ? $"  <color=#ffd84a>{new string('★', g.CatanWins[p])}</color>" : "";
            string me = Session.ViewSeat == p ? " (you)" : "";
            GUI.Label(new Rect(head.x + 22 * ui, head.y, head.width, head.height),
                $"<b>P{p + 1}</b>{me} <size={Mathf.RoundToInt(12 * ui)}>{SeatLabel(Session.Policies[p])}</size>{wins}" + (deciding ? "  <color=#ffd84a>◀ deciding</color>" : turn ? "  <color=#aaa>(turn)</color>" : ""), st.Label);
            string vp = v.HiddenVictoryPoints[p] > 0 ? $"{v.ShownVictoryPoints(p)} VP ({v.PublicVictoryPoints[p]} public)" : $"{v.PublicVictoryPoints[p]} VP";
            string extra = (v.LongestRoadHolder == p ? " · Longest Road" : "") + (v.LargestArmyHolder == p ? " · Largest Army" : "");
            GUILayout.Label($"<b>CATAN</b> {vp}{extra} · knights {v.Knights[p]}" + (g.Combined.MedicalKnightsBy[p] > 0 ? $" ({g.Combined.MedicalKnightsBy[p]} medical)" : ""), st.TinyText);
            if (v.KnowsHand(p))
            {
                var parts = Enumerable.Range(0, 5).Where(c => v.Hand[p][c] > 0).Select(c => $"{v.Hand[p][c]} {Res.Names[c]}").ToList();
                GUILayout.Label("cards: " + (parts.Count > 0 ? string.Join(", ", parts) : "none") + $" · development {v.DevCardCount[p]}", st.TinyText);
            }
            else GUILayout.Label($"cards: {v.HandSize[p]} · development {v.DevCardCount[p]}", st.TinyText);
            GUILayout.Label($"industry cards {g.IndustryCards[p]} · lost to infection {g.Catan.Stats[p].ResourcesLostToInfection}", st.TinyText);
            var c = g.Cradle.Cities[p]; var sheet = g.CradleScore(p);
            GUILayout.Label($"<b>Cradle</b> ({CRR.CradleText.SeatNames[p]}) {sheet.Total} pts · {c.Coins} coins · {c.Shields} shields · science {c.Science[0]}/{c.Science[1]}/{c.Science[2]}" +
                            $" ({c.ScienceSets} sets, {g.ScienceCuresBy[p]} cures) · monument {c.Stages}/{c.StageCount}", st.TinyText);
            if (!g.Cradle.IsOver)
                GUILayout.Label(ShowsCradleHand(p) ? $"Cradle hand: {g.Cradle.Hands[p].Count} cards" + (g.Cradle.HasPending[p] ? " · chosen" : "")
                                                   : $"Cradle hand: {g.Cradle.Hands[p].Count} cards (hidden)" + (g.Cradle.HasPending[p] ? " · ✓ chosen" : ""), st.TinyText);
            int bonus = g.ShieldActions ? g.ShieldBonus(p) : 0;
            GUILayout.Label($"<b>Outbreak</b> {Roles.Names[ob.Role[p]]} in {Network.World.Names[ob.Location[p]]}" +
                            (g.ShieldActions ? $" · <color=#ffd84a>+{bonus} action{(bonus == 1 ? "" : "s")} from shields</color>" : ""), st.TinyText);
            foreach (int card in ob.Hand[p].OrderBy(x => OB.Cards.IsEvent(x) ? 9 : Network.World.Region[x]).ThenBy(x => x))
            {
                var cr = GUILayoutUtility.GetRect(10, 15 * ui);
                st.Swatch(new Rect(cr.x, cr.y + 2 * ui, 9 * ui, 11 * ui), OB.Cards.IsEvent(card) ? new Color(1f, 0.85f, 0.3f) : OutbreakViewer.StrainColours[Network.World.Region[card]]);
                GUI.Label(new Rect(cr.x + 14 * ui, cr.y - 2, cr.width, cr.height + 2), OutbreakText.Card(card) + (OB.Cards.IsEvent(card) ? " (event)" : ""), st.TinyText);
            }
            GUILayout.EndVertical();
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private string StateText()
    {
        var g = G; var ob = g.Outbreak;
        if (g.IsOver) return g.Winner >= 0 ? $"<color=#7f7>{g.ResultText.ToUpperInvariant()}</color>" : g.CollectiveDefeat ? $"<color=#f77>EVERYONE LOSES ({ob.Defeat})</color>" : "Stopped (turn limit)";
        switch (g.Stage)
        {
            case TStage.Combined:
                return g.Combined.Stage == CStage.Catan
                    ? (g.MatchRules ? $"CATAN game {g.CatanGamesStarted}, " : "CATAN ") + $"turn {g.Catan.Turn}: P{g.Catan.CurrentPlayer + 1} ({g.Catan.Phase})"
                    : $"Outbreak turn of P{ob.Active + 1}: " + (ob.Phase == OB.Phase.Actions ? $"{ob.ActionsLeft} actions left" : ob.Phase.ToString());
            case TStage.Cradle: return $"Cradle era {g.Cradle.Era}, round {g.Cradle.Round}: everyone drafts" + (Session.WaitingForHuman ? " (your choice)" : "");
            case TStage.Cure: return $"P{g.CurrentPlayer + 1} chooses a disease to cure with science";
            case TStage.Industry: return $"P{g.CurrentPlayer + 1} allocates either/or industry";
            default: return "";
        }
    }

    private static string InTurns(int k) => k <= 1 ? "after this turn" : $"in {k} turns";

    private void DrawStatus(Rect r)
    {
        var g = G; var ob = g.Outbreak; var st = _st; float ui = Ui; var cc = g.Combined.Config;
        GUILayout.BeginArea(r);
        GUILayout.Label(StateText(), st.Bold);
        if (g.Catan.Turn > 0 && g.Catan.Die1 > 0) GUILayout.Label($"Last roll {g.Catan.Die1 + g.Catan.Die2} · match turn {g.MatchTurn}", st.Small);
        if (g.MatchRules)
        {
            string wins = string.Join(", ", Enumerable.Range(0, g.N).Where(p => g.CatanWins[p] > 0).Select(p => $"P{p + 1} {g.CatanWins[p]}"));
            GUILayout.Label($"<b>Match</b>: CATAN game {g.CatanGamesStarted} of {g.Config.CatanGames}" + (g.CatanGamesStarted == g.Config.CatanGames ? " (runs on to the end)" : " (10 points win it)") +
                            $" · CATAN wins: {(wins.Length > 0 ? wins : "none yet")}", st.Small);
            GUILayout.Label("The match ends when every disease is cured and Cradle is complete; most CATAN wins takes it (ties: Cradle score).", st.TinyText);
        }
        else
            GUILayout.Label($"10 points win once {cc.CuresToWin} cures are found" + (g.Config.RequireEras ? " and Cradle is complete" : "") + ".", st.TinyText);
        if (!g.IsOver)
        {
            int oe = Math.Max(1, cc.OutbreakEvery), de = Math.Max(1, g.Config.DraftEvery);
            string outbreakNext = oe == 1 ? "every turn" : InTurns(oe - g.Combined.PrimaryTurnsCompleted % oe);
            string cradleNext = g.Cradle.IsOver ? "complete" : de == 1 ? "every turn" : InTurns(de - g.PrimaryTurns % de);
            GUILayout.Label($"Next Outbreak turn: {outbreakNext} · next Cradle round: {cradleNext}", st.TinyText);
        }
        GUILayout.Label($"Cures {ob.CuredCount} / {cc.CuresToWin} ({ob.CuresDiscovered} by cards, {g.ScienceCures} by science) · {cc.CureCards} cards per cure", st.Small);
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
        string era = g.Cradle.IsOver ? "complete" : $"era {g.Cradle.Era}, round {g.Cradle.Round}";
        GUILayout.Label($"<b>Cradle</b> {era} · science sets so far {g.ScienceCures + g.ScienceSetsWasted}", st.TinyText);
        GUILayout.Space(4 * ui);
        Mode = (Overlay)GUILayout.Toolbar((int)Mode, new[] { "CATAN", "Outbreak", "Both", "Cradle" });
        if (_autoFrom != null && Mode != Overlay.Cradle) _autoFrom = null;
        GUILayout.Label(Mode == Overlay.Catan ? "Board, pieces, numbers and harbours." : Mode == Overlay.Outbreak
            ? "Districts, links (dashed: transport), cubes, hospitals (gold = CATAN city), pawns."
            : Mode == Overlay.Combined ? "Both games; red rings mark buildings in infected districts (they produce nothing)."
            : "Every Cradle city: monument, buildings, coins, shields, science and score.", st.TinyText);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game")) OnStartScreen = true;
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
        if (Session.Explanations.Count > 0 && Session.Explanations[^1] != null && Session.Explanations[^1] != "you" && Session.ViewSeat < 0)
            GUILayout.Label($"<b>Last AI decision</b> (P{Session.Actors[^1] + 1}): {Format(Session.Explanations[^1])}", st.TinyText);
        if (SelectedDistrict >= 0) DrawDistrict(SelectedDistrict);
        GUILayout.Label("Recent events", st.Bold);
        _logScroll = GUILayout.BeginScrollView(_logScroll);
        for (int i = Session.Feed.Count - 1, shown = 0; i >= 0 && shown < 50; i--, shown++)
            GUILayout.Label(Session.Feed[i], st.TinyText);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawDistrict(int d)
    {
        var g = G; var ob = g.Outbreak; var net = Network.World; var map = g.Combined.Map;
        var cubes = string.Join(", ", Enumerable.Range(0, 4).Where(s => ob.Cubes[d, s] > 0).Select(s => $"{ob.Cubes[d, s]} {OB.Strain.Names[s]}"));
        var buildings = map.Vertices[d].Where(v => g.Catan.VertexOwner[v] >= 0).Select(v => $"P{g.Catan.VertexOwner[v] + 1} {(g.Catan.VertexCity[v] ? "city" : "settlement")}").ToList();
        GUILayout.BeginVertical(_st.Box);
        GUILayout.Label($"<b>{net.Names[d]}</b> district ({OB.Strain.Names[net.Region[d]]})" + (ob.Hospital[d] ? (ob.CityHospital[d] ? " · city hospital" : " · hospital") : ""), _st.Small);
        GUILayout.Label($"cubes: {(cubes.Length > 0 ? cubes : "none")}" + (cubes.Length > 0 && buildings.Count > 0 ? " — <color=#f77>produces nothing</color>" : ""), _st.TinyText);
        GUILayout.Label("buildings: " + (buildings.Count > 0 ? string.Join(", ", buildings) : "none"), _st.TinyText);
        GUILayout.Label("links: " + string.Join(", ", net.Neighbours[d].Select(n => net.Names[n] + (map.Adjacent[d, n] ? "" : " (transport)"))), _st.TinyText);
        GUILayout.EndVertical();
    }

    // ---- the Cradle overlay: one tableau per seat

    private void DrawTable(Rect r)
    {
        var g = G; float ui = Ui;
        int n = g.N, cols = n <= 4 ? 2 : 3, rows = (n + cols - 1) / cols;
        float cw = r.width / cols, ch = Mathf.Max(250 * ui, r.height / rows);
        _tableScroll = GUI.BeginScrollView(r, _tableScroll, new Rect(0, 0, r.width - 20, ch * rows));
        int first = Session.ViewSeat >= 0 ? Session.ViewSeat : 0;
        for (int i = 0; i < n; i++)
        {
            int s = (first + i) % n;
            DrawCity(new Rect((i % cols) * cw + 3, (i / cols) * ch + 3, cw - 6 - (i % cols == cols - 1 ? 14 : 0), ch - 6), s);
        }
        GUI.EndScrollView();
    }

    private void DrawCity(Rect r, int s)
    {
        var g = G; var cg = g.Cradle; var st = _st; float ui = Ui; var c = cg.Cities[s]; var cat = cg.Cat;
        bool deciding = !g.IsOver && g.Stage == TStage.Cradle && g.CurrentPlayer == s, me = s == Session.ViewSeat;
        st.Swatch(r, deciding ? new Color(1f, 0.85f, 0.3f) : me ? new Color(0.5f, 0.75f, 1f) : new Color(0.25f, 0.25f, 0.3f));
        st.Swatch(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), new Color(0.13f, 0.13f, 0.16f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 8, r.y + 5, r.width - 16, r.height - 10));
        var head = GUILayoutUtility.GetRect(10, 22 * ui);
        st.Swatch(new Rect(head.x, head.y + 3 * ui, 16 * ui, 16 * ui), BoardRenderer.PlayerColours[s]);
        var sheet = cg.Score(s);
        GUI.Label(new Rect(head.x + 22 * ui, head.y, head.width, head.height),
            $"<b>P{s + 1}</b>{(me ? " (you)" : "")} <size={Mathf.RoundToInt(12 * ui)}>Cradle {CRR.CradleText.SeatNames[s]}</size>   <b>{sheet.Total} pts</b>" +
            (deciding ? "  <color=#ffd84a>◀ deciding</color>" : !cg.IsOver && cg.HasPending[s] ? "  <color=#9c9>✓ chosen</color>" : ""), st.Label);
        var m = c.MonumentDef;
        string stages = string.Join(" ", c.StageDefs.Select((d, k) => k < c.Stages ? $"<color=#ffd84a>[{k + 1}]</color>" : $"[{k + 1}]"));
        GUILayout.Label($"<b>{m.Name}</b> side {"AB"[c.Side]} · stages {stages} · makes {CR.Res.Names[m.StartGood]}", st.TinyText);
        if (c.NextStage != null) GUILayout.Label($"next stage costs {CostText(c.NextStage.Cost)}: {CRR.CradleText.Describe(c.NextStage.E.Text)}", st.TinyText);
        GUILayout.Label($"<b>{c.Coins}</b> coins · <b>{c.Shields}</b> shields · science: stars {c.Science[0]}, healing {c.Science[1]}, mechanics {c.Science[2]}" +
                        (c.Science[3] > 0 ? $", any {c.Science[3]}" : "") + $" ({c.ScienceSets} sets) · conflicts +{c.Victories}/−{c.Defeats}", st.TinyText);
        GUILayout.Label("produces: " + ProductionText(c) + $" · left P{cg.Left(s) + 1}, right P{cg.Right(s) + 1}", st.TinyText);
        GUILayout.Label($"military {sheet.Military} · treasury {sheet.Treasury} · monument {sheet.Monument} · civic {sheet.Civic} · commerce {sheet.Commerce} · guilds {sheet.Guilds} · science {sheet.Science}", st.TinyText);
        for (int col = 0; col < CR.Colours.Count; col++)
        {
            var built = c.Built.Where(id => (int)cat[id].Colour == col).ToList();
            if (built.Count == 0) continue;
            var row = GUILayoutUtility.GetRect(10, 16 * ui);
            st.Swatch(new Rect(row.x, row.y + 2 * ui, 10 * ui, 12 * ui), CradleViewer.ColourOf[col]);
            GUI.Label(new Rect(row.x + 14 * ui, row.y - 1, row.width - 14 * ui, row.height + 2), $"<b>{CR.Colours.Names[col]}</b>: " + string.Join(", ", built.Select(id => cat[id].Name)), st.TinyText);
        }
        if (c.Built.Count == 0) GUILayout.Label("(nothing built yet)", st.TinyText);
        if (!cg.IsOver)
        {
            if (ShowsCradleHand(s))
                GUILayout.Label($"<b>hand</b> ({cg.Hands[s].Count}): " + string.Join(", ", cg.Hands[s].Select(id => $"<color=#{ColorUtility.ToHtmlStringRGB(CradleViewer.ColourOf[(int)cat[id].Colour])}>{cat[id].Name}</color>")), st.TinyText);
            else GUILayout.Label($"hand: {cg.Hands[s].Count} cards (hidden)", st.TinyText);
        }
        GUILayout.EndArea();
    }

    private static string CostText(int[] cost)
    {
        var parts = new List<string>();
        for (int r = 0; r < cost.Length; r++) if (cost[r] > 0) parts.Add(cost[r] > 1 ? $"{cost[r]} {CR.Res.Names[r]}" : CR.Res.Names[r]);
        return parts.Count == 0 ? "nothing" : string.Join(" + ", parts);
    }

    private static string CardCost(CR.CardDef d)
    {
        string goods = CostText(d.Cost);
        if (d.CoinCost > 0) return goods == "nothing" ? $"{d.CoinCost} coin" : $"{goods} + {d.CoinCost} coin";
        return goods == "nothing" ? "free" : goods;
    }

    private static string ProductionText(CR.City c)
    {
        var parts = new List<string>();
        for (int r = 0; r < CR.Res.Count; r++) if (c.OwnFixed[r] > 0) parts.Add(c.OwnFixed[r] > 1 ? $"{c.OwnFixed[r]} {CR.Res.Names[r]}" : CR.Res.Names[r]);
        foreach (var mask in c.OwnChoice)
            parts.Add(string.Join("/", Enumerable.Range(0, CR.Res.Count).Where(r => (mask & (1 << r)) != 0).Select(r => CR.Res.Codes[r])));
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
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

    private IEnumerable<int> Districts(CAction a)
    {
        var g = G; var map = g.Combined.Map;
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
            case CAT.ActionType.PlaceSettlement: case CAT.ActionType.BuildCity: yield return map.DistrictOfVertex[a.C.Arg]; break;
            case CAT.ActionType.PlaceRoad:
                yield return map.DistrictOfVertex[g.Catan.Topo.EdgeA[a.C.Arg]];
                yield return map.DistrictOfVertex[g.Catan.Topo.EdgeB[a.C.Arg]];
                break;
            case CAT.ActionType.MoveRobber:
                foreach (int v in g.Catan.Topo.HexVertices[a.C.Arg]) yield return map.DistrictOfVertex[v];
                break;
        }
    }

    private static string Group(CAction a) =>
        a.Kind == CKind.MedicalKnight ? "Medical Knight" : a.Kind == CKind.Outbreak ? a.O.Type.ToString() : a.C.Type.ToString();

    private void DrawHuman(Rect r)
    {
        var g = G; var st = _st; float ui = Ui;
        st.Swatch(r, new Color(1f, 0.85f, 0.3f));
        st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        var legal = Session.Legal().ToList();
        GUILayout.BeginHorizontal();
        GUILayout.Label($"<b>Your decision: P{g.CurrentPlayer + 1}</b> — {DecisionTitle()}", st.Label);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Suggest", GUILayout.Width(100 * ui))) Suggest();
        if (Advice.HasValue && GUILayout.Button("Do suggestion", GUILayout.Width(140 * ui))) Click(Advice.Value);
        GUILayout.EndHorizontal();
        if (AdviceText != null) GUILayout.Label(AdviceText, st.TinyText);
        switch (g.Stage)
        {
            case TStage.Combined: DrawBoardChoices(r, legal); break;
            case TStage.Cradle: DrawCradleChoices(r, legal); break;
            default: DrawLinkChoices(r, legal); break;
        }
        GUILayout.EndArea();
    }

    private string DecisionTitle()
    {
        var g = G;
        switch (g.Stage)
        {
            case TStage.Combined:
                return g.Combined.Stage == CStage.Catan ? $"CATAN, {g.Catan.Phase}"
                     : g.Outbreak.Phase == OB.Phase.Actions ? $"Outbreak, {g.Outbreak.ActionsLeft} actions left" : $"Outbreak, {g.Outbreak.Phase}";
            case TStage.Cradle:
                return g.Cradle.Phase == CR.Phase.DiscardBuild ? "Cradle: your monument lets you build one card from the discard pile for free"
                     : $"Cradle era {g.Cradle.Era}, round {g.Cradle.Round}: pick a card, then build it, tuck it under your monument, or sell it for {g.Cradle.Config.SellBase + g.Cradle.Era} coins";
            case TStage.Cure: return "your Cradle science set cures a disease: choose which";
            case TStage.Industry: return "your Cradle production has either/or symbols: choose which CATAN cards they roll for this turn";
            default: return "";
        }
    }

    private void Button(string label, TAction a, float width)
    {
        int rank = AdviceRank.FindIndex(x => x.Action.Equals(a));
        if (Advice.HasValue && Advice.Value.Equals(a)) label = "★ " + label;
        else if (rank > 0) label = $"★{rank + 1} " + label;
        if (GUILayout.Button(label, GUILayout.Width(width))) Click(a);
    }

    private void DrawBoardChoices(Rect r, List<TAction> legal)
    {
        var st = _st; float ui = Ui;
        var groups = legal.Select(a => Group(a.C)).Distinct().ToList();
        if (_tab == null || !groups.Contains(_tab)) _tab = groups.FirstOrDefault();
        int sel = GUILayout.Toolbar(Math.Max(0, groups.IndexOf(_tab)), groups.Select(x => $"{x} ({legal.Count(a => Group(a.C) == x)})").ToArray());
        if (sel >= 0 && sel < groups.Count) _tab = groups[sel];
        var list = legal.Where(a => Group(a.C) == _tab).ToList();
        if (SelectedDistrict >= 0)
        {
            var filtered = list.Where(a => Districts(a.C).Contains(SelectedDistrict)).ToList();
            GUILayout.Label(filtered.Count > 0 ? $"Showing actions for {Network.World.Names[SelectedDistrict]} (click it again to show all)" : $"Nothing here concerns {Network.World.Names[SelectedDistrict]}; showing all.", st.TinyText);
            if (filtered.Count > 0) list = filtered;
        }
        else GUILayout.Label(Mode == Overlay.Cradle ? "Switch the overlay to Both to see the island." : "Click a district on the island to filter by place.", st.TinyText);
        _actScroll = GUILayout.BeginScrollView(_actScroll);
        int cols = Mathf.Max(1, (int)(r.width / (320 * ui)));
        for (int i = 0; i < list.Count; i += cols)
        {
            GUILayout.BeginHorizontal();
            for (int j = i; j < Math.Min(list.Count, i + cols); j++) Button(Session.ActionText(list[j]), list[j], r.width / cols - 12 * ui);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
    }

    private void DrawCradleChoices(Rect r, List<TAction> legal)
    {
        var g = G; var cg = g.Cradle; var cat = cg.Cat; var st = _st; float ui = Ui;
        int p = g.CurrentPlayer;
        _actScroll = GUILayout.BeginScrollView(_actScroll);
        if (cg.Phase == CR.Phase.DiscardBuild)
        {
            foreach (var a in legal)
                Button(a.D.Type == CR.ActionType.Skip ? "skip" : $"{Session.ActionText(a)} — {CRR.CradleText.Describe(cat[a.D.Card].E.Text)}", a, r.width - 40 * ui);
        }
        else
        {
            var hand = cg.Hands[p];
            if (SelectedCard >= 0 && hand.Contains(SelectedCard))
            {
                GUILayout.Label($"<b>{cat[SelectedCard].Name}</b>: choose how to play it", st.TinyText);
                GUILayout.BeginHorizontal();
                foreach (var a in legal.Where(a => a.D.Card == SelectedCard)) Button(Session.ActionText(a), a, Mathf.Min(360 * ui, r.width / 3));
                GUILayout.EndHorizontal();
                if (!legal.Any(a => a.D.Card == SelectedCard && a.D.Type != CR.ActionType.Sell)) GUILayout.Label("You cannot afford this card (or already own one with this name); you can still sell it.", st.TinyText);
            }
            else GUILayout.Label("Click a card to see how you can play it. The Cradle overlay above shows every city.", st.TinyText);
            int cols = Mathf.Max(1, (int)(r.width / (250 * ui)));
            var cardStyle = new GUIStyle(GUI.skin.button) { richText = true, fontSize = Mathf.RoundToInt(12 * ui), wordWrap = true };
            for (int i = 0; i < hand.Count; i += cols)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(hand.Count, i + cols); j++)
                {
                    var d = cat[hand[j]];
                    var old = GUI.backgroundColor;
                    GUI.backgroundColor = hand[j] == SelectedCard ? Color.white : CradleViewer.ColourOf[(int)d.Colour];
                    string star = Advice.HasValue && Advice.Value.Kind == TKind.Cradle && Advice.Value.D.Card == hand[j] ? "★ " : "";
                    string label = $"{star}<b>{d.Name}</b>\n{CR.Colours.Names[(int)d.Colour]} · cost {CardCost(d)}\n{CRR.CradleText.Describe(d.E.Text)}";
                    if (GUILayout.Button(label, cardStyle, GUILayout.Width(r.width / cols - 12 * ui), GUILayout.Height(62 * ui))) SelectedCard = hand[j];
                    GUI.backgroundColor = old;
                }
                GUILayout.EndHorizontal();
            }
        }
        GUILayout.EndScrollView();
    }

    private void DrawLinkChoices(Rect r, List<TAction> legal)
    {
        var g = G; var st = _st; float ui = Ui; var ob = g.Outbreak;
        if (g.Stage == TStage.Cure)
        {
            GUILayout.Label("A cured disease no longer needs cards to treat; one with no cubes left on the island is eradicated.", st.TinyText);
            GUILayout.BeginHorizontal();
            foreach (var a in legal)
            {
                int s = a.Arg, cubes = 0;
                for (int c = 0; c < OB.Cards.Cities; c++) cubes += ob.Cubes[c, s];
                var old = GUI.backgroundColor; GUI.backgroundColor = OutbreakViewer.StrainColours[s];
                Button($"Cure {OB.Strain.Names[s]} ({cubes} cubes on the island)", a, Mathf.Min(300 * ui, r.width / Math.Max(1, legal.Count) - 10 * ui));
                GUI.backgroundColor = old;
            }
            GUILayout.EndHorizontal();
        }
        else
        {
            GUILayout.Label($"Each CATAN card type with n symbols rolls once: success chance 1 − {g.Config.IndustryBase}^n (n = 1: {g.Config.SuccessChance(1) * 100:0}%, 2: {g.Config.SuccessChance(2) * 100:0}%, 3: {g.Config.SuccessChance(3) * 100:0}%); " +
                            $"at most {g.Config.IndustryMaxCards} cards a turn.", st.TinyText);
            _actScroll = GUILayout.BeginScrollView(_actScroll);
            int cols = Mathf.Max(1, (int)(r.width / (300 * ui)));
            for (int i = 0; i < legal.Count; i += cols)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(legal.Count, i + cols); j++) Button(Session.ActionText(legal[j]), legal[j], r.width / cols - 12 * ui);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }
    }
}
