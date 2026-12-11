using System.Diagnostics;
using Catan.Training;
using CatanOutbreak;
using Rng = Catan.Core.Rng;

namespace Catan.Cli;

/// <summary>
/// Training and evaluation of the CATAN + Outbreak network (CDecision inputs, the shared PolicyNetwork and optimiser).
/// One network plays every tendency: the tendency is an input.
/// </summary>
public static class CombinedTrainer
{
    static int[] Counts(Options o, string def)
    {
        var s = o.Get("players", def);
        if (s.Contains('-')) { var p = s.Split('-'); int a = int.Parse(p[0]), b = int.Parse(p[1]); return Enumerable.Range(a, b - a + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    /// <summary>A tendency AI that records a share of its decisions as training samples (network inputs + its choice).</summary>
    sealed class Teacher : ICombinedPolicy
    {
        readonly CombinedHeuristic _inner; readonly List<DecisionSample> _out; readonly CDecision _d = new();
        readonly double _share; Rng _rng; int _seat;
        public Teacher(int tendency, double share, List<DecisionSample> output, bool advisors)
        {
            _d.UseAdvisors = advisors;
            _inner = new CombinedHeuristic(Tendency.Preset(Tendency.Names[tendency])); _out = output; _share = share;
            _d.TendencyIndex = tendency;
        }
        public string Name => _inner.Name;
        public void Reset(int seat, int players, ulong seed)
        {
            _seat = seat; _inner.Reset(seat, players, seed); _d.Reset(seat, players, seed); _rng = new Rng(Rng.Mix(seed, 0x7EAC));
        }
        public CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            bool proposal = a.Kind == CKind.Catan && a.C.Type == Catan.Core.ActionType.ProposeTrade;
            if ((legal.Count > 1 || proposal) && _rng.NextDouble() < _share)
            {
                _d.Build(obs, legal, proposal || obs.Stage == CStage.Catan);
                int k = _d.IndexOf(a);
                if (k >= 0 && _d.LegalCount > 1) _out.Add(_d.Sample(k, _seat));
            }
            return a;
        }
    }

    static CombinedConfig Config(int n, ulong seed) => new() { Players = n, Seed = seed, RecordEvents = false };

    /// <summary>combined-train-bc: imitate the four tendency AIs at mixed tables (fresh games every round).</summary>
    public static int BehaviourCloning(Options o)
    {
        int rounds = o.Int("rounds", 10), games = o.Int("games", 200), epochs = o.Int("epochs", 2), batch = o.Int("batch", 512);
        int threads = o.Int("threads", Environment.ProcessorCount), hidden = o.Int("hidden", 256);
        float lr = Trainer.F(o, "lr", 0.001f);
        double share = double.Parse(o.Get("record", "0.25"), System.Globalization.CultureInfo.InvariantCulture);
        ulong seed = o.ULong("seed", 1);
        string outPath = o.Get("out", "combined_bc.bin"), log = o.Get("log", "");
        bool advisors = o.Int("advisors", 1) != 0;
        var counts = Counts(o, "3-6");
        var net = o.Has("init") ? NeuralCombinedPolicy.Load(o.Get("init", "")) : NeuralCombinedPolicy.NewNetwork(seed, hidden);
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, CDecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 7));
        var sw = Stopwatch.StartNew();
        void Log(string s) { Console.WriteLine(s); if (log.Length > 0) File.AppendAllText(log, s + "\n"); }
        Log($"Combined BC: {rounds} rounds x {games} games (players {string.Join(",", counts)}, mixed tendencies), recording {share:P0} of decisions, " +
            $"{epochs} epochs, lr {lr}, hidden {hidden}, advisor votes {(advisors ? "on" : "off")}, inputs {CDecision.Size}, actions {CDecision.Count}, action features {CDecision.K}");
        for (int round = 1; round <= rounds; round++)
        {
            var perGame = new List<DecisionSample>[games];
            var winners = new int[games];
            ulong rs = Rng.Mix(seed, (ulong)(1000 + round));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(rs, (ulong)gi);
                var grng = new Rng(gs);
                int n = counts[grng.Next(counts.Length)];
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(256)).ToArray();
                var seats = Enumerable.Range(0, n).Select(p => (ICombinedPolicy)new Teacher(grng.Next(4), share, lists[p], advisors)).ToArray();
                var r = new CombinedRunner(Config(n, gs), seats);
                r.RunToEnd();
                winners[gi] = r.Game.Winner;
                for (int p = 0; p < n; p++) foreach (var s in lists[p]) s.Return = r.Game.Winner == p ? 1 : 0;
                perGame[gi] = lists.SelectMany(x => x).ToList();
            });
            // Held-out data = whole games (every 10th game).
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
            var h = HeldOut(net, test, threads);
            Log($"round {round,3}: {train.Count + test.Count,7:N0} decisions, winner {winners.Count(w => w >= 0) * 100.0 / games:0}% of games, " +
                $"held-out agreement {h.Agree * 100:0.0}% (advisor of own tendency {h.Advisor * 100:0.0}%), value mse {h.Mse:0.000} (constant {h.Base:0.000})  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
        }
        return 0;
    }

    record HeldOutResult(double Agree, double Advisor, double Mse, double Base);

    /// <summary>Agreement with the teacher on held-out games; "Advisor" = how often the teacher's choice is the
    /// tendency advisor's vote feature (an upper reference: the network sees that vote).</summary>
    static HeldOutResult HeldOut(PolicyNetwork net, List<DecisionSample> data, int threads)
    {
        double agree = 0, adv = 0, mse = 0, mean = data.Count == 0 ? 0 : data.Average(s => s.Return), bse = 0; object lk = new();
        Parallel.For(0, threads, w =>
        {
            var act = new PolicyNetwork.Activations(net); var probs = new float[CDecision.MaxLegal]; var phi = new float[CDecision.MaxLegal * CDecision.K];
            double a = 0, ad = 0, m = 0, b = 0;
            for (int i = w; i < data.Count; i += threads)
            {
                var s = data[i];
                s.ExpandPhi(phi, CDecision.K);
                float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, s.Legal.Length, phi, probs, act);
                int best = 0; for (int k = 1; k < s.Legal.Length; k++) if (probs[k] > probs[best]) best = k;
                if (best == s.Chosen) a++;
                int t = 0; for (int i2 = 0; i2 < s.Idx.Length; i2++) { int j = s.Idx[i2] - (CDecision.CatanSize + CDecision.OutSize + 2); if (j >= 0 && j < 4) t = j; }
                if (phi[s.Chosen * CDecision.K + CDecision.KC + CDecision.KO + t] != 0) ad++;
                m += (v - s.Return) * (v - s.Return); b += (mean - s.Return) * (mean - s.Return);
            }
            lock (lk) { agree += a; adv += ad; mse += m; bse += b; }
        });
        double c = Math.Max(1, data.Count);
        return new HeldOutResult(agree / c, adv / c, mse / c, bse / c);
    }

    /// <summary>
    /// combined-train-ppo: self-play reinforcement learning from a BC network. Every seat is the sampling network with
    /// a random tendency input; reward 1 for winning the game, 0 otherwise (collective defeat is 0 for everyone).
    /// </summary>
    public static int Ppo(Options o)
    {
        int iters = o.Int("iters", 50), games = o.Int("games", 64), epochs = o.Int("epochs", 3), batch = o.Int("batch", 1024);
        int threads = o.Int("threads", Environment.ProcessorCount), evalEvery = o.Int("eval-every", 10), evalGames = o.Int("eval-games", 400);
        float lr = Trainer.F(o, "lr", 0.0001f), clip = Trainer.F(o, "clip", 0.2f), entCoef = Trainer.F(o, "entropy", 0.003f);
        float vCoef = Trainer.F(o, "value-coef", 0.5f), lambda = Trainer.F(o, "lambda", 0.95f), maxNorm = Trainer.F(o, "max-grad-norm", 1.0f);
        ulong seed = o.ULong("seed", 2);
        string init = o.Get("init", "combined_bc.bin"), outPath = o.Get("out", "combined_ppo.bin"), log = o.Get("log", "");
        var counts = Counts(o, "3-6");
        var net = NeuralCombinedPolicy.Load(init);
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, CDecision.MaxLegal)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 99));
        var sw = Stopwatch.StartNew();
        double best = double.NegativeInfinity;
        void Log(string s) { Console.WriteLine(s); if (log.Length > 0) File.AppendAllText(log, s + "\n"); }
        Log($"Combined PPO from {init}: {iters} x {games} self-play games, lr {lr}, entropy {entCoef}");
        for (int it = 1; it <= iters; it++)
        {
            var perGame = new List<DecisionSample>[games];
            var winners = new int[games];
            ulong itSeed = Rng.Mix(seed, (ulong)(100000 + it));
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(itSeed, (ulong)gi);
                var grng = new Rng(gs);
                int n = counts[grng.Next(counts.Length)];
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(512)).ToArray();
                var seats = Enumerable.Range(0, n).Select(p => (ICombinedPolicy)new NeuralCombinedPolicy(net, Tendency.Names[grng.Next(4)], sample: true) { Recorder = lists[p] }).ToArray();
                var r = new CombinedRunner(Config(n, gs), seats);
                r.RunToEnd();
                winners[gi] = r.Game.Winner;
                for (int p = 0; p < n; p++)
                {
                    var list = lists[p];
                    float reward = r.Game.Winner == p ? 1f : 0f, adv = 0;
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
            Log($"iter {it,4}: games with a winner {winners.Count(w => w >= 0) * 100.0 / games:0}%  decisions {data.Count,7:N0}  entropy {workers.Sum(w => w.Entropy) / cnt:0.000}  " +
                $"value mse {workers.Sum(w => w.ValueLoss) / cnt:0.000}  clipped {workers.Sum(w => w.ClipFrac) / cnt * 100:0.0}%  [{sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
            if (evalEvery > 0 && it % evalEvery == 0)
            {
                // Model selection on its own seeds (never the final evaluation's): one network seat at heuristic tables.
                var e = Evaluate(net, evalGames, Rng.Mix(seed, 5555), counts, threads);
                double score = e.Where(x => x.Label.StartsWith("nn")).Average(x => x.Share);
                Log($"  selection eval ({evalGames} games per tendency): network seat share of fair {score:0.000}");
                if (score > best) { best = score; string bp = Path.ChangeExtension(outPath, null) + "_best.bin"; net.Save(bp); Log("  new best -> " + bp); }
            }
        }
        return 0;
    }

    public record SeatResult(string Label, int Games, double Win, double Fair, double Share, double ShareSe, double Defeat, double Vp, double Lost, double Knights);

    /// <summary>
    /// One candidate seat per game at a table of tendency AIs (tendencies drawn from the seed). For each tendency t,
    /// the same games are played twice: the candidate seat played by the t AI ("heuristic t") and by the network
    /// with tendency input t ("nn t"). Share = candidate wins / fair share (1/players); se from the per-game values.
    /// </summary>
    public static List<SeatResult> Evaluate(PolicyNetwork net, int games, ulong seed, int[] counts, int threads, bool advisors = true)
    {
        var results = new List<SeatResult>();
        for (int t = 0; t < 4; t++)
            foreach (bool useNet in new[] { false, true })
            {
                var win = new double[games]; var fair = new double[games]; var def = new bool[games]; var vp = new double[games]; var lost = new double[games]; var kn = new double[games];
                Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
                {
                    ulong gs = Rng.Mix(seed, (ulong)(t * 1000003 + gi));
                    var grng = new Rng(gs);
                    int n = counts[gi % counts.Length], cand = grng.Next(n);
                    var seats = new ICombinedPolicy[n];
                    for (int p = 0; p < n; p++)
                    {
                        int tp = grng.Next(4);
                        seats[p] = p != cand ? new CombinedHeuristic(Tendency.Preset(Tendency.Names[tp]))
                                 : useNet ? new NeuralCombinedPolicy(net, Tendency.Names[t], advisors: advisors) : new CombinedHeuristic(Tendency.Preset(Tendency.Names[t]));
                    }
                    var r = new CombinedRunner(Config(n, gs), seats);
                    r.RunToEnd();
                    var g = r.Game;
                    win[gi] = g.Winner == cand ? 1 : 0; fair[gi] = 1.0 / n; def[gi] = g.CollectiveDefeat;
                    vp[gi] = g.Catan.TotalVictoryPoints(cand); lost[gi] = g.Catan.Stats[cand].ResourcesLostToInfection; kn[gi] = g.MedicalKnightsBy[cand];
                });
                double w = win.Average(), f = fair.Average();
                var ratio = win.Select((x, i) => x / fair[i] / games).ToArray();
                double share = ratio.Sum(), m = share;
                double se = Math.Sqrt(win.Select((x, i) => Math.Pow(x / fair[i] - m, 2)).Sum() / (games - 1) / games);
                results.Add(new SeatResult((useNet ? "nn " : "heuristic ") + Tendency.Names[t], games, w, f, share, se, def.Count(x => x) / (double)games, vp.Average(), lost.Average(), kn.Average()));
            }
        return results;
    }

    /// <summary>Whole tables: every seat the network (with the seat's drawn tendency) vs every seat the AIs.</summary>
    static (double winner, double defeat, double truncated, double vp, double lost) WholeTable(PolicyNetwork? net, int games, ulong seed, int[] counts, int threads, bool advisors)
    {
        var res = new int[games]; var vp = new double[games]; var lost = new double[games];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
        {
            ulong gs = Rng.Mix(seed, (ulong)(77_000_000 + gi));
            var grng = new Rng(gs);
            int n = counts[gi % counts.Length];
            var seats = new ICombinedPolicy[n];
            for (int p = 0; p < n; p++)
            {
                string t = Tendency.Names[grng.Next(4)];
                seats[p] = net != null ? new NeuralCombinedPolicy(net, t, advisors: advisors) : new CombinedHeuristic(Tendency.Preset(t));
            }
            var r = new CombinedRunner(Config(n, gs), seats);
            r.RunToEnd();
            var g = r.Game;
            res[gi] = g.Winner >= 0 ? 0 : g.CollectiveDefeat ? 1 : 2;
            vp[gi] = Enumerable.Range(0, n).Average(p => g.Catan.TotalVictoryPoints(p));
            lost[gi] = Enumerable.Range(0, n).Average(p => g.Catan.Stats[p].ResourcesLostToInfection);
        });
        return (res.Count(x => x == 0) / (double)games, res.Count(x => x == 1) / (double)games, res.Count(x => x == 2) / (double)games, vp.Average(), lost.Average());
    }

    /// <summary>combined-nn-eval --net file [--games N] [--seed S] [--players 3-6] [--whole M]</summary>
    public static int Eval(Options o)
    {
        int games = o.Int("games", 1000), whole = o.Int("whole", 0), threads = o.Int("threads", Environment.ProcessorCount);
        ulong seed = o.ULong("seed", 20261218);
        var counts = Counts(o, "3-6");
        string path = o.Get("net", "combined_nn.bin");
        bool advisors = o.Int("advisors", 1) != 0;
        var net = NeuralCombinedPolicy.Load(path);
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"Combined network evaluation: {path}{(advisors ? "" : " (no advisor votes)")}, {games} games per row, seed {seed}, players {string.Join(",", counts)} (rules v2 defaults)");
        Console.WriteLine("One candidate seat per game; the other seats are tendency AIs drawn from the seed; heuristic and network rows of a tendency use the same games.");
        Console.WriteLine($"  {"candidate",-26} {"win",6} {"fair",6} {"share of fair",17} {"defeat",7} {"VP",5} {"lost",6} {"med.K",6}");
        foreach (var r in Evaluate(net, games, seed, counts, threads, advisors))
            Console.WriteLine($"  {r.Label,-26} {r.Win * 100,5:0.0}% {r.Fair * 100,5:0.0}% {r.Share,8:0.000} +/- {r.ShareSe:0.000} {r.Defeat * 100,6:0.0}% {r.Vp,5:0.00} {r.Lost,6:0.00} {r.Knights,6:0.00}");
        if (whole > 0)
        {
            Console.WriteLine($"Whole tables ({whole} games each, same seeds): every seat the AIs vs every seat the network");
            foreach (bool useNet in new[] { false, true })
            {
                var w = WholeTable(useNet ? net : null, whole, seed, counts, threads, advisors);
                Console.WriteLine($"  {(useNet ? "network" : "tendency AIs"),-14} winner {w.winner * 100:0.0}%  collective defeat {w.defeat * 100:0.0}%  truncated {w.truncated * 100:0.0}%  mean VP {w.vp:0.00}  lost to infection {w.lost:0.00}");
            }
        }
        Console.WriteLine($"[{sw.Elapsed.TotalSeconds:0}s]");
        return 0;
    }
}
