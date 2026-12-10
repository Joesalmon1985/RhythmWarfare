using System.Diagnostics;
using Catan.AI;
using Catan.Core;
using Catan.Runner;

namespace Catan.Cli;

public static class Commands
{
    public static readonly string[] Colours = { "Red", "Blue", "Orange", "White", "Green", "Purple" };

    static GameConfig Config(Options o, int players, ulong seed) => new()
    {
        Players = players,
        Seed = seed,
        Layout = o.Get("layout", "random").ToLowerInvariant() == "beginner" ? BoardLayout.Beginner : BoardLayout.Random,
        MaxTurns = o.Int("max-turns", 1000),
        MaxActions = o.Int("max-actions", 200000),
    };

    static string[] PolicyList(Options o, int players, string def = "balanced")
    {
        var list = o.Get("policies", def).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, players).Select(i => list[i % list.Length]).ToArray();
    }

    static int[] PlayerCounts(Options o, string def)
    {
        var s = o.Get("players", def);
        if (s.Contains('-'))
        {
            var p = s.Split('-');
            int a = int.Parse(p[0]), b = int.Parse(p[1]);
            return Enumerable.Range(a, b - a + 1).ToArray();
        }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    public static int Play(Options o)
    {
        int players = o.Int("players", 4);
        var pols = PolicyList(o, players);
        var cfg = Config(o, players, o.ULong("seed", 1));
        var runner = new GameRunner(cfg, pols.Select(PolicyFactory.Create).ToArray());
        var names = Enumerable.Range(0, players).Select(p => $"{Colours[p]}({pols[p]})").ToArray();
        bool quiet = o.Has("quiet");
        int logPos = 0;
        while (runner.Step())
        {
            if (quiet) continue;
            var log = runner.Game.Log;
            var why = GameRunner.Format(runner.LastExplanation, names);
            if (why != null && runner.LastAction.Type != ActionType.RollDice) Console.WriteLine($"   > {names[runner.LastActor]} {why}");
            for (; logPos < log.Count; logPos++) Console.WriteLine(EventText.Describe(log[logPos], runner.Game.Board, names));
        }
        var g = runner.Game;
        Console.WriteLine();
        Console.WriteLine(g.Winner >= 0 ? $"Winner: {names[g.Winner]} after {g.Turn} turns" : $"No winner (truncated) after {g.Turn} turns");
        for (int p = 0; p < players; p++)
            Console.WriteLine($"  {names[p],-24} VP {g.TotalVictoryPoints(p),2}  settlements {g.SettlementsOnBoard(p)} cities {g.CitiesOnBoard(p)} roads {g.RoadsOnBoard(p)} (longest {g.RoadLength[p]}) knights {g.KnightsPlayed(p)}{(g.LongestRoadHolder == p ? " [Longest Road]" : "")}{(g.LargestArmyHolder == p ? " [Largest Army]" : "")}");
        if (o.Has("replay"))
        {
            Replay.From(runner, pols).Save(o.Get("replay", "replay.txt"));
            Console.WriteLine("Replay saved to " + o.Get("replay", "replay.txt"));
        }
        return 0;
    }

    /// <summary>Line-up and configuration for game i of a batch: reproducible from the base seed alone.</summary>
    static (GameConfig cfg, string[] pols) GameSpec(Options o, int i, ulong baseSeed, int[] counts, bool tournament, string[] pool)
    {
        int players = counts[i % counts.Length];
        ulong seed = Rng.Mix(baseSeed, (ulong)i);
        string[] pols;
        if (tournament)
        {
            var r = new Rng(Rng.Mix(seed, 0x70u));
            pols = Enumerable.Range(0, players).Select(_ => pool[r.Next(pool.Length)]).ToArray();
        }
        else pols = PolicyList(o, players);
        return (Config(o, players, seed), pols);
    }

    public static int Batch(Options o, bool tournament)
    {
        int games = o.Int("games", 1000);
        var counts = PlayerCounts(o, "4");
        ulong baseSeed = o.ULong("seed", 1);
        var pool = o.Get("pool", "random,balanced,expansionist,development").Split(',', StringSplitOptions.TrimEntries);
        int threads = o.Int("threads", Environment.ProcessorCount);
        string? replays = o.Has("replays") ? o.Get("replays", "replays") : null;
        if (replays != null) Directory.CreateDirectory(replays);
        var stats = new BatchStats();
        var records = new GameRecord[games];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var (cfg, pols) = GameSpec(o, i, baseSeed, counts, tournament, pool);
            var t = Stopwatch.StartNew();
            var runner = GameRunner.Play(cfg, pols.Select(PolicyFactory.Create).ToArray());
            records[i] = GameRecord.From(runner, pols, t.Elapsed.TotalMilliseconds);
            if (replays != null) Replay.From(runner, pols).Save(Path.Combine(replays, $"game_{i:D6}.txt"));
        });
        stats.WallSeconds = sw.Elapsed.TotalSeconds;
        foreach (var r in records) stats.Add(r);
        Console.WriteLine(tournament ? $"Tournament: {games} games, pool [{string.Join(", ", pool)}], seed {baseSeed}" : $"Batch: {games} games, seed {baseSeed}");
        Console.WriteLine(stats.Report());
        if (o.Has("csv"))
        {
            using var w = new StreamWriter(o.Get("csv", "results.csv"));
            w.WriteLine(GameRecord.CsvHeader);
            foreach (var r in records) w.WriteLine(r.ToCsv());
            Console.WriteLine("Results written to " + o.Get("csv", "results.csv"));
        }
        return 0;
    }

    public static int ReplayCmd(Options o)
    {
        var path = o.Get("file", "");
        var rep = Replay.Load(path);
        var g = rep.Rebuild();
        var names = Enumerable.Range(0, rep.Config.Players).Select(p => $"{Colours[p]}({(p < rep.Policies.Length ? rep.Policies[p] : "?")})").ToArray();
        if (o.Has("print"))
            foreach (var e in g.Log) Console.WriteLine(EventText.Describe(e, g.Board, names));
        bool same = g.StateHash() == rep.FinalHash && g.Winner == rep.Winner;
        Console.WriteLine($"Replay {path}: {rep.Actions.Count} actions, winner {(g.Winner >= 0 ? names[g.Winner] : "none")}, " +
                          (same ? "final state hash MATCHES the original." : $"MISMATCH (expected {rep.FinalHash}, got {g.StateHash()})"));
        return same ? 0 : 1;
    }

    public static int Bench(Options o)
    {
        int games = o.Int("games", 2000);
        int players = o.Int("players", 4);
        int threads = o.Int("threads", 1);
        var pols = PolicyList(o, players);
        ulong baseSeed = o.ULong("seed", 1);
        // Warm-up (JIT).
        for (int i = 0; i < 20; i++) RunQuiet(players, Rng.Mix(baseSeed + 999, (ulong)i), pols);
        long decisions = 0; int done = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var r = RunQuiet(players, Rng.Mix(baseSeed, (ulong)i), pols);
            Interlocked.Add(ref decisions, r.Game.ActionCount);
            if (r.Game.Winner >= 0) Interlocked.Increment(ref done);
        });
        double s = sw.Elapsed.TotalSeconds;
