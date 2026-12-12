using System.Diagnostics;
using System.Globalization;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Catan.Training;

namespace Catan.Cli;

/// <summary>
/// Stage 6 of docs/training/RUN_PLAN.md, CATAN: rollout-labelled behaviour cloning (RBC) of a copy of a network.
///
///   skill-train --init FILE --labels a.tsv[,b.tsv] --out nets/skill/NAME [--epochs 4] [--lr 0.0001] [--batch 256]
///               [--vote-dropout 0.25] [--retention-games 400] [--retention-ratio 1] [--seed 2026121321] [--tags CAT-08,...]
///
/// Labelled decisions (only labels kept by the paired test) are mixed 1:1 with retention decisions: the frozen
/// starting network's own choices in whole games (seed = games stream), so everything else stays as it was.
/// With probability vote-dropout a sample's advisor-vote features are zeroed. A checkpoint is written after every epoch
/// (NAME_e1.bin, ...); the caller picks one by selection-set regret, not by loss.
/// </summary>
public static class SkillTrain
{
    static readonly string[] Opp = CatanScen.Advisors;

    sealed class Recorder : IPolicy
    {
        readonly NeuralPolicy _inner; readonly List<DecisionSample> _out; readonly DecisionFeatures _f = new(); readonly Rng _drop; readonly double _p;
        int _seat;
        public Recorder(NeuralPolicy inner, List<DecisionSample> o, ulong seed, double p) { _inner = inner; _out = o; _drop = new Rng(seed); _p = p; }
        public string Name => "rec";
        public void Reset(int seat, int players, ulong seed) { _seat = seat; _inner.Reset(seat, players, seed); _f.Reset(seat, players, seed); }
        public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
        {
            var a = _inner.Choose(obs, legal, out explanation);
            _f.UseAdvisors = _drop.NextDouble() >= _p;
            _f.Build(obs, legal, allowProposals: true);
            if (_f.LegalCount > 1) { int k = _f.IndexOf(a, obs.Me, obs.N); if (k >= 0) _out.Add(DecisionSample.From(_f, k, _seat)); }
            return a;
        }
    }

    /// <summary>Zeroes the advisor-vote features (the first entries of every action's feature block) of a sample.</summary>
    static void DropVotes(DecisionSample s)
    {
        var keep = Enumerable.Range(0, s.PhiIdx.Length).Where(j => s.PhiIdx[j] % ActionFeatures.Count >= ActionFeatures.Advisors).ToArray();
        s.PhiIdx = keep.Select(j => s.PhiIdx[j]).ToArray(); s.PhiVal = keep.Select(j => s.PhiVal[j]).ToArray();
    }

