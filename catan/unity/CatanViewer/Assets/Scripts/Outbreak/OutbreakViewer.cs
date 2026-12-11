using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Outbreak.Core;
using Outbreak.Runner;
using Outbreak.Training;
using UnityEngine;

/// <summary>
/// The Outbreak viewer (IMGUI only, no scene objects): world map with links, regions, cubes, pawns, hospitals and
/// quarantines; every hand and role; actions left, spread rate, outbreaks, supplies, cures, decks and recent events.
/// Seats are AIs (random, balanced, containment, research, nn) or people ("human", any number: hot-seat). A person
/// chooses from the engine's legal actions, so every action, event, ability and discard is available.
/// All rules live in Outbreak.Engine.dll; this class only calls OutbreakSession.Step / ApplyHuman / Rewind.
/// </summary>
public sealed class OutbreakViewer : MonoBehaviour
{
    public static readonly Color[] StrainColours =
    {
        new Color(0.25f, 0.75f, 0.30f), new Color(0.62f, 0.38f, 0.88f), new Color(0.96f, 0.66f, 0.12f), new Color(0.12f, 0.72f, 0.78f),
    };
    public static readonly Color[] RoleColours =
    {
        new Color(0.95f, 0.30f, 0.30f), new Color(0.35f, 0.85f, 0.45f), new Color(1f, 0.85f, 0.25f), new Color(0.45f, 0.65f, 1f),
        new Color(0.85f, 0.55f, 0.25f), new Color(0.95f, 0.95f, 0.95f), new Color(0.95f, 0.45f, 0.85f),
    };
    public static readonly float[] Speeds = { 1, 3, 8, 25, 80, 100000 };
    public static readonly string[] SpeedNames = { "1/s", "3/s", "8/s", "25/s", "80/s", "max" };
    public static readonly string[] SeatChoices = { OutbreakSession.Human, "containment", "balanced", "research", "random", "nn" };

    // ---- setup (start screen)
    public bool OnStartScreen = true;
    public int Players = 3, Surges = 5;
    public readonly string[] Seats = { OutbreakSession.Human, "containment", "balanced", "containment", "balanced", "containment" };
    public readonly int[] RoleChoice = { -1, -1, -1, -1, -1, -1 };   // -1 = random
    public string SeedText = "", ReplayPath = "", Status = "";

    // ---- running
    public OutbreakSession Session;
    public ulong Seed;
    public bool Paused;
    public int Speed = 2;
    public int SelectedCity = -1;
    public string AdviceText;
    public OAction? Advice;
    /// <summary>The network's top three choices for the deciding seat (keys 1-3), with probabilities.</summary>
    public readonly List<NeuralOutbreakPolicy.Suggestion> Top = new List<NeuralOutbreakPolicy.Suggestion>();
    private float _carry;
    private int _typeTab;
    private Vector2 _actScroll, _logScroll, _handScroll;
    private Camera _cam;
    private ViewerStyles _st;
    private OutbreakMap _map;
    private OutbreakSelfTest _selfTest;