#if DEBUG
        Console.WriteLine("WARNING: Debug build. Use -c Release for real numbers.");
#endif
        Console.WriteLine($"{games} games, {players} players, policies [{string.Join(",", pols)}], {threads} thread(s)");
        Console.WriteLine($"  {s:0.000} s  ->  {games / s:0.0} games/s, {decisions / s:0} decisions/s, {1000 * s / games:0.000} ms/game, {done} with a winner");
        return 0;
    }

    static GameRunner RunQuiet(int players, ulong seed, string[] pols)
    {
        var cfg = new GameConfig { Players = players, Seed = seed, RecordEvents = false };
        var r = new GameRunner(cfg, pols.Select(PolicyFactory.Create).ToArray()) { RecordExplanations = false };
        r.RunToEnd();
        return r;
    }

    public static int Validate(Options o)
    {
        int games = o.Int("games", 10000);
        ulong baseSeed = o.ULong("seed", 20261210);
        int threads = o.Int("threads", Environment.ProcessorCount);
        var pool = new[] { "random", "balanced", "expansionist", "development" };
        var counts = new[] { 3, 4, 5, 6 };
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var records = new GameRecord[games];
        long checks = 0, probes = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            var (cfg, pols) = GameSpec(o, i, baseSeed, counts, tournament: true, pool);
            try
            {
                var runner = new GameRunner(cfg, pols.Select(PolicyFactory.Create).ToArray());
                var probeRng = new Rng(Rng.Mix(cfg.Seed, 0xBADu));
                var t = Stopwatch.StartNew();
                string? fail = Invariants.Check(runner.Game);
                int step = 0;
                while (fail == null && runner.Step())
                {
                    fail = Invariants.Check(runner.Game);
                    Interlocked.Increment(ref checks);
                    if (fail == null && ++step % 5 == 0 && !runner.Game.IsOver)
                    {
                        fail = Invariants.ProbeIllegal(runner.Game, probeRng);
                        Interlocked.Increment(ref probes);
                    }
                }
                if (fail == null)
                {
                    var rep = Replay.Parse(Replay.From(runner, pols).ToText());
                    var g2 = rep.Rebuild();
                    if (g2.StateHash() != runner.Game.StateHash() || g2.Winner != runner.Game.Winner) fail = "replay mismatch";
                }
                records[i] = GameRecord.From(runner, pols, t.Elapsed.TotalMilliseconds);
                if (fail != null) failures.Add($"game {i} seed {cfg.Seed} players {cfg.Players} [{string.Join(",", pols)}] action {runner.Game.ActionCount}: {fail}");
            }
            catch (Exception e)
            {
                failures.Add($"game {i} seed {cfg.Seed} players {cfg.Players} [{string.Join(",", pols)}]: CRASH {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }
        });
        var stats = new BatchStats { WallSeconds = sw.Elapsed.TotalSeconds };
        foreach (var r in records) if (r != null) stats.Add(r);
        Console.WriteLine($"Validation: {games} games over 3-6 players, random line-ups from [{string.Join(", ", pool)}], seed {baseSeed}");
        Console.WriteLine($"Invariant checks: {checks:N0} (after every action)  illegal-action probe rounds: {probes:N0}  replays verified: {games - failures.Count(f => f.Contains("replay"))}");
        Console.WriteLine($"Failures: {failures.Count}");
        foreach (var f in failures.Take(10)) Console.WriteLine("  " + f);
        Console.WriteLine();
        Console.WriteLine(stats.Report());
        foreach (var grp in stats.Games.GroupBy(g => g.Players).OrderBy(x => x.Key))
            Console.WriteLine($"  {grp.Key} players: {grp.Count()} games, {grp.Count(g => g.Truncated)} truncated, avg turns {grp.Where(g => !g.Truncated).DefaultIfEmpty().Average(g => g?.Turns ?? 0):0.0}");
        return failures.IsEmpty ? 0 : 1;
    }
}
