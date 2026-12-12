using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Catan.AI;
using Catan.Core;

namespace Catan.Training
{
    /// <summary>
    /// A scenario = a replay prefix (docs/training/TRAINING_APPROACH.md section 1): game kind, players, seed, seat
    /// policies of the game it was mined from, prefix length, deciding seat, tags, the state hash after the prefix, and
    /// the prefix actions. One line of tab-separated fields per scenario. Tooling only: the engine is not changed.
    /// </summary>
    public sealed class Scenario
    {
        public string Kind = "catan";
        public int Players;
        public ulong Seed;
        public string Policies = "";
        public int Prefix, Decider;
        public string Tags = "";
        public ulong Hash;
        public string[] Actions = new string[0];

        public bool Has(string tag) => ("|" + Tags + "|").Contains("|" + tag + "|");

        public string ToLine() => string.Join("\t", Kind, Players.ToString(CultureInfo.InvariantCulture), Seed.ToString(CultureInfo.InvariantCulture),
            Policies, Prefix.ToString(CultureInfo.InvariantCulture), Decider.ToString(CultureInfo.InvariantCulture), Tags, Hash.ToString("x16"), string.Join(" ", Actions));

        public static Scenario Parse(string line)
        {
            var f = line.Split('\t');
            return new Scenario
            {
                Kind = f[0], Players = int.Parse(f[1], CultureInfo.InvariantCulture), Seed = ulong.Parse(f[2], CultureInfo.InvariantCulture),
                Policies = f[3], Prefix = int.Parse(f[4], CultureInfo.InvariantCulture), Decider = int.Parse(f[5], CultureInfo.InvariantCulture),
                Tags = f[6], Hash = ulong.Parse(f[7], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                Actions = f.Length > 8 && f[8].Length > 0 ? f[8].Split(' ') : new string[0],
            };
        }

        public static List<Scenario> Load(string path) => File.ReadLines(path).Where(l => l.Length > 0 && !l.StartsWith("#")).Select(Parse).ToList();
        public static void Save(string path, IEnumerable<Scenario> xs) => File.WriteAllLines(path, xs.Select(x => x.ToLine()));
    }

    /// <summary>Rollout values of the candidates of one position: Wins[c][r] (1/0 for the deciding seat), Margin[c][r].
    /// Every candidate uses the same rollout seeds r (common random numbers).</summary>
    public sealed class QResult
    {
        public List<string> Candidates = new List<string>();   // serialized actions
        public List<string> Sources = new List<string>();      // who proposed each: net1, balanced, random, legal, ...
        public double[][] Wins = new double[0][], Margin = new double[0][];

        public double Q(int c) => Wins[c].Average();
        public double M(int c) => Margin[c].Average();

        bool Better(int a, int b) => Q(a) > Q(b) + 1e-12 || (Math.Abs(Q(a) - Q(b)) <= 1e-12 && M(a) > M(b) + 1e-12);

        /// <summary>Best candidate: highest win rate, ties broken by points margin, then candidate order.</summary>
        public int Best() { int b = 0; for (int c = 1; c < Candidates.Count; c++) if (Better(c, b)) b = c; return b; }

        public int Second()
        {
            int best = Best(), s = -1;
            for (int c = 0; c < Candidates.Count; c++) if (c != best && (s < 0 || Better(c, s))) s = c;
            return s;
        }

        /// <summary>Paired win difference a minus c over the rollout seeds: mean and standard error.</summary>
        public (double mean, double se) Diff(int a, int c)
        {
            int r = Wins[a].Length; if (r == 0) return (0, 0);
            var d = new double[r]; for (int j = 0; j < r; j++) d[j] = Wins[a][j] - Wins[c][j];
            double m = d.Average(); if (r < 2) return (m, 0);
            double v = d.Sum(x => (x - m) * (x - m)) / (r - 1);
            return (m, Math.Sqrt(v / r));
        }

