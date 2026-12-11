using System.Diagnostics;
using Catan.Training;
using Cradle.AI;
using Cradle.Core;
using Cradle.Runner;
using Cradle.Training;
using Rng = Catan.Core.Rng;

namespace Catan.Cli;

/// <summary>
/// Training and evaluation for the Cradle network. Reuses the CATAN network class, optimiser and minibatch code
/// (Trainer); only the inputs (CDecision) and the game loop differ. Reward = the seat's share of the win
/// (1, 1/k for a k-way shared win, 0 otherwise).
/// </summary>
public static class CradleTrainer
{
    public static readonly string[] Pool = { "balanced", "industrial", "scientific", "militaristic", "civilian", "monument" };

    static float WinShare(CradleGame g, int seat) => g.Winners.Contains(seat) ? 1f / g.Winners.Length : 0f;

    /// <summary>Wraps a heuristic and records each of its decisions as a training sample (network inputs + its choice).</summary>
    sealed class Teacher : ICradlePolicy
    {
        readonly ICradlePolicy _inner; readonly List<DecisionSample> _out; readonly CDecision _d = new();
        int _seat;
        public Teacher(ICradlePolicy inner, List<DecisionSample> output) { _inner = inner; _out = output; }
        public string Name => _inner.Name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _inner.Reset(seat, players, seed); }
        public CAction Choose(CradleObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            _d.Build(obs, legal);
            int k = _d.IndexOf(a);
            if (k >= 0 && _d.LegalCount > 1) _out.Add(_d.Sample(k, _seat));
            return a;
        }
    }

    /// <summary>cradle-train-bc: imitate heuristic players (seats drawn from --teachers); rounds of fresh games.</summary>
    public static int BehaviourCloning(Options o)
    {
        int rounds = o.Int("rounds", 10), games = o.Int("games", 300), epochs = o.Int("epochs", 2), batch = o.Int("batch", 512);
        int threads = o.Int("threads", Environment.ProcessorCount), hidden = o.Int("hidden", 256);
        float lr = Trainer.F(o, "lr", 0.001f);
        ulong seed = o.ULong("seed", 1);
        var teachers = o.Get("teachers", "industrial,militaristic,balanced,monument").Split(',');
        string outPath = o.Get("out", "cradle_bc.bin");
        var counts = CradleCommands.PlayerCounts(o, "3-7");
        var net = o.Has("init") ? NeuralCradlePolicy.Load(o.Get("init", "")) : NeuralCradlePolicy.NewNetwork(seed, hidden);
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, CDecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 7));
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"Cradle BC: teachers {string.Join(",", teachers)}, {rounds} rounds x {games} games, players {string.Join(",", counts)}, {epochs} epochs, lr {lr}, hidden {hidden}, inputs {CDecision.Size}");
        for (int round = 1; round <= rounds; round++)
        {
            var perGame = new List<DecisionSample>[games];
            ulong rs = Rng.Mix(seed, (ulong)(1000 + round));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(rs, (ulong)gi);
                var grng = new Rng(gs);
                int n = counts[grng.Next(counts.Length)];
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(64)).ToArray();
                var seats = Enumerable.Range(0, n).Select(p => (ICradlePolicy)new Teacher(CradlePolicyFactory.Create(teachers[grng.Next(teachers.Length)]), lists[p])).ToArray();
                var r = new CradleRunner(new CradleConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                for (int p = 0; p < n; p++) { float ws = WinShare(r.Game, p); foreach (var s in lists[p]) s.Return = ws; }
                perGame[gi] = lists.SelectMany(x => x).ToList();
            });
            var all = perGame.SelectMany(x => x).ToList();
            var test = perGame.Where((_, i) => i % 10 == 0).SelectMany(x => x).ToList();
            var train = perGame.Where((_, i) => i % 10 != 0).SelectMany(x => x).ToList();
            for (int ep = 0; ep < epochs; ep++)
            {
                Trainer.Shuffle(train, rng);
                for (int b = 0; b < train.Count; b += batch)
                {
                    var mb = train.GetRange(b, Math.Min(batch, train.Count - b));
                    Trainer.BatchGradients(net, workers, mb, (wk, s) =>
                    {
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi, CDecision.K);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        for (int k = 0; k < n; k++) wk.DLogits[k] = wk.Probs[k] - (k == s.Chosen ? 1f : 0f);
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, 0.5f * (v - s.Return), wk.Act, wk.G);
                    });
                    adam.Step(net, workers[0].G, lr, 1f / mb.Count);
                }
            }
            var (agree, mse) = HeldOut(net, test, threads);
            Console.WriteLine($"round {round,3}: {all.Count,7:N0} decisions, held-out agreement {agree * 100:0.0}%, value mse {mse:0.000}  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
        }
        return 0;
    }

    static (double agree, double mse) HeldOut(PolicyNetwork net, List<DecisionSample> data, int threads)
    {
        double agree = 0, mse = 0; object lk = new();
        Parallel.For(0, threads, w =>
        {
            var act = new PolicyNetwork.Activations(net); var probs = new float[CDecision.MaxLegal]; var phi = new float[CDecision.MaxLegal * CDecision.K];
            double a = 0, m = 0;
            for (int i = w; i < data.Count; i += threads)
            {
                var s = data[i];
                s.ExpandPhi(phi, CDecision.K);
                float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, s.Legal.Length, phi, probs, act);
                int best = 0; for (int k = 1; k < s.Legal.Length; k++) if (probs[k] > probs[best]) best = k;
                if (best == s.Chosen) a++;
                m += (v - s.Return) * (v - s.Return);
            }
            lock (lk) { agree += a; mse += m; }
        });
        return (agree / Math.Max(1, data.Count), mse / Math.Max(1, data.Count));
    }

    /// <summary>
    /// cradle-train-ppo: reinforcement learning. Each game has one sampling network seat; the other seats are drawn
    /// from --opponents (default the six heuristics), and with probability --self (default 0.25) every other seat is
    /// a sampling copy of the network too (self-play; all network seats are trained on).
    /// </summary>
    public static int Ppo(Options o)
    {
        int iters = o.Int("iters", 100), games = o.Int("games", 128), epochs = o.Int("epochs", 3), batch = o.Int("batch", 1024);
        int threads = o.Int("threads", Environment.ProcessorCount), evalEvery = o.Int("eval-every", 10), evalGames = o.Int("eval-games", 600);
        float lr = Trainer.F(o, "lr", 0.0002f), clip = Trainer.F(o, "clip", 0.2f), entCoef = Trainer.F(o, "entropy", 0.003f);
        float vCoef = Trainer.F(o, "value-coef", 0.5f), lambda = Trainer.F(o, "lambda", 0.95f), maxNorm = Trainer.F(o, "max-grad-norm", 1.0f);
        double selfShare = Trainer.F(o, "self", 0.25f);
        ulong seed = o.ULong("seed", 2);
        var opponents = o.Get("opponents", string.Join(",", Pool)).Split(',');
        string outPath = o.Get("out", "cradle_ppo.bin"), log = o.Get("log", "");
        var counts = CradleCommands.PlayerCounts(o, "3-7");
        var net = NeuralCradlePolicy.Load(o.Get("init", "cradle_bc.bin"));
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, CDecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 99));
        var sw = Stopwatch.StartNew();
        double best = double.NegativeInfinity;
        void Log(string s) { Console.WriteLine(s); if (log.Length > 0) File.AppendAllText(log, s + "\n"); }
        Log($"Cradle PPO from {o.Get("init", "cradle_bc.bin")}: {iters} x {games} games, players {string.Join(",", counts)}, opponents {string.Join(",", opponents)}, self-play share {selfShare}, lr {lr}");
        for (int it = 1; it <= iters; it++)
        {
            var perGame = new List<DecisionSample>[games];
            var share = new float[games];
            ulong itSeed = Rng.Mix(seed, (ulong)(100000 + it));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(itSeed, (ulong)gi);
                var grng = new Rng(gs);
                int n = counts[grng.Next(counts.Length)], agent = grng.Next(n);
                bool self = grng.NextDouble() < selfShare;
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(32)).ToArray();
                var seats = new ICradlePolicy[n];
                for (int p = 0; p < n; p++)
                    seats[p] = self || p == agent ? new NeuralCradlePolicy(net, sample: true) { Recorder = lists[p] } : CradlePolicyFactory.Create(opponents[grng.Next(opponents.Length)]);
                var r = new CradleRunner(new CradleConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                share[gi] = WinShare(r.Game, agent) * n;   // ratio to the fair share
                for (int p = 0; p < n; p++)
                {
                    var list = lists[p]; float reward = WinShare(r.Game, p), adv = 0;
                    for (int t = list.Count - 1; t >= 0; t--)
                    {
                        float next = t == list.Count - 1 ? reward : list[t + 1].Value;
                        adv = next - list[t].Value + lambda * adv;
                        list[t].Advantage = adv; list[t].Return = adv + list[t].Value;
                    }
                }
                perGame[gi] = lists.SelectMany(x => x).ToList();
            });
            var data = perGame.SelectMany(x => x).ToList();
            double mean = data.Average(s => s.Advantage);
            double std = Math.Sqrt(data.Average(s => (s.Advantage - mean) * (s.Advantage - mean))) + 1e-8;
            foreach (var s in data) s.Advantage = (float)((s.Advantage - mean) / std);
            foreach (var w in workers) w.ResetStats();
            for (int ep = 0; ep < epochs; ep++)
            {
                Trainer.Shuffle(data, rng);
                bool last = ep == epochs - 1;
                for (int b = 0; b < data.Count; b += batch)
                {
                    var mb = data.GetRange(b, Math.Min(batch, data.Count - b));
                    Trainer.BatchGradients(net, workers, mb, (wk, s) =>
                    {
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi, CDecision.K);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        float p = Math.Max(wk.Probs[s.Chosen], 1e-12f);
                        float ratio = MathF.Exp(MathF.Log(p) - s.LogProb), a = s.Advantage;
                        bool clipped = (a > 0 && ratio > 1 + clip) || (a < 0 && ratio < 1 - clip);
                        float dLogp = clipped ? 0f : -ratio * a, h = 0;
                        for (int k = 0; k < n; k++) { float q = Math.Max(wk.Probs[k], 1e-12f); h -= q * MathF.Log(q); }
                        for (int k = 0; k < n; k++)
                        {
                            float q = Math.Max(wk.Probs[k], 1e-12f);
                            wk.DLogits[k] = dLogp * ((k == s.Chosen ? 1f : 0f) - wk.Probs[k]) + entCoef * q * (MathF.Log(q) + h);
                        }
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, vCoef * (v - s.Return), wk.Act, wk.G);
                        if (last) { wk.Entropy += h; wk.ValueLoss += (v - s.Return) * (v - s.Return); if (clipped) wk.ClipFrac++; wk.Count++; }
                    });
                    float scale = 1f / mb.Count, norm = Trainer.GradNorm(workers[0].G, scale);
                    if (norm > maxNorm) scale *= maxNorm / norm;
                    adam.Step(net, workers[0].G, lr, scale);
                }
            }
            int cnt = Math.Max(1, workers.Sum(w => w.Count));
            Log($"iter {it,4}: agent win ratio {share.Average():0.00}  decisions {data.Count,6:N0}  entropy {workers.Sum(w => w.Entropy) / cnt:0.000}  " +
                $"value mse {workers.Sum(w => w.ValueLoss) / cnt:0.000}  clipped {workers.Sum(w => w.ClipFrac) / cnt * 100:0.0}%  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
            if (evalEvery > 0 && it % evalEvery == 0)
            {
                // Model selection on its own seed range (never the final evaluation seeds).
                var e = Evaluate(net, "nn", evalGames, Rng.Mix(seed, 5555), counts, threads, Pool);
                Log($"  selection eval ({evalGames} games, one seat vs heuristics): win ratio {e.Ratio:0.00} +/- {e.RatioSe:0.00}, score {e.Score:0.0}");
                if (e.Ratio > best) { best = e.Ratio; string bp = Path.ChangeExtension(outPath, null) + "_best.bin"; net.Save(bp); Log("  new best -> " + bp); }
            }
        }
        return 0;
    }

    public record EvalResult(double Ratio, double RatioSe, double Score, double Margin, Dictionary<int, (double ratio, double se, int games)> ByCount);

    /// <summary>
    /// One candidate seat per game (seat drawn from the seed) against opponents drawn from <paramref name="pool"/>; the
    /// same seeds and opponents for every candidate, so candidates are compared on identical games. Win ratio = win
    /// share × players (1.00 = fair share). Margin = candidate score minus the best opponent score.
    /// </summary>
    public static EvalResult Evaluate(PolicyNetwork? net, string policy, int games, ulong seed, int[] counts, int threads, string[] pool)
    {
        var ratio = new double[games]; var score = new double[games]; var margin = new double[games]; var n = new int[games];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
        {
            ulong gs = Rng.Mix(seed, (ulong)gi);
            var grng = new Rng(gs);
            int players = counts[gi % counts.Length], cand = grng.Next(players);
            var seats = new ICradlePolicy[players];
            for (int p = 0; p < players; p++)
            {
                string opp = pool[grng.Next(pool.Length)];
                seats[p] = p != cand ? CradlePolicyFactory.Create(opp) : net != null ? new NeuralCradlePolicy(net) : CradlePolicyFactory.Create(policy);
            }
            var r = new CradleRunner(new CradleConfig { Players = players, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
            r.RunToEnd();
            var g = r.Game;
            ratio[gi] = WinShare(g, cand) * players; score[gi] = g.Final[cand].Total; n[gi] = players;
            int bestOther = int.MinValue; for (int p = 0; p < players; p++) if (p != cand) bestOther = Math.Max(bestOther, g.Final[p].Total);
            margin[gi] = g.Final[cand].Total - bestOther;
        });
        double Se(IEnumerable<double> xs) { var a = xs.ToArray(); double m = a.Average(); return Math.Sqrt(a.Sum(x => (x - m) * (x - m)) / Math.Max(1, a.Length - 1) / a.Length); }
        var by = new Dictionary<int, (double, double, int)>();
        foreach (int c in counts.Distinct())
        {
            var sel = Enumerable.Range(0, games).Where(i => n[i] == c).Select(i => ratio[i]).ToArray();
            if (sel.Length > 0) by[c] = (sel.Average(), Se(sel), sel.Length);
        }
        return new EvalResult(ratio.Average(), Se(ratio), score.Average(), margin.Average(), by);
    }

    /// <summary>cradle-nn-eval --policies nn:a.bin,balanced,... --games N --seed S [--players 3-7] [--pool list]</summary>
    public static int Eval(Options o)
    {
        int games = o.Int("games", 3000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 20261219);
        var counts = CradleCommands.PlayerCounts(o, "3-7");
        var pool = o.Get("pool", string.Join(",", Pool)).Split(',');
        Console.WriteLine($"Cradle evaluation: {games} games per candidate, seed {seed}, players {string.Join(",", counts)} (evenly), " +
                          $"one candidate seat per game, other seats drawn from {string.Join(",", pool)}; identical games for every candidate.");
        Console.WriteLine("Win ratio = win share x players (1.00 = fair share). Margin = own score minus best opponent score.");
        Console.WriteLine($"  {"candidate",-34} {"ratio",6} {"+/-",5} {"score",6} {"margin",7}   " + string.Join("  ", counts.Select(c => $"{c}p ratio")));
        foreach (var pol in o.Get("policies", "balanced,industrial").Split(','))
        {
            var net = pol.StartsWith("nn:") ? NeuralCradlePolicy.Load(pol.Substring(3)) : null;
            var sw = Stopwatch.StartNew();
            var e = Evaluate(net, pol, games, seed, counts, threads, pool);
            Console.WriteLine($"  {pol,-34} {e.Ratio,6:0.00} {e.RatioSe,5:0.00} {e.Score,6:0.0} {e.Margin,7:0.0}   " +
                              string.Join("  ", counts.Select(c => e.ByCount.TryGetValue(c, out var b) ? $"{b.ratio,4:0.00}+-{b.se:0.00}" : "   -   ")) + $"  [{sw.Elapsed.TotalSeconds:0}s]");
        }
        return 0;
    }
}
