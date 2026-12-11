using System.Diagnostics;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Catan.Training;

namespace Catan.Cli;

/// <summary>
/// Trains a PolicyNetwork in-process (no Python, no extra packages):
///   1. Behaviour cloning: imitate the heuristic AIs' decisions (and learn a win-chance value from outcomes).
///   2. PPO: one network seat against heuristic opponents, randomised seats and player counts 3-6,
///      reward 1 for a win and 0 otherwise.
/// Every game runs on the real engine through GameRunner; the network only sees Observations.
/// </summary>
public static class Trainer
{
    static readonly string[] Opponents = { "balanced", "development", "expansionist" };

    // ------------------------------------------------------------------ shared pieces

    internal sealed class Worker
    {
        public readonly PolicyNetwork.Gradients G;
        public readonly PolicyNetwork.Activations Act;
        public readonly float[] Probs, DLogits, Phi;
        public double Loss, PolicyLoss, ValueLoss, Entropy, Correct, ClipFrac;
        public int Count;
        public Worker(PolicyNetwork net, int maxLegal = 0)
        {
            int m = Math.Max(net.Actions, maxLegal);
            G = new PolicyNetwork.Gradients(net); Act = new PolicyNetwork.Activations(net);
            Probs = new float[m]; DLogits = new float[m]; Phi = new float[m * net.K];
        }
        public void ResetStats() { Loss = PolicyLoss = ValueLoss = Entropy = Correct = ClipFrac = 0; Count = 0; }
    }

    internal sealed class Adam
    {
        readonly float[][] _p, _m, _v;
        int _t;
        public float Beta1 = 0.9f, Beta2 = 0.999f, Eps = 1e-8f;
        public Adam(PolicyNetwork n)
        {
            _p = n.Arrays;
            _m = _p.Select(a => new float[a.Length]).ToArray();
            _v = _p.Select(a => new float[a.Length]).ToArray();
        }
        float _mBv, _vBv;

        public void Step(PolicyNetwork net, PolicyNetwork.Gradients g, float lr, float scale)
        {
            _t++;
            float c1 = 1 - MathF.Pow(Beta1, _t), c2 = 1 - MathF.Pow(Beta2, _t);
            var grads = g.Arrays;
            Parallel.For(0, _p.Length, k =>
            {
                var p = _p[k]; var m = _m[k]; var v = _v[k]; var gr = grads[k];
                for (int i = 0; i < p.Length; i++)
                {
                    float x = gr[i] * scale;
                    m[i] = Beta1 * m[i] + (1 - Beta1) * x;
                    v[i] = Beta2 * v[i] + (1 - Beta2) * x * x;
                    p[i] -= lr * (m[i] / c1) / (MathF.Sqrt(v[i] / c2) + Eps);
                }
            });
            float gb = g.Bv * scale;
            _mBv = Beta1 * _mBv + (1 - Beta1) * gb; _vBv = Beta2 * _vBv + (1 - Beta2) * gb * gb;
            net.Bv -= lr * (_mBv / c1) / (MathF.Sqrt(_vBv / c2) + Eps);
        }
    }

    internal static float GradNorm(PolicyNetwork.Gradients g, float scale)
    {
        double s = 0;
        foreach (var a in g.Arrays) foreach (float x in a) s += (double)x * x;
        s += (double)g.Bv * g.Bv;
        return (float)Math.Sqrt(s) * scale;
    }

    /// <summary>Compute gradients for a minibatch across threads; returns the summed gradients (in workers[0].G).</summary>
    internal static void BatchGradients(PolicyNetwork net, Worker[] workers, List<DecisionSample> batch, Action<Worker, DecisionSample> perSample)
    {
        int t = workers.Length;
        Parallel.For(0, t, w =>
        {
            var wk = workers[w];
            wk.G.Clear();
            for (int i = w; i < batch.Count; i += t) perSample(wk, batch[i]);
        });
        for (int w = 1; w < t; w++) workers[0].G.Add(workers[w].G);
    }

    static int RandomPlayers(Rng rng) { int[] counts = { 3, 4, 4, 5, 6 }; return counts[rng.Next(counts.Length)]; }

    // ------------------------------------------------------------------ behaviour cloning

