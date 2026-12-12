using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Catan.Core;
using Trio;

namespace Catan.Cli;

/// <summary>Command-line entry points for CATAN + Outbreak + Cradle (rules: docs/trio/RULES.md).</summary>
public static class TrioCommands
{
    /// <summary>A configuration from --set "Name=value Name=value" (TrioConfig fields, space separated; CATAN + Outbreak
    /// settings go in CombinedSet with ';' between them, e.g. --set "DraftEvery=2 CombinedSet=CuresToWin=3;Surges=5").</summary>
    public static TrioConfig Config(Options o, int players, ulong seed)
    {
        var c = TrioConfig.Parse(o.Get("set", ""));
        c.Players = players; c.Seed = seed;
        if (o.Int("match", 0) > 0) c = c.WithMatchRules(o.Int("match", 0));   // --match N: the match rules with up to N CATAN games
        return c;
    }

    static int[] Range(string s)
    {
        if (s.Contains('-')) { var p = s.Split('-'); int a = int.Parse(p[0]), b = int.Parse(p[1]); return Enumerable.Range(a, b - a + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    public static readonly string[] DefaultPool = { "pragmatic", "altruistic", "self-interested", "opportunistic" };

    /// <summary>trio-play [--players 4] [--seed S] [--policies a,b,...] [--set ...] [--replay file] [--quiet] [--feed]</summary>
    public static int Play(Options o)
    {
        int players = o.Int("players", 4);
        var cfg = Config(o, players, o.ULong("seed", 1));
        var names = o.Get("policies", string.Join(",", DefaultPool)).Split(',');
        var seats = Enumerable.Range(0, players).Select(p => names[p % names.Length]).ToArray();
        if (o.Has("feed"))
        {
            var s = new TrioSession(cfg, seats);
            while (s.Step()) { }
            foreach (var line in s.Feed) Console.WriteLine(line);
        }
        var r = TrioRunner.Create(cfg, seats);
        r.RunToEnd();
        var g = r.Game;
        if (!o.Has("quiet") && cfg.RecordEvents)
            foreach (var e in g.Log.Where(e => e.Type is TEventType.ScienceCure or TEventType.CradleFinished or TEventType.ScienceSetWasted or TEventType.GameEnded))
                Console.WriteLine($"  turn {e.Turn}: {Describe(e, g)}");
        Console.WriteLine(Line(g, cfg.Seed));
        for (int p = 0; p < players; p++)
        {
            var sh = g.CradleScore(p);
            Console.WriteLine($"  P{p + 1} {seats[p],-28} VP {g.Catan.TotalVictoryPoints(p),2}  dice {g.Catan.Stats[p].ResourcesProduced,3}  industry {g.IndustryCards[p],3}  " +
                              $"science cures {g.ScienceCuresBy[p]}  Cradle {sh.Total,3} ({sh})");
        }
        if (o.Has("replay")) { File.WriteAllText(o.Get("replay", "trio.replay"), TrioReplay.From(r).ToText()); Console.WriteLine("replay saved: " + o.Get("replay", "")); }
        return 0;
    }

    static string Describe(TEvent e, TrioGame g)
    {
        switch (e.Type)
        {
            case TEventType.ScienceCure: return $"P{e.Player + 1} cures {Outbreak.Core.Strain.Names[e.A]} with science set {e.B}" + (e.C == 1 ? " (eradicated)" : "");
            case TEventType.ScienceSetWasted: return $"P{e.Player + 1}'s science set {e.A} finds every disease cured";
            case TEventType.CradleFinished: return "Cradle complete, best Cradle score: " + string.Join(",", g.Cradle.Winners.Select(w => "P" + (w + 1)));
            default: return g.ResultText;
        }
    }

    static string Line(TrioGame g, ulong seed) =>
        $"seed {seed}: {g.ResultText}; CATAN turns {g.Catan.Turn}, cures {g.Outbreak.CuredCount} ({g.Outbreak.CuresDiscovered} conventional, {g.ScienceCures} science), " +
        $"outbreaks {g.Outbreak.Outbreaks}, Cradle {(g.Cradle.IsOver ? "complete at turn " + g.CradleFinishedTurn + ", best P" + string.Join("/P", g.Cradle.Winners.Select(w => w + 1)) : $"era {g.Cradle.Era} round {g.Cradle.Round}")}, " +
        $"industry cards {g.IndustryCards.Sum()}";

    /// <summary>trio-replay --file f: rebuilds the match and checks the final state.</summary>
    public static int Replay(Options o)
    {
        string path = o.Get("file", o.Get("replay", ""));
        var rep = TrioReplay.Parse(File.ReadAllText(path));
        var g = rep.Rebuild();
        bool same = g.StateHash() == rep.FinalHash;
        Console.WriteLine($"{rep.Actions.Count} actions, {string.Join(",", rep.Policies)}: {g.ResultText}; final state {(same ? "matches" : "DIFFERS")}");
        return same ? 0 : 1;
    }

    /// <summary>trio-bench --policies a,b --games N --players P: single-thread speed, every seat the same policy.</summary>
    public static int Bench(Options o)
    {
        int games = o.Int("games", 20), players = o.Int("players", 4);
        foreach (var pol in o.Get("policies", "random,plain:pragmatic|balanced,pragmatic").Split(','))
        {
            var sw = Stopwatch.StartNew(); long decisions = 0;
            for (int i = 0; i < games; i++)
            {
                var r = TrioRunner.Create(new TrioConfig { Players = players, Seed = Rng.Mix(77, (ulong)i), RecordEvents = false }, Enumerable.Repeat(pol, players));
                r.RunToEnd(); decisions += r.Actions.Count;
            }
            double s = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"{pol,-28} {games / s,8:0.00} games/s  {decisions / s,10:0} actions/s  (1 thread, {players} players)");
        }
        return 0;
    }

    /// <summary>trio-hashes [--games 5] [--seed S] [--out f]: determinism report (3-6 players).</summary>
    public static int Hashes(Options o)
    {
        var pool = o.Has("pool") ? o.Get("pool", "").Split(',') : null;
        var text = TrioSession.DeterminismReport(o.Int("games", 5), o.ULong("seed", 20261211), pool, o.Get("cradle-set", ""));
        var outPath = o.Get("out", "");
        if (outPath.Length > 0) File.WriteAllText(outPath, text); else Console.Write(text);
        return 0;
    }

    /// <summary>
    /// trio-validate --games N [--pool a,b,...] [--seed S] [--threads T]: integrity campaign. Game i uses 3-6 players
    /// (cycling) and seats drawn from the pool; settings vary by game index: endurance Outbreak limits (every third game,
    /// so matches run on to cures and the three-game victory), draft frequency 1-3 and 2 rounds per phase, the 0.5
    /// factor 0.3-0.8, the eligibility switches, interactions off, RequireEras off, fewer required cures. After every
    /// action: CATAN, Outbreak, Cradle and trio invariants; every 5th action: illegal probes; at the end: an exact
    /// replay from the saved text.
    /// </summary>
    public static int Validate(Options o)
    {
        int games = o.Int("games", 10000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 20261211);
        var pool = o.Get("pool", "random,plain:pragmatic|balanced,plain:balanced+containment|scientific,pragmatic,altruistic,self-interested,opportunistic,altruistic|scientific,self-interested/expansionist|industrial").Split(',');
        var failures = new ConcurrentBag<string>();
        long checks = 0, probes = 0, actions = 0, rounds = 0, industryCards = 0, industryRolls = 0, bankEmpty = 0, allocations = 0;
        int[] outcome = new int[3]; int[] catanGames = new int[4]; int cradleDone = 0, sciCures = 0, wasted = 0, allCured = 0, paired = 0, sciAll = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong seed = Rng.Mix(baseSeed, (ulong)i);
            var rng = new Rng(seed);
            var cfg = Variant(i, seed);
            if (o.Int("match", 0) > 0) cfg = cfg.WithMatchRules(o.Int("match", 0));
            if (o.Has("combined")) cfg.CombinedSet = cfg.CombinedSet.Length > 0 ? cfg.CombinedSet + ";" + o.Get("combined", "") : o.Get("combined", "");   // extra CATAN + Outbreak settings
            var names = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray();
            try
            {
                var r = TrioRunner.Create(cfg, names);
                long c = 0, pr = 0, alloc = 0;
                while (!r.Game.IsOver)
                {
                    if (r.Game.Stage == TStage.Industry) alloc++;
                    r.Step();
                    string fail = TrioInvariants.Check(r.Game);
                    c++;
                    if (fail.Length > 0) throw new Exception($"after action {r.Actions.Count} ({r.LastAction}): {fail}");
                    if (r.Actions.Count % 5 == 0)
                    {
                        string pf = TrioInvariants.ProbeIllegal(r.Game, rng);
                        pr++;
                        if (pf != null) throw new Exception($"probe after action {r.Actions.Count}: {pf}");
                    }
                }
                var rep = TrioReplay.Parse(TrioReplay.From(r).ToText());
                if (rep.Rebuild().StateHash() != r.Game.StateHash()) throw new Exception("replay ended in a different state");
                var g = r.Game;
                lock (outcome)
                {
                    outcome[g.Winner >= 0 ? 0 : g.CollectiveDefeat ? 1 : 2]++;
                    if (g.Cradle.IsOver) cradleDone++;
                    if (g.Outbreak.AllCured) allCured++;
                    if (g.ScienceCures > 0 && g.Outbreak.AllCured && g.Outbreak.CuresDiscovered == 0) sciAll++;
                    sciCures += g.ScienceCures; wasted += g.ScienceSetsWasted;
                    if (cfg.Players >= 5) paired++;
                    catanGames[g.CatanGamesStarted]++;
                    checks += c; probes += pr; actions += r.Actions.Count; rounds += g.DraftRoundsPlayed; allocations += alloc;
                    industryCards += g.IndustryCards.Sum(); industryRolls += g.IndustryRolls.Sum(); bankEmpty += g.IndustryBankEmpty.Sum();
                }
            }
            catch (Exception e) { failures.Add($"game {i} seed {seed} players {cfg.Players} [{string.Join(",", names)}] {cfg}: {e.Message}"); }
        });
        Console.WriteLine($"CATAN + Outbreak + Cradle validation: {games} games in {sw.Elapsed.TotalSeconds:F1} s (pool {string.Join(",", pool)}, 3-6 players, varied settings)");
        Console.WriteLine($"actions {actions:N0}, invariant checks {checks:N0}, illegal-action probe rounds {probes:N0}, replays verified {games - failures.Count}");
        Console.WriteLine($"outcomes: individual winner {outcome[0]}, collective defeat {outcome[1]}, truncated {outcome[2]}");
        Console.WriteLine($"coverage: Cradle completed {cradleDone}, drafting rounds {rounds:N0}, all four cures {allCured}, 5-6 player games {paired}");
        Console.WriteLine($"          industry rolls {industryRolls:N0}, industry cards {industryCards:N0}, successes lost to an empty bank {bankEmpty:N0}, allocation decisions {allocations:N0}");
        Console.WriteLine($"          science cures {sciCures}, science sets after every cure {wasted}, games cured by science alone {sciAll}");
        if (o.Int("match", 0) > 0) Console.WriteLine($"          match rules: CATAN games per match 1: {catanGames[1]}, 2: {catanGames[2]}, 3: {catanGames[3]}");
        Console.WriteLine($"failures {failures.Count}");
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        return failures.IsEmpty ? 0 : 1;
    }

