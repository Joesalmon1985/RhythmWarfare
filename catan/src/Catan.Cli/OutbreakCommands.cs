using System.Diagnostics;
using Rng = Catan.Core.Rng;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;

namespace Catan.Cli;

/// <summary>Command-line entry points for the Outbreak game (rules: docs/outbreak/RULES.md).</summary>
public static class OutbreakCommands
{
    /// <summary>
    /// outbreak-validate --games N [--seed S] [--threads T]: random-play validation. Game i uses 2-6 players
    /// (cycling), surges 4/5/6 (cycling), alternates the uniform and eager random players, and plays a third of games
    /// with the validation-only endurance limits (see OutbreakValidator.Endurance).
    /// </summary>
    public static int Validate(Options o)
    {
        if (o.Has("policies")) return ValidatePolicies(o);
        int games = o.Int("games", 10000);
        ulong baseSeed = o.ULong("seed", 20261211);
        int threads = o.Int("threads", Environment.ProcessorCount);
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var total = new Coverage();
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, () => new Coverage(), (i, _, cov) =>
        {
            var cfg = new OutbreakConfig { Players = 2 + i % 5, Surges = 4 + (i / 5) % 3, Seed = Rng.Mix(baseSeed, (ulong)i) };
            bool eager = (i / 15) % 2 == 1;
            bool endurance = (i / 30) % 3 == 2;   // a third of games: outbreaks and cubes never end the game
            if (endurance) cfg = OutbreakValidator.Endurance(cfg);
            try
            {
                var fail = OutbreakValidator.PlayOne(cfg, eager, cov);
                if (fail != null) failures.Add($"game {i} seed {cfg.Seed} players {cfg.Players} surges {cfg.Surges} {(eager ? "eager" : "uniform")}{(endurance ? " endurance" : "")}: {fail}");
            }
            catch (Exception e) { failures.Add($"game {i} seed {cfg.Seed}: exception {e.GetType().Name}: {e.Message}"); }
            return cov;
        }, cov => { lock (total) total.Add(cov); });
        Console.WriteLine($"Outbreak random-play validation: {games} games in {sw.Elapsed.TotalSeconds:F1} s");
        Console.WriteLine(total);
        Console.WriteLine($"failures {failures.Count}");
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        return failures.IsEmpty ? 0 : 1;
    }

    // ------------------------------------------------------------------ the laboratory

    static string[] Names = { "Red", "Blue", "Orange", "White", "Green", "Purple" };

    /// <summary>A configuration from the common options: --players --seed --surges --roles a,b,c --set name=value,...</summary>
    public static OutbreakConfig Config(Options o, int players, ulong seed)
    {
        var c = new OutbreakConfig { Players = players, Seed = seed, Surges = o.Int("surges", 5), RecordEvents = true };
        var roles = o.Get("roles", "");
        if (roles.Length > 0)
            c.Roles = roles.Split(',').Select(r => Array.FindIndex(Roles.Names, n => n.Replace(" ", "").Equals(r.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)))
                           .Select(i => i >= 0 ? i : throw new ArgumentException("Unknown role in --roles; known: " + string.Join(", ", Roles.Names))).Take(players).ToArray();
        foreach (var kv in o.Get("set", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = kv.Split('=');
            ConfigText.Set(c, parts[0], parts[1]);
        }
        return c;
    }

    static string[] PolicyList(Options o, int players) =>
        Enumerable.Range(0, players).Select(i => o.Get("policies", "balanced").Split(',')[i % o.Get("policies", "balanced").Split(',').Length]).ToArray();

    static int[] PlayerCounts(Options o, string def)
    {
        var s = o.Get("players", def);
        if (s.Contains('-')) { var p = s.Split('-'); return Enumerable.Range(int.Parse(p[0]), int.Parse(p[1]) - int.Parse(p[0]) + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    /// <summary>outbreak-play: one game with every event and AI explanation.</summary>
    public static int Play(Options o)
    {
        var cfg = Config(o, o.Int("players", 4), o.ULong("seed", 1));
        var pols = PolicyList(o, cfg.Players);
        var r = OutbreakRunner.Create(cfg, pols);
        var names = Enumerable.Range(0, cfg.Players).Select(p => $"{Names[p]}({Roles.Names[r.Game.Role[p]]},{pols[p]})").ToArray();
        bool quiet = o.Has("quiet");
        int logPos = 0;
        bool hands = o.Has("hands");
        void Flush()
        {
            for (; logPos < r.Game.Log.Count; logPos++)
            {
                var e = r.Game.Log[logPos];
                var t = OutbreakText.Event(e, r.Game, names);
                if (t != null && !quiet) Console.WriteLine(t);
                if (hands && e.Type == OEventType.TurnStarted)
                    for (int p = 0; p < cfg.Players; p++)
                        Console.WriteLine($"     {names[p]} at {OutbreakText.City(r.Game.Location[p])}: " +
                            string.Join(" ", r.Game.Hand[p].Select(c => c < Cards.Cities ? Strain.Names[r.Game.Net.Region[c]][0] + ":" + OutbreakText.City(c) : OutbreakText.Card(c))));
            }
        }
        Flush();
        while (r.Step())
        {
            if (!quiet && r.LastExplanation != null) Console.WriteLine($"   > {names[r.LastActor]}: {OutbreakText.Action(r.LastAction, r.Game, names)} [{r.LastExplanation}]");
            Flush();
        }
        var g = r.Game;
        Console.WriteLine();
        Console.WriteLine(g.Won ? $"WON after {g.Turn} turns" : g.Truncated ? "Truncated" : $"LOST ({g.Defeat}) on turn {g.Turn}");
        Console.WriteLine($"cures {g.CuredCount}, outbreaks {g.Outbreaks}, cubes treated {g.CubesTreated}, shares {g.Shares}, hospitals built {g.HospitalsBuilt}, events {g.EventsPlayed}");
        var rep = o.Get("replay", "");
        if (rep.Length > 0) { File.WriteAllText(rep, OutbreakReplay.From(r).ToText()); Console.WriteLine("replay -> " + rep); }
        return 0;
    }

    /// <summary>One game for the batch: seed i, player count cycling, policies cycled per seat (or drawn from a pool).</summary>
    static (OutbreakConfig, string[]) Spec(Options o, int i, ulong baseSeed, int[] counts, string[]? pool)
    {
        var seed = Rng.Mix(baseSeed, (ulong)i);
        var cfg = Config(o, counts[i % counts.Length], seed);
        cfg.RecordEvents = false;
        string[] pols;
        if (pool != null) { var rng = new Rng(Rng.Mix(seed, 0x9001UL)); pols = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray(); }
        else pols = PolicyList(o, cfg.Players);
        return (cfg, pols);
    }

    /// <summary>outbreak-batch: many games, summary statistics, optional CSV and replays.</summary>
    public static int Batch(Options o)
    {
        int games = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 1);
        var counts = PlayerCounts(o, "4");
        string[]? pool = o.Has("pool") ? o.Get("pool", "balanced").Split(',') : null;
        string replays = o.Get("replays", "");
        if (replays.Length > 0) Directory.CreateDirectory(replays);
        var recs = new OutbreakRecord[games];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var (cfg, pols) = Spec(o, i, baseSeed, counts, pool);
            var t = Stopwatch.StartNew();
            var r = OutbreakRunner.Create(cfg, pols);
            r.RecordExplanations = false;
            r.RunToEnd();
            recs[i] = OutbreakRecord.From(r, t.Elapsed.TotalMilliseconds);
            if (replays.Length > 0) File.WriteAllText(Path.Combine(replays, $"game_{i:D5}.txt"), OutbreakReplay.From(r).ToText());
        });
        Console.WriteLine($"Outbreak batch: {games} games in {sw.Elapsed.TotalSeconds:0.0} s ({games / sw.Elapsed.TotalSeconds:0.0} games/s on {threads} threads)");
        Console.Write(OutbreakStats.Summary(recs));
        var csv = o.Get("csv", "");
        if (csv.Length > 0) { File.WriteAllLines(csv, new[] { OutbreakRecord.CsvHeader }.Concat(recs.Select(r => r.ToCsv()))); Console.WriteLine("csv -> " + csv); }
        return 0;
    }

    /// <summary>outbreak-replay --file f [--print]: verifies a replay reproduces its final state.</summary>
    public static int Replay(Options o)
    {
        var rep = OutbreakReplay.Parse(File.ReadAllText(o.Get("file", "")));
        var g = rep.Rebuild();
        bool ok = g.StateHash() == rep.FinalHash;
        if (o.Has("print")) foreach (var e in g.Log) { var t = OutbreakText.Event(e, g); if (t != null) Console.WriteLine(t); }
        Console.WriteLine($"{rep.Actions.Count} actions, {(g.Won ? "won" : g.Defeat.ToString())}, final state {(ok ? "matches" : "DIFFERS")}");
        return ok ? 0 : 1;
    }

    /// <summary>outbreak-bench: single-thread throughput per policy.</summary>
    public static int Bench(Options o)
    {
        int games = o.Int("games", 200);
        foreach (var pol in o.Get("policies", "random,balanced").Split(','))
        {
            var sw = Stopwatch.StartNew(); long decisions = 0;
            for (int i = 0; i < games; i++)
            {
                var cfg = Config(o, o.Int("players", 4), Rng.Mix(77, (ulong)i)); cfg.RecordEvents = false;
                var r = OutbreakRunner.Create(cfg, Enumerable.Repeat(pol, cfg.Players));
                r.RecordExplanations = false;
                r.RunToEnd(); decisions += r.Actions.Count;
            }
            double s = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"{pol,-12} {games / s,8:0.0} games/s  {decisions / s,10:0} decisions/s  (1 thread, {o.Int("players", 4)} players)");
        }
        return 0;
    }

    /// <summary>outbreak-validate --policies list: the same checks on games played by the given AIs.</summary>
    public static int ValidatePolicies(Options o)
    {
        int games = o.Int("games", 10000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 20261211);
        var pool = o.Get("policies", "balanced").Split(',');
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var recs = new OutbreakRecord[games];
        long checks = 0, probes = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var seed = Rng.Mix(baseSeed, (ulong)i);
            var cfg = new OutbreakConfig { Players = 2 + i % 5, Surges = 4 + (i / 5) % 3, Seed = seed, RecordEvents = false };
            var rng = new Rng(Rng.Mix(seed, 0x9001UL));
            var pols = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray();
            try
            {
                var r = OutbreakRunner.Create(cfg, pols);
                r.RecordExplanations = false;
                var probe = new Rng(Rng.Mix(seed, 0xBADUL));
                string? fail = OutbreakInvariants.Check(r.Game);
                int step = 0;
                var t = Stopwatch.StartNew();
                while (fail == null && r.Step())
                {
                    fail = OutbreakInvariants.Check(r.Game); Interlocked.Increment(ref checks);
                    if (fail == null && ++step % 5 == 0 && !r.Game.IsOver) { fail = OutbreakValidator.ProbeIllegal(r.Game, probe); Interlocked.Increment(ref probes); }
                }
                if (fail == null)
                {
                    var rep = OutbreakReplay.Parse(OutbreakReplay.From(r).ToText());
                    if (rep.Rebuild().StateHash() != r.Game.StateHash()) fail = "replay mismatch";
                }
                recs[i] = OutbreakRecord.From(r, t.Elapsed.TotalMilliseconds);
                if (fail != null) failures.Add($"game {i} seed {seed} players {cfg.Players} [{string.Join(",", pols)}]: {fail}");
            }
            catch (Exception e) { failures.Add($"game {i} seed {seed}: {e.GetType().Name}: {e.Message}"); }
        });
        Console.WriteLine($"Outbreak AI validation: {games} games ({string.Join(",", pool)} seats, 2-6 players, 4-6 surges) in {sw.Elapsed.TotalSeconds:0.0} s");
        Console.WriteLine($"invariant checks {checks}, illegal probes {probes}, replays verified {games - failures.Count}, failures {failures.Count}");
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        Console.Write(OutbreakStats.Summary(recs.Where(r => r != null).ToList()));
        return failures.IsEmpty ? 0 : 1;
    }
}
