using System.Diagnostics;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Cradle.AI;
using Cradle.Core;
using Cradle.Runner;
using Cradle.Training;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;
using Outbreak.Training;

namespace Catan.Cli;

/// <summary>
/// skill-table: whole-game tables per player count with standard errors and paired differences (same seeds, same seats
/// and opponents for every policy compared). Stage 1 of docs/training/RUN_PLAN.md.
///
///   skill-table --game catan|outbreak|cradle --policies a,b,... --games N (per player count) --players 3,4,5,6
///               --seed S [--mode mixed|vs:STYLE|self] [--threads T] [--out file]
///
/// catan: mixed = the policy in one seat (drawn from the seed), the others drawn from balanced/development/expansionist;
///        vs:STYLE = every other seat plays STYLE; self = every seat plays the policy (reports game length, seat spread).
/// outbreak: the whole team plays the policy; outcome = team win.
/// cradle: mixed = the policy in one seat, the others drawn from the six heuristic styles.
/// Values: CATAN and Cradle "ratio" = win share x players (1.0 = fair share); Outbreak = team win rate.
/// </summary>
public static class SkillTable
{
    static readonly string[] CatanOpp = { "balanced", "development", "expansionist" };

    public sealed class Row
    {
        public string Policy = "";
        public double[] Value = Array.Empty<double>();      // per game
        public int[] Players = Array.Empty<int>();
        public double Seconds;
        public long Decisions, Deviations, Truncated; public double Turns;
    }

    public static double Mean(IList<double> a) => a.Count == 0 ? 0 : a.Average();
    public static double Se(IList<double> a)
    {
        if (a.Count < 2) return 0;
        double m = a.Average();
        return Math.Sqrt(a.Sum(x => (x - m) * (x - m)) / (a.Count - 1) / a.Count);
    }

    public static int[] ParseCounts(string s) =>
        s.Contains('-') ? Enumerable.Range(int.Parse(s.Split('-')[0]), int.Parse(s.Split('-')[1]) - int.Parse(s.Split('-')[0]) + 1).ToArray()
                        : s.Split(',').Select(int.Parse).ToArray();

    public static int Run(Options o)
    {
        string game = o.Get("game", "catan"), mode = o.Get("mode", game == "outbreak" ? "team" : "mixed");
        int per = o.Int("games", 1000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 2026121322);
        var counts = ParseCounts(o.Get("players", game == "outbreak" ? "2-6" : game == "cradle" ? "3-7" : "3-6"));
        var pols = o.Get("policies", "balanced").Split(',');
        var rows = pols.Select(p => Play(game, mode, p, per, counts, seed, threads)).ToList();
        var text = Format(game, mode, seed, per, counts, rows);
        Console.Write(text);
        var path = o.Get("out", "");
        if (path.Length > 0) File.AppendAllText(path, text + "\n");
        return 0;
    }

    public static string Format(string game, string mode, ulong seed, int per, int[] counts, List<Row> rows)
    {
        var sb = new StringBuilder();
        string unit = game == "outbreak" ? "team win %" : "ratio (win share x players)";
        sb.AppendLine($"skill-table {game}, mode {mode}, seed {seed}, {per} games per player count, players {string.Join(",", counts)}; value = {unit}, ± 1 standard error");
        sb.AppendLine($"| policy | {string.Join(" | ", counts.Select(c => c + "p"))} | all | decisions/s | deviation from every advisor |");
        sb.AppendLine($"|---|{string.Join("|", counts.Select(_ => "---"))}|---|---|---|");
        foreach (var r in rows)
        {
            string Cell(IList<double> v) => game == "outbreak" ? $"{100 * Mean(v):0.0} ± {100 * Se(v):0.0}" : $"{Mean(v):0.00} ± {Se(v):0.00}";
            var cells = counts.Select(c => Cell(Enumerable.Range(0, r.Value.Length).Where(i => r.Players[i] == c).Select(i => r.Value[i]).ToList()));
            string dev = r.Decisions > 0 && r.Deviations >= 0 ? $"{100.0 * r.Deviations / r.Decisions:0.0}% of {r.Decisions:N0}" : "–";
            sb.AppendLine($"| {r.Policy} | {string.Join(" | ", cells)} | {Cell(r.Value)} | {(r.Decisions > 0 ? (r.Decisions / Math.Max(1e-9, r.Seconds)).ToString("0") : "–")} | {dev} |");
        }
        if (mode == "self") foreach (var r in rows) sb.AppendLine($"  {r.Policy}: average turns {r.Turns:0.0}, truncated games {r.Truncated}");
        if (rows.Count > 1)
        {
            sb.AppendLine($"Paired differences against {rows[0].Policy} (same games and seats):");
            for (int k = 1; k < rows.Count; k++)
            {
                var d = rows[k].Value.Zip(rows[0].Value, (a, b) => a - b).ToList();
                double m = Mean(d), se = Se(d);
                string f(double x) => game == "outbreak" ? $"{100 * x:+0.0;-0.0} pts" : $"{x:+0.000;-0.000}";
                sb.AppendLine($"  {rows[k].Policy} - {rows[0].Policy}: {f(m)} ± {f(se).TrimStart('+')} (90% interval {f(m - 1.645 * se)} to {f(m + 1.645 * se)})");
            }
        }
        return sb.ToString();
    }

