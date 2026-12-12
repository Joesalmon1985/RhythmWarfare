using System.Diagnostics;
using System.Globalization;
using Catan.Core;
using Catan.Training;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Training;
using Phase = Outbreak.Core.Phase;

namespace Catan.Cli;

/// <summary>
/// Stages 5-6 of docs/training/RUN_PLAN.md for Outbreak (skill OUT-13, the plan of a turn):
///
///   outbreak-skill-train --net FILE --games 300 [--players 3,4,5] [--rollouts 32] [--stream 2026121311]
///                        [--seed 2026121301] [--variants a:0.25,b:0.5] [--epochs 3] [--lr 0.00003] [--retention-ratio 4]
///                        --out nets/skill/outbreak_rbc
///
/// Label games: the network plays every seat. At the first action of each turn the four plans (containment, balanced,
/// research, the network) are valued by rollouts as in outbreak-gate (Sandbox copies, the same R seeds for each plan,
/// containment continuation, team win). When the best plan beats the second by a paired test at 90%, the turn is
/// played by that plan in an exact copy of the game and every decision of the seat in it becomes a label (inputs built
/// from the seat's observation only). The real game then goes on with the network, whose own decisions are the
/// retention set. Each variant fine-tunes a copy of the network (vote dropout as given).
/// </summary>
public static class OutbreakSkill
{
    static void DropVotes(DecisionSample s, int k)
    {
        var keep = Enumerable.Range(0, s.PhiIdx.Length).Where(j => { int f = s.PhiIdx[j] % k; return f < 1 || f > 3; }).ToArray();
        s.PhiIdx = keep.Select(j => s.PhiIdx[j]).ToArray(); s.PhiVal = keep.Select(j => s.PhiVal[j]).ToArray();
    }

    static DecisionSample Copy(DecisionSample s) => new DecisionSample
    {
        Idx = s.Idx, Val = s.Val, Legal = s.Legal, PhiIdx = s.PhiIdx, PhiVal = s.PhiVal, Chosen = s.Chosen, Seat = s.Seat,
    };

    sealed class GameOut { public List<DecisionSample> Labels = new(), Retention = new(); public int Turns, Kept, Changed; public int[] Best = new int[4]; }

