using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cradle.Core;
using Cradle.Runner;
using Cradle.Training;
using UnityEngine;

/// <summary>
/// The Cradle viewer (IMGUI only, no scene objects). One tableau per seat: monument and stages, built cards grouped
/// by colour, production, coins, shields, science symbols and sets, conflict tokens, neighbours and the running score
/// breakdown; era, round, pass direction, controls and recent events at the side.
/// Spectator mode (no person seated, or a replay) shows every hand and each AI's reason. When a person plays, other
/// hands, this round's choices of other seats, tucked stage cards and AI reasons stay hidden; the person picks from
/// the engine's legal actions for their own hand. All rules live in Cradle.Engine.dll; this class only calls
/// CradleSession.Step / ApplyHuman / Rewind.
/// </summary>
public sealed class CradleViewer : MonoBehaviour
{
    public static readonly Color[] ColourOf =
    {
        new Color(0.62f, 0.42f, 0.24f), new Color(0.62f, 0.64f, 0.68f), new Color(0.30f, 0.52f, 0.92f), new Color(0.95f, 0.80f, 0.22f),
        new Color(0.88f, 0.27f, 0.25f), new Color(0.30f, 0.75f, 0.38f), new Color(0.62f, 0.40f, 0.85f),
    };
    public static readonly Color[] SeatColour =
    {
        new Color(0.92f, 0.32f, 0.30f), new Color(0.38f, 0.58f, 1f), new Color(1f, 0.82f, 0.25f), new Color(0.35f, 0.82f, 0.42f),
        new Color(0.70f, 0.45f, 0.95f), new Color(0.20f, 0.78f, 0.78f), new Color(0.92f, 0.92f, 0.92f),
    };
    public static readonly float[] Speeds = { 1, 3, 8, 25, 80, 100000 };
    public static readonly string[] SpeedNames = { "1/s", "3/s", "8/s", "25/s", "80/s", "max" };
    public static readonly string[] SeatChoices = { CradleSession.Human, "balanced", "industrial", "scientific", "militaristic", "civilian", "monument", "random", "nn" };

    // ---- setup (start screen)
    public bool OnStartScreen = true;
    public int Players = 4, Sides = -1;
    public readonly string[] Seats = { CradleSession.Human, "balanced", "industrial", "scientific", "militaristic", "civilian", "monument" };
    public string SeedText = "", ReplayPath = "", Status = "";

