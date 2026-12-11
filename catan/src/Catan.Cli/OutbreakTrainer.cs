using System.Diagnostics;
using Catan.Training;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;
using Outbreak.Training;
using Rng = Catan.Core.Rng;

namespace Catan.Cli;

/// <summary>
/// Training and evaluation for the Outbreak network. Reuses the CATAN network class, optimiser and minibatch code
/// (Trainer); only the inputs (ODecision) and the game loop differ.
/// </summary>
public static class OutbreakTrainer
{
    static int Players(Rng rng, int[] counts) => counts[rng.Next(counts.Length)];

    static int[] Counts(Options o, string def)
    {
        var s = o.Get("players", def);
        if (s.Contains('-')) { var p = s.Split('-'); int a = int.Parse(p[0]), b = int.Parse(p[1]); return Enumerable.Range(a, b - a + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    /// <summary>Wraps a heuristic and records each of its decisions as a training sample (network inputs + its choice).</summary>
    sealed class Teacher : IOutbreakPolicy
    {
        readonly IOutbreakPolicy _inner; readonly List<DecisionSample> _out; readonly ODecision _d = new();
        int _seat;
        public Teacher(IOutbreakPolicy inner, List<DecisionSample> output) { _inner = inner; _out = output; }
        public string Name => _inner.Name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _inner.Reset(seat, players, seed); _d.Reset(seat, players, seed); }
        public OAction Choose(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            if (legal.Count > 1)
            {
                _d.Build(obs, legal);
                int k = _d.IndexOf(a);
                if (k >= 0 && _d.LegalCount > 1) _out.Add(_d.Sample(k, _seat));
            }
            return a;
        }
    }

    /// <summary>outbreak-train-bc: imitate a heuristic team (rounds of fresh games; each round's data trained then dropped).</summary>
    public static int BehaviourCloning(Options o)
    {
        int rounds = o.Int("rounds", 10), games = o.Int("games", 300), epochs = o.Int("epochs", 2), batch = o.Int("batch", 512);
        int threads = o.Int("threads", Environment.ProcessorCount), hidden = o.Int("hidden", 256);
        float lr = Trainer.F(o, "lr", 0.001f);
        ulong seed = o.ULong("seed", 1);
        string teacher = o.Get("teacher", "containment"), outPath = o.Get("out", "outbreak_bc.bin");
        var counts = Counts(o, "2-4");
        var net = o.Has("init") ? NeuralOutbreakPolicy.Load(o.Get("init", "")) : NeuralOutbreakPolicy.NewNetwork(seed, hidden);
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, ODecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 7));
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"Outbreak BC: teacher {teacher}, {rounds} rounds x {games} games, {epochs} epochs, lr {lr}, hidden {hidden}");
        for (int round = 1; round <= rounds; round++)
        {
            var perGame = new List<DecisionSample>[games];
            var won = new bool[games];
            ulong rs = Rng.Mix(seed, (ulong)(1000 + round));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(rs, (ulong)gi);
                var grng = new Rng(gs);
                int n = Players(grng, counts);
                var list = new List<DecisionSample>(512);
                var seats = Enumerable.Range(0, n).Select(_ => (IOutbreakPolicy)new Teacher(OutbreakPolicyFactory.Create(teacher), list)).ToArray();
                var r = new OutbreakRunner(new OutbreakConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                won[gi] = r.Game.Won;
                foreach (var s in list) s.Return = r.Game.Won ? 1 : 0;
                perGame[gi] = list;
            });
            // Held-out data = whole games (every 10th), so the value check is not flattered by same-game decisions.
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
                        s.ExpandPhi(wk.Phi, ODecision.K);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        for (int k = 0; k < n; k++) wk.DLogits[k] = wk.Probs[k] - (k == s.Chosen ? 1f : 0f);
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, 0.5f * (v - s.Return), wk.Act, wk.G);
                    });
                    adam.Step(net, workers[0].G, lr, 1f / mb.Count);
                }
            }
            var (agree, mse) = HeldOut(net, test, threads);
            Console.WriteLine($"round {round,3}: {all.Count,7:N0} decisions, teacher won {won.Count(x => x) * 100.0 / games:0.0}%, held-out agreement {agree * 100:0.0}%, value mse {mse:0.000}  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
        }
        return 0;
    }

    static (double agree, double mse) HeldOut(PolicyNetwork net, List<DecisionSample> data, int threads)
    {
        double agree = 0, mse = 0; object lk = new();
        Parallel.For(0, threads, w =>
        {
            var act = new PolicyNetwork.Activations(net); var probs = new float[ODecision.MaxLegal]; var phi = new float[ODecision.MaxLegal * ODecision.K];
            double a = 0, m = 0;
            for (int i = w; i < data.Count; i += threads)
            {
                var s = data[i];
                s.ExpandPhi(phi, ODecision.K);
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
    /// outbreak-train-ppo: reinforcement learning. --teammates nn: every seat is the sampling network (cooperative
    /// self-play, all decisions share the team reward); otherwise one network seat with that heuristic as teammates.
    /// Reward = 1 for a team win, plus --shaping x cures/4 (default 0).
    /// </summary>
    public static int Ppo(Options o)
    {
        int iters = o.Int("iters", 100), games = o.Int("games", 128), epochs = o.Int("epochs", 3), batch = o.Int("batch", 1024);
        int threads = o.Int("threads", Environment.ProcessorCount), evalEvery = o.Int("eval-every", 10), evalGames = o.Int("eval-games", 600);
        float lr = Trainer.F(o, "lr", 0.0002f), clip = Trainer.F(o, "clip", 0.2f), entCoef = Trainer.F(o, "entropy", 0.003f);
        float vCoef = Trainer.F(o, "value-coef", 0.5f), lambda = Trainer.F(o, "lambda", 0.95f), maxNorm = Trainer.F(o, "max-grad-norm", 1.0f);
        float shaping = Trainer.F(o, "shaping", 0f);
        ulong seed = o.ULong("seed", 2);
        string mates = o.Get("teammates", "nn"), outPath = o.Get("out", "outbreak_ppo.bin"), log = o.Get("log", "");
        var counts = Counts(o, "2-4");
        var net = NeuralOutbreakPolicy.Load(o.Get("init", "outbreak_bc.bin"));
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, ODecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 99));
        var sw = Stopwatch.StartNew();
        double best = double.NegativeInfinity;
        void Log(string s) { Console.WriteLine(s); if (log.Length > 0) File.AppendAllText(log, s + "\n"); }
        Log($"Outbreak PPO from {o.Get("init", "outbreak_bc.bin")}: {iters} x {games} games, teammates {mates}, shaping {shaping}, lr {lr}");
        for (int it = 1; it <= iters; it++)
        {
            var perGame = new List<DecisionSample>[games];
            var won = new bool[games];
            ulong itSeed = Rng.Mix(seed, (ulong)(100000 + it));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(itSeed, (ulong)gi);
                var grng = new Rng(gs);
                int n = Players(grng, counts);
                int agent = grng.Next(n);
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(256)).ToArray();
                var seats = new IOutbreakPolicy[n];
                for (int p = 0; p < n; p++)
                    seats[p] = mates == "nn" || p == agent ? new NeuralOutbreakPolicy(net, sample: true) { Recorder = lists[p] } : OutbreakPolicyFactory.Create(mates);
                var r = new OutbreakRunner(new OutbreakConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                float reward = (r.Game.Won ? 1f : 0f) + shaping * r.Game.CuredCount / 4f;
                won[gi] = r.Game.Won;
                foreach (var list in lists)
                {
                    float adv = 0;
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
                        s.ExpandPhi(wk.Phi, ODecision.K);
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
            Log($"iter {it,4}: train win {won.Count(x => x) * 100.0 / games:0.0}%  decisions {data.Count,7:N0}  entropy {workers.Sum(w => w.Entropy) / cnt:0.000}  " +
                $"value mse {workers.Sum(w => w.ValueLoss) / cnt:0.000}  clipped {workers.Sum(w => w.ClipFrac) / cnt * 100:0.0}%  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
            if (evalEvery > 0 && it % evalEvery == 0)
            {
                // Model selection on its own seed range (never the final evaluation seeds).
                double score = Evaluate(net, "nn", evalGames, Rng.Mix(seed, 5555), counts, threads, mates == "nn" ? null : mates).Win;
                Log($"  selection eval ({evalGames} games): team win {score * 100:0.0}%");
                if (score > best) { best = score; string bp = Path.ChangeExtension(outPath, null) + "_best.bin"; net.Save(bp); Log("  new best -> " + bp); }
            }
        }
        return 0;
    }

    public record EvalResult(double Win, double Se, double Cures, double Outbreaks);

    /// <summary>
    /// Team win rate of a policy on fixed seeds. mixedWith == null: every seat plays the policy; otherwise one seat
    /// (drawn from the seed) plays it and the others play mixedWith.
    /// </summary>
    public static EvalResult Evaluate(PolicyNetwork? net, string policy, int games, ulong seed, int[] counts, int threads, string? mixedWith)
    {
        var won = new bool[games]; var cures = new int[games]; var outb = new int[games];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
        {
            ulong gs = Rng.Mix(seed, (ulong)gi);
            var grng = new Rng(gs);
            int n = counts[gi % counts.Length], cand = grng.Next(n);
            var seats = new IOutbreakPolicy[n];
            for (int p = 0; p < n; p++)
                seats[p] = mixedWith != null && p != cand ? OutbreakPolicyFactory.Create(mixedWith)
                         : net != null ? new NeuralOutbreakPolicy(net) : OutbreakPolicyFactory.Create(policy);
            var r = new OutbreakRunner(new OutbreakConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
            r.RunToEnd();
            won[gi] = r.Game.Won; cures[gi] = r.Game.CuredCount; outb[gi] = r.Game.Outbreaks;
        });
        double w = won.Count(x => x) / (double)games;
        return new EvalResult(w, Math.Sqrt(w * (1 - w) / games), cures.Average(), outb.Average());
    }

    /// <summary>outbreak-nn-eval --policies nn:a.bin,containment,... --games N --seed S [--players 2-4] [--mixed containment]</summary>
    public static int Eval(Options o)
    {
        int games = o.Int("games", 2000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 20261215);
        var counts = Counts(o, "2-4");
        string? mixed = o.Has("mixed") ? o.Get("mixed", "containment") : null;
        Console.WriteLine($"Outbreak evaluation: {games} games per policy, seed {seed}, players {string.Join(",", counts)}" +
                          (mixed != null ? $", one seat per game with {mixed} teammates" : ", whole team plays the policy"));
        foreach (var pol in o.Get("policies", "containment,balanced").Split(','))
        {
            var net = pol.StartsWith("nn:") ? NeuralOutbreakPolicy.Load(pol.Substring(3)) : null;
            var sw = Stopwatch.StartNew();
            var e = Evaluate(net, pol, games, seed, counts, threads, mixed);
            Console.WriteLine($"  {pol,-40} team win {e.Win * 100:0.0}% +/- {e.Se * 100:0.0}  cures {e.Cures:0.00}  outbreaks {e.Outbreaks:0.00}  [{sw.Elapsed.TotalSeconds:0}s]");
        }
        return 0;
    }
}
