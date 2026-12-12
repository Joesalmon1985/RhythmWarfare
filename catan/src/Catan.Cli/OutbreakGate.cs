using System.Diagnostics;
using System.Globalization;
using System.Text;
using Catan.Core;
using Catan.Training;
using Outbreak.AI;
using Outbreak.Core;
using Phase = Outbreak.Core.Phase;

namespace Catan.Cli;

/// <summary>
/// Gate G1 for Outbreak (docs/training/RUN_PLAN.md stage 3):
///
///   outbreak-gate --pairs 600 --players 4 --seed S --stream S --net FILE [--base containment|nn] [--cont containment]
///                 [--rollouts 16] [--switch-z 0] [--out report.md]
///
/// Rollout team: at the first action of each turn the active seat chooses a plan for the whole turn among the advisors
/// (containment, balanced, research) and the network, by rollouts. Each rollout is a Sandbox copy (hidden decks
/// re-shuffled, generator reseeded; the same R sandbox seeds for every candidate), the candidate plays the rest of the
/// turn, then the continuation policy plays every seat to the end; value = team win. All other decisions use the base.
/// Compared on the same seeds with a containment team and a network team.
/// </summary>
public static class OutbreakGate
{
    static string F(double x, string f = "0.000") => x.ToString(f, CultureInfo.InvariantCulture);

    sealed class Res { public double R, C, N; public int Plans, Changed; public double Seconds; public int[] Picked = new int[4]; }

    public static int Run(Options o)
    {
        int pairs = o.Int("pairs", 600), players = o.Int("players", 4), R = o.Int("rollouts", 16), threads = o.Int("threads", Environment.ProcessorCount);
        int first = o.Int("first", 0);
        ulong seed = o.ULong("seed", 2026121322), stream = o.ULong("stream", 2026121312);
        string net = "nn:" + o.Get("net", ""), cont = o.Get("cont", "containment"), baseName = o.Get("base", "containment");
        if (baseName == "nn") baseName = net;
        if (cont == "nn") cont = net;
        double z = double.Parse(o.Get("switch-z", "0"), CultureInfo.InvariantCulture);
        string[] cands = { "containment", "balanced", "research", net };
        int baseIdx = Array.IndexOf(cands, baseName);
        var res = new Res[pairs];
        var sw = Stopwatch.StartNew(); int done = 0;
        Parallel.For(0, pairs, new ParallelOptions { MaxDegreeOfParallelism = threads }, k =>
        {
            ulong gs = Rng.Mix(seed, (ulong)(first + k));
            var t0 = Stopwatch.StartNew();
            var r = new Res
            {
                C = PlayTeam(players, gs, "containment") ? 1 : 0,
                N = PlayTeam(players, gs, net) ? 1 : 0,
            };
            r.R = PlayRollout(players, gs, cands, baseIdx, cont, R, stream, z, r) ? 1 : 0;
            r.Seconds = t0.Elapsed.TotalSeconds;
            res[k] = r;
            int d = Interlocked.Increment(ref done);
            if (d % 20 == 0) Console.Error.WriteLine($"  {d}/{pairs} pairs, {sw.Elapsed.TotalSeconds:0}s");
        });
        var sb = new StringBuilder();
        sb.AppendLine($"outbreak-gate: {pairs} pairs (games {first}..{first + pairs - 1}), {players}p, seed {seed}, rollout stream {stream}, plans {string.Join("/", cands.Select(SkillTable.Label))}, base {SkillTable.Label(baseName)}, continuation {SkillTable.Label(cont)}, {R} rollouts, switch {(z > 0 ? "guarded z=" + F(z, "0.00") + " against the base plan" : "to the best estimate")}");
        sb.AppendLine($"  team win: rollout {F(100 * res.Average(x => x.R), "0.0")}% ± {F(100 * SkillTable.Se(res.Select(x => x.R).ToList()), "0.0")}, containment {F(100 * res.Average(x => x.C), "0.0")}% ± {F(100 * SkillTable.Se(res.Select(x => x.C).ToList()), "0.0")}, network {F(100 * res.Average(x => x.N), "0.0")}% ± {F(100 * SkillTable.Se(res.Select(x => x.N).ToList()), "0.0")}");
        foreach (var (name, sel) in new (string, Func<Res, double>)[] { ("containment", x => x.C), ("network", x => x.N) })
        {
            var d = res.Select(x => x.R - sel(x)).ToList();
            double m = SkillTable.Mean(d), se = SkillTable.Se(d);
            sb.AppendLine($"  rollout - {name}: {F(100 * m, "+0.0;-0.0")} pts ± {F(100 * se, "0.0")} (90% interval {F(100 * (m - 1.645 * se), "+0.0;-0.0")} to {F(100 * (m + 1.645 * se), "+0.0;-0.0")}) -> {(m - 1.645 * se > 0 ? "GO" : m > 0 ? "UNCLEAR" : "NO-GO")}");
        }
        int plans = res.Sum(x => x.Plans);
        sb.AppendLine($"  plans chosen per game {F(plans / (double)pairs, "0.0")}: " + string.Join(", ", cands.Select((c, i) => $"{SkillTable.Label(c)} {F(100.0 * res.Sum(x => x.Picked[i]) / Math.Max(1, plans), "0.0")}%")));
        sb.AppendLine($"  {sw.Elapsed.TotalSeconds:0}s wall, {F(res.Average(x => x.Seconds), "0.0")}s per pair on one thread");
        sb.AppendLine();
        Console.Write(sb.ToString());
        var path = o.Get("out", "");
        if (path.Length > 0) File.AppendAllText(path, sb.ToString());
        return 0;
    }