    /// <summary>Wraps a heuristic policy and records each of its decisions as a training sample.</summary>
    sealed class TeacherRecorder : IPolicy
    {
        readonly IPolicy _inner; readonly List<DecisionSample> _out; readonly DecisionFeatures _f = new();
        int _seat;
        public TeacherRecorder(IPolicy inner, List<DecisionSample> output) { _inner = inner; _out = output; }
        public string Name => _inner.Name;
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _inner.Reset(seat, players, seed); _f.Reset(seat, players, seed); }
        public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            _f.Build(obs, legal, allowProposals: true);
            if (_f.LegalCount > 1)
            {
                int k = _f.IndexOf(a, obs.Me, obs.N);
                if (k >= 0) _out.Add(DecisionSample.From(_f, k, _seat));
            }
            return a;
        }
    }

    public static int BehaviourCloning(Options o)
    {
        int rounds = o.Int("rounds", 30), gamesPerRound = o.Int("games", 1000), epochs = o.Int("epochs", 1);
        float valueCoef = F(o, "value-coef", 0.25f);
        int batch = o.Int("batch", 512), threads = o.Int("threads", Environment.ProcessorCount);
        float lr = float.Parse(o.Get("lr", "0.001"), System.Globalization.CultureInfo.InvariantCulture);
        ulong seed = o.ULong("seed", 1);
        string outPath = o.Get("out", "bc.bin");
        int h = o.Int("hidden", 256);
        var net = o.Has("init") ? PolicyNetwork.Load(o.Get("init", "")) : PolicyNetwork.CreateDefault(seed, h, h);
        Console.WriteLine($"Behaviour cloning: {net.ParameterCount:N0} parameters, {rounds} rounds x {gamesPerRound} games, {threads} threads");
        var adam = new Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Worker(net)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 77));
        var sw = Stopwatch.StartNew();

        for (int round = 0; round < rounds; round++)
        {
            // 1. Play heuristic games and record every decision with its seat's final result.
            var perGame = new List<DecisionSample>[gamesPerRound];
            ulong roundSeed = Rng.Mix(seed, (ulong)(1000 + round));
            Parallel.For(0, gamesPerRound, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(roundSeed, (ulong)gi);
                var grng = new Rng(gs);
                int n = RandomPlayers(grng);
                var list = new List<DecisionSample>(2048);
                var seats = new IPolicy[n];
                for (int p = 0; p < n; p++) seats[p] = new TeacherRecorder(PolicyFactory.Create(Opponents[grng.Next(Opponents.Length)]), list);
                var r = new GameRunner(new GameConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                foreach (var s in list) s.Return = r.Game.Winner == s.Seat ? 1f : 0f;
                perGame[gi] = list;
            });
            var data = perGame.SelectMany(x => x).ToList();

            // Held-out check before fitting this round's (unseen) games.
            var held = HeldOut(net, data, threads);
            Console.WriteLine($"           unseen games: agreement {held.agree * 100:0.0}%  value mse {held.mse:0.000} (always-mean baseline {held.baseline:0.000})");

            // 2. Fit: cross-entropy on the teacher's choice + squared error on the win/loss outcome.
            foreach (var w in workers) w.ResetStats();
            for (int ep = 0; ep < epochs; ep++)
            {
                Shuffle(data, rng);
                for (int b = 0; b < data.Count; b += batch)
                {
                    var mb = data.GetRange(b, Math.Min(batch, data.Count - b));
                    BatchGradients(net, workers, mb, (wk, s) =>
                    {
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        int best = 0;
                        for (int k = 0; k < n; k++) { wk.DLogits[k] = wk.Probs[k] - (k == s.Chosen ? 1f : 0f); if (wk.Probs[k] > wk.Probs[best]) best = k; }
                        float dv = valueCoef * (v - s.Return);
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, dv, wk.Act, wk.G);
                        if (ep == epochs - 1)
                        {
                            wk.Loss += -Math.Log(Math.Max(wk.Probs[s.Chosen], 1e-9f));
                            wk.ValueLoss += (v - s.Return) * (v - s.Return);
                            if (best == s.Chosen) wk.Correct++;
                            wk.Count++;
                        }
                    });
                    adam.Step(net, workers[0].G, lr, 1f / mb.Count);
                }
            }
            int cnt = workers.Sum(w => w.Count);
            Console.WriteLine($"round {round + 1,3}: {data.Count,7:N0} decisions  cross-entropy {workers.Sum(w => w.Loss) / cnt:0.000}  " +
                              $"agreement {workers.Sum(w => w.Correct) / cnt * 100:0.0}%  value mse {workers.Sum(w => w.ValueLoss) / cnt:0.000}  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
        }
        Console.WriteLine("Saved " + outPath);
        return 0;
    }

    static (double agree, double mse, double baseline) HeldOut(PolicyNetwork net, List<DecisionSample> data, int threads)
    {
        var sample = data.Where((_, i) => i % 5 == 0).ToList();
        double agree = 0, mse = 0, mean = sample.Average(s => s.Return), baseline = sample.Average(s => (s.Return - mean) * (s.Return - mean));
        var lockObj = new object();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, sample.Count), new ParallelOptions { MaxDegreeOfParallelism = threads }, range =>
        {
            var act = new PolicyNetwork.Activations(net); var probs = new float[net.Actions]; var phi = new float[net.Actions * net.K];
            double a = 0, m = 0;
            for (int i = range.Item1; i < range.Item2; i++)
            {
                var s = sample[i];
                s.ExpandPhi(phi);
                float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, s.Legal.Length, phi, probs, act);
                int best = 0; for (int k = 1; k < s.Legal.Length; k++) if (probs[k] > probs[best]) best = k;
                if (best == s.Chosen) a++;
                m += (v - s.Return) * (v - s.Return);
            }
            lock (lockObj) { agree += a; mse += m; }
        });
        return (agree / sample.Count, mse / sample.Count, baseline);
    }

    internal static void Shuffle<T>(List<T> list, Rng rng)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }

    // ------------------------------------------------------------------ PPO

    public static int Ppo(Options o)
    {
        int iters = o.Int("iters", 200), games = o.Int("games", 256), epochs = o.Int("epochs", 3);
        int batch = o.Int("batch", 1024), threads = o.Int("threads", Environment.ProcessorCount);
        int evalEvery = o.Int("eval-every", 10), evalGames = o.Int("eval-games", 2000);
        float lr = F(o, "lr", 0.0002f), clip = F(o, "clip", 0.2f), entCoef = F(o, "entropy", 0.003f), vCoef = F(o, "value-coef", 0.5f);
        float lambda = F(o, "lambda", 0.95f), maxNorm = F(o, "max-grad-norm", 1.0f);
        ulong seed = o.ULong("seed", 2);
        string outPath = o.Get("out", "ppo.bin");
        var net = PolicyNetwork.Load(o.Get("init", "bc.bin"));
        var adam = new Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Worker(net)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 99));
        var sw = Stopwatch.StartNew();
        double bestScore = double.NegativeInfinity;
        string log = o.Get("log", "");
        Console.WriteLine($"PPO from {o.Get("init", "bc.bin")}: {iters} iterations x {games} games, lr {lr}, {threads} threads");

        for (int it = 1; it <= iters; it++)
        {
            // 1. Roll out: one sampling network seat per game against heuristic opponents.
            var perGame = new List<DecisionSample>[games];
            var won = new bool[games];
            ulong itSeed = Rng.Mix(seed, (ulong)(100000 + it));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(itSeed, (ulong)gi);
                var grng = new Rng(gs);
                int n = RandomPlayers(grng);
                int agent = grng.Next(n);
                var list = new List<DecisionSample>(512);
                var seats = new IPolicy[n];
                for (int p = 0; p < n; p++)
                    seats[p] = p == agent ? new NeuralPolicy(net, sample: true) { Recorder = list } : PolicyFactory.Create(Opponents[grng.Next(Opponents.Length)]);
                var r = new GameRunner(new GameConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
                r.RunToEnd();
                float reward = r.Game.Winner == agent ? 1f : 0f;
                won[gi] = r.Game.Winner == agent;
                // GAE with gamma = 1 and a single terminal reward.
                float adv = 0;
                for (int t = list.Count - 1; t >= 0; t--)
                {
                    float next = t == list.Count - 1 ? reward : list[t + 1].Value;
                    float delta = next - list[t].Value;
                    adv = delta + lambda * adv;
                    list[t].Advantage = adv;
                    list[t].Return = adv + list[t].Value;
                }
                perGame[gi] = list;
            });
            var data = perGame.SelectMany(x => x).ToList();
            double mean = data.Average(s => s.Advantage);
            double std = Math.Sqrt(data.Average(s => (s.Advantage - mean) * (s.Advantage - mean))) + 1e-8;
            foreach (var s in data) s.Advantage = (float)((s.Advantage - mean) / std);

            // 2. Update with the clipped PPO objective.
            foreach (var w in workers) w.ResetStats();
            for (int ep = 0; ep < epochs; ep++)
            {
                Shuffle(data, rng);
                for (int b = 0; b < data.Count; b += batch)
                {
                    var mb = data.GetRange(b, Math.Min(batch, data.Count - b));
                    bool last = ep == epochs - 1;
                    BatchGradients(net, workers, mb, (wk, s) =>
                    {
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        float p = Math.Max(wk.Probs[s.Chosen], 1e-12f);
                        float ratio = MathF.Exp(MathF.Log(p) - s.LogProb);
                        float a = s.Advantage;
                        bool clipped = (a > 0 && ratio > 1 + clip) || (a < 0 && ratio < 1 - clip);
                        float dLogp = clipped ? 0f : -ratio * a;          // d(-min(r A, clip(r) A)) / d log p
                        float h = 0;
                        for (int k = 0; k < n; k++) { float q = Math.Max(wk.Probs[k], 1e-12f); h -= q * MathF.Log(q); }
                        for (int k = 0; k < n; k++)
                        {
                            float q = Math.Max(wk.Probs[k], 1e-12f);
                            float d = dLogp * ((k == s.Chosen ? 1f : 0f) - wk.Probs[k]);
                            d += entCoef * q * (MathF.Log(q) + h);       // gradient of -entCoef * H
                            wk.DLogits[k] = d;
                        }
                        float dv = vCoef * (v - s.Return);
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, dv, wk.Act, wk.G);
                        if (last)
                        {
                            wk.PolicyLoss += -Math.Min(ratio * a, Math.Clamp(ratio, 1 - clip, 1 + clip) * a);
                            wk.ValueLoss += (v - s.Return) * (v - s.Return);
                            wk.Entropy += h;
                            if (clipped) wk.ClipFrac++;
                            wk.Count++;
                        }
                    });
                    float scale = 1f / mb.Count;
                    float norm = GradNorm(workers[0].G, scale);
                    if (norm > maxNorm) scale *= maxNorm / norm;
                    adam.Step(net, workers[0].G, lr, scale);
                }
            }
            int cnt = Math.Max(1, workers.Sum(w => w.Count));
            string line = $"iter {it,4}: train win {won.Count(x => x) * 100.0 / games:0.0}%  decisions {data.Count,6:N0}  " +
                          $"entropy {workers.Sum(w => w.Entropy) / cnt:0.000}  value mse {workers.Sum(w => w.ValueLoss) / cnt:0.000}  " +
                          $"clipped {workers.Sum(w => w.ClipFrac) / cnt * 100:0.0}%  [{sw.Elapsed.TotalSeconds:0}s]";
            Console.WriteLine(line);
            if (log.Length > 0) File.AppendAllText(log, line + "\n");
            net.Save(outPath);

            if (evalEvery > 0 && it % evalEvery == 0)
            {
                var ev = Evaluate(net, evalGames, Rng.Mix(seed, 5555), threads);
                string evl = $"  eval ({evalGames} games, greedy): {ev.Text}";
                Console.WriteLine(evl);
                if (log.Length > 0) File.AppendAllText(log, evl + "\n");
                if (ev.Score > bestScore)
                {
                    bestScore = ev.Score;
                    string best = Path.ChangeExtension(outPath, null) + "_best.bin";
                    net.Save(best);
                    Console.WriteLine("  new best -> " + best);
                }
            }
        }
        return 0;
    }

    internal static float F(Options o, string k, float def) => float.Parse(o.Get(k, def.ToString(System.Globalization.CultureInfo.InvariantCulture)), System.Globalization.CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ evaluation

    public sealed record EvalResult(double Score, string Text);

    /// <summary>
    /// Greedy network in one random seat vs heuristic opponents, for player counts 3-6. Score = mean of
    /// (win rate / fair share) over player counts, so 1.0 means "as good as an average seat".
    /// </summary>
    public static EvalResult Evaluate(PolicyNetwork? net, int games, ulong seed, int threads, string? candidate = null)
    {
        var wins = new int[7]; var played = new int[7];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
        {
            ulong gs = Rng.Mix(seed, (ulong)gi);
            var grng = new Rng(Rng.Mix(gs, 1));
            int n = 3 + gi % 4;
            int agent = grng.Next(n);
            var seats = new IPolicy[n];
            for (int p = 0; p < n; p++)
                seats[p] = p == agent ? (candidate != null ? PolicyFactory.Create(candidate) : new NeuralPolicy(net!)) : PolicyFactory.Create(Opponents[grng.Next(Opponents.Length)]);
            var r = new GameRunner(new GameConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false };
            r.RunToEnd();
            Interlocked.Increment(ref played[n]);
            if (r.Game.Winner == agent) Interlocked.Increment(ref wins[n]);
        });
        double score = 0; var parts = new List<string>();
        for (int n = 3; n <= 6; n++)
        {
            double wr = played[n] == 0 ? 0 : (double)wins[n] / played[n];
            score += wr * n / 4.0;
            parts.Add($"{n}p {wr * 100:0.0}% (fair {100.0 / n:0.0}%)");
        }
        return new EvalResult(score, $"{string.Join("  ", parts)}  ratio {score:0.00}");
    }

    /// <summary>`catan nn-eval`: compare policies in the same seats, games and opponents.</summary>
    public static int Eval(Options o)
    {
        int games = o.Int("games", 4000), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 424242);
        foreach (var spec in o.Get("policies", "balanced,development,expansionist").Split(','))
        {
            var ev = spec.StartsWith("nn:", StringComparison.OrdinalIgnoreCase)
                ? Evaluate(NeuralPolicy.LoadShared(spec.Substring(3)), games, seed, threads)
                : Evaluate(null, games, seed, threads, spec);
            Console.WriteLine($"{spec,-28} {ev.Text}");
        }
        return 0;
    }
}
