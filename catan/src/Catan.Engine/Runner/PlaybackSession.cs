using System;
using System.Collections.Generic;
using Catan.AI;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>
    /// What a viewer drives: either a live AI game (a GameRunner) or the playback of a saved replay.
    /// Both advance one engine action per Step(). The viewer only reads state and calls Step(),
    /// so it cannot change the outcome: a live session produces exactly the game the headless
    /// runner produces for the same seed and policies.
    /// </summary>
    public sealed class PlaybackSession
    {
        public Game Game { get; private set; }
        public readonly string[] Policies;
        public readonly string[] Names;
        public readonly bool IsReplay;

        private readonly GameRunner _runner;   // live mode
        private readonly Replay _replay;       // replay mode
        private int _replayPos;

        public int LastActor { get; private set; } = -1;
        public string LastExplanation { get; private set; }
        public int StepsTaken { get; private set; }

        /// <summary>Per seat: the latest explanation that seat gave for its own decision.</summary>
        public readonly string[] SeatExplanation;

        public static readonly string[] Colours = { "Red", "Blue", "Orange", "White", "Green", "Purple" };

        public static PlaybackSession Live(GameConfig config, string[] policies)
        {
            var seats = new IPolicy[policies.Length];
            for (int i = 0; i < seats.Length; i++) seats[i] = PolicyFactory.Create(policies[i]);
            return new PlaybackSession(new GameRunner(config, seats), policies);
        }

        public static PlaybackSession FromReplay(Replay replay) => new PlaybackSession(replay);

        private PlaybackSession(GameRunner runner, string[] policies)
        {
            _runner = runner;
            Game = runner.Game;
            Policies = (string[])policies.Clone();
            Names = MakeNames(Policies);
            SeatExplanation = new string[Policies.Length];
        }

        private PlaybackSession(Replay replay)
        {
            _replay = replay;
            IsReplay = true;
            Game = new Game(replay.Config);
            Policies = new string[replay.Config.Players];
            for (int p = 0; p < Policies.Length; p++) Policies[p] = p < replay.Policies.Length ? replay.Policies[p] : "?";
            Names = MakeNames(Policies);
            SeatExplanation = new string[Policies.Length];
        }

        private static string[] MakeNames(string[] policies)
        {
            var n = new string[policies.Length];
            for (int p = 0; p < n.Length; p++) n[p] = Colours[p];
            return n;
        }

        public bool IsOver => Game.IsOver;

        /// <summary>Advance one action. Returns false when the game is over.</summary>
        public bool Step()
        {
            if (Game.IsOver) return false;
            if (_runner != null)
            {
                if (!_runner.Step()) return false;
                Record(_runner.LastActor, _runner.LastExplanation);
                return true;
            }
            if (_replayPos >= _replay.Actions.Count)
            {
                if (_replay.ForcedTruncation >= 0) { Game.ForceTruncate(_replay.ForcedTruncation); return true; }
                return false;
            }
            int actor = Game.CurrentPlayer;
            if (!Game.Apply(_replay.Actions[_replayPos]))
                throw new InvalidOperationException($"Replay action {_replayPos} ({_replay.Actions[_replayPos]}) is illegal.");
            string why = _replayPos < _replay.Explanations.Count ? _replay.Explanations[_replayPos] : null;
            _replayPos++;
            if (_replayPos == _replay.Actions.Count && _replay.ForcedTruncation >= 0) Game.ForceTruncate(_replay.ForcedTruncation);
            Record(actor, why);
            return true;
        }

        private void Record(int actor, string why)
        {
            StepsTaken++;
            LastActor = actor;
            LastExplanation = GameRunner.Format(why, Names);
            if (actor >= 0 && !string.IsNullOrEmpty(why)) SeatExplanation[actor] = LastExplanation;
        }

        /// <summary>The game so far as a replay (live sessions record every action; replay sessions return their source).</summary>
        public Replay ToReplay() => _runner != null ? Replay.From(_runner, Policies) : _replay;

        /// <summary>Run to the end (used by determinism checks).</summary>
        public void RunToEnd(int safety = 10000000)
        {
            while (safety-- > 0 && Step()) { }
        }

        /// <summary>Current leader by public victory points (ties: lowest seat). Hidden VP stay hidden.</summary>
        public int Leader()
        {
            int best = 0;
            for (int p = 1; p < Game.N; p++) if (Game.PublicVictoryPoints(p) > Game.PublicVictoryPoints(best)) best = p;
            return best;
        }

        /// <summary>
        /// Play `gamesPerCount` live sessions for each player count 3-6 and list each final state.
        /// The CLI ("catan hashes") and the Unity viewer (menu Catan > Determinism Report) both call
        /// this, so the two outputs can be compared line by line across the two runtimes.
        /// </summary>
        public static string DeterminismReport(int gamesPerCount, ulong baseSeed)
        {
            string[] pool = PolicyFactory.Known;
            var sb = new System.Text.StringBuilder();
            sb.Append("# players seed winner actions turns hash policies\n");
            for (int players = 3; players <= 6; players++)
                for (int i = 0; i < gamesPerCount; i++)
                {
                    ulong seed = Rng.Mix(baseSeed, (ulong)(players * 100000 + i));
                    var pols = new string[players];
                    for (int p = 0; p < players; p++) pols[p] = pool[(int)((seed >> (p * 4)) % (ulong)pool.Length)];
                    var s = Live(new GameConfig { Players = players, Seed = seed }, pols);
                    s.RunToEnd();
                    sb.Append(players).Append(' ').Append(seed).Append(' ').Append(s.Game.Winner).Append(' ')
                      .Append(s.StepsTaken).Append(' ').Append(s.Game.Turn).Append(' ')
                      .Append(s.Game.StateHash().ToString("x16")).Append(' ').Append(string.Join(",", pols)).Append('\n');
                }
            return sb.ToString();
        }

        /// <summary>Text of the last `count` public log events, newest last.</summary>
        public List<string> RecentEvents(int count)
        {
            var list = new List<string>(count);
            var log = Game.Log;
            int start = Math.Max(0, log.Count - count);
            for (int i = start; i < log.Count; i++) list.Add(EventText.Describe(log[i], Game.Board, Names));
            return list;
        }
    }
}
