using System.Diagnostics;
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

    public static int ValidatePolicies(Options o) => throw new ArgumentException("--policies validation arrives with the AIs (M3).");
}
