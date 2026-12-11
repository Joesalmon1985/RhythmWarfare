using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CatanOutbreak;
using Catan.Core;
using CAT = Catan.Core;

namespace Catan.Cli;

/// <summary>Command-line entry points for CATAN + Outbreak (rules: docs/combined/RULES.md).</summary>
public static class CombinedCommands
{
    /// <summary>A configuration from the common options: --surges, --timing, --set name=value,... (CombinedConfig fields;
    /// Outbreak settings go in OutbreakSet, e.g. --set "OutbreakSet=CureCards=5").</summary>
    public static CombinedConfig Config(Options o, int players, ulong seed)
    {
        var c = new CombinedConfig { Players = players, Seed = seed, Surges = o.Int("surges", 0) };
        if (o.Has("timing")) c.Timing = Enum.Parse<VictoryTiming>(o.Get("timing", "OwnCatanTurn"), true);
        foreach (var kv in SplitSet(o.Get("set", "")))
        {
            int eq = kv.IndexOf('=');
            if (eq > 0) c.Set(kv.Substring(0, eq), kv.Substring(eq + 1));
        }
        return c;
    }

    /// <summary>Splits "a=1,b=2,OutbreakSet=x=1;y=2" on commas; inside OutbreakSet, ';' separates Outbreak settings.</summary>
    static IEnumerable<string> SplitSet(string s)
    {
        foreach (var part in s.Split(',', StringSplitOptions.RemoveEmptyEntries))
            yield return part.StartsWith("OutbreakSet=", StringComparison.OrdinalIgnoreCase) ? part.Replace(';', ',') : part;
    }

