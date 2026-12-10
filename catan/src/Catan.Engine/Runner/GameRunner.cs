using System;
using System.Collections.Generic;
using Catan.AI;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>
    /// Drives one game: asks the deciding seat's policy for an action, applies it, records it.
    /// Headless runs, training and the Unity viewer all use this same loop.
    /// </summary>
    public sealed class GameRunner
    {
        public readonly Game Game;
        public readonly IPolicy[] Seats;
        public readonly List<GameAction> Actions = new List<GameAction>();
        public readonly List<string> Explanations = new List<string>();
        public readonly List<int> Actors = new List<int>();
        public readonly int[] InvalidAttempts;
        public bool RecordExplanations = true;

        /// <summary>Safety limit: a turn with more decisions than this is truncated (catches looping policies).</summary>
        public int MaxActionsPerTurn = 2000;

        private readonly Observation[] _obs;
        private readonly List<GameAction> _legal = new List<GameAction>(128);
        private int _turnSeen = -1, _actionsThisTurn;

        public GameRunner(GameConfig config, IPolicy[] seats)
        {
            if (seats.Length != config.Players) throw new ArgumentException("One policy per player is required.");
            Game = new Game(config);
            Seats = seats;
            InvalidAttempts = new int[seats.Length];
            _obs = new Observation[seats.Length];
            for (int p = 0; p < seats.Length; p++)
            {
                _obs[p] = new Observation();
                seats[p].Reset(p, seats.Length, Rng.Mix(config.Seed, 0xA1UL + (ulong)p));
            }
        }

        public bool IsOver => Game.IsOver;

        /// <summary>The last applied action's actor, action and explanation (null before the first step).</summary>
        public int LastActor { get; private set; } = -1;
        public GameAction LastAction { get; private set; }
        public string LastExplanation { get; private set; }

        /// <summary>Make one decision. Returns false if the game was already over.</summary>
        public bool Step()
        {
            if (Game.IsOver) return false;
            int p = Game.CurrentPlayer;
            var obs = _obs[p];
            obs.Fill(Game, p);
            Game.GetLegalActions(_legal);
            var choice = Seats[p].Choose(obs, _legal, out string why);
            if (!Game.Apply(choice))
            {
                InvalidAttempts[p]++;
                choice = Fallback(_legal);
                why = "(invalid choice replaced by a safe legal action)";
                if (!Game.Apply(choice)) throw new InvalidOperationException("Fallback action rejected: " + choice);
            }
            Record(p, choice, why);
            return true;
        }

        /// <summary>Apply an externally chosen action (e.g. from a neural network). Returns false if illegal.</summary>
        public bool ApplyExternal(GameAction a, string why = null)
        {
            int p = Game.CurrentPlayer;
            if (!Game.Apply(a)) { if (p >= 0) InvalidAttempts[p]++; return false; }
            Record(p, a, why);
            return true;
        }

        private void Record(int p, GameAction a, string why)
        {
            Actions.Add(a);
            Actors.Add(p);
            if (RecordExplanations) Explanations.Add(why);
            LastActor = p; LastAction = a; LastExplanation = why;
            if (Game.Turn != _turnSeen) { _turnSeen = Game.Turn; _actionsThisTurn = 0; }
            if (++_actionsThisTurn > MaxActionsPerTurn) Game.ForceTruncate(2);
        }

        private static GameAction Fallback(List<GameAction> legal)
        {
            foreach (var a in legal) if (a.Type == ActionType.EndTurn) return a;
            foreach (var a in legal) if (a.Type == ActionType.RejectTrade) return a;
            foreach (var a in legal) if (a.Type == ActionType.CancelTrade) return a;
            return legal[0];
        }

        public void RunToEnd()
        {
            while (Step()) { }
        }

        public static GameRunner Play(GameConfig config, IPolicy[] seats)
        {
            var r = new GameRunner(config, seats);
            r.RunToEnd();
            return r;
        }

        /// <summary>Replace {pN} tokens in an explanation with names.</summary>
        public static string Format(string text, IReadOnlyList<string> names)
        {
            if (string.IsNullOrEmpty(text)) return text;
            for (int p = 0; p < names.Count; p++) text = text.Replace("{p" + p + "}", names[p]);
            return text;
        }
    }
}