        public int IndexOf(string action) => Candidates.IndexOf(action);
    }

    /// <summary>
    /// CATAN scenario machinery: restore by replay, re-randomised rollouts with common random numbers, candidates,
    /// detectors that read the deciding seat's observation and legal actions only.
    /// Known limit: opponents' unplayed development cards keep their identities in rollouts (only the undrawn deck,
    /// dice and every seat's stream are re-randomised); resource hands are treated as open, as in the game.
    /// </summary>
    public static class CatanScen
    {
        public static readonly string[] Advisors = { "balanced", "development", "expansionist" };
        public static readonly string[] Skills = { "CAT-08", "CAT-17", "CAT-20", "CAT-03", "CAT-04", "CAT-13" };

        public static GameConfig Config(int players, ulong seed) => new GameConfig { Players = players, Seed = seed, RecordEvents = false };

        /// <summary>Replays the prefix through the real engine. Throws if an action is refused or the hash differs.</summary>
        public static Game Restore(Scenario s, bool check = true)
        {
            var g = new Game(Config(s.Players, s.Seed));
            foreach (var a in s.Actions) if (!g.Apply(GameAction.Parse(a))) throw new InvalidOperationException("restore: refused " + a);
            if (check && g.StateHash() != s.Hash) throw new InvalidOperationException("restore: state hash differs");
            return g;
        }

        /// <summary>Plays the game to its end from the current state with <paramref name="cont"/> in every seat, after the
        /// future has been re-randomised from <paramref name="r"/> (dice, undrawn development cards, every seat's stream).</summary>
        public static void PlayOut(Game g, string cont, ulong r, int maxActions = 40000)
        {
            g.RerandomiseFuture(Rng.Mix(r, 0x5EEDUL));
            int n = g.N;
            var seats = new IPolicy[n];
            for (int p = 0; p < n; p++) { seats[p] = PolicyFactory.Create(cont); seats[p].Reset(p, n, Rng.Mix(r, 0x51UL + (ulong)p)); }
            var obs = new Observation(); var legal = new List<GameAction>(64);
            int steps = 0, turn = g.Turn, perTurn = 0;
            while (!g.IsOver && steps++ < maxActions)
            {
                int p = g.CurrentPlayer;
                obs.Fill(g, p);
                g.GetLegalActions(legal);
                var a = seats[p].Choose(obs, legal, out _);
                if (!g.Apply(a)) { if (!g.Apply(Fallback(legal))) break; }
                if (g.Turn != turn) { turn = g.Turn; perTurn = 0; }
                if (++perTurn > 2000) break;
            }
            if (!g.IsOver) g.ForceTruncate(2);
        }

        public static GameAction Fallback(List<GameAction> legal)
        {
            foreach (var a in legal) if (a.Type == ActionType.EndTurn) return a;
            foreach (var a in legal) if (a.Type == ActionType.RejectTrade) return a;
            foreach (var a in legal) if (a.Type == ActionType.CancelTrade) return a;
            return legal[0];
        }

        /// <summary>Win (1/0) for the seat and its points margin over the best other seat.</summary>
        public static (double win, double margin) Score(Game g, int seat)
        {
            int best = int.MinValue;
            for (int p = 0; p < g.N; p++) if (p != seat) best = Math.Max(best, g.TotalVictoryPoints(p));
            return (g.Winner == seat ? 1 : 0, g.TotalVictoryPoints(seat) - best);
        }