    static int[] Range(string s)
    {
        if (s.Contains('-')) { var p = s.Split('-'); int a = int.Parse(p[0]), b = int.Parse(p[1]); return Enumerable.Range(a, b - a + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    /// <summary>
    /// combined-validate --games N [--policies a,b,...] [--seed S] [--threads T]: integrity validation. Game i uses
    /// 3-6 players (cycling), 4-6 surges, seats drawn from the pool, both victory timings, every third game with
    /// endurance Outbreak limits (so games run on to cures and CATAN victories) and every fifth with an interaction
    /// switched off. After every action: CATAN, Outbreak and combined invariants; every 5th action: illegal probes;
    /// at the end: an exact replay from the saved text.
    /// </summary>
    /// <summary>combined-bench --policies a,b --games N --players P: single-thread speed, every seat the same policy.</summary>
    public static int Bench(Options o)
    {
        int games = o.Int("games", 50), players = o.Int("players", 4);
        foreach (var pol in o.Get("policies", "random,pragmatic").Split(','))
        {
            var sw = Stopwatch.StartNew(); long decisions = 0;
            for (int i = 0; i < games; i++)
            {
                var r = CombinedRunner.Create(new CombinedConfig { Players = players, Seed = Rng.Mix(77, (ulong)i), RecordEvents = false }, Enumerable.Repeat(pol, players));
                r.RunToEnd(); decisions += r.Actions.Count;
            }
            double s = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"{(pol.StartsWith("nn:") ? "nn" + (pol.Contains('@') ? pol.Substring(pol.LastIndexOf('@')) : "") : pol),-22} {games / s,8:0.00} games/s  {decisions / s,10:0} actions/s  (1 thread, {players} players)");
        }
        return 0;
    }

    public static int Validate(Options o)
    {
        int games = o.Int("games", 10000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 20261216);
        var pool = o.Get("policies", "random,balanced+containment,development+research,altruistic,self-interested,pragmatic,opportunistic,pragmatic/expansionist/balanced").Split(',');
        var failures = new ConcurrentBag<string>();
        long checks = 0, probes = 0, actions = 0;
        var outcome = new int[3]; int allCured = 0, knights = 0, cityHosp = 0, returned = 0, lost = 0, paired = 0, gatedWaits = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong seed = Rng.Mix(baseSeed, (ulong)i);
            var rng = new Rng(seed);
            // Surges: by player count (the default), 4, 5 or 6; every seventh game uses the rules-v1 cure size.
            var cfg = new CombinedConfig { Players = 3 + i % 4, Seed = seed, Surges = (i / 4) % 4 == 3 ? 0 : 4 + (i / 4) % 4, RecordEvents = false };
            if (i % 7 == 3) cfg.CureCards = 4;
            if (i % 11 == 5) cfg.SpreadAfterCures = false;   // rules v1 ending
            if ((i / 12) % 2 == 1) cfg.Timing = VictoryTiming.OwnCatanOrOutbreakTurn;
            if (i % 3 == 2) cfg.OutbreakSet = "OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=1";
            if (i % 9 == 8) { cfg.OutbreakSet = "OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=0"; cfg.MaxTurns = 150; }   // no cures: the gate never opens
            switch (i % 5 == 4 ? (i / 5) % 4 : -1)
            {
                case 0: cfg.InfectionBlocksProduction = false; break;
                case 1: cfg.CitiesAreHospitals = false; break;
                case 2: cfg.MedicalKnight = false; break;
                case 3: cfg.CuresToWin = 2; break;
            }
            var names = Enumerable.Range(0, cfg.Players).Select(_ => pool[rng.Next(pool.Length)]).ToArray();
            try
            {
                var r = CombinedRunner.Create(cfg, names);
                long c = 0, pr = 0;
                bool sawTenGated = false;
                while (!r.Game.IsOver)
                {
                    r.Step();
                    string fail = CombinedInvariants.Check(r.Game);
                    c++;
                    if (fail.Length > 0) throw new Exception($"after action {r.Actions.Count} ({r.LastAction}): {fail}");
                    if (r.Actions.Count % 5 == 0)
                    {
                        string pf = CombinedInvariants.ProbeIllegal(r.Game, rng);
                        pr++;
                        if (pf != null) throw new Exception($"probe after action {r.Actions.Count}: {pf}");
                    }
                    if (!sawTenGated && !r.Game.IsOver && r.Game.Catan.Turn > 0)
                        for (int p = 0; p < r.Game.N; p++) if (r.Game.Catan.TotalVictoryPoints(p) >= 10) sawTenGated = true;
                }
                var rep = CombinedReplay.Parse(CombinedReplay.From(r).ToText());
                if (rep.Rebuild().StateHash() != r.Game.StateHash()) throw new Exception("replay ended in a different state");
                var g = r.Game;
                lock (outcome)
                {
                    outcome[g.Winner >= 0 ? 0 : g.CollectiveDefeat ? 1 : 2]++;
                    if (g.Outbreak.AllCured) allCured++;
                    knights += g.MedicalKnights; cityHosp += g.CityHospitals; returned += g.HospitalsReturned;
                    for (int p = 0; p < g.N; p++) lost += g.Catan.Stats[p].ResourcesLostToInfection;
                    if (cfg.Players >= 5) paired++;
                    if (sawTenGated) gatedWaits++;
                    checks += c; probes += pr; actions += r.Actions.Count;
                }
            }
            catch (Exception e) { failures.Add($"game {i} seed {seed} players {cfg.Players} [{string.Join(",", names)}] {cfg}: {e.Message}"); }
        });
        Console.WriteLine($"CATAN + Outbreak validation: {games} games in {sw.Elapsed.TotalSeconds:F1} s (pool {string.Join(",", pool)}, 3-6 players, 4-6 surges, 3- and 4-card cures, with and without disease after the cures)");
        Console.WriteLine($"actions {actions:N0}, invariant checks {checks:N0}, illegal-action probe rounds {probes:N0}, replays verified {games - failures.Count}");
        Console.WriteLine($"outcomes: individual winner {outcome[0]}, collective defeat {outcome[1]}, truncated {outcome[2]}");
        Console.WriteLine($"coverage: games reaching all four cures {allCured}, games where someone held 10+ VP before winning was allowed {gatedWaits}, 5-6 player (paired) games {paired}");
        Console.WriteLine($"          medical Knights {knights}, CATAN cities as hospitals {cityHosp}, standalone hospitals returned {returned}, resources lost to infection {lost:N0}");
        Console.WriteLine($"failures {failures.Count}");
        foreach (var f in failures.OrderBy(x => x).Take(20)) Console.WriteLine("  " + f);
        return failures.IsEmpty ? 0 : 1;
    }

