using System.Diagnostics;
using Cradle.AI;
using Cradle.Core;
using Cradle.Runner;
using Rng = Catan.Core.Rng;

namespace Catan.Cli;

/// <summary>Command-line entry points for Cradle, the drafting civilisation game (rules: docs/cradle/RULES.md).</summary>
public static partial class CradleCommands
{
    /// <summary>cradle-catalogue [--json f] [--md f]: validates the catalogue and writes its JSON / Markdown copies.</summary>
    public static int CatalogueCmd(Options o)
    {
        var cat = Catalogue.Standard;
        var errs = cat.Validate();
        Console.WriteLine($"Cradle catalogue: {cat.Cards.Count} cards ({cat.NameCount} names, {cat.Guilds.Count()} guilds), {cat.Monuments.Count} monuments; {errs.Count} problems");
        foreach (var e in errs) Console.WriteLine("  " + e);
        var json = o.Get("json", "");
        if (json.Length > 0) { File.WriteAllText(json, cat.ToJson()); Console.WriteLine("json -> " + json); }
        var md = o.Get("md", "");
        if (md.Length > 0) { File.WriteAllText(md, cat.ToMarkdown()); Console.WriteLine("markdown -> " + md); }
        return errs.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// cradle-validate --games N [--seed S] [--threads T]: random-play validation. Game i uses 2-7 players (cycling),
    /// monument sides A / B / random (cycling), alternates the uniform and eager random players; invariants after every
    /// action, illegal-action probes, replay of every game.
    /// </summary>
    public static int Validate(Options o)
    {
        if (o.Has("policies")) return ValidatePolicies(o);
        int games = o.Int("games", 10000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 20261211);
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var total = new CradleCoverage();
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, () => new CradleCoverage(), (i, _, cov) =>
        {
            var cfg = new CradleConfig { Players = 2 + i % 6, Sides = (i / 6) % 3 - 1, Seed = Rng.Mix(baseSeed, (ulong)i) };
            bool eager = (i / 18) % 2 == 1;
            try
            {
                var fail = CradleValidator.PlayOne(cfg, eager, cov);
                if (fail != null) failures.Add($"game {i} seed {cfg.Seed} players {cfg.Players} sides {cfg.Sides} {(eager ? "eager" : "uniform")}: {fail}");
            }
            catch (Exception e) { failures.Add($"game {i} seed {cfg.Seed} players {cfg.Players}: exception {e.GetType().Name}: {e.Message}"); }
            return cov;
        }, cov => { lock (total) total.Add(cov); });
        Console.WriteLine($"Cradle random-play validation: {games} games in {sw.Elapsed.TotalSeconds:F1} s");
        Console.WriteLine(total);
        Console.WriteLine($"failures {failures.Count}");
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        return failures.IsEmpty ? 0 : 1;
    }

    // ------------------------------------------------------------------ the laboratory