    /// <summary>The settings of validation game i (see <see cref="Validate"/>).</summary>
    public static TrioConfig Variant(int i, ulong seed)
    {
        var c = new TrioConfig { Players = 3 + i % 4, Seed = seed, RecordEvents = i % 10 == 0 };
        var comb = new List<string>();
        if (i % 3 == 2) comb.Add("OutbreakSet=OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=1");
        if (i % 13 == 7) comb.Add("CuresToWin=2");
        if (i % 17 == 9) comb.Add("Timing=OwnCatanOrOutbreakTurn");
        if (i % 19 == 4) comb.Add("SpreadAfterCures=false");
        c.CombinedSet = string.Join(";", comb);
        switch ((i / 4) % 8)
        {
            case 1: c.DraftEvery = 2; break;
            case 2: c.DraftEvery = 3; break;
            case 3: c.DraftRounds = 2; break;
            case 4: c.IndustryBase = 0.3; c.IndustryStartGood = true; break;
            case 5: c.IndustryBase = 0.8; c.IndustryCommerce = true; c.IndustryMonument = true; break;
            case 6: c.Industry = (i / 32) % 2 == 0; c.ScienceCures = !c.Industry; break;
            case 7: c.RequireEras = false; c.IndustryMaxCards = 2; break;
        }
        if (i % 23 == 11) c.Mapping = "Ti=wood,Cl=brick,Br=wool,Or=ore,In=wheat,Dy=wool,Gr=wheat";
        return c;
    }

