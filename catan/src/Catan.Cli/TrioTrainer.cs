using System.Diagnostics;
using System.Globalization;
using System.Text;
using Catan.Training;
using CatanOutbreak;
using Trio;
using Rng = Catan.Core.Rng;

namespace Catan.Cli;

/// <summary>
/// Training and evaluation of the trio network (docs/trio/NETWORK.md): behaviour cloning from the trio tendency AIs at
/// mixed tables (trio-train-bc) and paired-seed match evaluation (trio-nn-eval). Self-contained (its own optimiser
/// and batch helpers), and every parallel loop is capped at --threads.
/// </summary>
public static class TrioTrainer
{
    static readonly string[] Names = Tendency.Names;   // altruistic, self-interested, pragmatic, opportunistic

    static int[] Range(string s)
    {
        if (s.Contains('-')) { var p = s.Split('-'); int a = int.Parse(p[0]), b = int.Parse(p[1]); return Enumerable.Range(a, b - a + 1).ToArray(); }
        return s.Split(',').Select(int.Parse).ToArray();
    }

    static float F(Options o, string k, float def) => float.Parse(o.Get(k, def.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
    static double D(Options o, string k, double def) => double.Parse(o.Get(k, def.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);

    static TrioConfig Config(Options o, int players, ulong seed)
    {
        var c = TrioCommands.Config(o, players, seed);
        // Leaders stay on (the default) unless --set names CradleLeaders. TrioConfig.Parse now keeps the default itself;
        // this line is kept as a guard.
        if (!o.Get("set", "").Contains("CradleLeaders", StringComparison.OrdinalIgnoreCase)) c.CradleLeaders = true;
        if (!o.Has("match")) c = c.WithMatchRules(3);   // the match rules are the default here
        c.RecordEvents = false;
        return c;
    }

    // ------------------------------------------------------------------ optimiser and batches (thread-capped)

    sealed class Worker
    {
        public readonly PolicyNetwork.Gradients G;
        public readonly PolicyNetwork.Activations Act;
        public readonly float[] Probs, DLogits, Phi;
        public Worker(PolicyNetwork net)
        {
            G = new PolicyNetwork.Gradients(net); Act = new PolicyNetwork.Activations(net);
            Probs = new float[TrioDecision.MaxLegal]; DLogits = new float[TrioDecision.MaxLegal]; Phi = new float[TrioDecision.MaxLegal * net.K];
        }
    }

    sealed class Adam
    {
        readonly float[][] _p, _m, _v;
        readonly int _threads;
        int _t; float _mBv, _vBv;
        const float B1 = 0.9f, B2 = 0.999f, Eps = 1e-8f;
        public Adam(PolicyNetwork n, int threads)
        {
            _p = n.Arrays; _threads = threads;
            _m = _p.Select(a => new float[a.Length]).ToArray();
            _v = _p.Select(a => new float[a.Length]).ToArray();
        }

        public void Step(PolicyNetwork net, PolicyNetwork.Gradients g, float lr, float scale)
        {
            _t++;
            float c1 = 1 - MathF.Pow(B1, _t), c2 = 1 - MathF.Pow(B2, _t);
            var grads = g.Arrays;
            Parallel.For(0, _p.Length, new ParallelOptions { MaxDegreeOfParallelism = _threads }, k =>
            {
                var p = _p[k]; var m = _m[k]; var v = _v[k]; var gr = grads[k];
                for (int i = 0; i < p.Length; i++)
                {
                    float x = gr[i] * scale;
                    m[i] = B1 * m[i] + (1 - B1) * x;
                    v[i] = B2 * v[i] + (1 - B2) * x * x;
                    p[i] -= lr * (m[i] / c1) / (MathF.Sqrt(v[i] / c2) + Eps);
                }
            });
            float gb = g.Bv * scale;
            _mBv = B1 * _mBv + (1 - B1) * gb; _vBv = B2 * _vBv + (1 - B2) * gb * gb;
            net.Bv -= lr * (_mBv / c1) / (MathF.Sqrt(_vBv / c2) + Eps);
        }
    }

    static void BatchGradients(Worker[] workers, List<DecisionSample> batch, Action<Worker, DecisionSample> perSample)
    {
        int t = workers.Length;
        Parallel.For(0, t, new ParallelOptions { MaxDegreeOfParallelism = t }, w =>
        {
            var wk = workers[w];
            wk.G.Clear();
            for (int i = w; i < batch.Count; i += t) perSample(wk, batch[i]);
        });
        for (int w = 1; w < t; w++) workers[0].G.Add(workers[w].G);
    }

    static void Shuffle<T>(List<T> list, Rng rng)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }

    // ------------------------------------------------------------------ behaviour cloning

    /// <summary>A trio tendency AI that records a share of its decisions (network inputs + its choice).</summary>
    sealed class Teacher : ITrioPolicy
    {
        readonly TrioHeuristic _inner; readonly List<DecisionSample> _out; readonly TrioDecision _d;
        readonly double _share, _trioShare; Rng _rng = null!; int _seat;
        public Teacher(int tendency, double share, double trioShare, List<DecisionSample> output, bool advisors)
        {
            _inner = TrioHeuristic.TryCreate(Names[tendency]); _out = output; _share = share; _trioShare = trioShare;
            _d = new TrioDecision { TendencyIndex = tendency, UseAdvisors = advisors };
        }
        public string Name => _inner.Name;
        public void Reset(int seat, int players, ulong seed)
        {
            _seat = seat; _inner.Reset(seat, players, seed); _d.Reset(seat, players, seed); _rng = new Rng(Rng.Mix(seed, 0x7EAC7));
        }
        public TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            bool proposal = a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == Catan.Core.ActionType.ProposeTrade;
            double share = obs.Stage == TStage.Combined ? _share : _trioShare;
            if ((legal.Count > 1 || proposal) && _rng.NextDouble() < share)
            {
                _d.Build(obs, legal, proposal || (obs.Stage == TStage.Combined && obs.Combined.Stage == CStage.Catan));
                int k = _d.IndexOf(a);
                if (k >= 0 && _d.LegalCount > 1) _out.Add(_d.Sample(k, _seat));
            }
            return a;
        }
    }

    /// <summary>Stage group of a sample (from its trio-block stage input): 0 CATAN, 1 Outbreak, 2 Cradle (cards and
    /// leaders), 3 science cure, 4 allocation.</summary>
    static int Group(DecisionSample s)
    {
        for (int i = s.Idx.Length - 1; i >= 0; i--)
        {
            int j = s.Idx[i] - TrioDecision.TOff;
            if (j >= 0 && j < TrioDecision.Stages) return j <= 1 ? j : j <= 5 ? 2 : j == 6 ? 3 : 4;
        }
        return 0;
    }
    static readonly string[] GroupNames = { "CATAN", "Outbreak", "Cradle", "cure", "allocation" };

    /// <summary>
    /// trio-train-bc [--match 3] [--players 3-6] [--rounds 8] [--games 200] [--record 0.25] [--record-trio 1]
    /// [--epochs 2] [--batch 512] [--lr 0.001] [--lr-end 0.001] [--hidden 256] [--threads 4] [--seed S] [--advisors 1] [--init f]
    /// [--out f] [--log f]: plays matches of the four trio tendency AIs (each seat's tendency drawn from the seed),
    /// records a share of their decisions (all Cradle, cure and allocation decisions by default) and trains the
    /// network to imitate them; the value head learns team survival (1 unless a collective defeat). Round r uses
    /// seed S + r - 1 (game g: Mix(S + r - 1, g)); every 10th game is held out.
    /// </summary>
    public static int BehaviourCloning(Options o)
    {
        int rounds = o.Int("rounds", 8), games = o.Int("games", 200), epochs = o.Int("epochs", 2), batch = o.Int("batch", 512);
        int threads = o.Int("threads", 4), hidden = o.Int("hidden", 256);
        float lr = F(o, "lr", 0.001f), lrEnd = F(o, "lr-end", lr), valueCoef = F(o, "value-coef", 0.5f);
        double share = D(o, "record", 0.25), trioShare = D(o, "record-trio", 1.0);
        ulong seed = o.ULong("seed", 2026121401);
        string outPath = o.Get("out", "trio_bc.bin"), log = o.Get("log", "");
        bool advisors = o.Int("advisors", 1) != 0;
        var counts = Range(o.Get("players", "3-6"));
        var net = o.Has("init") ? NeuralTrioPolicy.Load(o.Get("init", "")) : NeuralTrioPolicy.NewNetwork(seed, hidden);
        var adam = new Adam(net, threads);
        var workers = Enumerable.Range(0, threads).Select(_ => new Worker(net)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 7));
        var sw = Stopwatch.StartNew();
        void Log(string s) { Console.WriteLine(s); if (log.Length > 0) File.AppendAllText(log, s + "\n"); }
        var probe = Config(o, counts[0], seed);
        Log($"Trio BC: {rounds} rounds x {games} matches (players {string.Join(",", counts)}, CatanGames {probe.CatanGames}, DraftEvery {probe.DraftEvery}, leaders {probe.CradleLeaders}, mixed tendencies), " +
            $"recording {share:P0} of CATAN+Outbreak and {trioShare:P0} of Cradle/cure/allocation decisions, {epochs} epochs, lr {lr} to {lrEnd}, hidden {hidden}, threads {threads}, " +
            $"advisor votes {(advisors ? "on" : "off")}, inputs {TrioDecision.Size} (combined {TrioDecision.XSize}, Cradle {TrioDecision.DSize}, leaders {TrioDecision.LSize}, trio {TrioDecision.TSize}), actions {TrioDecision.Count} (Cradle from {TrioCodec.CradleBase}, leaders from {TrioCodec.LeaderBase}, cures from {TrioCodec.CureBase}, allocations from {TrioCodec.AllocBase}), action features {TrioDecision.K} ({TrioDecision.KX}+{TrioDecision.KD}+{TrioDecision.KT}), parameters {net.ParameterCount:N0}, seeds {seed}..{seed + (ulong)rounds - 1}");
        for (int round = 1; round <= rounds; round++)
        {
            var perGame = new List<DecisionSample>[games];
            var defeat = new bool[games];
            ulong rs = seed + (ulong)(round - 1);
            var tPlay = Stopwatch.StartNew();
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(rs, (ulong)gi);
                var grng = new Rng(Rng.Mix(gs, 0x5EA7));
                int n = counts[grng.Next(counts.Length)];
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(512)).ToArray();
                var seats = Enumerable.Range(0, n).Select(p => (ITrioPolicy)new Teacher(grng.Next(4), share, trioShare, lists[p], advisors)).ToArray();
                var r = new TrioRunner(Config(o, n, gs), seats);
                r.RunToEnd();
                defeat[gi] = r.Game.CollectiveDefeat;
                float survived = r.Game.CollectiveDefeat ? 0f : 1f;
                for (int p = 0; p < n; p++) foreach (var s in lists[p]) s.Return = survived;
                perGame[gi] = lists.SelectMany(x => x).ToList();
            });
            double playSecs = tPlay.Elapsed.TotalSeconds;
            var test = perGame.Where((_, i) => i % 10 == 0).SelectMany(x => x).ToList();
            var train = perGame.Where((_, i) => i % 10 != 0).SelectMany(x => x).ToList();
            perGame = null;
            var tTrain = Stopwatch.StartNew();
            float lrRound = rounds <= 1 ? lr : lr + (lrEnd - lr) * (round - 1) / (rounds - 1);   // linear from --lr to --lr-end
            for (int ep = 0; ep < epochs; ep++)
            {
                Shuffle(train, rng);
                for (int b = 0; b < train.Count; b += batch)
                {
                    var mb = train.GetRange(b, Math.Min(batch, train.Count - b));
                    BatchGradients(workers, mb, (wk, s) =>
                    {
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi, TrioDecision.K);
                        float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        for (int k = 0; k < n; k++) wk.DLogits[k] = wk.Probs[k] - (k == s.Chosen ? 1f : 0f);
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, valueCoef * (v - s.Return), wk.Act, wk.G);
                    });
                    adam.Step(net, workers[0].G, lrRound, 1f / mb.Count);
                }
            }
            var h = HeldOut(net, test, threads);
            Log($"round {round,3} (seed {rs}, lr {lrRound:0.00000}): {train.Count + test.Count,8:N0} decisions, collective defeat {defeat.Count(x => x) * 100.0 / games:0.0}%, " +
                $"held-out agreement {h.Agree * 100:0.0}% (own-tendency advisor {h.Advisor * 100:0.0}%) [{string.Join(", ", Enumerable.Range(0, 5).Where(g => h.N[g] > 0).Select(g => $"{GroupNames[g]} {h.ByGroup[g] * 100:0.0}% of {h.N[g]:N0}"))}], " +
                $"survival mse {h.Mse:0.000} (constant {h.Base:0.000})  [play {playSecs:0}s, train {tTrain.Elapsed.TotalSeconds:0}s, total {sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
        }
        Log($"saved {outPath}");
        return 0;
    }

    // ------------------------------------------------------------------ PPO (team survival, then the individual games)

    /// <summary>Match reward of seat p (owner goal, docs/trio/PPO.md): nothing after a collective defeat; otherwise
    /// <paramref name="survive"/> for the team survival, plus <paramref name="catan"/> x the seat's share of the CATAN
    /// wins and <paramref name="cradle"/> x its Cradle score relative to the best Cradle score.</summary>
    public static float MatchReward(TrioGame g, int p, float survive, float catan, float cradle)
    {
        if (g.CollectiveDefeat) return 0f;
        int wins = 0; for (int q = 0; q < g.N; q++) wins += g.CatanWins[q];
        int best = 1; for (int q = 0; q < g.N; q++) best = Math.Max(best, g.CradleScore(q).Total);
        return survive + catan * (wins > 0 ? (float)g.CatanWins[p] / wins : 0f) + cradle * (float)g.CradleScore(p).Total / best;
    }

    sealed class PpoEval { public double Defeat, NetReward, HeurReward, CatanShare, HeurCatanShare, Cradle, HeurCradle; }

    /// <summary>Selection evaluation on its own seeds. "all": the network in every seat (tendencies rotated as trio-batch
    /// rotates them) -> collective defeat. "one": the network in seat i mod n at a tendency-AI table, against the same seat
    /// of the all-tendency-AI table (paired seeds) -> its reward, CATAN win share and Cradle score.</summary>
    static PpoEval PpoEvaluate(Options o, PolicyNetwork net, bool advisors, int games, ulong seed, int[] counts, int threads, float survive, float catan, float cradle, PolicyNetwork? opponent = null)
    {
        var e = new PpoEval();
        var defeat = new double[games]; var netR = new double[games]; var heurR = new double[games];
        var netC = new double[games]; var heurC = new double[games]; var netK = new double[games]; var heurK = new double[games];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong gs = Rng.Mix(seed, (ulong)i);
            int n = counts[i % counts.Length], me = i % n;
            TrioGame Play(Func<int, ITrioPolicy> seat)
            {
                var r = new TrioRunner(Config(o, n, gs), Enumerable.Range(0, n).Select(seat).ToArray());
                r.RunToEnd(); return r.Game;
            }
            ITrioPolicy Heur(int p) => opponent != null ? new NeuralTrioPolicy(opponent, SeatTendency(i, p), false, null, advisors) : TrioHeuristic.TryCreate(SeatTendency(i, p));
            ITrioPolicy Net(int p) => new NeuralTrioPolicy(net, SeatTendency(i, p), false, null, advisors);
            var all = Play(Net);
            defeat[i] = all.CollectiveDefeat ? 1 : 0;
            var h = Play(Heur);
            var one = Play(p => p == me ? Net(p) : Heur(p));
            netR[i] = MatchReward(one, me, survive, catan, cradle); heurR[i] = MatchReward(h, me, survive, catan, cradle);
            int Wins(TrioGame g) { int w = 0; for (int q = 0; q < n; q++) w += g.CatanWins[q]; return w; }
            netC[i] = Wins(one) > 0 ? (double)one.CatanWins[me] / Wins(one) * n : 1; heurC[i] = Wins(h) > 0 ? (double)h.CatanWins[me] / Wins(h) * n : 1;
            netK[i] = one.CradleScore(me).Total; heurK[i] = h.CradleScore(me).Total;
        });
        e.Defeat = defeat.Average(); e.NetReward = netR.Average(); e.HeurReward = heurR.Average();
        e.CatanShare = netC.Average(); e.HeurCatanShare = heurC.Average(); e.Cradle = netK.Average(); e.HeurCradle = heurK.Average();
        return e;
    }

    /// <summary>
    /// trio-train-ppo --init f [--out f] [--iters 100] [--games 48] [--players 3-6] [--epochs 2] [--batch 2048] [--lr 0.00003]
    /// [--clip 0.2] [--entropy 0.002] [--value-coef 0.5] [--lambda 0.95] [--threads 12] [--seed S] [--advisors 0]
    /// [--survive 0.5] [--catan 0.25] [--cradle 0.25] [--heuristic-share 0.25] [--eval-every 10] [--eval-games 200]
    /// [--eval-seed S2] [--log f]: self-play PPO under the match rules (current default version). Each seat is the network
    /// (sampling, tendency input drawn) or, with probability --heuristic-share, a trio tendency AI (not trained on; at
    /// least one network seat). Reward at the end of the match (<see cref="MatchReward"/>), GAE without discount.
    /// Every --eval-every iterations a selection evaluation on --eval-seed; the best by (1 - defeat) + (reward of one
    /// network seat - reward of the tendency AI in that seat) is kept as &lt;out&gt;_best.bin.
    /// </summary>
    public static int Ppo(Options o)
    {
        int iters = o.Int("iters", 100), games = o.Int("games", 48), epochs = o.Int("epochs", 2), batch = o.Int("batch", 2048);
        int threads = o.Int("threads", Math.Max(1, Environment.ProcessorCount - 2)), evalEvery = o.Int("eval-every", 10), evalGames = o.Int("eval-games", 200);
        float lr = F(o, "lr", 0.00003f), clip = F(o, "clip", 0.2f), entCoef = F(o, "entropy", 0.002f), vCoef = F(o, "value-coef", 0.5f);
        float lambda = F(o, "lambda", 0.95f), maxNorm = F(o, "max-grad-norm", 1.0f);
        float survive = F(o, "survive", 0.5f), catan = F(o, "catan", 0.25f), cradle = F(o, "cradle", 0.25f);
        double heurShare = D(o, "heuristic-share", 0.25);
        bool advisors = o.Int("advisors", 0) != 0;
        ulong seed = o.ULong("seed", 2026121801), evalSeed = o.ULong("eval-seed", 2026121802);
        string init = o.Get("init", ""), outPath = o.Get("out", "nets/skill/trio_ppo.bin"), log = o.Get("log", "");
        // League: frozen earlier networks play some seats (not trained on), so the network learns to compete with them.
        var pool = o.Get("pool", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(NeuralTrioPolicy.Load).ToArray();
        double poolShare = pool.Length > 0 ? D(o, "pool-share", 0.35) : 0;
        var evalOpp = o.Has("eval-opponent") ? NeuralTrioPolicy.Load(o.Get("eval-opponent", "")) : null;
        var counts = Range(o.Get("players", "3-6"));
        var net = NeuralTrioPolicy.Load(init);
        var adam = new Adam(net, threads);
        var workers = Enumerable.Range(0, threads).Select(_ => new Worker(net)).ToArray();
        var rng = new Rng(Rng.Mix(seed, 99));
        var sw = Stopwatch.StartNew();
        double best = double.NegativeInfinity;
        void Log(string m) { Console.WriteLine(m); if (log.Length > 0) File.AppendAllText(log, m + "\n"); }
        var probe = Config(o, counts[0], seed);
        Log($"Trio PPO from {init}: {iters} x {games} matches (players {string.Join(",", counts)}, match rules v{probe.MatchRules}, leaders {probe.CradleLeaders}), " +
            $"reward survive {survive} + CATAN-win share x {catan} + Cradle score / best x {cradle}, tendency-AI seats {heurShare:P0}, lr {lr}, clip {clip}, entropy {entCoef}, " +
            $"epochs {epochs}, batch {batch}, advisor votes {(advisors ? "on" : "off")}, threads {threads}, seed {seed}, selection seed {evalSeed}" +
            (pool.Length > 0 ? $", pool {o.Get("pool", "")} in {poolShare:P0} of seats" : "") + (evalOpp != null ? $", selection opponent {o.Get("eval-opponent", "")}" : ""));
        void Select(int it)
        {
            var e = PpoEvaluate(o, net, advisors, evalGames, evalSeed, counts, threads, survive, catan, cradle, evalOpp);
            double score = (1 - e.Defeat) + (e.NetReward - e.HeurReward);
            Log($"  selection (iter {it}, {evalGames} matches): all-network defeat {e.Defeat * 100:0.0}% | one network seat: reward {e.NetReward:0.000} vs {(evalOpp != null ? "opponent network" : "tendency AI")} {e.HeurReward:0.000}, " +
                $"CATAN wins {e.CatanShare:0.00}x fair vs {e.HeurCatanShare:0.00}x, Cradle score {e.Cradle:0.0} vs {e.HeurCradle:0.0} | score {score:0.000}  [{sw.Elapsed.TotalSeconds:0}s]");
            if (score > best) { best = score; string bp = Path.ChangeExtension(outPath, null) + "_best.bin"; net.Save(bp); Log("  new best -> " + bp); }
        }
        if (evalEvery > 0) Select(0);
        for (int it = 1; it <= iters; it++)
        {
            var perGame = new List<DecisionSample>[games];
            var defeat = new bool[games]; var meanR = new double[games];
            ulong itSeed = Rng.Mix(seed, (ulong)(100000 + it));
            var tPlay = Stopwatch.StartNew();
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, gi =>
            {
                ulong gs = Rng.Mix(itSeed, (ulong)gi);
                var grng = new Rng(Rng.Mix(gs, 0x9907));
                int n = counts[grng.Next(counts.Length)];
                // seat kind: 0 the network (trained on), 1 a tendency AI, 2 a pool network (frozen)
                var kind = Enumerable.Range(0, n).Select(_ => { double u = grng.NextDouble(); return u < heurShare ? 1 : u < heurShare + poolShare ? 2 : 0; }).ToArray();
                if (kind.All(x => x != 0)) kind[grng.Next(n)] = 0;
                var heur = kind.Select(k => k != 0).ToArray();
                var lists = Enumerable.Range(0, n).Select(_ => new List<DecisionSample>(1024)).ToArray();
                var seats = Enumerable.Range(0, n).Select(p => kind[p] == 1
                    ? (ITrioPolicy)TrioHeuristic.TryCreate(Names[grng.Next(4)])
                    : kind[p] == 2 ? new NeuralTrioPolicy(pool[grng.Next(pool.Length)], Names[grng.Next(4)], true, null, advisors)
                    : new NeuralTrioPolicy(net, Names[grng.Next(4)], true, null, advisors) { Recorder = lists[p] }).ToArray();
                var r = new TrioRunner(Config(o, n, gs), seats);
                r.RunToEnd();
                defeat[gi] = r.Game.CollectiveDefeat;
                double rs = 0; int cnt = 0;
                for (int p = 0; p < n; p++)
                {
                    if (heur[p]) continue;
                    var list = lists[p];
                    float reward = MatchReward(r.Game, p, survive, catan, cradle), adv = 0;
                    rs += reward; cnt++;
                    for (int t = list.Count - 1; t >= 0; t--)
                    {
                        float next = t == list.Count - 1 ? reward : list[t + 1].Value;
                        adv = next - list[t].Value + lambda * adv;
                        list[t].Advantage = adv; list[t].Return = adv + list[t].Value;
                    }
                }
                meanR[gi] = cnt > 0 ? rs / cnt : 0;
                perGame[gi] = lists.SelectMany(x => x).ToList();
            });
            double playSecs = tPlay.Elapsed.TotalSeconds;
            var data = perGame.SelectMany(x => x).ToList();
            perGame = null;
            double mean = data.Average(x => x.Advantage);
            double std = Math.Sqrt(data.Average(x => (x.Advantage - mean) * (x.Advantage - mean))) + 1e-8;
            foreach (var x in data) x.Advantage = (float)((x.Advantage - mean) / std);
            double ent = 0, vl = 0, cf = 0; long count = 0; object lk = new();
            var tTrain = Stopwatch.StartNew();
            for (int ep = 0; ep < epochs; ep++)
            {
                Shuffle(data, rng);
                bool last = ep == epochs - 1;
                for (int b = 0; b < data.Count; b += batch)
                {
                    var mb = data.GetRange(b, Math.Min(batch, data.Count - b));
                    BatchGradients(workers, mb, (wk, x) =>
                    {
                        int n = x.Legal.Length;
                        x.ExpandPhi(wk.Phi, TrioDecision.K);
                        float v = net.Forward(x.Idx, x.Val, x.Idx.Length, x.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        float pr = Math.Max(wk.Probs[x.Chosen], 1e-12f);
                        float ratio = MathF.Exp(MathF.Log(pr) - x.LogProb), a = x.Advantage;
                        bool clipped = (a > 0 && ratio > 1 + clip) || (a < 0 && ratio < 1 - clip);
                        float dLogp = clipped ? 0f : -ratio * a, h = 0;
                        for (int k = 0; k < n; k++) { float q = Math.Max(wk.Probs[k], 1e-12f); h -= q * MathF.Log(q); }
                        for (int k = 0; k < n; k++)
                        {
                            float q = Math.Max(wk.Probs[k], 1e-12f);
                            wk.DLogits[k] = dLogp * ((k == x.Chosen ? 1f : 0f) - wk.Probs[k]) + entCoef * q * (MathF.Log(q) + h);
                        }
                        net.Backward(x.Idx, x.Val, x.Idx.Length, x.Legal, n, wk.Phi, wk.DLogits, vCoef * (v - x.Return), wk.Act, wk.G);
                        if (last) lock (lk) { ent += h; vl += (v - x.Return) * (v - x.Return); if (clipped) cf++; count++; }
                    });
                    float scale = 1f / mb.Count, norm = Trainer.GradNorm(workers[0].G, scale);
                    if (norm > maxNorm) scale *= maxNorm / norm;
                    adam.Step(net, workers[0].G, lr, scale);
                }
            }
            count = Math.Max(1, count);
            Log($"iter {it,4}: collective defeat {defeat.Count(x => x) * 100.0 / games:0.0}%  mean reward {meanR.Average():0.000}  decisions {data.Count,8:N0}  " +
                $"entropy {ent / count:0.000}  value mse {vl / count:0.000}  clipped {cf / count * 100:0.0}%  [play {playSecs:0}s, train {tTrain.Elapsed.TotalSeconds:0}s, total {sw.Elapsed.TotalSeconds:0}s]");
            net.Save(outPath);
            if (evalEvery > 0 && it % evalEvery == 0) Select(it);
        }
        return 0;
    }

    sealed record HeldOutResult(double Agree, double Advisor, double Mse, double Base, double[] ByGroup, int[] N);

    /// <summary>Agreement with the teacher on held-out matches, overall and per decision group; "Advisor" = how often the
    /// teacher's choice is the own-tendency advisor's vote (a reference: the network sees that vote).</summary>
    static HeldOutResult HeldOut(PolicyNetwork net, List<DecisionSample> data, int threads)
    {
        double agree = 0, adv = 0, mse = 0, bse = 0, mean = data.Count == 0 ? 0 : data.Average(s => s.Return);
        var byG = new double[5]; var nG = new int[5]; object lk = new();
        int tendencyOff = TrioDecision.XOff + XDecisionCatanOut + 2;
        Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, w =>
        {
            var act = new PolicyNetwork.Activations(net); var probs = new float[TrioDecision.MaxLegal]; var phi = new float[TrioDecision.MaxLegal * TrioDecision.K];
            double a = 0, ad = 0, m = 0, b = 0; var bg = new double[5]; var ng = new int[5];
            for (int i = w; i < data.Count; i += threads)
            {
                var s = data[i];
                s.ExpandPhi(phi, TrioDecision.K);
                float v = net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, s.Legal.Length, phi, probs, act);
                int best = 0; for (int k = 1; k < s.Legal.Length; k++) if (probs[k] > probs[best]) best = k;
                int g = Group(s); ng[g]++;
                if (best == s.Chosen) { a++; bg[g]++; }
                int t = 2; foreach (int ix in s.Idx) { int j = ix - tendencyOff; if (j >= 0 && j < 4) { t = j; break; } }
                int col = g <= 1 ? CatanOutbreak.CDecision.KC + CatanOutbreak.CDecision.KO + t : TrioDecision.KX + TrioDecision.KD + t;
                if (phi[s.Chosen * TrioDecision.K + col] != 0) ad++;
                m += (v - s.Return) * (v - s.Return); b += (mean - s.Return) * (mean - s.Return);
            }
            lock (lk) { agree += a; adv += ad; mse += m; bse += b; for (int g = 0; g < 5; g++) { byG[g] += bg[g]; nG[g] += ng[g]; } }
        });
        double c = Math.Max(1, data.Count);
        for (int g = 0; g < 5; g++) byG[g] /= Math.Max(1, nG[g]);
        return new HeldOutResult(agree / c, adv / c, mse / c, bse / c, byG, nG);
    }

    static readonly int XDecisionCatanOut = CatanOutbreak.CDecision.CatanSize + CatanOutbreak.CDecision.OutSize;

    // ------------------------------------------------------------------ evaluation

    sealed class TableResult
    {
        public string Label = "";
        public int Games;
        public bool[] Defeat = Array.Empty<bool>(), Truncated = Array.Empty<bool>();
        public int[] Winner = Array.Empty<int>(), Players = Array.Empty<int>(), Turns = Array.Empty<int>(), Cures = Array.Empty<int>();
        public int[][] CatanWins = Array.Empty<int[]>(), Cradle = Array.Empty<int[]>();
        public long Decisions; public double Seconds;
    }

    /// <summary>The seat tendencies of match i: rotated by the game index as trio-batch rotates --policies, so every
    /// tendency plays every seat; the network seats get the same tendency inputs as the heuristic seats.</summary>
    static string SeatTendency(int i, int p) => Names[(p + i) % 4];

    static TableResult RunTable(string label, Options o, int games, ulong baseSeed, int[] counts, int threads, Func<int, int, int, string> seat)
    {
        var t = new TableResult
        {
            Label = label, Games = games, Defeat = new bool[games], Truncated = new bool[games], Winner = new int[games], Players = new int[games],
            Turns = new int[games], Cures = new int[games], CatanWins = new int[games][], Cradle = new int[games][],
        };
        long decisions = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong seed = Rng.Mix(baseSeed, (ulong)i);
            int n = counts[i % counts.Length];
            var names = Enumerable.Range(0, n).Select(p => seat(i, n, p)).ToArray();
            var r = TrioRunner.Create(Config(o, n, seed), names);
            r.RunToEnd();
            var g = r.Game;
            t.Defeat[i] = g.CollectiveDefeat; t.Truncated[i] = g.Truncated; t.Winner[i] = g.Winner; t.Players[i] = n;
            t.Turns[i] = g.MatchTurn; t.Cures[i] = g.Outbreak.CuredCount;
            t.CatanWins[i] = (int[])g.CatanWins.Clone();
            t.Cradle[i] = Enumerable.Range(0, n).Select(p => g.CradleScore(p).Total).ToArray();
            long d = 0; foreach (var s in r.Seats) if (s is NeuralTrioPolicy np) d += np.Decisions;
            Interlocked.Add(ref decisions, d);
        });
        t.Decisions = decisions; t.Seconds = sw.Elapsed.TotalSeconds;
        return t;
    }

    static (double m, double se) MeanSe(IList<double> x)
    {
        int n = x.Count; if (n == 0) return (0, 0);
        double m = x.Average();
        double v = n > 1 ? x.Sum(a => (a - m) * (a - m)) / (n - 1) : 0;
        return (m, Math.Sqrt(v / n));
    }

    static string Pct((double m, double se) x) => $"{x.m * 100,5:0.0}% +/- {x.se * 100:0.0}";

    /// <summary>
    /// trio-nn-eval --net f [--match 3] [--players 4] [--games 500] [--seed S] [--threads 4] [--tables heuristic,network,noadv,one,plain]
    /// [--plain "plain:nn:a|nn:b"] [--net2 f --label2 name]: paired-seed evaluation. Match i has the same seed and seat
    /// tendencies in every table. Tables: heuristic = the four trio tendency AIs (mixed); network = the network in every
    /// seat with the seat's tendency input; noadv = the same with advisor votes zeroed; one = the network in seat i mod n,
    /// tendency AIs elsewhere (compared with the same seat of the heuristic table); plain = the --plain policy in every
    /// seat (default: the shipped CATAN + Outbreak and Cradle networks played plain); net2 = a second network in every seat.
    /// Reports collective defeat, match winner, CATAN wins and Cradle score per seat (standard errors over matches),
    /// paired differences against the heuristic table, and network decisions per second.
    /// </summary>
    public static int Eval(Options o)
    {
        int games = o.Int("games", 500), threads = o.Int("threads", 4);
        ulong seed = o.ULong("seed", 2026121450);
        var counts = Range(o.Get("players", "4"));
        string path = o.Get("net", "nets/skill/trio_bc_v1.bin");
        string plain = o.Get("plain", "plain:nn:unity/CatanViewer/Assets/StreamingAssets/combined_nn.bin|nn:unity/CatanViewer/Assets/StreamingAssets/cradle_nn.bin");
        var tables = o.Get("tables", "heuristic,network,noadv,one,plain").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (o.Has("net2") && !tables.Contains("net2")) tables.Add("net2");
        if (!tables.Contains("heuristic")) tables.Insert(0, "heuristic");
        string net2 = o.Get("net2", ""), label2 = o.Get("label2", "net2");
        NeuralTrioPolicy.LoadShared(path);
        var probe = Config(o, counts[0], seed);
        var sb = new StringBuilder();
        void Out(string s) { Console.WriteLine(s); sb.AppendLine(s); }
        Out($"Trio network evaluation: {path}; {games} matches per table, players {string.Join(",", counts)}, seeds Mix({seed}, i), CatanGames {probe.CatanGames}, DraftEvery {probe.DraftEvery}, leaders {probe.CradleLeaders}, threads {threads}");
        Out("Seat tendencies rotate altruistic, self-interested, pragmatic, opportunistic by match index; every table uses the same seeds and tendencies.");
        var results = new Dictionary<string, TableResult>();
        foreach (var table in tables)
        {
            Func<int, int, int, string> seat = table switch
            {
                "heuristic" => (i, n, p) => SeatTendency(i, p),
                "network" => (i, n, p) => $"nn:{path}@{SeatTendency(i, p)}",
                "noadv" => (i, n, p) => $"nn:{path}@{SeatTendency(i, p)}#noadv",
                "one" => (i, n, p) => p == i % n ? $"nn:{path}@{SeatTendency(i, p)}" : SeatTendency(i, p),
                "plain" => (i, n, p) => plain,
                "net2" => (i, n, p) => $"nn:{net2}@{SeatTendency(i, p)}",
                _ => throw new ArgumentException("Unknown table " + table),
            };
            string label = table == "net2" ? label2 : table;
            var r = RunTable(label, o, games, seed, counts, threads, seat);
            results[table] = r;
            Console.Error.WriteLine($"  {label}: {r.Seconds:0} s");
        }
        var h = results["heuristic"];
        Out("");
        Out($"  {"table",-12} {"collective defeat",20} {"diff vs heuristic",20} {"match winner",18} {"CATAN wins/seat",17} {"Cradle/seat",13} {"cures",5} {"turns",6} {"trunc",6} {"nn decisions/s",15}");
        foreach (var table in tables)
        {
            var r = results[table];
            var def = MeanSe(r.Defeat.Select(x => x ? 1.0 : 0).ToList());
            var diff = MeanSe(Enumerable.Range(0, games).Select(i => (r.Defeat[i] ? 1.0 : 0) - (h.Defeat[i] ? 1.0 : 0)).ToList());
            var win = MeanSe(r.Winner.Select(x => x >= 0 ? 1.0 : 0).ToList());
            var cw = MeanSe(Enumerable.Range(0, games).Select(i => r.CatanWins[i].Average()).ToList());
            var cs = MeanSe(Enumerable.Range(0, games).Select(i => r.Cradle[i].Average()).ToList());
            string dps = r.Decisions > 0 ? $"{r.Decisions / r.Seconds,10:0} ({threads}t)" : "-";
            Out($"  {r.Label,-12} {Pct(def),20} {(table == "heuristic" ? "" : Pct(diff)),20} {Pct(win),18} {cw.m,7:0.00} +/- {cw.se:0.00} {cs.m,5:0.0} +/- {cs.se:0.0} {r.Cures.Average(),5:0.00} {r.Turns.Average(),6:0.0} {r.Truncated.Count(x => x) * 100.0 / games,5:0.0}% {dps,15}");
        }
        if (results.TryGetValue("one", out var one))
        {
            // The network seat against the heuristic seat it replaced (same match seed, same seat, same tendency).
            var dw = MeanSe(Enumerable.Range(0, games).Select(i => (double)(one.CatanWins[i][i % one.Players[i]] - h.CatanWins[i][i % h.Players[i]])).ToList());
            var dc = MeanSe(Enumerable.Range(0, games).Select(i => (double)(one.Cradle[i][i % one.Players[i]] - h.Cradle[i][i % h.Players[i]])).ToList());
            var dm = MeanSe(Enumerable.Range(0, games).Select(i => (one.Winner[i] == i % one.Players[i] ? 1.0 : 0) - (h.Winner[i] == i % h.Players[i] ? 1.0 : 0)).ToList());
            var nw = MeanSe(Enumerable.Range(0, games).Select(i => (double)one.CatanWins[i][i % one.Players[i]]).ToList());
            var hw = MeanSe(Enumerable.Range(0, games).Select(i => (double)h.CatanWins[i][i % h.Players[i]]).ToList());
            var nc = MeanSe(Enumerable.Range(0, games).Select(i => (double)one.Cradle[i][i % one.Players[i]]).ToList());
            var hc = MeanSe(Enumerable.Range(0, games).Select(i => (double)h.Cradle[i][i % h.Players[i]]).ToList());
            var nm = MeanSe(Enumerable.Range(0, games).Select(i => one.Winner[i] == i % one.Players[i] ? 1.0 : 0).ToList());
            var hm = MeanSe(Enumerable.Range(0, games).Select(i => h.Winner[i] == i % h.Players[i] ? 1.0 : 0).ToList());
            Out("");
            Out("  One network seat (seat i mod n) vs the tendency AI in the same seat of the heuristic table:");
            Out($"    CATAN wins of that seat: network {nw.m:0.000} +/- {nw.se:0.000}, heuristic {hw.m:0.000} +/- {hw.se:0.000}, paired difference {dw.m:+0.000;-0.000} +/- {dw.se:0.000}");
            Out($"    Cradle score of that seat: network {nc.m:0.0} +/- {nc.se:0.0}, heuristic {hc.m:0.0} +/- {hc.se:0.0}, paired difference {dc.m:+0.0;-0.0} +/- {dc.se:0.0}");
            Out($"    match won by that seat: network {nm.m * 100:0.0}% +/- {nm.se * 100:0.0}, heuristic {hm.m * 100:0.0}% +/- {hm.se * 100:0.0}, paired difference {dm.m * 100:+0.0;-0.0} +/- {dm.se * 100:0.0} points");
        }
        if (o.Has("out")) File.WriteAllText(o.Get("out", ""), sb.ToString());
        return 0;
    }
}
