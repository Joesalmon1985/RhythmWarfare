using System;
using System.Collections.Generic;
using System.Linq;
using Outbreak.AI;
using Outbreak.Core;
using Rng = Catan.Core.Rng;

namespace Outbreak.Runner
{
    /// <summary>
    /// What a viewer drives: one game with AI seats and human seats (policy name "human"), or a replay stepped
    /// action by action. All rules stay in <see cref="OutbreakGame"/>; a viewer only calls Step / ApplyHuman and reads
    /// the game. Outbreak hands are public, so viewers may show every hand; the hidden deck orders are never exposed.
    /// </summary>
    public sealed class OutbreakSession
    {
        public const string Human = "human";
        public OutbreakGame Game { get; private set; }
        public readonly OutbreakConfig Config;
        public readonly string[] Policies;
        private readonly IOutbreakPolicy[] _seats;
        public readonly List<OAction> Actions = new List<OAction>(1024);
        public readonly List<string> Explanations = new List<string>(1024);
        public readonly List<int> Actors = new List<int>(1024);
        private readonly List<OAction> _replay;
        private readonly List<OAction> _legal = new List<OAction>(256);
        public bool IsReplay => _replay != null;
        public int ReplayLength => _replay?.Count ?? 0;

        public OutbreakSession(OutbreakConfig cfg, string[] policies, List<OAction> replay = null)
        {
            Config = cfg.Clone();
            Config.RecordEvents = true;
            Policies = policies;
            _replay = replay;
            Game = new OutbreakGame(Config);
            if (policies.Length != Game.N) throw new ArgumentException($"{policies.Length} policies for {Game.N} players.");
            _seats = new IOutbreakPolicy[Game.N];
            if (replay == null)
                for (int p = 0; p < Game.N; p++)
                    if (policies[p] != Human)
                    {
                        _seats[p] = OutbreakPolicyFactory.Create(policies[p]);
                        _seats[p].Reset(p, Game.N, Rng.Mix(Config.Seed, (ulong)(p + 1)));
                    }
        }

        public static OutbreakSession FromReplay(OutbreakReplay r) => new OutbreakSession(r.Config, r.Policies, r.Actions);

        public bool IsOver => Game.IsOver || (IsReplay && Actions.Count >= _replay.Count);
        public int Decider => Game.IsOver ? -1 : Game.CurrentPlayer;
        /// <summary>True when the game waits for a person (never in a replay).</summary>
        public bool WaitingForHuman => !IsReplay && !Game.IsOver && Policies[Game.CurrentPlayer] == Human;
        public bool HasHuman => !IsReplay && Policies.Contains(Human);

        public IReadOnlyList<OAction> Legal() { Game.GetLegalActions(_legal); return _legal; }

        /// <summary>Advances one AI decision or one replay action. False if a person must act or the game is over.</summary>
        public bool Step()
        {
            if (IsOver) return false;
            if (IsReplay) { Record(_replay[Actions.Count], Game.CurrentPlayer, null); return true; }
            int p = Game.CurrentPlayer;
            if (_seats[p] == null) return false;
            var legal = Legal();
            var a = _seats[p].Choose(new OutbreakObservation(Game, p), legal, out string why);
            Record(a, p, why);
            return true;
        }

        /// <summary>Applies a person's action for the seat that must decide. False (and nothing changes) if illegal.</summary>
        public bool ApplyHuman(OAction a)
        {
            if (!WaitingForHuman || !Game.IsLegal(a)) return false;
            Record(a, Game.CurrentPlayer, "you");
            return true;
        }

        private void Record(OAction a, int p, string why)
        {
            if (!Game.Apply(a)) throw new InvalidOperationException($"Refused action {Actions.Count}: {a}");
            Actions.Add(a); Actors.Add(p); Explanations.Add(why);
        }

        /// <summary>Rebuilds the game from the start up to <paramref name="count"/> actions (step back, scrub).</summary>
        public void Rewind(int count)
        {
            count = Math.Max(0, Math.Min(count, Actions.Count));
            var keep = Actions.Take(count).ToList();
            var actors = Actors.Take(count).ToList();
            var why = Explanations.Take(count).ToList();
            Game = new OutbreakGame(Config);
            Actions.Clear(); Actors.Clear(); Explanations.Clear();
            for (int i = 0; i < keep.Count; i++) Record(keep[i], actors[i], why[i]);
            if (!IsReplay)
                for (int p = 0; p < Game.N; p++)
                    _seats[p]?.Reset(p, Game.N, Rng.Mix(Config.Seed, (ulong)(p + 1)));
        }

        /// <summary>The finished or current game as a replay (policy names kept, "human" included).</summary>
        public OutbreakReplay ToReplay() => new OutbreakReplay
        {
            Config = Config.Clone(), Policies = (string[])Policies.Clone(), Actions = new List<OAction>(Actions), FinalHash = Game.StateHash(),
        };

        /// <summary>
        /// One line per AI game (2-6 players, gamesPerCount each, heuristic seats): seed, players, result, turns,
        /// actions and final state hash. Identical text from two runtimes (Unity's Mono, .NET) shows identical games.
        /// </summary>
        public static string DeterminismReport(int gamesPerCount, ulong seed)
        {
            var sb = new System.Text.StringBuilder("seed,players,policies,won,defeat,turns,actions,hash\n");
            string[] pool = { "containment", "balanced", "research", "random" };
            for (int n = 2; n <= 6; n++)
                for (int i = 0; i < gamesPerCount; i++)
                {
                    ulong s = Rng.Mix(seed, (ulong)(n * 100000 + i));
                    var names = Enumerable.Range(0, n).Select(p => pool[(i + p) % pool.Length]).ToArray();
                    var r = OutbreakRunner.Create(new OutbreakConfig { Players = n, Seed = s, RecordEvents = false }, names);
                    r.RunToEnd();
                    var g = r.Game;
                    sb.Append(s).Append(',').Append(n).Append(',').Append(string.Join("|", names)).Append(',').Append(g.Won ? 1 : 0).Append(',')
                      .Append(g.Defeat).Append(',').Append(g.Turn).Append(',').Append(r.Actions.Count).Append(',').Append(g.StateHash().ToString("x16")).Append('\n');
                }
            return sb.ToString();
        }

        /// <summary>A neural-network or heuristic suggestion for the deciding seat (viewer advice). Null if none.</summary>
        public OAction? Suggest(string policy, out string explanation)
        {
            explanation = null;
            if (Game.IsOver) return null;
            int p = Game.CurrentPlayer;
            var pol = OutbreakPolicyFactory.Create(policy);
            pol.Reset(p, Game.N, Rng.Mix(Config.Seed, (ulong)(p + 1)));
            return pol.Choose(new OutbreakObservation(Game, p), Legal(), out explanation);
        }
    }
}
