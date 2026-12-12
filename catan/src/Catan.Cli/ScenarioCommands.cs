using System.Diagnostics;
using System.Globalization;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Training;

namespace Catan.Cli;

/// <summary>
/// Stage 2-5 tools of docs/training/RUN_PLAN.md for CATAN:
///
///   scenario-mine   --games N --players 4 --seed S --net FILE [--random-every 10] [--random-share 0.2] [--ordinary 0]
///                   [--max-per-tag M] --out scen.tsv
///   scenario-regret --scen scen.tsv --policies nn:F,balanced,nnnv:F --rollouts 32 --stream S [--cont balanced]
///                   [--per-tag N] [--candidates 6] [--labels labels.tsv] [--out report.md]
///   scenario-label  (scenario-regret with --labels required)
///   skill-gate      --pairs 600 --players 4 --seed S --net FILE [--cont balanced] [--candidates 6] [--rollouts 16]
///                   [--stream S] [--tags CAT-08,CAT-17,...] [--out report.md]
/// </summary>
public static class ScenarioCommands
{
    static readonly string[] Opp = CatanScen.Advisors;
    static string F(double x, string f = "0.000") => x.ToString(f, CultureInfo.InvariantCulture);

    static void Write(Options o, string text)
    {
        Console.Write(text);
        var path = o.Get("out", "");
        if (path.Length > 0) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); File.AppendAllText(path, text); }
    }

    // ------------------------------------------------------------------ mine

    public static int Mine(Options o)
    {
        int games = o.Int("games", 1000), players = o.Int("players", 4), randomEvery = o.Int("random-every", 10), ordinary = o.Int("ordinary", 0);
        int maxPerTag = o.Int("max-per-tag", int.MaxValue), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 2026121301);
        double randomShare = double.Parse(o.Get("random-share", "0.2"), CultureInfo.InvariantCulture);
        string net = o.Get("net", "");
        var pool = new List<string>(); if (net.Length > 0) pool.Add("nn:" + net); pool.AddRange(Opp);
        var perGame = new List<Scenario>[games];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong gs = Rng.Mix(seed, (ulong)i);
            var pols = new string[players];
            for (int p = 0; p < players; p++) pols[p] = pool[(i + p) % pool.Count];
            double share = randomEvery > 0 && i % randomEvery == randomEvery - 1 ? randomShare : 0;
            perGame[i] = CatanScen.MineGame(players, gs, pols, share, ordinary, Rng.Mix(seed, 0x9999UL));
        });
        // Keep at most maxPerTag per primary tag, spread over games by a seeded shuffle.
        var all = perGame.SelectMany(x => x).ToList();
        var rng = new Rng(Rng.Mix(seed, 0x5CA1EUL));
        for (int i = all.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (all[i], all[j]) = (all[j], all[i]); }
        var kept = new List<Scenario>(); var count = new Dictionary<string, int>();
        foreach (var s in all)
        {
            string tag = s.Tags.Split('|')[0];
            count.TryGetValue(tag, out int c);
            if (c >= maxPerTag) continue;
            count[tag] = c + 1; kept.Add(s);
        }
        var outPath = o.Get("out", "scenarios.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        Scenario.Save(outPath, kept);
        var found = new Dictionary<string, int>();
        foreach (var s in all) foreach (var t in s.Tags.Split('|')) { found.TryGetValue(t, out int c); found[t] = c + 1; }
        Console.WriteLine($"scenario-mine: {games} games, seed {seed}, {players}p, pool {string.Join(",", pool)}, {sw.Elapsed.TotalSeconds:0.0}s");
        foreach (var kv in found.OrderBy(k => k.Key)) Console.WriteLine($"  {kv.Key}: found {kv.Value} ({kv.Value / (double)games:0.00} per game), kept {(count.TryGetValue(kv.Key, out int k) ? k : 0)} as primary tag");
        Console.WriteLine($"  wrote {kept.Count} scenarios to {outPath}");
        return 0;
    }

    // ------------------------------------------------------------------ regret and labels

    public static int Label(Options o)
    {
        if (o.Get("labels", "").Length == 0) { Console.Error.WriteLine("scenario-label needs --labels FILE"); return 2; }
        return Regret(o);
    }

    public static int Regret(Options o)
    {
        var scen = Scenario.Load(o.Get("scen", "scenarios.tsv"));
        int R = o.Int("rollouts", 32), perTag = o.Int("per-tag", int.MaxValue), maxCand = o.Int("candidates", 6), threads = o.Int("threads", Environment.ProcessorCount);
        ulong stream = o.ULong("stream", 2026121312);
        string cont = o.Get("cont", "balanced");
        var pols = o.Get("policies", "balanced").Split(',', StringSplitOptions.RemoveEmptyEntries);
        string netPath = pols.Where(p => p.StartsWith("nn:")).Select(p => p.Substring(3)).FirstOrDefault() ?? "";
        string labels = o.Get("labels", "");
        string only = o.Get("tag", "");

        // Subsample per primary tag (file order is already a seeded shuffle).
        var pick = new List<Scenario>(); var cnt = new Dictionary<string, int>();
        foreach (var s in scen)
        {
            string t = s.Tags.Split('|')[0];
            if (only.Length > 0 && !s.Has(only)) continue;
            cnt.TryGetValue(t, out int c); if (c >= perTag) continue; cnt[t] = c + 1; pick.Add(s);
        }
        var regret = pols.ToDictionary(p => p, _ => new Dictionary<string, List<double>>());
        var agree = pols.ToDictionary(p => p, _ => new Dictionary<string, List<double>>());
        var sbLab = new StringBuilder();
        var sw = Stopwatch.StartNew(); long rollouts = 0;
        int kept = 0, done = 0;
        foreach (var s in pick)
        {
            var g = CatanScen.Restore(s);
            var net = netPath.Length > 0 ? new NeuralPolicy(NeuralPolicy.LoadShared(netPath), sample: false) : null;
            var (acts, src) = CatanScen.Candidates(g, net, maxCand, Rng.Mix(stream, s.Hash));
            // Every measured policy's own choice is a candidate.
            var obs = Observation.For(g, s.Decider);
            var legal = new List<GameAction>(64); g.GetLegalActions(legal);
            var choice = new Dictionary<string, GameAction>();
            foreach (var p in pols)
            {
                var pol = PolicyFactory.Create(p); pol.Reset(s.Decider, s.Players, Rng.Mix(s.Seed, 0xA1UL + (ulong)s.Decider));
                var a = pol.Choose(obs, legal, out _);
                if (!g.IsLegal(a)) a = CatanScen.Fallback(legal);
                choice[p] = a;
                if (!acts.Contains(a)) { acts.Add(a); src.Add(p); }
            }
            var q = CatanScen.Evaluate(s, acts, src, R, stream, cont, threads);
            rollouts += (long)acts.Count * R;
            int best = q.Best();
            // Unbiased regret: the best candidate is picked on the first half of the rollout seeds and the regret is
            // measured on the second half (picking and scoring on the same rollouts overstates regret).
            int h = R / 2;
            int bestA = 0;
            for (int c = 1; c < acts.Count; c++) if (q.Wins[c].Take(h).Sum() > q.Wins[bestA].Take(h).Sum()) bestA = c;
            double QB(int c) => q.Wins[c].Skip(h).Average();
            foreach (var t in s.Tags.Split('|'))
                foreach (var p in pols)
                {
                    int c = acts.IndexOf(choice[p]);
                    if (!regret[p].ContainsKey(t)) { regret[p][t] = new List<double>(); agree[p][t] = new List<double>(); }
                    regret[p][t].Add(QB(bestA) - QB(c));
                    agree[p][t].Add(c == bestA ? 1 : 0);
                }
            if (labels.Length > 0)
            {
                int second = q.Second();
                var (dm, dse) = second >= 0 ? q.Diff(best, second) : (1.0, 0.0);
                bool keep = second < 0 || dm - 1.645 * dse > 0;
                if (keep) kept++;
                sbLab.Append(s.ToLine()).Append('\t').Append(q.Candidates[best]).Append('\t').Append(keep ? 1 : 0).Append('\t')
                     .Append(string.Join(",", Enumerable.Range(0, acts.Count).Select(c => q.Candidates[c] + "=" + F(q.Q(c), "0.0000") + "/" + q.Sources[c])))
                     .Append('\n');
            }
            if (++done % 50 == 0) Console.Error.WriteLine($"  {done}/{pick.Count} positions, {sw.Elapsed.TotalSeconds:0}s, {rollouts / Math.Max(1, sw.Elapsed.TotalSeconds):0} rollouts/s");
        }
        if (labels.Length > 0) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(labels))!); File.WriteAllText(labels, sbLab.ToString()); }
        var sb = new StringBuilder();
        sb.AppendLine($"scenario-regret: {pick.Count} positions from {o.Get("scen", "")}, {R} rollouts per candidate, stream {stream}, continuation {cont}, up to {maxCand} candidates + each policy's choice");
        sb.AppendLine($"rollouts {rollouts:N0} in {sw.Elapsed.TotalSeconds:0}s = {rollouts / Math.Max(1, sw.Elapsed.TotalSeconds):0} rollouts/s on {threads} threads");
        if (labels.Length > 0) sb.AppendLine($"labels: {kept} of {pick.Count} kept (best beats second, paired, 90%) -> {labels}");
        var tags = regret[pols[0]].Keys.OrderBy(k => k).ToList();
        sb.AppendLine("Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best");
        sb.AppendLine("| skill | positions | " + string.Join(" | ", pols.Select(p => SkillTable.Label(p) + " regret | agree")) + " |");
        sb.AppendLine("|---|---|" + string.Concat(pols.Select(_ => "---|---|")));
        foreach (var t in tags)
        {
            sb.Append($"| {t} | {regret[pols[0]][t].Count} |");
            foreach (var p in pols) sb.Append($" {F(SkillTable.Mean(regret[p][t]), "0.0000")} ± {F(SkillTable.Se(regret[p][t]), "0.0000")} | {F(SkillTable.Mean(agree[p][t]), "0.00")} |");
            sb.AppendLine();
        }
        sb.AppendLine();
        Write(o, sb.ToString());
        return 0;
    }

    // ------------------------------------------------------------------ gate G1

    sealed class GateGame { public double WinA, WinB, VpA, VpB; public int Tagged, Changed, Decisions; public double Seconds; }

    public static int Gate(Options o)
    {
        int pairs = o.Int("pairs", 600), players = o.Int("players", 4), maxCand = o.Int("candidates", 6), R = o.Int("rollouts", 16);
        int threads = o.Int("threads", Environment.ProcessorCount), first = o.Int("first", 0);
        ulong seed = o.ULong("seed", 2026121322), stream = o.ULong("stream", 2026121312);
        string net = o.Get("net", ""), cont = o.Get("cont", "balanced");
        double z = double.Parse(o.Get("switch-z", "0"), CultureInfo.InvariantCulture);
        if (cont.StartsWith("nn:")) NeuralPolicy.LoadShared(cont.Substring(3));
        var tags = o.Get("tags", string.Join(",", CatanScen.Skills)).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var shared = NeuralPolicy.LoadShared(net);
        var res = new GateGame[pairs];
        var sw = Stopwatch.StartNew(); int done = 0;
        Parallel.For(0, pairs, new ParallelOptions { MaxDegreeOfParallelism = threads }, k =>
        {
            int i = first + k;
            ulong gs = Rng.Mix(seed, (ulong)i);
            int seat = i % players;
            var pols = new string[players];
            for (int j = 1; j < players; j++) pols[(seat + j) % players] = Opp[(i + j) % Opp.Length];
            var t0 = Stopwatch.StartNew();
            var r = new GateGame();
            var (wb, vb, _, _, _) = PlayGate(players, gs, seat, pols, shared, false, null, cont, maxCand, R, stream, z);
            var (wa, va, tg, ch, dc) = PlayGate(players, gs, seat, pols, shared, true, tags, cont, maxCand, R, stream, z);
            r.WinA = wa; r.WinB = wb; r.VpA = va; r.VpB = vb; r.Tagged = tg; r.Changed = ch; r.Decisions = dc; r.Seconds = t0.Elapsed.TotalSeconds;
            res[k] = r;
            int d = Interlocked.Increment(ref done);
            if (d % 20 == 0) Console.Error.WriteLine($"  {d}/{pairs} pairs, {sw.Elapsed.TotalSeconds:0}s");
        });
        var diff = res.Select(x => x.WinA - x.WinB).ToList();
        double m = SkillTable.Mean(diff), se = SkillTable.Se(diff);
        var sb = new StringBuilder();
        sb.AppendLine($"skill-gate catan: {pairs} pairs (games {first}..{first + pairs - 1}), {players}p, seed {seed}, rollout stream {stream}, continuation {cont}, up to {maxCand} candidates x {R} rollouts, switch {(z > 0 ? "only when best beats the network's choice at z=" + F(z, "0.00") : "to the best estimate")}");
        sb.AppendLine($"  tags used: {string.Join(",", tags.OrderBy(x => x))}; base = {SkillTable.Label("nn:" + net)} in one seat (rotating), others from {string.Join("/", Opp)}");
        sb.AppendLine($"  rollout player win rate {F(res.Average(x => x.WinA))} ± {F(SkillTable.Se(res.Select(x => x.WinA).ToList()))}; base {F(res.Average(x => x.WinB))} ± {F(SkillTable.Se(res.Select(x => x.WinB).ToList()))}");
        sb.AppendLine($"  paired difference {F(m)} ± {F(se)} (90% interval {F(m - 1.645 * se)} to {F(m + 1.645 * se)}) -> {(m - 1.645 * se > 0 ? "GO" : m > 0 ? "UNCLEAR" : "NO-GO")}");
        sb.AppendLine($"  final VP: rollout {F(res.Average(x => x.VpA), "0.00")}, base {F(res.Average(x => x.VpB), "0.00")}; tagged decisions per game {F(res.Average(x => (double)x.Tagged), "0.0")}, changed from the network's choice {F(res.Sum(x => (double)x.Changed) / Math.Max(1, res.Sum(x => (double)x.Tagged)) * 100, "0.0")}%");
        sb.AppendLine($"  {sw.Elapsed.TotalSeconds:0}s wall, {F(res.Average(x => x.Seconds), "0.0")}s per pair on one thread");
        sb.AppendLine();
        Write(o, sb.ToString());
        return 0;
    }

    /// <summary>One gate game. The network seat either plays the network everywhere (rollout=false) or, at decisions whose
    /// detector tags intersect <paramref name="tags"/>, the best candidate by rollout value.</summary>
    static (double win, double vp, int tagged, int changed, int decisions) PlayGate(int players, ulong gs, int seat, string[] pols, PolicyNetwork shared,
        bool rollout, HashSet<string>? tags, string cont, int maxCand, int R, ulong stream, double z)
    {
        var g = new Game(CatanScen.Config(players, gs));
        var seats = new IPolicy[players];
        var mine = new NeuralPolicy(shared, sample: false);
        for (int p = 0; p < players; p++) { seats[p] = p == seat ? mine : PolicyFactory.Create(pols[p]); seats[p].Reset(p, players, Rng.Mix(gs, 0xA1UL + (ulong)p)); }
        var obs = new Observation(); var legal = new List<GameAction>(64);
        var actions = new List<string>(1024);
        var last04 = new int[players];
        int lastMainTurn = -1, steps = 0, turn = 0, perTurn = 0, tagged = 0, changed = 0, decisions = 0;
        while (!g.IsOver && steps++ < 40000)
        {
            int p = g.CurrentPlayer;
            obs.Fill(g, p);
            g.GetLegalActions(legal);
            GameAction a;
            if (p == seat)
            {
                decisions++;
                bool firstMain = false;
                if (obs.Phase == Phase.Main && lastMainTurn != g.Turn) { firstMain = true; lastMainTurn = g.Turn; }
                string tg = legal.Count >= 2 ? CatanScen.OncePerTurn(CatanScen.Detect(obs, legal, firstMain), last04, p, g.Turn) : "";
                a = mine.Choose(obs, legal, out _);
                if (rollout && a.Type != ActionType.ProposeTrade && tg.Length > 0 && tg.Split('|').Any(tags!.Contains))
                {
                    tagged++;
                    var s = new Scenario { Players = players, Seed = gs, Prefix = actions.Count, Decider = seat, Tags = tg, Hash = g.StateHash(), Actions = actions.ToArray() };
                    var helper = new NeuralPolicy(shared, sample: false);
                    var (acts, src) = CatanScen.Candidates(g, helper, maxCand, Rng.Mix(stream, s.Hash));
                    // The network's own choice goes first, so a tie in rollout value keeps it.
                    int at = acts.IndexOf(a);
                    if (at >= 0) { acts.RemoveAt(at); src.RemoveAt(at); }
                    else if (acts.Count >= maxCand) { acts.RemoveAt(acts.Count - 1); src.RemoveAt(src.Count - 1); }
                    acts.Insert(0, a); src.Insert(0, "net");
                    if (acts.Count >= 2)
                    {
                        var q = CatanScen.Evaluate(s, acts, src, R, stream, cont, 1);
                        int bi = q.Best();
                        // With z > 0 the network's choice (index 0) is kept unless the best beats it by a paired test.
                        if (bi != 0 && z > 0) { var (dm, dse) = q.Diff(bi, 0); if (dm - z * dse <= 0) bi = 0; }
                        var b = acts[bi];
                        if (!b.Equals(a)) { changed++; a = b; }
                    }
                }
            }
            else a = seats[p].Choose(obs, legal, out _);
            if (!g.Apply(a)) { a = CatanScen.Fallback(legal); if (!g.Apply(a)) break; }
            actions.Add(a.Serialize());
            if (g.Turn != turn) { turn = g.Turn; perTurn = 0; }
            if (++perTurn > 2000) { g.ForceTruncate(2); break; }
        }
        if (!g.IsOver) g.ForceTruncate(2);
        return (g.Winner == seat ? 1 : 0, g.TotalVictoryPoints(seat), tagged, changed, decisions);
    }
}