        /// <summary>Candidates at the position: all legal actions when 6 or fewer; otherwise the network's first choice,
        /// each advisor's choice, the network's 2nd and 3rd and random legal actions, without duplicates, up to max.
        /// Every candidate is checked with the engine's IsLegal.</summary>
        public static (List<GameAction> acts, List<string> src) Candidates(Game g, NeuralPolicy net, int max, ulong salt, int randoms = 2)
        {
            int me = g.CurrentPlayer, n = g.N;
            var obs = Observation.For(g, me);
            var legal = new List<GameAction>(64); g.GetLegalActions(legal);
            var acts = new List<GameAction>(); var src = new List<string>();
            // Trade proposals are left out: a proposal answered "no" returns to the same position, so a one-step rollout
        // choice can repeat it without end.
        void Add(GameAction a, string who) { if (acts.Count < max && a.Type != ActionType.ProposeTrade && !acts.Contains(a) && g.IsLegal(a)) { acts.Add(a); src.Add(who); } }
            if (legal.Count <= 6) { foreach (var a in legal) Add(a, "legal"); if (acts.Count == legal.Count) return (acts, src); acts.Clear(); src.Clear(); }
            var adv = new List<GameAction>();
            foreach (var name in Advisors)
            {
                var h = PolicyFactory.Create(name); h.Reset(me, n, Rng.Mix(salt, (ulong)name.Length));
                adv.Add(h.Choose(obs, legal, out _));
            }
            var sug = new List<NeuralPolicy.Suggestion>();
            if (net != null) { net.Reset(me, n, Rng.Mix(salt, 0xBEEFUL)); net.Suggest(obs, legal, 3, sug); }
            if (sug.Count > 0) Add(sug[0].Action, "net1");
            for (int i = 0; i < adv.Count; i++) Add(adv[i], Advisors[i]);
            for (int i = 1; i < sug.Count; i++) Add(sug[i].Action, "net" + (i + 1));
            var rng = new Rng(Rng.Mix(salt, 0xAD0UL));
            for (int k = 0, tries = 0; k < randoms && tries < 20 && legal.Count > 0; tries++)
            {
                var a = legal[rng.Next(legal.Count)];
                if (!acts.Contains(a)) { Add(a, "random"); k++; }
            }
            return (acts, src);
        }

        /// <summary>Q values: for each candidate and each of R rollout seeds (the same seeds for every candidate), restore,
        /// apply the candidate, re-randomise the future and play on with the continuation policy.</summary>
        public static QResult Evaluate(Scenario s, List<GameAction> cands, List<string> src, int R, ulong stream, string cont, int threads)
        {
            var q = new QResult { Candidates = cands.Select(a => a.Serialize()).ToList(), Sources = src.ToList() };
            q.Wins = cands.Select(_ => new double[R]).ToArray(); q.Margin = cands.Select(_ => new double[R]).ToArray();
            ulong baseSeed = Rng.Mix(stream, s.Hash);
            void One(int k)
            {
                int c = k / R, j = k % R;
                var g = Restore(s, check: false);
                if (!g.Apply(cands[c])) throw new InvalidOperationException("candidate not legal: " + cands[c].Serialize());
                PlayOut(g, cont, Rng.Mix(baseSeed, (ulong)j));
                var (w, m) = Score(g, s.Decider);
                q.Wins[c][j] = w; q.Margin[c][j] = m;
            }
            if (threads <= 1) for (int k = 0; k < cands.Count * R; k++) One(k);
            else Parallel.For(0, cands.Count * R, new ParallelOptions { MaxDegreeOfParallelism = threads }, One);
            return q;
        }

        // ------------------------------------------------------------------ detectors (observation only)

        /// <summary>CAT-04 counts once per turn of the seat (the first time it applies); otherwise every action that
        /// leaves the hand above 7 would fire it again. <paramref name="last04"/> holds the turn it last fired, per seat.</summary>
        public static string OncePerTurn(string tags, int[] last04, int seat, int turn)
        {
            if (!tags.Contains("CAT-04")) return tags;
            if (last04[seat] == turn) return string.Join("|", tags.Split('|').Where(t => t != "CAT-04"));
            last04[seat] = turn; return tags;
        }