    // ---- running
    public CradleSession Session;
    public ulong Seed;
    public bool Paused;
    public int Speed = 2;
    public int SelectedCard = -1;
    public string AdviceText;
    public CAction? Advice;
    public readonly List<NeuralCradlePolicy.Suggestion> Top = new List<NeuralCradlePolicy.Suggestion>();
    private float _carry;
    private CAction? _clicked;   // a person's click, applied in the next Update so the layout does not change during a GUI pass
    private Vector2 _tableScroll, _logScroll, _actScroll;
    private Camera _cam;
    private ViewerStyles _st;
    private CradleSelfTest _selfTest;

    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "cradle_nn.bin");
    public static bool HasNetwork => File.Exists(NetworkPath);

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.09f, 0.09f, 0.11f);
        _cam.cullingMask = 0;
        _st = new ViewerStyles();
        Application.targetFrameRate = 60;
        NeuralCradlePolicy.Register();
        _selfTest = CradleSelfTest.FromCommandLine(this);
    }

    // ---------------------------------------------------------------- session control

    public static string PolicyName(string seat) => seat == "nn" ? "nn:" + NetworkPath : seat;
    public static string Short(string policy) => policy.StartsWith("nn:") ? "nn" : policy;

    /// <summary>True when every hand and AI reason may be shown (no person playing, or a replay).</summary>
    public bool Spectator => Session == null || !Session.HasHuman;
    /// <summary>The seat whose point of view the screen takes when a person plays.</summary>
    public int Viewer => Session != null && Session.HasHuman ? Session.HumanSeat : -1;
    /// <summary>Whether this seat's hand is drawn face up.</summary>
    public bool ShowsHand(int seat) => Spectator || seat == Viewer;

    public void NewGame(bool newSeed)
    {
        try
        {
            if (newSeed || Seed == 0)
                Seed = ulong.TryParse(SeedText.Trim(), out var s) && SeedText.Trim().Length > 0 ? s : (ulong)DateTime.Now.Ticks % 1000000007UL;
            var cfg = new CradleConfig { Players = Players, Seed = Seed, Sides = Sides };
            var pols = Enumerable.Range(0, Players).Select(p => PolicyName(Seats[p])).ToArray();
            if (pols.Any(p => p.StartsWith("nn:")) && !HasNetwork) throw new InvalidOperationException("No trained network in StreamingAssets/cradle_nn.bin.");
            if (pols.Count(p => p == CradleSession.Human) > 1) throw new InvalidOperationException("One person per game: the screen hides the other hands from that seat's point of view.");
            Session = new CradleSession(cfg, pols);
            OnStartScreen = false; Paused = false; SelectedCard = -1; Advice = null; AdviceText = null; Status = ""; Top.Clear();
        }
        catch (Exception e) { Status = e.Message; }
    }

    public void Restart() => NewGame(newSeed: false);

    public void LoadReplay(string path)
    {
        try
        {
            var r = CradleReplay.Parse(File.ReadAllText(path.Trim().Trim('"')));
            Session = CradleSession.FromReplay(r);
            Seed = r.Config.Seed; Players = r.Config.Players;
            OnStartScreen = false; Paused = true; SelectedCard = -1; Advice = null; Top.Clear();
            Status = $"Replay loaded: {r.Actions.Count} actions. Press Resume or Step.";
        }
        catch (Exception e) { Status = "Could not load replay: " + e.Message; }
    }

    public string SaveReplay(string dir = null)
    {
        dir = dir ?? Path.Combine(Application.persistentDataPath, "replays");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"cradle_{Seed}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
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
        // In a game with a person, step back to that person's previous decision so they can choose again.
        if (Session.HasHuman)
            while (target > 0 && !Session.IsHuman(Session.Actors[target])) target--;
        Session.Rewind(target);
        Paused = true; Advice = null; Top.Clear(); SelectedCard = -1;
    }

    /// <summary>What a click on an action button does: the action is applied in the next Update.</summary>
    public void Click(CAction a) => _clicked = a;
    public bool ClickPending => _clicked.HasValue;

    public bool ApplyHuman(CAction a)
    {
        bool ok = Session != null && Session.ApplyHuman(a);
        if (!ok) Status = "That action is not legal now.";
        else { Advice = null; AdviceText = null; Status = ""; Top.Clear(); SelectedCard = -1; }
        return ok;
    }

    public void Suggest()
    {
        if (Session == null || Session.Game.IsOver) return;
        Top.Clear();
        int p = Session.Game.CurrentPlayer;
        if (HasNetwork)
        {
            try
            {
                var nn = new NeuralCradlePolicy(NeuralCradlePolicy.LoadShared(NetworkPath));
                nn.Reset(p, Session.Game.Players, Session.Config.Seed);
                float v = nn.Suggest(new CradleObservation(Session.Game, p), Session.Legal(), 3, Top);
                Advice = Top.Count > 0 ? Top[0].Action : (CAction?)null;
                AdviceText = $"Network's top choices (press 1-3); its estimate of your win chance: {v * 100:0}%";
                return;
            }
            catch (Exception e) { AdviceText = "Network unavailable: " + e.Message; }
        }
        try { Advice = Session.Suggest("balanced", out string why); AdviceText = "balanced AI suggests: " + (why ?? CradleText.Action(Advice.Value, Session.Game.Cat)); }
        catch (Exception e) { AdviceText = "No suggestion: " + e.Message; }
    }

    private void Update()
    {
        if (_clicked.HasValue) { var a = _clicked.Value; _clicked = null; ApplyHuman(a); }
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
        _cam.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
        if (OnStartScreen || Session == null) { DrawStart(); return; }
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && Session.WaitingForHuman && ev.keyCode >= KeyCode.Alpha1 && ev.keyCode <= KeyCode.Alpha3)
        {
            int k = ev.keyCode - KeyCode.Alpha1;
            if (k < Top.Count) { _clicked = Top[k].Action; ev.Use(); }
        }
        float right = 380 * Ui;
        bool human = Session.WaitingForHuman;
        float bottom = human ? 300 * Ui : 0;
        _st.Background(new Rect(Screen.width - right, 0, right, Screen.height));
        DrawTable(new Rect(6, 6, Screen.width - right - 12, Screen.height - bottom - 12));
        DrawStatus(new Rect(Screen.width - right + 6, 6, right - 12, Screen.height - 12));
        if (human) DrawHuman(new Rect(6, Screen.height - bottom, Screen.width - right - 12, bottom - 6));
    }

    private void DrawStart()
    {
        var st = _st; float ui = Ui;
        st.Background(new Rect(0, 0, Screen.width, Screen.height));
        float w = Mathf.Min(Screen.width - 40, 920 * ui), h = Mathf.Min(Screen.height - 40, 760 * ui);
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h));
        GUILayout.BeginHorizontal();
        GUILayout.Label("CRADLE", st.Title);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("CATAN", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Catan);
        if (GUILayout.Button("Outbreak", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Outbreak);
        if (GUILayout.Button("CATAN + Outbreak", GUILayout.Width(170 * ui))) GameSwitch.Show(GameSwitch.Combined);
        if (GUILayout.Button("All three", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Trio);
        GUILayout.EndHorizontal();
        GUILayout.Label("A card-drafting civilisation game for 2-7 players. Over three eras, everyone picks one card from their hand at the same time, " +
                        "builds it (paying goods, or coins to a neighbour for theirs), tucks it under a monument stage or sells it, then passes the rest on. " +
                        "Points come from military, coins, monument, civic, commerce, guild and science cards.", st.Small);
        GUILayout.Space(8 * ui);
        GUILayout.BeginVertical(st.Box);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {Players}", st.Label, GUILayout.Width(140 * ui));
        if (GUILayout.Button("−", GUILayout.Width(40 * ui))) Players = Math.Max(2, Players - 1);
        if (GUILayout.Button("+", GUILayout.Width(40 * ui))) Players = Math.Min(7, Players + 1);
        GUILayout.Label(Players == 2 ? "  (2 players add a neutral third city; RULES.md section 10)" : "", st.Small);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Monument sides:", st.Label, GUILayout.Width(140 * ui));
        Sides = GUILayout.Toolbar(Sides + 1, new[] { "random", "all A", "all B" }) - 1;
        GUILayout.EndHorizontal();
        GUILayout.Space(6 * ui);
        for (int p = 0; p < Players; p++)
        {
            GUILayout.BeginHorizontal();
            var sw = GUILayoutUtility.GetRect(16 * ui, 22 * ui, GUILayout.Width(16 * ui));
            st.Swatch(new Rect(sw.x, sw.y + 4 * ui, 14 * ui, 14 * ui), SeatColour[p]);
            GUILayout.Label(CradleText.SeatNames[p], st.Label, GUILayout.Width(80 * ui));
            if (GUILayout.Button(Seats[p], GUILayout.Width(180 * ui))) Seats[p] = NextSeat(Seats[p]);
            GUILayout.EndHorizontal();
        }
        GUILayout.Label("Click a seat to cycle: human (you; other hands stay hidden), balanced, industrial, scientific, militaristic, civilian, monument, random" +
                        (HasNetwork ? ", nn (trained network)." : ". (No trained network installed.)"), st.Small);
        GUILayout.EndVertical();
        GUILayout.Space(6 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", st.Small, GUILayout.Width(150 * ui));
        SeedText = GUILayout.TextField(SeedText, GUILayout.Width(220 * ui));
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game", GUILayout.Height(44 * ui))) NewGame(newSeed: true);
        if (GUILayout.Button("Watch AIs (all hands visible)", GUILayout.Height(44 * ui)))
        {
            for (int p = 0; p < Seats.Length; p++) if (Seats[p] == CradleSession.Human) Seats[p] = "balanced";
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

    private string NextSeat(string s)
    {
        int i = Array.IndexOf(SeatChoices, s);
        do i = (i + 1) % SeatChoices.Length; while (SeatChoices[i] == "nn" && !HasNetwork);
        return SeatChoices[i];
    }

    // ---- the table: one tableau per seat

    private void DrawTable(Rect r)
    {
        var g = Session.Game; float ui = Ui;
        int n = g.N, cols = n <= 3 ? n : n <= 4 ? 2 : n <= 6 ? 3 : 4, rows = (n + cols - 1) / cols;
        float cw = r.width / cols, ch = Mathf.Max(330 * ui, r.height / rows);
        _tableScroll = GUI.BeginScrollView(r, _tableScroll, new Rect(0, 0, r.width - 20, ch * rows));
        // Seats in table order from the viewer's seat, so the person sits first with neighbours either side.
        int first = Viewer >= 0 ? Viewer : 0;
        for (int i = 0; i < n; i++)
        {
            int s = (first + i) % n;
            DrawCity(new Rect((i % cols) * cw + 3, (i / cols) * ch + 3, cw - 6 - (i % cols == cols - 1 ? 14 : 0), ch - 6), s);
        }
        GUI.EndScrollView();
    }

    private void DrawCity(Rect r, int s)
    {
        var g = Session.Game; var st = _st; float ui = Ui; var c = g.Cities[s]; var cat = g.Cat;
        bool neutral = g.IsNeutral(s), deciding = !g.IsOver && g.CurrentPlayer == s, me = s == Viewer;
        st.Swatch(r, deciding ? new Color(1f, 0.85f, 0.3f) : me ? new Color(0.5f, 0.75f, 1f) : new Color(0.25f, 0.25f, 0.3f));
        st.Swatch(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), new Color(0.13f, 0.13f, 0.16f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 8, r.y + 5, r.width - 16, r.height - 10));
        var head = GUILayoutUtility.GetRect(10, 22 * ui);
        st.Swatch(new Rect(head.x, head.y + 3 * ui, 16 * ui, 16 * ui), neutral ? Color.gray : SeatColour[s]);
        string who = neutral ? "neutral city" : Short(Session.Policies[s]) + (me ? " (you)" : "");
        var sheet = g.Score(s);
        bool won = g.IsOver && g.Winners.Contains(s);
        GUI.Label(new Rect(head.x + 22 * ui, head.y, head.width, head.height),
            $"<b>{CradleText.Seat(g, s)}</b>  <size={Mathf.RoundToInt(12 * ui)}>{who}</size>   <b>{sheet.Total} pts</b>" +
            (won ? "  <color=#7f7>WINNER</color>" : deciding ? "  <color=#ffd84a>◀ deciding</color>" : !g.IsOver && g.HasPending[s] ? "  <color=#9c9>✓ chosen</color>" : ""), st.Label);
        var m = c.MonumentDef;
        string stages = string.Join(" ", c.StageDefs.Select((d, k) => k < c.Stages ? $"<color=#ffd84a>[{k + 1}]</color>" : $"[{k + 1}]"));
        GUILayout.Label($"<b>{m.Name}</b> side {"AB"[c.Side]} · stages {stages} · makes {Res.Names[m.StartGood]}" +
                        (c.HasFreeBuild ? (c.FreeBuildUsed ? " · free build used" : " · <color=#ffd84a>free build ready</color>") : "") +
                        (c.HasLastCard ? " · plays last card" : "") + (c.HasCopyGuild ? " · copies a guild" : ""), st.TinyText);
        if (c.NextStage != null) GUILayout.Label($"next stage costs {CostText(c.NextStage.Cost)}: {CradleText.Describe(c.NextStage.E.Text)}", st.TinyText);
        GUILayout.Label($"<b>{c.Coins}</b> coins · <b>{c.Shields}</b> shields · science: stars {c.Science[0]}, healing {c.Science[1]}, mechanics {c.Science[2]}" +
                        (c.Science[3] > 0 ? $", any {c.Science[3]}" : "") + $" ({c.ScienceSets} sets) · conflicts +{c.Victories}/−{c.Defeats}", st.TinyText);
        GUILayout.Label("produces: " + ProductionText(c), st.TinyText);
        GUILayout.Label($"left {CradleText.Seat(g, g.Left(s))} · right {CradleText.Seat(g, g.Right(s))} · buys raw {c.Price[0]}/{c.Price[Res.Count]} crafted {c.Price[4]}/{c.Price[Res.Count + 4]} (left/right)", st.TinyText);
        GUILayout.Label($"military {sheet.Military} · treasury {sheet.Treasury} · monument {sheet.Monument} · civic {sheet.Civic} · commerce {sheet.Commerce} · guilds {sheet.Guilds} · science {sheet.Science}" +
                        (sheet.CopiedGuild >= 0 ? $" (copies {cat[sheet.CopiedGuild].Name})" : ""), st.TinyText);
        for (int col = 0; col < Colours.Count; col++)
        {
            var built = c.Built.Where(id => (int)cat[id].Colour == col).ToList();
            if (built.Count == 0) continue;
            var row = GUILayoutUtility.GetRect(10, 16 * ui);
            st.Swatch(new Rect(row.x, row.y + 2 * ui, 10 * ui, 12 * ui), ColourOf[col]);
            GUI.Label(new Rect(row.x + 14 * ui, row.y - 1, row.width - 14 * ui, row.height + 2),
                $"<b>{Colours.Names[col]}</b>: " + string.Join(", ", built.Select(id => cat[id].Name)), st.TinyText);
        }
        if (c.Built.Count == 0) GUILayout.Label("(nothing built yet)", st.TinyText);
        if (g.StageCards[s].Count > 0) GUILayout.Label($"{g.StageCards[s].Count} card(s) tucked under the monument (face down)", st.TinyText);
        if (!neutral && !g.IsOver)
        {
            if (ShowsHand(s))
            {
                string hand = string.Join(", ", g.Hands[s].Select(id => $"<color=#{ColorUtility.ToHtmlStringRGB(ColourOf[(int)cat[id].Colour])}>{cat[id].Name}</color>"));
                string chosen = g.HasPending[s] && Spectator ? $" · chose: {CradleText.Action(g.Pending[s], cat)}" : "";
                GUILayout.Label($"<b>hand</b> ({g.Hands[s].Count}): {hand}{chosen}", st.TinyText);
            }
            else GUILayout.Label($"hand: {g.Hands[s].Count} cards (hidden)", st.TinyText);
        }
        GUILayout.EndArea();
    }

    private static string CardCost(CardDef d)
    {
        string goods = CostText(d.Cost);
        if (d.CoinCost > 0) return goods == "nothing" ? $"{d.CoinCost} coin" : $"{goods} + {d.CoinCost} coin";
        return goods == "nothing" ? "free" : goods;
    }

    private static string CostText(int[] cost)
    {
        var parts = new List<string>();
        for (int r = 0; r < cost.Length; r++) if (cost[r] > 0) parts.Add(cost[r] > 1 ? $"{cost[r]} {Res.Names[r]}" : Res.Names[r]);
        return parts.Count == 0 ? "nothing" : string.Join(" + ", parts);
    }

    private static string ProductionText(City c)
    {
        var parts = new List<string>();
        for (int r = 0; r < Res.Count; r++) if (c.OwnFixed[r] > 0) parts.Add(c.OwnFixed[r] > 1 ? $"{c.OwnFixed[r]} {Res.Names[r]}" : Res.Names[r]);
        foreach (var mask in c.OwnChoice)
            parts.Add(string.Join("/", Enumerable.Range(0, Res.Count).Where(r => (mask & (1 << r)) != 0).Select(r => Res.Codes[r])));
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }

    // ---- status, controls and events

    private void DrawStatus(Rect r)
    {
        var g = Session.Game; var st = _st;
        GUILayout.BeginArea(r);
        string era = new[] { "", "I", "II", "III" }[Math.Max(1, Math.Min(3, g.Era))];
        string state = g.IsOver ? "<color=#7f7>GAME OVER</color>: " + string.Join(", ", g.Winners.Select(w => CradleText.Seat(g, w))) + (g.Winners.Length > 1 ? " share the win" : " wins")
                     : $"Era {era}, round {g.Round}" + (g.Phase == Phase.DiscardBuild ? " — building from the discard pile" : "");
        GUILayout.Label(state, st.Bold);
        if (!g.IsOver)
            GUILayout.Label($"Hands pass to the {(g.Era == 2 ? "right" : "left")} this era · {g.Discard.Count} cards in the discard pile · " +
                            (Spectator ? "spectator: every hand visible" : $"you play {CradleText.Seat(g, Viewer)}: other hands hidden"), st.Small);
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
        if (Spectator && Session.Explanations.Count > 0 && Session.Explanations[^1] != null)
            GUILayout.Label($"<b>Last AI decision</b> ({CradleText.Seat(g, Session.Actors[^1])}): {Session.Explanations[^1]}", st.TinyText);
        if (!Spectator && Viewer >= 0)
        {
            var obs = new CradleObservation(g, Viewer);
            if (obs.Passed.Count > 0) GUILayout.Label("<b>You passed on</b>: " + string.Join(", ", obs.Passed.Select(id => g.Cat[id].Name)), st.TinyText);
        }
        GUILayout.Label("Recent events", st.Bold);
        _logScroll = GUILayout.BeginScrollView(_logScroll);
        int shown = 0;
        for (int i = g.Log.Count - 1; i >= 0 && shown < 60; i--)
        {
            string t = CradleText.Event(g.Log[i], g);
            if (t == null) continue;
            GUILayout.Label(t, st.TinyText);
            shown++;
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    // ---- the person's decision

    private void DrawHuman(Rect r)
    {
        var g = Session.Game; var st = _st; float ui = Ui; var cat = g.Cat;
        st.Swatch(r, new Color(1f, 0.85f, 0.3f));
        st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        int p = g.CurrentPlayer;
        var legal = Session.Legal().ToList();
        GUILayout.BeginHorizontal();
        GUILayout.Label(g.Phase == Phase.DiscardBuild ? "<b>Your monument lets you build one card from the discard pile for free</b>"
                      : $"<b>Your choice ({CradleText.Seat(g, p)})</b>: pick a card, then build it, tuck it under your monument, or sell it for {g.Config.SellBase + g.Era} coins", st.Label);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Suggest", GUILayout.Width(100 * ui))) Suggest();
        if (Advice.HasValue && GUILayout.Button("Do suggestion", GUILayout.Width(140 * ui))) _clicked = Advice.Value;
        GUILayout.EndHorizontal();
        if (AdviceText != null) GUILayout.Label(AdviceText, st.TinyText);
        if (Top.Count > 0)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Top.Count; i++)
                if (GUILayout.Button($"{i + 1}. {CradleText.Action(Top[i].Action, cat)}  {Top[i].Probability * 100:0}%")) { _clicked = Top[i].Action; break; }
            GUILayout.EndHorizontal();
        }
        _actScroll = GUILayout.BeginScrollView(_actScroll);
        if (g.Phase == Phase.DiscardBuild)
        {
            foreach (var a in legal)
                if (GUILayout.Button((Advice.HasValue && Advice.Value.Equals(a) ? "★ " : "") + (a.Type == ActionType.Skip ? "skip" : a.IsLeader ? $"{CradleText.Action(a, cat)} — {CradleText.Describe(cat.Leaders[a.Card].E.Text)}" : $"{CradleText.Action(a, cat)} — {CradleText.Describe(cat[a.Card].E.Text)}"))) { _clicked = a; break; }
        }
        else
        {
            // The hand as cards; the selected card shows every legal way to play it (above the hand).
            var hand = g.Hands[p];
            if (SelectedCard >= 0 && hand.Contains(SelectedCard))
            {
                GUILayout.Label($"<b>{cat[SelectedCard].Name}</b>: choose how to play it", st.TinyText);
                GUILayout.BeginHorizontal();
                foreach (var a in legal.Where(a => a.Card == SelectedCard))
                    if (GUILayout.Button((Advice.HasValue && Advice.Value.Equals(a) ? "★ " : "") + CradleText.Action(a, cat))) { _clicked = a; break; }
                GUILayout.EndHorizontal();
                if (!legal.Any(a => a.Card == SelectedCard && a.Type != ActionType.Sell)) GUILayout.Label("You cannot afford this card (or already own one with this name); you can still sell it.", st.TinyText);
            }
            else GUILayout.Label("Click a card to see how you can play it.", st.TinyText);
            int cols = Mathf.Max(1, (int)(r.width / (250 * ui)));
            for (int i = 0; i < hand.Count; i += cols)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(hand.Count, i + cols); j++)
                {
                    var d = cat[hand[j]];
                    var old = GUI.backgroundColor;
                    GUI.backgroundColor = hand[j] == SelectedCard ? Color.white : ColourOf[(int)d.Colour];
                    string label = $"<b>{d.Name}</b>\n{Colours.Names[(int)d.Colour]} · cost {CardCost(d)}\n{CradleText.Describe(d.E.Text)}";
                    if (GUILayout.Button(label, new GUIStyle(GUI.skin.button) { richText = true, fontSize = Mathf.RoundToInt(12 * ui), wordWrap = true }, GUILayout.Width(r.width / cols - 12 * ui), GUILayout.Height(62 * ui)))
                        SelectedCard = hand[j];
                    GUI.backgroundColor = old;
                }
                GUILayout.EndHorizontal();
            }
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