    /// <summary>"nn:dir/x.bin" -> "nn:x.bin" for tables.</summary>
    public static string Label(string policy)
    {
        int c = policy.IndexOf(':');
        return c > 0 && (policy.Contains('/') || policy.Contains('\\')) ? policy.Substring(0, c + 1) + Path.GetFileName(policy.Substring(c + 1)) : policy;
    }

    public static Row Play(string game, string mode, string policy, int per, int[] counts, ulong seed, int threads)
    {
        int games = per * counts.Length;
        var row = new Row { Policy = Label(policy) + (mode.StartsWith("vs:") ? " " + mode : ""), Value = new double[games], Players = new int[games] };
        long dec = 0, dev = 0, trunc = 0; double turns = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
        {
            int n = counts[gi % counts.Length];
            ulong gs = Rng.Mix(seed, (ulong)gi);
            var grng = new Rng(Rng.Mix(gs, 1));
            int cand = grng.Next(n);
            row.Players[gi] = n;
            long d = 0, v = 0;
            switch (game)
            {
                case "catan":
                {
                    var seats = new IPolicy[n];
                    for (int p = 0; p < n; p++)
                    {
                        string opp = CatanOpp[grng.Next(CatanOpp.Length)];
                        bool mine = mode == "self" || p == cand;
                        seats[p] = PolicyFactory.Create(mine ? policy : mode.StartsWith("vs:") ? mode.Substring(3) : opp);
                    }
                    var r = new GameRunner(new GameConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                    r.RunToEnd();
                    row.Value[gi] = mode == "self" ? (r.Game.Winner == 0 ? n : 0) : (r.Game.Winner == cand ? n : 0);
                    foreach (var s in seats) if (s is NeuralPolicy np) { d += np.Decisions; v += np.UseAdvisors ? np.Deviations : 0; }
                    lock (row) { turns += r.Game.Turn; if (r.Game.Winner < 0) trunc++; }
                    break;
                }
                case "outbreak":
                {
                    var seats = new IOutbreakPolicy[n];
                    for (int p = 0; p < n; p++) seats[p] = OutbreakPolicyFactory.Create(policy);
                    var r = new OutbreakRunner(new OutbreakConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                    r.RunToEnd();
                    row.Value[gi] = r.Game.Won ? 1 : 0;
                    foreach (var s in seats) if (s is NeuralOutbreakPolicy np) { d += np.Decisions; v += np.UseAdvisors ? np.Deviations : 0; }
                    break;
                }
                case "cradle":
                {
                    var seats = new ICradlePolicy[n];
                    for (int p = 0; p < n; p++)
                    {
                        string opp = CradlePolicyFactory.Heuristics[grng.Next(CradlePolicyFactory.Heuristics.Length)];
                        seats[p] = CradlePolicyFactory.Create(p == cand ? policy : mode.StartsWith("vs:") ? mode.Substring(3) : opp);
                    }
                    var r = new CradleRunner(new CradleConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                    r.RunToEnd();
                    var g = r.Game;
                    row.Value[gi] = g.Winners.Contains(cand) ? (double)n / g.Winners.Length : 0;
                    foreach (var s in seats) if (s is NeuralCradlePolicy np) { d += np.Decisions; v += np.UseAdvisors ? np.Deviations : 0; }
                    break;
                }
                default: throw new ArgumentException("game must be catan, outbreak or cradle");
            }
            Interlocked.Add(ref dec, d); Interlocked.Add(ref dev, v);
        });
        row.Seconds = sw.Elapsed.TotalSeconds;
        row.Decisions = dec; row.Deviations = policy.StartsWith("nnnv:") ? -1 : dev; row.Truncated = trunc; row.Turns = turns / games;
        return row;
    }
}