    public static int Run(Options o)
    {
        string init = o.Get("init", ""), outBase = o.Get("out", "nets/skill/catan_rbc");
        int epochs = o.Int("epochs", 4), batch = o.Int("batch", 256), threads = o.Int("threads", Environment.ProcessorCount);
        int retentionGames = o.Int("retention-games", 400);
        int ratio = o.Int("retention-ratio", 1);
        float lr = float.Parse(o.Get("lr", "0.0001"), CultureInfo.InvariantCulture);
        double drop = double.Parse(o.Get("vote-dropout", "0.25"), CultureInfo.InvariantCulture);
        ulong seed = o.ULong("seed", 2026121321);
        var tagFilter = o.Get("tags", "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var net = PolicyNetwork.Load(init);
        var frozen = NeuralPolicy.LoadShared(init);
        var rng = new Rng(Rng.Mix(seed, 0x7A1UL));
        var sw = Stopwatch.StartNew();

        // 1. Labelled decisions.
        var labelled = new List<DecisionSample>(); var perTag = new Dictionary<string, int>();
        int skipped = 0;
        foreach (var path in o.Get("labels", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            foreach (var line in File.ReadLines(path))
            {
                var f = line.Split('\t');
                if (f.Length < 12 || f[10] != "1") continue;          // kept labels only
                var s = Scenario.Parse(string.Join("\t", f.Take(9)));
                string tag = s.Tags.Split('|')[0];
                if (tagFilter.Count > 0 && !s.Tags.Split('|').Any(tagFilter.Contains)) continue;
                var g = CatanScen.Restore(s);
                var legal = new List<GameAction>(64); g.GetLegalActions(legal);
                var df = new DecisionFeatures(); df.Reset(s.Decider, s.Players, Rng.Mix(s.Seed, 0xA1UL + (ulong)s.Decider));
                df.UseAdvisors = rng.NextDouble() >= drop;
                df.Build(Observation.For(g, s.Decider), legal, allowProposals: true);
                int k = df.IndexOf(GameAction.Parse(f[9]), s.Decider, s.Players);
                if (k < 0 || df.LegalCount < 2) { skipped++; continue; }
                labelled.Add(DecisionSample.From(df, k, s.Decider));
                perTag.TryGetValue(tag, out int c); perTag[tag] = c + 1;
            }
        Console.WriteLine($"skill-train: {labelled.Count} labelled decisions ({string.Join(", ", perTag.OrderBy(x => x.Key).Select(x => x.Key + " " + x.Value))}), {skipped} skipped");

        // 2. Retention decisions: the frozen network's own choices in whole games, recorded by the network itself against the heuristics.
        var perGame = new List<DecisionSample>[retentionGames];
        Parallel.For(0, retentionGames, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            ulong gs = Rng.Mix(seed, (ulong)i);
            int n = 3 + i % 4, seat = i % n;
            var list = new List<DecisionSample>(1024);
            var seats = new IPolicy[n];
            for (int p = 0; p < n; p++)
                seats[p] = p == seat ? new NeuralPolicy(frozen, sample: false) { Recorder = list } : PolicyFactory.Create(Opp[(i + p) % Opp.Length]);
            new GameRunner(new GameConfig { Players = n, Seed = gs, RecordEvents = false }, seats) { RecordExplanations = false }.RunToEnd();
            var dr = new Rng(Rng.Mix(gs, 0xD0UL));
            foreach (var smp in list) if (dr.NextDouble() < drop) DropVotes(smp);
            perGame[i] = list;
        });
        var retention = perGame.SelectMany(x => x).ToList();
        Console.WriteLine($"  {retention.Count} retention decisions from {retentionGames} games (frozen network), vote dropout {drop:0.00}, {sw.Elapsed.TotalSeconds:0}s");

        Fit(net, labelled, retention, epochs, lr, batch, ratio, threads, rng, outBase, sw);
        return 0;
    }

    /// <summary>Cross-entropy on labelled decisions mixed with ratio x as many retention decisions per epoch; a
    /// checkpoint per epoch (outBase_eN.bin). Shared by the CATAN and Outbreak fine-tunes.</summary>
    public static void Fit(PolicyNetwork net, List<DecisionSample> labelled, List<DecisionSample> retention, int epochs, float lr, int batch, int ratio,
        int threads, Rng rng, string outBase, Stopwatch sw)
    {
        var adam = new Trainer.Adam(net);
        var workers = Enumerable.Range(0, threads).Select(_ => new Trainer.Worker(net, 640)).ToArray();
        for (int ep = 1; ep <= epochs; ep++)
        {
            Trainer.Shuffle(retention, rng);
            var data = new List<(DecisionSample s, bool lab)>(labelled.Count * 2);
            data.AddRange(labelled.Select(s => (s, true)));
            data.AddRange(retention.Take(labelled.Count * ratio).Select(s => (s, false)));
            for (int i = data.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (data[i], data[j]) = (data[j], data[i]); }
            double lossL = 0, lossR = 0, agL = 0, agR = 0; int nL = 0, nR = 0; var lk = new object();
            for (int b = 0; b < data.Count; b += batch)
            {
                var mb = data.GetRange(b, Math.Min(batch, data.Count - b));
                Parallel.For(0, threads, w =>
                {
                    var wk = workers[w]; wk.G.Clear();
                    double l1 = 0, l2 = 0, a1 = 0, a2 = 0; int c1 = 0, c2 = 0;
                    for (int i = w; i < mb.Count; i += threads)
                    {
                        var (s, lab) = mb[i];
                        int n = s.Legal.Length;
                        s.ExpandPhi(wk.Phi, net.K);
                        net.Forward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.Probs, wk.Act);
                        int best = 0;
                        for (int k = 0; k < n; k++) { wk.DLogits[k] = wk.Probs[k] - (k == s.Chosen ? 1f : 0f); if (wk.Probs[k] > wk.Probs[best]) best = k; }
                        net.Backward(s.Idx, s.Val, s.Idx.Length, s.Legal, n, wk.Phi, wk.DLogits, 0f, wk.Act, wk.G);
                        double l = -Math.Log(Math.Max(wk.Probs[s.Chosen], 1e-9f));
                        if (lab) { l1 += l; a1 += best == s.Chosen ? 1 : 0; c1++; } else { l2 += l; a2 += best == s.Chosen ? 1 : 0; c2++; }
                    }
                    lock (lk) { lossL += l1; lossR += l2; agL += a1; agR += a2; nL += c1; nR += c2; }
                });
                for (int w = 1; w < threads; w++) workers[0].G.Add(workers[w].G);
                adam.Step(net, workers[0].G, lr, 1f / mb.Count);
            }
            string path = $"{outBase}_e{ep}.bin";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            net.Save(path);
            Console.WriteLine($"  epoch {ep}: labelled cross-entropy {lossL / Math.Max(1, nL):0.000} agreement {100 * agL / Math.Max(1, nL):0.0}% | retention cross-entropy {lossR / Math.Max(1, nR):0.000} agreement {100 * agR / Math.Max(1, nR):0.0}% -> {path} [{sw.Elapsed.TotalSeconds:0}s]");
        }
    }
}