    public static string NetworkPath => Path.Combine(Application.streamingAssetsPath, "outbreak_nn.bin");
    public static bool HasNetwork => File.Exists(NetworkPath);

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.08f, 0.10f, 0.14f);
        _cam.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
        _cam.cullingMask = 0;
        _st = new ViewerStyles();
        _map = new OutbreakMap();
        Application.targetFrameRate = 60;
        NeuralOutbreakPolicy.Register();
        _selfTest = OutbreakSelfTest.FromCommandLine(this);
    }

    private void OnDestroy() => _map?.Dispose();

    // ---------------------------------------------------------------- session control

    public static string PolicyName(string seat) => seat == "nn" ? "nn:" + NetworkPath : seat;
    public static string Short(string policy) => policy.StartsWith("nn:") ? "nn" : policy;

    public void NewGame(bool newSeed)
    {
        try
        {
            if (newSeed || Seed == 0)
                Seed = ulong.TryParse(SeedText.Trim(), out var s) && SeedText.Trim().Length > 0 ? s : (ulong)DateTime.Now.Ticks % 1000000007UL;
            var cfg = new OutbreakConfig { Players = Players, Seed = Seed, Surges = Surges };
            if (RoleChoice.Take(Players).Any(r => r >= 0))
            {
                // Chosen roles stay; the rest are filled from the unused roles in a seeded order.
                var used = new HashSet<int>(RoleChoice.Take(Players).Where(r => r >= 0));
                if (used.Count != RoleChoice.Take(Players).Count(r => r >= 0)) throw new ArgumentException("Two seats chose the same role.");
                var free = Enumerable.Range(0, 7).Where(r => !used.Contains(r)).ToList();
                var rng = new Catan.Core.Rng(Seed ^ 0x5EA7UL);
                rng.Shuffle(free);
                int k = 0;
                cfg.Roles = Enumerable.Range(0, Players).Select(p => RoleChoice[p] >= 0 ? RoleChoice[p] : free[k++]).ToArray();
            }
            var pols = Enumerable.Range(0, Players).Select(p => PolicyName(Seats[p])).ToArray();
            if (pols.Any(p => p.StartsWith("nn:")) && !HasNetwork) throw new InvalidOperationException("No trained network in StreamingAssets/outbreak_nn.bin.");
            Session = new OutbreakSession(cfg, pols);
            OnStartScreen = false; Paused = false; SelectedCity = -1; Advice = null; AdviceText = null; Status = "";
        }
        catch (Exception e) { Status = e.Message; }
    }

    public void Restart() => NewGame(newSeed: false);

    public void LoadReplay(string path)
    {
        try
        {
            var r = OutbreakReplay.Parse(File.ReadAllText(path.Trim().Trim('"')));
            Session = OutbreakSession.FromReplay(r);
            Seed = r.Config.Seed; Players = r.Config.Players;
            OnStartScreen = false; Paused = true; SelectedCity = -1; Advice = null;
            Status = $"Replay loaded: {r.Actions.Count} actions. Press Play or Step.";
        }
        catch (Exception e) { Status = "Could not load replay: " + e.Message; }
    }

    public string SaveReplay(string dir = null)
    {
        dir = dir ?? Path.Combine(Application.persistentDataPath, "replays");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"outbreak_{Seed}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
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
        // In a game with people, step back to the previous human decision so they can choose again.
        if (Session.HasHuman)
            while (target > 0 && Session.Policies[Session.Actors[target]] != OutbreakSession.Human) target--;
        Session.Rewind(target);
        Paused = true; Advice = null;
    }

    public bool ApplyHuman(OAction a)
    {
        bool ok = Session != null && Session.ApplyHuman(a);
        if (!ok) Status = "That action is not legal now.";
        else { Advice = null; AdviceText = null; Status = ""; Top.Clear(); }
        return ok;
    }

    public void Suggest()
    {
        if (Session == null || Session.Game.IsOver) return;
        Top.Clear();
        if (HasNetwork)
        {
            try
            {
                int p = Session.Game.CurrentPlayer;
                var nn = new NeuralOutbreakPolicy(NeuralOutbreakPolicy.LoadShared(NetworkPath));
                nn.Reset(p, Session.Game.N, Session.Config.Seed);
                float v = nn.Suggest(new OutbreakObservation(Session.Game, p), Session.Legal(), 3, Top);
                Advice = Top.Count > 0 ? Top[0].Action : (OAction?)null;
                AdviceText = $"Network's top choices (press 1-3); its estimate of the team's win chance: {v * 100:0}%";
                return;
            }
            catch (Exception e) { AdviceText = "Network unavailable: " + e.Message; }
        }
        string pol = "containment";
        try { Advice = Session.Suggest(pol, out string why); AdviceText = $"{Short(pol)} suggests: {OutbreakText.Action(Advice.Value, Session.Game)}" + (why != null ? $"  ({why})" : ""); }
        catch (Exception e) { AdviceText = "No suggestion: " + e.Message; }
    }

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
        _cam.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
        if (OnStartScreen || Session == null) { DrawStart(); return; }
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && Session.WaitingForHuman && ev.keyCode >= KeyCode.Alpha1 && ev.keyCode <= KeyCode.Alpha3)
        {
            int k = ev.keyCode - KeyCode.Alpha1;
            if (k < Top.Count) { ApplyHuman(Top[k].Action); ev.Use(); }
        }
        float left = 330 * Ui, right = 380 * Ui;
        bool human = Session.WaitingForHuman;
        float bottom = human ? 230 * Ui : 0;
        var mapRect = new Rect(left + 6, 6, Screen.width - left - right - 12, Screen.height - bottom - 12);
        _map.Draw(mapRect, Session.Game, SelectedCity, Advice, _st, out int clicked);
        if (clicked != -2) SelectedCity = clicked == SelectedCity ? -1 : clicked;
        _st.Background(new Rect(0, 0, left, Screen.height));
        _st.Background(new Rect(Screen.width - right, 0, right, Screen.height));
        DrawPlayers(new Rect(6, 6, left - 12, Screen.height - 12));
        DrawStatus(new Rect(Screen.width - right + 6, 6, right - 12, Screen.height - 12));
        if (human) DrawHuman(new Rect(left + 6, Screen.height - bottom, Screen.width - left - right - 12, bottom - 6));
    }

    private void DrawStart()
    {
        var st = _st; float ui = Ui;
        st.Background(new Rect(0, 0, Screen.width, Screen.height));
        float w = Mathf.Min(Screen.width - 40, 900 * ui), h = Mathf.Min(Screen.height - 40, 720 * ui);
        GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h));
        GUILayout.BeginHorizontal();
        GUILayout.Label("OUTBREAK", st.Title);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Switch to CATAN", GUILayout.Width(180 * ui))) GameSwitch.Show(GameSwitch.Catan);
        if (GUILayout.Button("CATAN + Outbreak", GUILayout.Width(180 * ui))) GameSwitch.Show(GameSwitch.Combined);
        GUILayout.EndHorizontal();
        GUILayout.Label("A cooperative game: the team wins by discovering all four cures and loses on 8 outbreaks, an empty cube supply or an empty player deck. Every hand is visible to everyone.", st.Small);
        GUILayout.Space(8 * ui);
        GUILayout.BeginVertical(st.Box);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Players: {Players}", st.Label, GUILayout.Width(140 * ui));
        if (GUILayout.Button("−", GUILayout.Width(40 * ui))) Players = Math.Max(2, Players - 1);
        if (GUILayout.Button("+", GUILayout.Width(40 * ui))) Players = Math.Min(6, Players + 1);
        GUILayout.Label(Players > 4 ? "  (5-6 players is an adaptation; see RULES.md)" : "", st.Small);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Surges:", st.Label, GUILayout.Width(140 * ui));
        Surges = 4 + GUILayout.Toolbar(Surges - 4, new[] { "4 introductory", "5 standard", "6 heroic" });
        GUILayout.EndHorizontal();
        GUILayout.Space(6 * ui);
        for (int p = 0; p < Players; p++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Seat {p + 1}", st.Label, GUILayout.Width(80 * ui));
            if (GUILayout.Button(Seats[p], GUILayout.Width(160 * ui))) Seats[p] = NextSeat(Seats[p]);
            GUILayout.Label("role:", st.Small, GUILayout.Width(40 * ui));
            if (GUILayout.Button(RoleChoice[p] < 0 ? "random" : Roles.Names[RoleChoice[p]], GUILayout.Width(170 * ui)))
                RoleChoice[p] = RoleChoice[p] + 1 >= 7 ? -1 : RoleChoice[p] + 1;
            GUILayout.EndHorizontal();
        }
        GUILayout.Label("Click a seat to cycle: human (you choose every action), containment, balanced, research, random" + (HasNetwork ? ", nn (trained network)." : ". (No trained network installed.)"), st.Small);
        GUILayout.EndVertical();
        GUILayout.Space(6 * ui);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Seed (blank = new):", st.Small, GUILayout.Width(150 * ui));
        SeedText = GUILayout.TextField(SeedText, GUILayout.Width(220 * ui));
        GUILayout.EndHorizontal();
        GUILayout.Space(10 * ui);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("New Game", GUILayout.Height(44 * ui))) NewGame(newSeed: true);
        if (GUILayout.Button("Watch AI team", GUILayout.Height(44 * ui)))
        {
            for (int p = 0; p < 6; p++) if (Seats[p] == OutbreakSession.Human) Seats[p] = "containment";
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

    private void DrawPlayers(Rect r)
    {
        var g = Session.Game; var st = _st; float ui = Ui;
        GUILayout.BeginArea(r);
        GUILayout.Label(Session.IsReplay ? "Replay" : "Team", st.Title);
        _handScroll = GUILayout.BeginScrollView(_handScroll);
        for (int p = 0; p < g.N; p++)
        {
            bool deciding = !g.IsOver && g.CurrentPlayer == p, active = g.Active == p;
            GUILayout.BeginVertical(st.Box);
            var head = GUILayoutUtility.GetRect(10, 22 * ui);
            st.Swatch(new Rect(head.x, head.y + 3 * ui, 16 * ui, 16 * ui), RoleColours[g.Role[p]]);
            GUI.Label(new Rect(head.x + 22 * ui, head.y, head.width, head.height),
                $"<b>P{p + 1} {Roles.Names[g.Role[p]]}</b>  <size={Mathf.RoundToInt(12 * ui)}>{Short(Session.Policies[p])}</size>" + (deciding ? "  <color=#ffd84a>◀ deciding</color>" : active ? "  <color=#aaa>(turn)</color>" : ""), st.Label);
            GUILayout.Label($"in {Network.World.Names[g.Location[p]]}" + (active && g.Phase == Phase.Actions ? $" · {g.ActionsLeft} actions left" : ""), st.Small);
            foreach (int c in g.Hand[p].OrderBy(c => Cards.IsEvent(c) ? 9 : Network.World.Region[c]).ThenBy(c => c))
            {
                var cr = GUILayoutUtility.GetRect(10, 17 * ui);
                st.Swatch(new Rect(cr.x, cr.y + 2 * ui, 10 * ui, 13 * ui), Cards.IsEvent(c) ? new Color(1f, 0.85f, 0.3f) : StrainColours[Network.World.Region[c]]);
                GUI.Label(new Rect(cr.x + 16 * ui, cr.y - 1, cr.width, cr.height + 2), Cards.IsEvent(c) ? "<b>" + OutbreakText.Card(c) + "</b> (event)" : Network.World.Names[c], st.TinyText);
            }
            if (g.Hand[p].Count == 0) GUILayout.Label("(no cards)", st.Small);
            GUILayout.EndVertical();
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawStatus(Rect r)
    {
        var g = Session.Game; var st = _st; float ui = Ui;
        GUILayout.BeginArea(r);
        string state = g.IsOver ? (g.Won ? "<color=#7f7>THE TEAM WON</color>" : g.Truncated ? "Stopped (turn limit)" : $"<color=#f77>LOST: {g.Defeat}</color>")
                     : $"Turn {g.Turn}: P{g.Active + 1} {Roles.Names[g.Role[g.Active]]}";
        GUILayout.Label(state, st.Bold);
        if (!g.IsOver)
            GUILayout.Label(g.Phase == Phase.Actions ? $"Action step: {g.ActionsLeft} of {g.Config.ActionsPerTurn} actions left"
                          : g.Phase == Phase.Discard ? $"P{g.CurrentPlayer + 1} must discard (hand limit {g.Config.HandLimit})"
                          : $"Event window ({g.Window}): P{g.CurrentPlayer + 1} may play an event", st.Small);
        // Tracks.
        var track = string.Join(" ", g.Config.SpreadTrack.Select((v, i) => i == Math.Min(g.SpreadIndex, g.Config.SpreadTrack.Length - 1) ? $"<b><color=#ffd84a>[{v}]</color></b>" : v.ToString()));
        GUILayout.Label($"Spread rate {g.SpreadRate}:  {track}", st.Small);
        GUILayout.Label($"Outbreaks <b>{g.Outbreaks}</b> / {g.Config.OutbreakLimit}" + (g.Outbreaks >= g.Config.OutbreakLimit - 2 ? "  <color=#f77>danger</color>" : ""), st.Small);
        var ob = GUILayoutUtility.GetRect(10, 8 * ui);
        st.Swatch(ob, new Color(0.25f, 0.25f, 0.28f));
        st.Swatch(new Rect(ob.x, ob.y, ob.width * Mathf.Clamp01(g.Outbreaks / (float)g.Config.OutbreakLimit), ob.height), new Color(0.9f, 0.3f, 0.25f));
        GUILayout.Label($"Surges drawn {g.SurgesDrawn} / {g.Config.Surges} · player deck {g.PlayerDeck.Count} cards · hospitals {g.HospitalsPlaced} / {g.Config.Hospitals}", st.Small);
        GUILayout.Label($"Infection deck {g.InfectionDeck.Count} (known top {g.InfectionKnownTop}) · discard {g.InfectionDiscard.Count}" + (g.LockdownPending > 0 ? $" · Lockdown pending {g.LockdownPending}" : ""), st.Small);
        for (int s = 0; s < Strain.Count; s++)
        {
            var row = GUILayoutUtility.GetRect(10, 18 * ui);
            st.Swatch(new Rect(row.x, row.y + 3 * ui, 12 * ui, 12 * ui), StrainColours[s]);
            float bw = row.width * 0.42f;
            var bar = new Rect(row.x + 18 * ui, row.y + 5 * ui, bw, 8 * ui);
            st.Swatch(bar, new Color(0.25f, 0.25f, 0.28f));
            st.Swatch(new Rect(bar.x, bar.y, bw * g.Supply[s] / (float)g.Config.CubesPerStrain, bar.height), StrainColours[s]);
            string cure = g.Eradicated[s] ? "<color=#7f7>eradicated</color>" : g.Cured[s] ? "<color=#7f7>cured</color>" : "not cured";
            GUI.Label(new Rect(bar.xMax + 6 * ui, row.y, row.width - bw, row.height), $"{Strain.Names[s]} {g.Supply[s]} left · {cure}", st.TinyText);
        }
        GUILayout.Space(4 * ui);
        // Controls.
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
            GUILayout.Label($"<b>Last AI decision</b> (P{Session.Actors[^1] + 1}): {OutbreakText.Action(Session.Actions[^1], g)} — {Session.Explanations[^1]}", st.TinyText);
        if (SelectedCity >= 0) DrawCity(SelectedCity);
        GUILayout.Label("Recent events", st.Bold);
        _logScroll = GUILayout.BeginScrollView(_logScroll);
        int shown = 0;
        for (int i = g.Log.Count - 1; i >= 0 && shown < 40; i--)
        {
            string t = OutbreakText.Event(g.Log[i], g);
            if (t == null) continue;
            GUILayout.Label(t, st.TinyText);
            shown++;
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawCity(int c)
    {
        var g = Session.Game; var net = Network.World;
        var cubes = string.Join(", ", Enumerable.Range(0, 4).Where(s => g.Cubes[c, s] > 0).Select(s => $"{g.Cubes[c, s]} {Strain.Names[s]}"));
        var here = string.Join(", ", Enumerable.Range(0, g.N).Where(p => g.Location[p] == c).Select(p => $"P{p + 1}"));
        GUILayout.BeginVertical(_st.Box);
        GUILayout.Label($"<b>{net.Names[c]}</b> ({Strain.Names[net.Region[c]]})" + (g.Hospital[c] ? " · hospital" : "") + (g.Quarantined[c] ? " · quarantined" : "") + (g.Protected(c) ? " · protected" : ""), _st.Small);
        GUILayout.Label($"cubes: {(cubes.Length > 0 ? cubes : "none")}" + (here.Length > 0 ? $" · here: {here}" : "") + (g.InfectionDiscard.Contains(c) ? " · in infection discard" : ""), _st.TinyText);
        GUILayout.Label("links: " + string.Join(", ", net.Neighbours[c].Select(n => net.Names[n])), _st.TinyText);
        GUILayout.EndVertical();
    }

    private static int TargetCity(OAction a)
    {
        switch (a.Type)
        {
            case ActionType.Move: case ActionType.DirectFlight: case ActionType.OpenFlight: case ActionType.HospitalHop: return a.Arg;
            case ActionType.CoordinatorMove: return a.Arg2;
            case ActionType.PlayEvent: return a.Arg == Cards.EmergencyFlight ? a.Arg3 : a.Arg == Cards.Lockdown ? -1 : a.Arg2;
            default: return -1;
        }
    }

    private static readonly string[] TypeLabels = { "Move", "Direct flight", "Open flight", "Hospital hop", "Build hospital", "Treat", "Give", "Take", "Cure", "Coordinate", "Swap", "Pass", "Event", "Discard" };

    private void DrawHuman(Rect r)
    {
        var g = Session.Game; var st = _st; float ui = Ui;
        st.Swatch(r, new Color(1f, 0.85f, 0.3f));
        st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.98f));
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
        int p = g.CurrentPlayer;
        var legal = Session.Legal().ToList();
        GUILayout.BeginHorizontal();
        GUILayout.Label($"<b>Your decision: P{p + 1} {Roles.Names[g.Role[p]]}</b>" + (g.Phase == Phase.Actions ? $" — {g.ActionsLeft} actions left" : g.Phase == Phase.Discard ? " — over the hand limit: discard or play an event" : " — event window: play an event or pass"), st.Label);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Suggest", GUILayout.Width(100 * ui))) Suggest();
        if (Advice.HasValue && GUILayout.Button("Do suggestion", GUILayout.Width(140 * ui))) ApplyHuman(Advice.Value);
        GUILayout.EndHorizontal();
        if (AdviceText != null) GUILayout.Label(AdviceText, st.TinyText);
        if (Top.Count > 0)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Top.Count; i++)
                if (GUILayout.Button($"{i + 1}. {OutbreakText.Action(Top[i].Action, g)}  {Top[i].Probability * 100:0}%")) { ApplyHuman(Top[i].Action); break; }
            GUILayout.EndHorizontal();
        }
        var types = legal.Select(a => (int)a.Type).Distinct().OrderBy(t => t).ToList();
        if (!types.Contains(_typeTab)) _typeTab = types.Count > 0 ? types[0] : 0;
        int sel = GUILayout.Toolbar(types.IndexOf(_typeTab), types.Select(t => $"{TypeLabels[t]} ({legal.Count(a => (int)a.Type == t)})").ToArray());
        if (sel >= 0) _typeTab = types[sel];
        var list = legal.Where(a => (int)a.Type == _typeTab).ToList();
        if (SelectedCity >= 0)
        {
            var filtered = list.Where(a => TargetCity(a) == SelectedCity).ToList();
            GUILayout.Label(filtered.Count > 0 ? $"Showing actions for {Network.World.Names[SelectedCity]} (click the city again to show all)" : $"No {TypeLabels[_typeTab]} action targets {Network.World.Names[SelectedCity]}; showing all.", st.TinyText);
            if (filtered.Count > 0) list = filtered;
        }
        else GUILayout.Label("Click a city on the map to filter by target.", st.TinyText);
        _actScroll = GUILayout.BeginScrollView(_actScroll);
        int cols = Mathf.Max(1, (int)(r.width / (300 * ui)));
        for (int i = 0; i < list.Count; i += cols)
        {
            GUILayout.BeginHorizontal();
            for (int j = i; j < Math.Min(list.Count, i + cols); j++)
            {
                var a = list[j];
                string label = OutbreakText.Action(a, g);
                if (a.Type == ActionType.Cure) label += ": " + string.Join(", ", Enumerable.Range(0, 64).Where(b => (a.Mask & (1UL << b)) != 0).Select(b => Network.World.Names[b]));
                if (Advice.HasValue && Advice.Value.Equals(a)) label = "★ " + label;
                if (GUILayout.Button(label, GUILayout.Width(r.width / cols - 12 * ui))) ApplyHuman(a);
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