    public static int Run(Options o)
    {
        string netPath = o.Get("net", ""), net = "nn:" + netPath, outBase = o.Get("out", "nets/skill/outbreak_rbc");
        int games = o.Int("games", 300), R = o.Int("rollouts", 32), threads = o.Int("threads", Environment.ProcessorCount);
        int epochs = o.Int("epochs", 3), batch = o.Int("batch", 256), ratio = o.Int("retention-ratio", 4);
        float lr = float.Parse(o.Get("lr", "0.00003"), CultureInfo.InvariantCulture);
        ulong seed = o.ULong("seed", 2026121301), stream = o.ULong("stream", 2026121311);
        var counts = o.Get("players", "3,4,5").Split(',').Select(int.Parse).ToArray();
        string[] plans = { "containment", "balanced", "research", net };
        var shared = NeuralOutbreakPolicy.LoadShared(netPath);
        var sw = Stopwatch.StartNew();
        var outs = new GameOut[games]; int done = 0;
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            outs[i] = LabelGame(counts[i % counts.Length], Rng.Mix(seed, (ulong)i), plans, shared, R, stream);
            int d = Interlocked.Increment(ref done);
            if (d % 20 == 0) Console.Error.WriteLine($"  {d}/{games} label games, {sw.Elapsed.TotalSeconds:0}s");
        });
        var labelled = outs.SelectMany(x => x.Labels).ToList();
        var retention = outs.SelectMany(x => x.Retention).ToList();
        int turns = outs.Sum(x => x.Turns), kept = outs.Sum(x => x.Kept), changed = outs.Sum(x => x.Changed);
        Console.WriteLine($"outbreak-skill-train: {games} label games ({string.Join(",", counts)} players), seed {seed}, stream {stream}, {R} rollouts per plan, {sw.Elapsed.TotalSeconds:0}s");
        Console.WriteLine($"  turns {turns:N0}; kept (best beats second at 90%) {kept:N0} = {100.0 * kept / Math.Max(1, turns):0.0}%; best plan in kept turns: " +
                          string.Join(", ", plans.Select((p, k) => $"{SkillTable.Label(p)} {100.0 * outs.Sum(x => x.Best[k]) / Math.Max(1, kept):0.0}%")) +
                          $"; kept turns whose best plan is not the network's {changed:N0}");
        Console.WriteLine($"  {labelled.Count:N0} labelled decisions, {retention.Count:N0} retention decisions (the network's own)");

        foreach (var v in o.Get("variants", "a:0.25,b:0.5").Split(','))
        {
            string name = v.Split(':')[0]; double drop = double.Parse(v.Split(':')[1], CultureInfo.InvariantCulture);
            var rng = new Rng(Rng.Mix(seed, (ulong)name[0]));
            var lab = labelled.Select(Copy).ToList(); var ret = retention.Select(Copy).ToList();
            foreach (var s in lab) if (rng.NextDouble() < drop) DropVotes(s, ODecision.K);
            foreach (var s in ret) if (rng.NextDouble() < drop) DropVotes(s, ODecision.K);
            Console.WriteLine($"  variant {name}: vote dropout {drop:0.00}, lr {lr}, retention {ratio}:1, {epochs} epochs");
            var model = NeuralOutbreakPolicy.Load(netPath);
            SkillTrain.Fit(model, lab, ret, epochs, lr, batch, ratio, threads, rng, $"{outBase}_{name}", sw);
        }
        return 0;
    }

    static GameOut LabelGame(int players, ulong gs, string[] plans, PolicyNetwork shared, int R, ulong stream)
    {
        var res = new GameOut();
        var g = new OutbreakGame(new OutbreakConfig { Players = players, Seed = gs, RecordEvents = false });
        var seats = new NeuralOutbreakPolicy[players];
        var labeller = new ODecision[players];
        for (int p = 0; p < players; p++)
        {
            seats[p] = new NeuralOutbreakPolicy(shared, false) { Recorder = res.Retention };
            seats[p].Reset(p, players, Rng.Mix(gs, (ulong)(p + 1)));
            labeller[p] = new ODecision(); labeller[p].Reset(p, players, Rng.Mix(gs, (ulong)(p + 1)));
        }
        var legal = new List<OAction>(256);
        int step = 0, lastSeat = -1, lastTurn = -1, netIdx = plans.Length - 1;
        while (!g.IsOver)
        {
            int p = g.CurrentPlayer;
            if (OutbreakGate.FirstActionOfTurn(g) && !(lastSeat == p && lastTurn == g.Turn))
            {
                lastSeat = p; lastTurn = g.Turn; res.Turns++;
                var q = new QResult { Candidates = plans.ToList(), Sources = plans.ToList(), Wins = new double[plans.Length][], Margin = plans.Select(_ => new double[R]).ToArray() };
                ulong baseSeed = Rng.Mix(stream, Rng.Mix(gs, (ulong)step));
                for (int c = 0; c < plans.Length; c++)
                {
                    q.Wins[c] = new double[R];
                    for (int j = 0; j < R; j++) { ulong rs = Rng.Mix(baseSeed, (ulong)j); q.Wins[c][j] = OutbreakGate.RollOut(g.Sandbox(rs), plans[c], "containment", rs) ? 1 : 0; }
                }
                int best = 0, second = -1;
                for (int c = 1; c < plans.Length; c++) if (q.Q(c) > q.Q(best)) best = c;
                for (int c = 0; c < plans.Length; c++) if (c != best && (second < 0 || q.Q(c) > q.Q(second))) second = c;
                var (dm, dse) = q.Diff(best, second);
                if (dm - 1.645 * dse > 0)
                {
                    res.Kept++; res.Best[best]++; if (best != netIdx) res.Changed++;
                    // Play the best plan for the rest of this turn in an exact copy; label every decision of the seat.
                    var copy = g.Clone();
                    var plan = OutbreakPolicyFactory.Create(plans[best]); plan.Reset(p, players, Rng.Mix(gs, 0x9000UL + (ulong)step));
                    var others = Enumerable.Range(0, players).Select(x => { var h = OutbreakPolicyFactory.Create("containment"); h.Reset(x, players, Rng.Mix(gs, (ulong)x + 1)); return h; }).ToArray();
                    int turn = copy.Turn;
                    while (!copy.IsOver && copy.Phase == Phase.Actions && copy.Active == p && copy.Turn == turn)
                    {
                        int cp = copy.CurrentPlayer;
                        copy.GetLegalActions(legal);
                        var obs = new OutbreakObservation(copy, cp);
                        var a = (cp == p ? plan : others[cp]).Choose(obs, legal, out _);
                        if (cp == p && legal.Count > 1)
                        {
                            labeller[p].Build(obs, legal);
                            int k = labeller[p].IndexOf(a);
                            if (k >= 0 && labeller[p].LegalCount > 1) res.Labels.Add(labeller[p].Sample(k, p));
                        }
                        copy.Apply(a);
                    }
                }
            }
            g.GetLegalActions(legal);
            g.Apply(seats[p].Choose(new OutbreakObservation(g, p), legal, out _));
            step++;
        }
        return res;
    }
}