    /// <summary>combined-play [--players 4] [--seed S] [--policies a,b,...] [--replay file] [--quiet]</summary>
    public static int Play(Options o)
    {
        int players = o.Int("players", 4);
        var cfg = Config(o, players, o.ULong("seed", 1));
        var names = o.Get("policies", "pragmatic").Split(',');
        var seats = Enumerable.Range(0, players).Select(p => names[p % names.Length]).ToArray();
        var r = CombinedRunner.Create(cfg, seats);
        r.RunToEnd();
        var g = r.Game;
        if (!o.Has("quiet"))
        {
            foreach (var e in g.Catan.Log.Where(e => e.Type is EventType.GameWon or EventType.LargestArmyChanged or EventType.LongestRoadChanged))
                Console.WriteLine($"  CATAN turn {e.Turn}: {e.Type} P{e.Player + 1}");
            foreach (var e in g.Outbreak.Log.Where(e => e.Type is Outbreak.Core.OEventType.Cured or Outbreak.Core.OEventType.Lost or Outbreak.Core.OEventType.CityHospital))
                Console.WriteLine("  Outbreak: " + Outbreak.Runner.OutbreakText.Event(e, g.Outbreak));
        }
        Console.WriteLine($"seed {cfg.Seed}: {g.ResultText}; CATAN turns {g.Catan.Turn}, cures {g.Outbreak.CuredCount}, outbreaks {g.Outbreak.Outbreaks}, medical Knights {g.MedicalKnights}, city hospitals {g.CityHospitals}");
        for (int p = 0; p < players; p++)
            Console.WriteLine($"  P{p + 1} {seats[p],-28} VP {g.Catan.TotalVictoryPoints(p),2}  lost to infection {g.Catan.Stats[p].ResourcesLostToInfection,3}  Outbreak role {Outbreak.Core.Roles.Names[g.Outbreak.Role[p]]}");
        if (o.Has("replay")) { File.WriteAllText(o.Get("replay", "combined.replay"), CombinedReplay.From(r).ToText()); Console.WriteLine("replay saved: " + o.Get("replay", "")); }
        return 0;
    }

    /// <summary>combined-replay --file f: rebuilds the game and checks the final state.</summary>
    public static int Replay(Options o)
    {
        string path = o.Get("file", o.Get("replay", ""));
        var rep = CombinedReplay.Parse(File.ReadAllText(path));
        var g = rep.Rebuild();
        bool same = g.StateHash() == rep.FinalHash;
        Console.WriteLine($"{rep.Actions.Count} actions, {string.Join(",", rep.Policies)}: {g.ResultText}; final state {(same ? "matches" : "DIFFERS")}");
        return same ? 0 : 1;
    }

    public sealed record GameRow(int Index, ulong Seed, int Players, int Surges, string[] Seats, int Winner, bool Defeat, string Cause, bool Truncated,
        int CatanTurns, int Cures, int CuresTurn, int Outbreaks, int Knights, int CityHospitals, int Returned, int[] Lost, int[] Vp, bool AllCured, int Actions, double Ms, int[] KnightsBy, int[] Withheld, int First);