    public sealed record Row(int Index, ulong Seed, int Players, string[] Seats, int Winner, bool Defeat, string Cause, bool Truncated,
        int Turns, int PrimaryTurns, int CuresConv, int CuresSci, int FirstSciTurn, bool AllCured, int CuresTurn, int CradleTurn, int Era,
        int[] CradleWinners, int[] CradleScore, int[] Industry, int[] Dice, int IndustryRolls, int BankEmpty, int Wasted, int[] Vp, int Actions, double Ms, int Outbreaks, int CatanGames, int[] CatanWins, int FirstCatanEnd);

    static Row MakeRow(int i, ulong seed, string[] seats, TrioRunner r, double ms)
    {
        var g = r.Game;
        int n = g.N;
        return new Row(i, seed, n, seats, g.Winner, g.CollectiveDefeat, g.CollectiveDefeat ? g.Outbreak.Defeat.ToString() : "", g.Truncated,
            g.MatchTurn, g.PrimaryTurns, g.Outbreak.CuresDiscovered, g.ScienceCures, g.ScienceCureTurns.Count > 0 ? g.ScienceCureTurns[0] : -1,
            g.Outbreak.AllCured, g.CuresCompleteTurn, g.CradleFinishedTurn, g.Cradle.IsOver ? 4 : g.Cradle.Era, g.CradleWinners,
            Enumerable.Range(0, n).Select(p => g.CradleScore(p).Total).ToArray(), (int[])g.IndustryCards.Clone(),
            Enumerable.Range(0, n).Select(p => g.Catan.Stats[p].ResourcesProduced).ToArray(), g.IndustryRolls.Sum(), g.IndustryBankEmpty.Sum(), g.ScienceSetsWasted,
            Enumerable.Range(0, n).Select(p => g.Catan.TotalVictoryPoints(p)).ToArray(), r.Actions.Count, ms, g.Outbreak.Outbreaks, g.CatanGamesStarted, (int[])g.CatanWins.Clone(), g.CatanGameEndTurns.Count > 0 && g.CatanGameWinners[0] >= 0 && g.CatanGamesStarted > 1 ? g.CatanGameEndTurns[0] : -1);
    }

