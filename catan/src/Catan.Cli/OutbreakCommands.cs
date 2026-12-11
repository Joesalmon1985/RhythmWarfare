using System.Diagnostics;
using Rng = Catan.Core.Rng;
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
}