    /// <summary>
    /// combined-batch --games N [--players 3-6] [--policies a,b,...|--pool a,b,...] [--surges 5] [--set k=v,...]
    /// [--csv file] [--threads T] [--seed S]: many games, summary statistics and optional per-game CSV.
    /// --policies assigns seats in order (cycled); --pool draws every seat at random from the pool.
    /// </summary>
    public static int Batch(Options o)
    {
        int games = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong baseSeed = o.ULong("seed", 1);
        var counts = Range(o.Get("players", "4"));
        string[] fixedSeats = o.Has("pool") ? null : o.Get("policies", "pragmatic").Split(',');
        string[] pool = o.Has("pool") ? o.Get("pool", "").Split(',') : null;
        var rows = new GameRow[games];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong seed = Rng.Mix(baseSeed, (ulong)i);
            int n = counts[i % counts.Length];
            var cfg = Config(o, n, seed);
            cfg.RecordEvents = false;
            var rng = new Rng(Rng.Mix(seed, 77));
            var seats = Enumerable.Range(0, n).Select(p => pool != null ? pool[rng.Next(pool.Length)] : fixedSeats[p % fixedSeats.Length]).ToArray();
            var t = Stopwatch.StartNew();
            var r = CombinedRunner.Create(cfg, seats);
            r.RunToEnd();
            var g = r.Game;
            var knightsBy = (int[])g.MedicalKnightsBy.Clone();
            var withheld = r.Seats.Select(x => x is CombinedHeuristic ch ? ch.CuresWithheldDecisions : 0).ToArray();
            rows[i] = new GameRow(i, seed, n, cfg.EffectiveSurges, seats, g.Winner, g.CollectiveDefeat, g.CollectiveDefeat ? g.Outbreak.Defeat.ToString() : "", g.Truncated,
                g.Catan.Turn, g.Outbreak.CuredCount, g.CuresCompleteTurn, g.Outbreak.Outbreaks, g.MedicalKnights, g.CityHospitals, g.HospitalsReturned,
                Enumerable.Range(0, n).Select(p => g.Catan.Stats[p].ResourcesLostToInfection).ToArray(),
                Enumerable.Range(0, n).Select(p => g.Catan.TotalVictoryPoints(p)).ToArray(), g.Outbreak.AllCured, r.Actions.Count, t.Elapsed.TotalMilliseconds, knightsBy, withheld, g.Catan.FirstPlayer);
        });
        double secs = sw.Elapsed.TotalSeconds;
        Console.Write(Summary(rows, secs));
        if (o.Has("csv"))
        {
            var sb = new StringBuilder("game,seed,players,surges,seats,winner,winner_policy,collective_defeat,cause,truncated,catan_turns,cures,cures_turn,outbreaks,medical_knights,city_hospitals,hospitals_returned,lost_total,max_vp,all_cured,actions,ms\n");
            foreach (var r in rows)
                sb.AppendLine(string.Join(",", r.Index, r.Seed, r.Players, r.Surges, string.Join("|", r.Seats), r.Winner, r.Winner >= 0 ? r.Seats[r.Winner] : "", r.Defeat ? 1 : 0, r.Cause, r.Truncated ? 1 : 0,
                    r.CatanTurns, r.Cures, r.CuresTurn, r.Outbreaks, r.Knights, r.CityHospitals, r.Returned, r.Lost.Sum(), r.Vp.Max(), r.AllCured ? 1 : 0, r.Actions, r.Ms.ToString("F1", CultureInfo.InvariantCulture)));
            File.WriteAllText(o.Get("csv", "combined.csv"), sb.ToString());
            Console.WriteLine("csv: " + o.Get("csv", ""));
        }
        return 0;
    }

    public static string Summary(GameRow[] rows, double secs)
    {
        var sb = new StringBuilder();
        int n = rows.Length;
        double P(int k) => k * 100.0 / Math.Max(1, n);
        int win = rows.Count(r => r.Winner >= 0), def = rows.Count(r => r.Defeat), trunc = rows.Count(r => r.Truncated);
        sb.AppendLine($"games {n}: individual winner {P(win):0.0}%, collective defeat {P(def):0.0}%, truncated {P(trunc):0.0}%  ({n / Math.Max(secs, 1e-9):0.0} games/s)");
        foreach (var g in rows.Where(r => r.Defeat).GroupBy(r => r.Cause).OrderBy(x => x.Key)) sb.AppendLine($"  defeat by {g.Key}: {P(g.Count()):0.0}%");
        sb.AppendLine($"means: CATAN turns {rows.Average(r => r.CatanTurns):0.0}, cures {rows.Average(r => r.Cures):0.00}, all cured {P(rows.Count(r => r.AllCured)):0.0}%, outbreaks {rows.Average(r => r.Outbreaks):0.00}, " +
                      $"medical Knights {rows.Average(r => r.Knights):0.00}, city hospitals {rows.Average(r => r.CityHospitals):0.00}, hospitals returned {rows.Average(r => r.Returned):0.00}, " +
                      $"resources lost to infection {rows.Average(r => r.Lost.Sum()):0.0}, highest VP {rows.Average(r => r.Vp.Max()):0.0}, actions {rows.Average(r => r.Actions):0}");
        var cured = rows.Where(r => r.Winner >= 0 && r.CuresTurn >= 0).ToList();
        if (cured.Count > 0) sb.AppendLine($"  winning games: cures complete at CATAN turn {cured.Average(r => r.CuresTurn):0.0}, win at turn {cured.Average(r => r.CatanTurns):0.0}");
        foreach (var g in rows.GroupBy(r => r.Players).OrderBy(x => x.Key))
            sb.AppendLine($"  {g.Key} players: {g.Count()} games, winner {g.Count(r => r.Winner >= 0) * 100.0 / g.Count():0.0}%, collective defeat {g.Count(r => r.Defeat) * 100.0 / g.Count():0.0}%, truncated {g.Count(r => r.Truncated) * 100.0 / g.Count():0.0}%");
        // Turn order: which position (1st = the first player) won, as a share of decided games.
        var won = rows.Where(r => r.Winner >= 0).ToList();
        if (won.Count > 0)
            sb.AppendLine("  winner by turn order: " + string.Join(", ", Enumerable.Range(0, 6).Where(k => rows.Any(r => r.Players > k))
                .Select(k => $"{k + 1}{(k == 0 ? "st" : k == 1 ? "nd" : k == 2 ? "rd" : "th")} {won.Count(r => (r.Winner - r.First + r.Players) % r.Players == k) * 100.0 / won.Count:0.0}%")));
        // Policy performance: seats played, wins (share of seats), defeats shared.
        var seatStats = new Dictionary<string, (int seats, int wins, int lost, int vp, int knights, int withheld, double fair)>();
        foreach (var r in rows)
            for (int p = 0; p < r.Players; p++)
            {
                seatStats.TryGetValue(r.Seats[p], out var s);
                seatStats[r.Seats[p]] = (s.seats + 1, s.wins + (r.Winner == p ? 1 : 0), s.lost + r.Lost[p], s.vp + r.Vp[p], s.knights + r.KnightsBy[p],
                                         s.withheld + r.Withheld[p], s.fair + (r.Winner >= 0 ? 1.0 / r.Players : 0));
            }
        sb.AppendLine("  policy                         seats   win rate per seat (+/- 1 s.e.)  share of wins vs fair  final VP  lost/seat  medical Knights/seat  cure-withholding decisions/seat");
        foreach (var kv in seatStats.OrderByDescending(k => k.Value.wins * 1.0 / k.Value.seats))
        {
            var v = kv.Value; double w = v.wins * 1.0 / v.seats;
            sb.AppendLine($"  {kv.Key,-30} {v.seats,6}   {w * 100,6:0.0}% +/- {Math.Sqrt(w * (1 - w) / v.seats) * 100:0.0}" +
                          $"            {(v.fair > 0 ? v.wins / v.fair : 0),5:0.00}x      {v.vp * 1.0 / v.seats,6:0.0}   {v.lost * 1.0 / v.seats,7:0.0}   {v.knights * 1.0 / v.seats,10:0.000}   {v.withheld * 1.0 / v.seats,12:0.00}");
        }
        return sb.ToString();
    }
}