    /// <summary>Plays a batch and returns the rows (shared by trio-batch and trio-balance).</summary>
    public static Row[] RunBatch(int games, int threads, ulong baseSeed, int[] counts, Func<int, ulong, TrioConfig> config, string[] fixedSeats, string[] pool)
    {
        var rows = new Row[games];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong seed = Rng.Mix(baseSeed, (ulong)i);
            int n = counts[i % counts.Length];
            var cfg = config(n, seed);
            cfg.Players = n; cfg.Seed = seed; cfg.RecordEvents = false;
            var rng = new Rng(Rng.Mix(seed, 77));
            var seats = Enumerable.Range(0, n).Select(p => pool != null ? pool[rng.Next(pool.Length)] : fixedSeats[(p + i) % fixedSeats.Length]).ToArray();
            var t = Stopwatch.StartNew();
            var r = TrioRunner.Create(cfg, seats);
            r.RunToEnd();
            rows[i] = MakeRow(i, seed, seats, r, t.Elapsed.TotalMilliseconds);
        });
        return rows;
    }

    /// <summary>
    /// trio-batch --games N [--players 3-6] [--policies a,b,...|--pool a,b,...] [--set ...] [--csv file] [--threads T] [--seed S]:
    /// many matches, summary statistics and optional per-match CSV. --policies assigns seats in order, rotated by game
    /// index so every policy plays every seat; --pool draws every seat at random from the pool.
    /// </summary>
    public static int Batch(Options o)
    {
        int games = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        var counts = Range(o.Get("players", "4"));
        string[] fixedSeats = o.Has("pool") ? null : o.Get("policies", string.Join(",", DefaultPool)).Split(',');
        string[] pool = o.Has("pool") ? o.Get("pool", "").Split(',') : null;
        var sw = Stopwatch.StartNew();
        var rows = RunBatch(games, threads, o.ULong("seed", 1), counts, (n, s) => Config(o, n, s), fixedSeats, pool);
        Console.Write(Summary(rows, sw.Elapsed.TotalSeconds));
        if (o.Has("csv"))
        {
            var sb = new StringBuilder("game,seed,players,seats,winner,winner_policy,collective_defeat,cause,truncated,catan_turns,primary_turns,cures_conventional,cures_science,first_science_cure_turn,all_cured,cures_turn,cradle_turn,cradle_era,cradle_winners,industry_cards,dice_income,industry_rolls,bank_empty,sets_wasted,max_vp,outbreaks,actions,ms\n");
            foreach (var r in rows)
                sb.AppendLine(string.Join(",", r.Index, r.Seed, r.Players, string.Join("|", r.Seats), r.Winner, r.Winner >= 0 ? r.Seats[r.Winner] : "", r.Defeat ? 1 : 0, r.Cause, r.Truncated ? 1 : 0,
                    r.Turns, r.PrimaryTurns, r.CuresConv, r.CuresSci, r.FirstSciTurn, r.AllCured ? 1 : 0, r.CuresTurn, r.CradleTurn, r.Era, string.Join("|", r.CradleWinners),
                    r.Industry.Sum(), r.Dice.Sum(), r.IndustryRolls, r.BankEmpty, r.Wasted, r.Vp.Max(), r.Outbreaks, r.Actions, r.Ms.ToString("F1", CultureInfo.InvariantCulture)));
            File.WriteAllText(o.Get("csv", "trio.csv"), sb.ToString());
            Console.WriteLine("csv: " + o.Get("csv", ""));
        }
        return 0;
    }

    public static string Summary(Row[] rows, double secs)
    {
        var sb = new StringBuilder();
        int n = rows.Length;
        double P(int k) => k * 100.0 / Math.Max(1, n);
        int win = rows.Count(r => r.Winner >= 0), def = rows.Count(r => r.Defeat), trunc = rows.Count(r => r.Truncated);
        sb.AppendLine($"games {n}: individual winner {P(win):0.0}%, collective defeat {P(def):0.0}%, truncated {P(trunc):0.0}%  ({n / Math.Max(secs, 1e-9):0.0} games/s)");
        foreach (var g in rows.Where(r => r.Defeat).GroupBy(r => r.Cause).OrderBy(x => x.Key)) sb.AppendLine($"  defeat by {g.Key}: {P(g.Count()):0.0}%");
        if (rows.Any(r => r.CatanGames > 1 || r.CatanWins.Sum() > 0))
            sb.AppendLine($"match rules: CATAN games started 1/2/3: {P(rows.Count(r => r.CatanGames == 1)):0.0}% / {P(rows.Count(r => r.CatanGames == 2)):0.0}% / {P(rows.Count(r => r.CatanGames == 3)):0.0}%, " +
                          $"CATAN wins per match {rows.Average(r => r.CatanWins.Sum()):0.00}, first CATAN game won (10 VP) at match turn " +
                          $"{(rows.Any(r => r.FirstCatanEnd >= 0) ? rows.Where(r => r.FirstCatanEnd >= 0).Average(r => r.FirstCatanEnd) : 0):0.0}; cures done at turn {(rows.Any(r => r.AllCured) ? rows.Where(r => r.AllCured).Average(r => r.CuresTurn) : 0):0.0}");
        double dice = rows.Sum(r => (double)r.Dice.Sum()), ind = rows.Sum(r => (double)r.Industry.Sum());
        sb.AppendLine($"means: CATAN turns {rows.Average(r => r.Turns):0.0}, primary turns {rows.Average(r => r.PrimaryTurns):0.0}, actions {rows.Average(r => r.Actions):0}, outbreaks {rows.Average(r => r.Outbreaks):0.00}, highest VP {rows.Average(r => r.Vp.Max()):0.0}");
        sb.AppendLine($"economy: dice income {dice / n:0.0}/game, industry cards {ind / n:0.0}/game = {(dice > 0 ? ind / dice * 100 : 0):0.0}% of dice income; " +
                      $"industry rolls {rows.Average(r => r.IndustryRolls):0.0}/game, successes lost to an empty bank {rows.Average(r => r.BankEmpty):0.00}/game (in {P(rows.Count(r => r.BankEmpty > 0)):0.0}% of games)");
        int conv = rows.Sum(r => r.CuresConv), sci = rows.Sum(r => r.CuresSci);
        var firstSci = rows.Where(r => r.FirstSciTurn >= 0).ToList();
        sb.AppendLine($"cures: {(conv + sci) / (double)n:0.00}/game, by science {(conv + sci > 0 ? sci * 100.0 / (conv + sci) : 0):0.0}% (conventional {conv / (double)n:0.00}, science {sci / (double)n:0.00}); " +
                      $"games with a science cure {P(firstSci.Count):0.0}%, first science cure at CATAN turn {(firstSci.Count > 0 ? firstSci.Average(r => r.FirstSciTurn) : 0):0.0}; " +
                      $"all cured {P(rows.Count(r => r.AllCured)):0.0}%; science sets after every cure {rows.Average(r => r.Wasted):0.00}/game");
        var done = rows.Where(r => r.CradleTurn >= 0).ToList();
        sb.AppendLine($"Cradle: completed in {P(done.Count):0.0}% of games (at CATAN turn {(done.Count > 0 ? done.Average(r => r.CradleTurn) : 0):0.0}); " +
                      $"of collective defeats, {(def > 0 ? rows.Count(r => r.Defeat && r.CradleTurn >= 0) * 100.0 / def : 0):0.0}% after Cradle was complete; " +
                      $"Cradle winner = overall winner in {(win > 0 ? rows.Count(r => r.Winner >= 0 && r.CradleWinners.Contains(r.Winner)) * 100.0 / win : 0):0.0}% of won games");
        foreach (var g in rows.GroupBy(r => r.Players).OrderBy(x => x.Key))
            sb.AppendLine($"  {g.Key} players: {g.Count()} games, winner {g.Count(r => r.Winner >= 0) * 100.0 / g.Count():0.0}%, collective defeat {g.Count(r => r.Defeat) * 100.0 / g.Count():0.0}%, " +
                          $"truncated {g.Count(r => r.Truncated) * 100.0 / g.Count():0.0}%, turns {g.Average(r => r.Turns):0.0}, industry/dice {g.Sum(r => (double)r.Industry.Sum()) / Math.Max(1, g.Sum(r => (double)r.Dice.Sum())) * 100:0.0}%");
        var seat = new Dictionary<string, (int seats, int wins, int cradleWins, double fair, double cradleFair, int vp, int ind, int score)>();
        foreach (var r in rows)
            for (int p = 0; p < r.Players; p++)
            {
                seat.TryGetValue(r.Seats[p], out var s);
                bool cw = r.CradleWinners.Contains(p);
                seat[r.Seats[p]] = (s.seats + 1, s.wins + (r.Winner == p ? 1 : 0), s.cradleWins + (cw ? 1 : 0), s.fair + (r.Winner >= 0 ? 1.0 / r.Players : 0),
                                    s.cradleFair + (r.CradleWinners.Length > 0 ? 1.0 / r.Players : 0), s.vp + r.Vp[p], s.ind + r.Industry[p], s.score + r.CradleScore[p]);
            }
        sb.AppendLine("  policy                              seats   win rate/seat (+/- s.e.)  wins vs fair  Cradle best/seat  vs fair  final VP  industry/seat  Cradle score");
        foreach (var kv in seat.OrderByDescending(k => k.Value.wins * 1.0 / k.Value.seats))
        {
            var v = kv.Value; double w = v.wins * 1.0 / v.seats;
            sb.AppendLine($"  {kv.Key,-34} {v.seats,6}   {w * 100,6:0.0}% +/- {Math.Sqrt(w * (1 - w) / v.seats) * 100:0.0}      {(v.fair > 0 ? v.wins / v.fair : 0),5:0.00}x" +
                          $"        {v.cradleWins * 100.0 / v.seats,6:0.0}%    {(v.cradleFair > 0 ? v.cradleWins / v.cradleFair : 0),5:0.00}x   {v.vp * 1.0 / v.seats,6:0.0}   {v.ind * 1.0 / v.seats,10:0.0}   {v.score * 1.0 / v.seats,8:0.0}");
        }
        return sb.ToString();
    }

    /// <summary>
    /// trio-balance --games N [--players 3-6] [--pool ...] [--variants name,name,...]: the balance experiments. Each
    /// variant changes one setting from the defaults; all use the same seeds and seats. One row per variant.
    /// </summary>
    public static int Balance(Options o)
    {
        int games = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        var counts = Range(o.Get("players", "3-6"));
        var pool = o.Get("pool", string.Join(",", DefaultPool)).Split(',');
        var variants = new List<(string name, string set)>
        {
            ("default", ""),
            ("no-industry", "Industry=false"),
            ("no-science-cures", "ScienceCures=false"),
            ("neither-link", "Industry=false ScienceCures=false"),
            ("base-0.3", "IndustryBase=0.3"),
            ("base-0.7", "IndustryBase=0.7"),
            ("draft-every-2", "DraftEvery=2"),
            ("draft-every-3", "DraftEvery=3"),
            ("draft-2-rounds", "DraftRounds=2"),
            ("start-goods", "IndustryStartGood=true"),
            ("commerce+monument", "IndustryCommerce=true IndustryMonument=true"),
            ("all-eligible", "IndustryStartGood=true IndustryCommerce=true IndustryMonument=true"),
            ("no-era-requirement", "RequireEras=false"),
        };
        if (o.Has("variants"))
        {
            var want = o.Get("variants", "").Split(',');
            variants = variants.Where(v => want.Contains(v.name)).Concat(want.Where(w => w.Contains('=')).Select(w => (w, w.Replace(';', ' ')))).ToList();
        }
        var sb = new StringBuilder();
        sb.AppendLine($"trio-balance: {games} games per variant, players {string.Join(",", counts)}, seats drawn from {string.Join(",", pool)}, seed {o.ULong("seed", 1)}");
        sb.AppendLine("variant              winner  defeat  trunc  turns  ind/dice  bank-empty/g  cures  sci%  1st-sci  allcured  cradle-done  cradle-turn  defeat-after-cradle  wasted/g");
        foreach (var (name, set) in variants)
        {
            var sw = Stopwatch.StartNew();
            var rows = RunBatch(games, threads, o.ULong("seed", 1), counts, (n, s) => TrioConfig.Parse(set), null, pool);
            int g = rows.Length, def = rows.Count(r => r.Defeat);
            double dice = rows.Sum(r => (double)r.Dice.Sum()), ind = rows.Sum(r => (double)r.Industry.Sum());
            int conv = rows.Sum(r => r.CuresConv), sci = rows.Sum(r => r.CuresSci);
            var fs = rows.Where(r => r.FirstSciTurn >= 0).ToList();
            var cd = rows.Where(r => r.CradleTurn >= 0).ToList();
            sb.AppendLine($"{name,-20} {rows.Count(r => r.Winner >= 0) * 100.0 / g,5:0.0}%  {def * 100.0 / g,5:0.0}%  {rows.Count(r => r.Truncated) * 100.0 / g,4:0.0}%  {rows.Average(r => r.Turns),5:0.0}  {(dice > 0 ? ind / dice * 100 : 0),6:0.0}%  " +
                          $"{rows.Average(r => r.BankEmpty),10:0.00}  {(conv + sci) / (double)g,5:0.00}  {(conv + sci > 0 ? sci * 100.0 / (conv + sci) : 0),4:0.0}  {(fs.Count > 0 ? fs.Average(r => r.FirstSciTurn) : 0),6:0.0}  " +
                          $"{rows.Count(r => r.AllCured) * 100.0 / g,6:0.0}%  {cd.Count * 100.0 / g,8:0.0}%  {(cd.Count > 0 ? cd.Average(r => r.CradleTurn) : 0),9:0.0}  {(def > 0 ? rows.Count(r => r.Defeat && r.CradleTurn >= 0) * 100.0 / def : 0),12:0.0}%  {rows.Average(r => r.Wasted),8:0.00}");
            Console.Error.WriteLine($"  {name}: {sw.Elapsed.TotalSeconds:F0} s");
            if (o.Has("detail")) sb.Append(Summary(rows, sw.Elapsed.TotalSeconds));
        }
        Console.Write(sb.ToString());
        if (o.Has("out")) File.WriteAllText(o.Get("out", ""), sb.ToString());
        return 0;
    }
}