    /// <summary>A configuration from the common options: --sides A|B|random --set Name=value,...</summary>
    public static CradleConfig Config(Options o, int players, ulong seed)
    {
        var c = new CradleConfig { Players = players, Seed = seed };
        var sides = o.Get("sides", "random");
        c.Sides = sides.Equals("A", StringComparison.OrdinalIgnoreCase) ? 0 : sides.Equals("B", StringComparison.OrdinalIgnoreCase) ? 1 : -1;
        foreach (var kv in o.Get("set", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = kv.Split('=');
            CradleConfigText.Set(c, parts[0], parts[1]);
        }
        return c;
    }

    public static int[] PlayerCounts(Options o, string def)
    {
        var s = o.Get("players", def);
        if (s.Contains('-')) { var p = s.Split('-'); return Enumerable.Range(int.Parse(p[0]), int.Parse(p[1]) - int.Parse(p[0]) + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    static string[] PolicyList(Options o, int players)
    {
        var list = o.Get("policies", "balanced").Split(',');
        return Enumerable.Range(0, players).Select(i => list[i % list.Length]).ToArray();
    }

    /// <summary>cradle-play: one game with every event and AI explanation, and the final score sheets.</summary>
    public static int Play(Options o)
    {
        var cfg = Config(o, o.Int("players", 4), o.ULong("seed", 1));
        var pols = PolicyList(o, cfg.Players);
        var r = CradleRunner.Create(cfg, pols);
        var g = r.Game;
        bool quiet = o.Has("quiet");
        int logPos = 0;
        void Flush()
        {
            for (; logPos < g.Log.Count; logPos++)
            {
                var t = CradleText.Event(g.Log[logPos], g);
                if (t != null && !quiet) Console.WriteLine(t);
            }
        }
        Flush();
        while (r.Step())
        {
            if (!quiet && r.LastExplanation != null) Console.WriteLine($"   > {CradleText.Seat(g, r.LastActor)} chose: {r.LastExplanation}");
            Flush();
        }
        Console.WriteLine();
        for (int s = 0; s < g.N; s++)
            Console.WriteLine($"{CradleText.Seat(g, s),-8} {(s < g.Players ? pols[s] : "neutral"),-14} {g.Cat.Monuments[g.Cities[s].Monument].Name} {"AB"[g.Cities[s].Side]} " +
                              $"stages {g.Cities[s].Stages}/{g.Cities[s].StageCount}: {g.Final[s]}{(g.Winners.Contains(s) ? "  WINNER" : "")}");
        var rep = o.Get("replay", "");
        if (rep.Length > 0) { File.WriteAllText(rep, CradleReplay.From(r).ToText()); Console.WriteLine("replay -> " + rep); }
        return 0;
    }

    /// <summary>One game of a batch: seed i, player count cycling, policies cycled per seat or drawn from a pool.</summary>
    static (CradleConfig, string[]) Spec(Options o, int i, ulong baseSeed, int[] counts, string[]? pool)
    {
        var seed = Rng.Mix(baseSeed, (ulong)i);
        var cfg = Config(o, counts[i % counts.Length], seed);
        cfg.RecordEvents = o.Has("replays");
        string[] pols;
        if (pool != null) { var rng = new Rng(Rng.Mix(seed, 0x9001UL)); pols = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray(); }
        else
        {
            pols = PolicyList(o, cfg.Players);
            if (o.Has("rotate")) { int k = i % cfg.Players; pols = pols.Skip(k).Concat(pols.Take(k)).ToArray(); }
        }
        return (cfg, pols);
    }

    /// <summary>cradle-batch / cradle-tournament: many games, summary statistics, optional CSV, JSON and replays.</summary>
    public static int Batch(Options o, bool tournament)
    {
        int games = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 1);
        var counts = PlayerCounts(o, tournament ? "3-7" : "4");
        string[]? pool = tournament || o.Has("pool") ? o.Get("pool", string.Join(",", CradlePolicyFactory.Known)).Split(',') : null;
        string replays = o.Get("replays", "");
        if (replays.Length > 0) Directory.CreateDirectory(replays);
        var recs = new List<CradleSeatRecord>[games];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var (cfg, pols) = Spec(o, i, baseSeed, counts, pool);
            var t = Stopwatch.StartNew();
            var r = CradleRunner.Create(cfg, pols);
            r.RecordExplanations = false;
            r.RunToEnd();
            recs[i] = CradleSeatRecord.From(i, r, t.Elapsed.TotalMilliseconds);
            if (replays.Length > 0) File.WriteAllText(Path.Combine(replays, $"cradle_{i:D5}.txt"), CradleReplay.From(r).ToText());
        });
        var all = recs.SelectMany(x => x).ToList();
        double secs = sw.Elapsed.TotalSeconds;
        Console.WriteLine($"Cradle {(tournament ? "tournament" : "batch")}: {games} games, players {string.Join(",", counts)}, " +
                          (pool != null ? $"seats drawn from {string.Join(",", pool)}" : $"policies {o.Get("policies", "balanced")}{(o.Has("rotate") ? " (rotated)" : "")}") + $", seed {baseSeed}, {secs:0.0} s");
        Console.Write(CradleStats.Summary(all, Catalogue.Standard, secs, threads));
        var csv = o.Get("csv", "");
        if (csv.Length > 0) { File.WriteAllLines(csv, new[] { CradleSeatRecord.CsvHeader }.Concat(all.Select(r => r.ToCsv(Catalogue.Standard)))); Console.WriteLine("csv -> " + csv); }
        var json = o.Get("json", "");
        if (json.Length > 0) { File.WriteAllText(json, CradleStats.Json(all)); Console.WriteLine("json -> " + json); }
        return 0;
    }

    /// <summary>cradle-replay --file f [--print]: verifies a replay reproduces its final state.</summary>
    public static int Replay(Options o)
    {
        var rep = CradleReplay.Parse(File.ReadAllText(o.Get("file", "")));
        var g = rep.Rebuild();
        bool ok = g.StateHash() == rep.FinalHash;
        if (o.Has("print")) foreach (var e in g.Log) { var t = CradleText.Event(e, g); if (t != null) Console.WriteLine(t); }
        Console.WriteLine($"{rep.Actions.Count} actions, winners {string.Join(",", g.Winners.Select(w => CradleText.Seat(g, w)))}, final state {(ok ? "matches" : "DIFFERS")}");
        return ok ? 0 : 1;
    }

    /// <summary>cradle-bench: single-thread throughput per policy.</summary>
    public static int Bench(Options o)
    {
        int games = o.Int("games", 200);
        foreach (var n in PlayerCounts(o, "4"))
            foreach (var pol in o.Get("policies", "random,balanced").Split(','))
            {
                var sw = Stopwatch.StartNew(); long decisions = 0;
                for (int i = 0; i < games; i++)
                {
                    var cfg = Config(o, n, Rng.Mix(77, (ulong)i)); cfg.RecordEvents = false;
                    var r = CradleRunner.Create(cfg, Enumerable.Repeat(pol, n));
                    r.RecordExplanations = false;
                    r.RunToEnd(); decisions += r.Actions.Count;
                }
                double s = sw.Elapsed.TotalSeconds;
                Console.WriteLine($"{pol,-14} {n} players {games / s,9:0.0} games/s {decisions / s,10:0} decisions/s  (1 thread, {games} games)");
            }
        return 0;
    }

    /// <summary>cradle-validate --policies list: the same checks on games played by those AIs (seats drawn from the list).</summary>
    public static int ValidatePolicies(Options o)
    {
        int games = o.Int("games", 10000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 20261212);
        var pool = o.Get("policies", "balanced").Split(',');
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var recs = new List<CradleSeatRecord>[games];
        long checks = 0, probes = 0;
        var cov = new CradleCoverage();
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var seed = Rng.Mix(baseSeed, (ulong)i);
            var cfg = new CradleConfig { Players = 2 + i % 6, Sides = (i / 6) % 3 - 1, Seed = seed };
            var rng = new Rng(Rng.Mix(seed, 0x9001UL));
            var pols = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray();
            try
            {
                var r = CradleRunner.Create(cfg, pols);
                r.RecordExplanations = false;
                var probe = new Rng(Rng.Mix(seed, 0xBADUL));
                string? fail = CradleInvariants.Check(r.Game);
                int step = 0;
                var t = Stopwatch.StartNew();
                while (fail == null && r.Step())
                {
                    fail = CradleInvariants.Check(r.Game); Interlocked.Increment(ref checks);
                    if (fail == null && ++step % 3 == 0 && !r.Game.IsOver) { fail = CradleValidator.ProbeIllegal(r.Game, probe); Interlocked.Increment(ref probes); }
                }
                if (fail == null)
                {
                    var rep = CradleReplay.Parse(CradleReplay.From(r).ToText());
                    if (rep.Rebuild().StateHash() != r.Game.StateHash()) fail = "replay mismatch";
                }
                recs[i] = CradleSeatRecord.From(i, r, t.Elapsed.TotalMilliseconds);
                lock (cov) { cov.Count(r.Game); foreach (var a in r.Actions) { cov.Actions++; cov.ActionsByType[(int)a.Type]++; } }
                if (fail != null) failures.Add($"game {i} seed {seed} players {cfg.Players} [{string.Join(",", pols)}]: {fail}");
            }
            catch (Exception e) { failures.Add($"game {i} seed {seed}: {e.GetType().Name}: {e.Message}"); }
        });
        Console.WriteLine($"Cradle AI validation: {games} games ({string.Join(",", pool)} seats, 2-7 players, sides A/B/random) in {sw.Elapsed.TotalSeconds:0.0} s");
        cov.InvariantChecks = checks; cov.IllegalProbes = probes;
        Console.WriteLine($"invariant checks {checks}, illegal probe rounds {probes}, replays verified {games - failures.Count}, failures {failures.Count}");
        Console.WriteLine(cov);
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        Console.Write(CradleStats.Summary(recs.Where(r => r != null).SelectMany(x => x).ToList(), Catalogue.Standard, sw.Elapsed.TotalSeconds, threads));
        return failures.IsEmpty ? 0 : 1;
    }

    /// <summary>cradle-weights --preset name: an editable weights file.</summary>
    public static int Weights(Options o) { Console.Write(CWeights.Preset(o.Get("preset", "balanced")).ToText()); return 0; }

    /// <summary>cradle-hashes: one line per AI game (2-7 players) with the final state hash, for runtime comparisons.</summary>
    public static int Hashes(Options o)
    {
        var text = CradleLab.DeterminismReport(o.Int("games", 25), o.ULong("seed", 20261210), o.Has("network") ? "nn:" + o.Get("network", "") : null, o.Get("cradle-set", ""));
        var outPath = o.Get("out", "");
        if (outPath.Length > 0) File.WriteAllText(outPath, text); else Console.Write(text);
        return 0;
    }
}
