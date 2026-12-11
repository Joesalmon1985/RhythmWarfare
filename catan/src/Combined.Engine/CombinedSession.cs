using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Outbreak.Core;
using Outbreak.Runner;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>
    /// What the viewer drives for CATAN + Outbreak: one game with AI seats and human seats (policy name "human"), or a
    /// replay stepped action by action. All rules stay in <see cref="CombinedGame"/>. AI seats are seeded exactly as in
    /// <see cref="CombinedRunner"/>, so an all-AI session plays the same game as the headless runner.
    /// </summary>
    public sealed class CombinedSession
    {
        public const string Human = "human";
        public CombinedGame Game { get; private set; }
        public readonly CombinedConfig Config;
        public readonly string[] Policies;
        public readonly string[] Names;
        private readonly ICombinedPolicy[] _seats;
        public readonly List<CAction> Actions = new List<CAction>(4096);
        public readonly List<int> Actors = new List<int>(4096);
        public readonly List<string> Explanations = new List<string>(4096);
        /// <summary>Readable history: CATAN and Outbreak events in the order they happened, newest last.</summary>
        public readonly List<string> Feed = new List<string>(8192);
        private readonly List<CAction> _replay;
        private readonly List<CAction> _legal = new List<CAction>(256);
        private int _catanLog, _outLog, _turnSeen = -1, _inTurn;
        public int MaxActionsPerTurn = 3000;

        public CombinedSession(CombinedConfig cfg, string[] policies, List<CAction> replay = null)
        {
            Config = cfg.Clone();
            Config.RecordEvents = true;
            Policies = policies;
            _replay = replay;
            Game = new CombinedGame(Config);
            if (policies.Length != Game.N) throw new ArgumentException($"{policies.Length} policies for {Game.N} players.");
            Names = Enumerable.Range(0, Game.N).Select(p => "P" + (p + 1)).ToArray();
            _seats = new ICombinedPolicy[Game.N];
            if (replay == null)
                for (int p = 0; p < Game.N; p++)
                    if (policies[p] != Human) _seats[p] = CombinedPolicyFactory.Create(policies[p]);
            ResetSeats();
            SyncFeed();
        }

        public static CombinedSession FromReplay(CombinedReplay r) => new CombinedSession(r.Config, r.Policies, r.Actions);

        public bool IsReplay => _replay != null;
        public int ReplayLength => _replay?.Count ?? 0;
        public bool IsOver => Game.IsOver || (IsReplay && Actions.Count >= _replay.Count);
        public int Decider => Game.IsOver ? -1 : Game.CurrentPlayer;
        public bool WaitingForHuman => !IsReplay && !Game.IsOver && Policies[Game.CurrentPlayer] == Human;
        public bool HasHuman => !IsReplay && Policies.Contains(Human);
        /// <summary>The seat whose hidden CATAN information the viewer may show: the only human, or the deciding human
        /// in hot-seat play; -1 = spectator (AI-only games and replays).</summary>
        public int ViewSeat
        {
            get
            {
                if (!HasHuman) return -1;
                var humans = Enumerable.Range(0, Game.N).Where(p => Policies[p] == Human).ToList();
                if (humans.Count == 1) return humans[0];
                return WaitingForHuman ? Game.CurrentPlayer : -1;
            }
        }

        public IReadOnlyList<CAction> Legal() { Game.GetLegalActions(_legal); return _legal; }

        private void ResetSeats()
        {
            for (int p = 0; p < Game.N; p++) _seats[p]?.Reset(p, Game.N, Rng.Mix(Config.Seed, 0xC0UL + (ulong)p));
        }

        /// <summary>Advances one AI decision or one replay action. False if a person must act or the game is over.</summary>
        public bool Step()
        {
            if (IsOver) return false;
            if (IsReplay) { Record(_replay[Actions.Count], Game.CurrentPlayer, null); return true; }
            int p = Game.CurrentPlayer;
            if (_seats[p] == null) return false;
            var legal = Legal();
            var a = _seats[p].Choose(new CombinedObservation(Game, p), legal, out string why);
            // As CombinedRunner: an action the game refuses is replaced by a safe legal one.
            if (!TryRecord(a, p, why)) Record(Fallback(legal), p, "(invalid choice replaced by a safe legal action)");
            if (Game.Catan.Turn != _turnSeen) { _turnSeen = Game.Catan.Turn; _inTurn = 0; }
            if (++_inTurn > MaxActionsPerTurn) Game.ForceTruncate();
            return true;
        }

        private static CAction Fallback(IReadOnlyList<CAction> legal)
        {
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.EndTurn) return a;
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.RejectTrade) return a;
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.CancelTrade) return a;
            foreach (var a in legal) if (a.Kind == CKind.Outbreak && a.O.Type == OB.ActionType.Pass) return a;
            return legal[0];
        }

        /// <summary>Applies a person's action for the seat that must decide. False (and nothing changes) if illegal.</summary>
        public bool ApplyHuman(CAction a)
        {
            if (!WaitingForHuman || !Game.IsLegal(a)) return false;
            Record(a, Game.CurrentPlayer, "you");
            return true;
        }

        private void Record(CAction a, int p, string why)
        {
            if (!TryRecord(a, p, why)) throw new InvalidOperationException($"Refused action {Actions.Count}: {a}");
        }

        private bool TryRecord(CAction a, int p, string why)
        {
            if (!Game.Apply(a)) return false;
            Actions.Add(a); Actors.Add(p); Explanations.Add(why);
            SyncFeed();
            return true;
        }

        private void SyncFeed()
        {
            var cl = Game.Catan.Log; var ol = Game.Outbreak.Log;
            bool spectator = ViewSeat < 0;
            for (; _catanLog < cl.Count; _catanLog++)
            {
                var t = EventText.Describe(cl[_catanLog], Game.Catan.Board, Names, spectator);
                if (!string.IsNullOrEmpty(t)) Feed.Add("CATAN: " + t);
            }
            for (; _outLog < ol.Count; _outLog++)
            {
                var t = OutbreakText.Event(ol[_outLog], Game.Outbreak, Names);
                if (!string.IsNullOrEmpty(t)) Feed.Add("Outbreak: " + t);
            }
        }

        /// <summary>Rebuilds the game from the start up to <paramref name="count"/> actions (step back, scrub).</summary>
        public void Rewind(int count)
        {
            count = Math.Max(0, Math.Min(count, Actions.Count));
            var keep = Actions.Take(count).ToList();
            var actors = Actors.Take(count).ToList();
            var why = Explanations.Take(count).ToList();
            Game = new CombinedGame(Config);
            Actions.Clear(); Actors.Clear(); Explanations.Clear(); Feed.Clear();
            _catanLog = _outLog = 0; _turnSeen = -1; _inTurn = 0;
            SyncFeed();
            ResetSeats();
            for (int i = 0; i < keep.Count; i++) Record(keep[i], actors[i], why[i]);
        }

        public CombinedReplay ToReplay() => new CombinedReplay
        {
            Config = Config.Clone(), Policies = (string[])Policies.Clone(), Actions = new List<CAction>(Actions), FinalHash = Game.StateHash(),
        };

        /// <summary>A suggestion for the deciding seat from a combined policy (viewer advice). Null if none.</summary>
        public CAction? Suggest(string policy, out string explanation)
        {
            explanation = null;
            if (Game.IsOver) return null;
            int p = Game.CurrentPlayer;
            var pol = CombinedPolicyFactory.Create(policy);
            pol.Reset(p, Game.N, Rng.Mix(Config.Seed, 0xC0UL + (ulong)p));
            var a = pol.Choose(new CombinedObservation(Game, p), Legal(), out explanation);
            return Game.IsLegal(a) ? a : (CAction?)null;
        }

        /// <summary>Plain text for an action, as the deciding player would read it.</summary>
        public string ActionText(CAction a)
        {
            switch (a.Kind)
            {
                case CKind.Catan:
                    int p = Game.Catan.CurrentPlayer < 0 ? 0 : Game.Catan.CurrentPlayer;
                    return MoveText.ForPlayer(Observation.For(Game.Catan, p), a.C, Names);
                case CKind.Outbreak: return OutbreakText.Action(a.O, Game.Outbreak, Names);
                default: return $"Medical Knight: clear {OB.Strain.Names[a.Strain]} from {OutbreakText.City(a.City)}";
            }
        }

        /// <summary>One line per AI game (3-6 players, gamesPerCount each, tendency seats): seed, players, result,
        /// turns, actions and final state hash, for comparing runtimes (Unity's Mono, .NET).</summary>
        public static string DeterminismReport(int gamesPerCount, ulong seed)
        {
            var sb = new StringBuilder("seed,players,policies,result,catan_turns,actions,hash\n");
            string[] pool = { "pragmatic", "altruistic", "self-interested", "opportunistic", "balanced+containment", "random" };
            for (int n = 3; n <= 6; n++)
                for (int i = 0; i < gamesPerCount; i++)
                {
                    ulong s = Rng.Mix(seed, (ulong)(n * 100000 + i));
                    var names = Enumerable.Range(0, n).Select(p => pool[(i + p) % pool.Length]).ToArray();
                    var r = CombinedRunner.Create(new CombinedConfig { Players = n, Seed = s, RecordEvents = false }, names);
                    r.RunToEnd();
                    var g = r.Game;
                    sb.Append(s).Append(',').Append(n).Append(',').Append(string.Join("|", names)).Append(',').Append(g.ResultText).Append(',')
                      .Append(g.Catan.Turn).Append(',').Append(r.Actions.Count).Append(',').Append(g.StateHash().ToString("x16")).Append('\n');
                }
            return sb.ToString();
        }
    }
}