    static OutbreakGame NewGame(int players, ulong gs) => new OutbreakGame(new OutbreakConfig { Players = players, Seed = gs, RecordEvents = false });

    static IOutbreakPolicy[] Seats(OutbreakGame g, string name, ulong seed)
    {
        var s = new IOutbreakPolicy[g.N];
        for (int p = 0; p < g.N; p++) { s[p] = OutbreakPolicyFactory.Create(name); s[p].Reset(p, g.N, Rng.Mix(seed, (ulong)(p + 1))); }
        return s;
    }

    static bool PlayTeam(int players, ulong gs, string name)
    {
        var g = NewGame(players, gs);
        var seats = Seats(g, name, gs);
        var legal = new List<OAction>(256);
        while (!g.IsOver) { g.GetLegalActions(legal); int p = g.CurrentPlayer; g.Apply(seats[p].Choose(new OutbreakObservation(g, p), legal, out _)); }
        return g.Won;
    }

    internal static bool FirstActionOfTurn(OutbreakGame g) => g.Phase == Phase.Actions && g.CurrentPlayer == g.Active && g.ActionsLeft == g.Config.ActionsPerTurn;

    /// <summary>Plays the seat's plan for the rest of its action phase (others answer with the continuation), then the
    /// continuation everywhere. Returns team win.</summary>
    internal static bool RollOut(OutbreakGame sb, string plan, string cont, ulong r)
    {
        int me = sb.Active, turn = sb.Turn;
        var pl = OutbreakPolicyFactory.Create(plan); pl.Reset(me, sb.N, Rng.Mix(r, 0x77UL));
        var seats = Seats(sb, cont, r);
        var legal = new List<OAction>(256);
        while (!sb.IsOver)
        {
            sb.GetLegalActions(legal);
            int p = sb.CurrentPlayer;
            bool inPlan = sb.Phase == Phase.Actions && sb.Active == me && sb.Turn == turn && p == me;
            var a = (inPlan ? pl : seats[p]).Choose(new OutbreakObservation(sb, p), legal, out _);
            sb.Apply(a);
        }
        return sb.Won;
    }

    static bool PlayRollout(int players, ulong gs, string[] cands, int baseIdx, string cont, int R, ulong stream, double z, Res res)
    {
        var g = NewGame(players, gs);
        // One instance of every plan per seat, all seeded as in a normal game, plus the base for other decisions.
        var plans = cands.Select(c => Seats(g, c, gs)).ToArray();
        var legal = new List<OAction>(256);
        int planSeat = -1, planTurn = -1, plan = baseIdx, step = 0;
        while (!g.IsOver)
        {
            g.GetLegalActions(legal);
            int p = g.CurrentPlayer;
            if (FirstActionOfTurn(g) && !(planSeat == p && planTurn == g.Turn))
            {
                var wins = new double[cands.Length][];
                ulong baseSeed = Rng.Mix(stream, Rng.Mix(gs, (ulong)step));
                for (int c = 0; c < cands.Length; c++)
                {
                    wins[c] = new double[R];
                    for (int j = 0; j < R; j++)
                    {
                        ulong rs = Rng.Mix(baseSeed, (ulong)j);
                        wins[c][j] = RollOut(g.Sandbox(rs), cands[c], cont, rs) ? 1 : 0;
                    }
                }
                var q = new QResult { Candidates = cands.ToList(), Sources = cands.ToList(), Wins = wins, Margin = cands.Select(_ => new double[R]).ToArray() };
                // Base plan first in tie order: ties keep it.
                int best = baseIdx;
                for (int c = 0; c < cands.Length; c++) if (q.Q(c) > q.Q(best) + 1e-12) best = c;
                if (best != baseIdx && z > 0) { var (dm, dse) = q.Diff(best, baseIdx); if (dm - z * dse <= 0) best = baseIdx; }
                plan = best; planSeat = p; planTurn = g.Turn;
                res.Plans++; res.Picked[best]++; if (best != baseIdx) res.Changed++;
            }
            bool inPlan = g.Phase == Phase.Actions && g.Active == p && planSeat == p && planTurn == g.Turn;
            var pol = inPlan ? plans[plan][p] : plans[baseIdx][p];
            g.Apply(pol.Choose(new OutbreakObservation(g, p), legal, out _));
            step++;
        }
        return g.Won;
    }
}