        /// <summary>Skill tags for the deciding seat's position, from its observation and legal actions only.
        /// <paramref name="firstMainOfTurn"/>: this is the seat's first main-phase decision of its turn (the caller tracks it
        /// from the observation's turn number).</summary>
        public static string Detect(Observation o, List<GameAction> legal, bool firstMainOfTurn)
        {
            var tags = new List<string>();
            if (o.Phase == Phase.SetupSettlement || o.Phase == Phase.SetupRoad) tags.Add("CAT-08");
            if (o.Phase == Phase.TradeResponse && legal.Any(a => a.Type == ActionType.AcceptTrade)) tags.Add("CAT-17");
            if (o.Phase == Phase.Main && firstMainOfTurn && o.MyVictoryPoints >= 7) tags.Add("CAT-20");
            if (o.Phase == Phase.MoveRobber && legal.Count(a => a.Type == ActionType.MoveRobber) >= 2) tags.Add("CAT-03");
            if (o.Phase == Phase.Main && o.HandSize(o.Me) > 7 && legal.Any(a => a.Type == ActionType.EndTurn)
                && legal.Any(a => a.Type == ActionType.PlaceSettlement || a.Type == ActionType.PlaceRoad || a.Type == ActionType.BuildCity || a.Type == ActionType.BuyDevCard)) tags.Add("CAT-04");
            if (o.Phase == Phase.PreRoll && legal.Any(a => a.Type == ActionType.PlayKnight)) tags.Add("CAT-13");
            return string.Join("|", tags);
        }

        /// <summary>Plays one game with the given seats and keeps positions where a detector fires for the deciding seat
        /// (and every k-th untagged decision with 2+ legal actions, tagged "ordinary", when keepOrdinary > 0).
        /// With probability <paramref name="randomShare"/> per decision a seat plays a random legal action instead.</summary>
        public static List<Scenario> MineGame(int players, ulong seed, string[] pols, double randomShare, int keepOrdinary, ulong pickSeed)
        {
            var g = new Game(Config(players, seed));
            var seats = pols.Select(PolicyFactory.Create).ToArray();
            for (int p = 0; p < players; p++) seats[p].Reset(p, players, Rng.Mix(seed, 0xA1UL + (ulong)p));
            var rng = new Rng(Rng.Mix(pickSeed, seed));
            var obs = new Observation(); var legal = new List<GameAction>(64);
            var actions = new List<string>(1024);
            var outList = new List<Scenario>();
            var lastMainTurn = new int[players]; var last04 = new int[players];
            int ordinaryCounter = 0, steps = 0, turn = 0, perTurn = 0;
            while (!g.IsOver && steps++ < 40000)
            {
                int p = g.CurrentPlayer;
                obs.Fill(g, p);
                g.GetLegalActions(legal);
                bool firstMain = false;
                if (obs.Phase == Phase.Main && lastMainTurn[p] != g.Turn) { firstMain = true; lastMainTurn[p] = g.Turn; }
                if (legal.Count >= 2)
                {
                    string tags = OncePerTurn(Detect(obs, legal, firstMain), last04, p, g.Turn);
                    bool ordinary = tags.Length == 0 && keepOrdinary > 0 && (++ordinaryCounter % keepOrdinary == 0);
                    if (tags.Length > 0 || ordinary)
                        outList.Add(new Scenario
                        {
                            Kind = "catan", Players = players, Seed = seed, Policies = string.Join(",", pols), Prefix = actions.Count, Decider = p,
                            Tags = tags.Length > 0 ? tags : "ordinary", Hash = g.StateHash(), Actions = actions.ToArray(),
                        });
                }
                GameAction a = rng.NextDouble() < randomShare ? legal[rng.Next(legal.Count)] : seats[p].Choose(obs, legal, out _);
                if (!g.Apply(a)) { a = Fallback(legal); if (!g.Apply(a)) break; }
                actions.Add(a.Serialize());
                if (g.Turn != turn) { turn = g.Turn; perTurn = 0; }
                if (++perTurn > 2000) break;
            }
            return outList;
        }
    }
}
