using System;
using System.Collections.Generic;
using System.Linq;
using Cradle.AI;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.Runner
{
    /// <summary>
    /// What a viewer drives: one game with AI seats and human seats (policy name "human"), or a replay stepped action
    /// by action. All rules stay in <see cref="CradleGame"/>; a viewer only calls Step / ApplyHuman and reads the game.
    /// Hidden information (other hands, this round's choices, tucked stage cards, deck order) is the viewer's job to
    /// hide when a person plays; the session gives the person's seat a <see cref="CradleObservation"/> for that.
    /// </summary>
    public sealed class CradleSession
    {
        public const string Human = "human";
        public CradleGame Game { get; private set; }
        public readonly CradleConfig Config;
        public readonly string[] Policies;            // one per player (the neutral seat has none)
        private readonly ICradlePolicy[] _seats;
        public readonly List<CAction> Actions = new List<CAction>(256);
        public readonly List<string> Explanations = new List<string>(256);
        public readonly List<int> Actors = new List<int>(256);
        private readonly List<CAction> _replay;
        private readonly List<CAction> _legal = new List<CAction>(128);
        public bool IsReplay => _replay != null;
        public int ReplayLength => _replay?.Count ?? 0;

        public CradleSession(CradleConfig cfg, string[] policies, List<CAction> replay = null)
        {
            Config = cfg.Clone();
            Config.RecordEvents = true;
            Policies = policies;
            _replay = replay;
            Game = new CradleGame(Config);
            if (policies.Length != Game.Players) throw new ArgumentException($"{policies.Length} policies for {Game.Players} players.");
            _seats = new ICradlePolicy[Game.Players];
            if (replay == null)
                for (int p = 0; p < Game.Players; p++)
                    if (policies[p] != Human) _seats[p] = CradlePolicyFactory.Create(policies[p]);
            ResetSeats();
        }

        private void ResetSeats()
        {
            for (int p = 0; p < _seats.Length; p++) _seats[p]?.Reset(p, Game.Players, Rng.Mix(Config.Seed, (ulong)(p + 1)));
        }

        public static CradleSession FromReplay(CradleReplay r) => new CradleSession(r.Config, r.Policies, r.Actions);

        public bool IsOver => Game.IsOver || (IsReplay && Actions.Count >= _replay.Count);
        public int Decider => Game.IsOver ? -1 : Game.CurrentPlayer;
        public bool IsHuman(int seat) => !IsReplay && seat >= 0 && seat < Policies.Length && Policies[seat] == Human;
        /// <summary>True when the game waits for a person (never in a replay; forced single moves are applied by Step).</summary>
        public bool WaitingForHuman => !IsReplay && !Game.IsOver && IsHuman(Game.CurrentPlayer) && Legal().Count > 1;
        public bool HasHuman => !IsReplay && Policies.Contains(Human);
        /// <summary>The first human seat (the person's point of view), or -1.</summary>
        public int HumanSeat => IsReplay ? -1 : Array.IndexOf(Policies, Human);

        public IReadOnlyList<CAction> Legal() { Game.GetLegalActions(_legal); return _legal; }

        /// <summary>Advances one AI decision, one forced move or one replay action. False if a person must act or the game is over.</summary>
        public bool Step()
        {
            if (IsOver) return false;
            if (IsReplay) { Record(_replay[Actions.Count], Game.CurrentPlayer, null); return true; }
            int p = Game.CurrentPlayer;
            var legal = Legal();
            if (legal.Count == 1) { Record(legal[0], p, null); return true; }
            if (_seats[p] == null) return false;
            var a = _seats[p].Choose(new CradleObservation(Game, p), legal, out string why);
            Record(a, p, why);
            return true;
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
            Game = new CradleGame(Config);
            Actions.Clear(); Actors.Clear(); Explanations.Clear();
            for (int i = 0; i < keep.Count; i++) Record(keep[i], actors[i], why[i]);
            ResetSeats();
        }

        /// <summary>The finished or current game as a replay (policy names kept, "human" included).</summary>
        public CradleReplay ToReplay() => new CradleReplay
        {
            Config = Config.Clone(), Policies = (string[])Policies.Clone(), Actions = new List<CAction>(Actions), FinalHash = Game.StateHash(),
        };

        /// <summary>A neural-network or heuristic suggestion for the deciding seat (viewer advice). Null if none.</summary>
        public CAction? Suggest(string policy, out string explanation)
        {
            explanation = null;
            if (Game.IsOver) return null;
            int p = Game.CurrentPlayer;
            var pol = CradlePolicyFactory.Create(policy);
            pol.Reset(p, Game.Players, Rng.Mix(Config.Seed, (ulong)(p + 1)));
            return pol.Choose(new CradleObservation(Game, p), Legal(), out explanation);
        }
    }
}
