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

        /// <summary>
        /// The seat a person plays (the first "human" seat), or -1. When set, everything shown to the person
        /// should be that seat's view: other players' development cards and hidden VP stay hidden.
        /// </summary>
        public int HumanSeat { get; private set; } = -1;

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
            HumanSeat = Array.IndexOf(Policies, "human");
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

        /// <summary>True when the game is waiting for the person's decision (Step() will not advance).</summary>
        public bool IsHumanTurn => _runner != null && !Game.IsOver && Game.CurrentPlayer >= 0
                                   && Policies[Game.CurrentPlayer] == "human";

        /// <summary>
        /// The person's action. The engine validates it; an illegal action is refused (returns false) and changes
        /// nothing. Only accepted while it is a human seat's decision.
        /// </summary>
        public bool ApplyHuman(GameAction a)
        {
            if (!IsHumanTurn) return false;
            int p = Game.CurrentPlayer;
            if (_advisor != null) _humanObs.Fill(Game, p);
            if (!_runner.ApplyExternal(a, null)) return false;
            _advisor?.NoteChosen(_humanObs, a);
            Record(p, null);
            return true;
        }

        // ---------------------------------------------------------------- advice for the person

        private NeuralPolicy _advisor;
        private readonly Observation _humanObs = new Observation();
        private readonly List<GameAction> _adviceLegal = new List<GameAction>(128);
        private readonly List<NeuralPolicy.Suggestion> _advice = new List<NeuralPolicy.Suggestion>();
        private readonly List<string> _adviceText = new List<string>();
        private int _adviceAt = -1;

        public bool HasAdvisor => _advisor != null;

        /// <summary>The advising network's estimate of the person's win chance at the current decision (0-1).</summary>
        public float AdviceWinChance { get; private set; }

        /// <summary>
        /// Let a trained network advise the human seat. It sees only that seat's Observation, exactly as if it
        /// were playing the seat, and never chooses: the person does.
        /// </summary>
        public void SetHumanAdvisor(Catan.Training.PolicyNetwork net)
        {
            if (HumanSeat < 0) throw new InvalidOperationException("There is no human seat to advise.");
            _advisor = new NeuralPolicy(net, sample: false, name: "advisor");
            _advisor.Reset(HumanSeat, Game.N, Rng.Mix(Game.Config.Seed, 0xA1UL + (ulong)HumanSeat));
            _adviceAt = -1;
        }

        /// <summary>
        /// The advising network's top options for the person's current decision, most likely first, with text
        /// for each (same order). Empty when there is no advisor or it is not the person's decision.
        /// </summary>
        public IReadOnlyList<NeuralPolicy.Suggestion> Advice(int k, out IReadOnlyList<string> text)
        {
            text = _adviceText;
            if (_advisor == null || !IsHumanTurn) { _advice.Clear(); _adviceText.Clear(); _adviceAt = -1; return _advice; }
            if (_adviceAt == StepsTaken) return _advice;   // same decision as last time
            _humanObs.Fill(Game, Game.CurrentPlayer);
            Game.GetLegalActions(_adviceLegal);
            AdviceWinChance = _advisor.Suggest(_humanObs, _adviceLegal, k, _advice);
            _adviceText.Clear();
            foreach (var sug in _advice) _adviceText.Add(MoveText.ForPlayer(_humanObs, sug.Action, Names));
            _adviceAt = StepsTaken;
            return _advice;
        }

        /// <summary>Legal actions for the deciding human, proposals excluded (any bundle is checked by the engine).</summary>
        public void HumanLegalActions(List<GameAction> list)
        {
            if (IsHumanTurn) Game.GetLegalActions(list); else list.Clear();
        }

        /// <summary>Advance one action. Returns false when the game is over or waiting for a person.</summary>
        public bool Step()
        {
            if (Game.IsOver) return false;
            if (_runner != null)
            {
                if (IsHumanTurn) return false;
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
            // Public victory points only, so a person playing learns nothing hidden.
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

        /// <summary>
        /// An event as the person at the table sees it: other players' bought cards stay face down (the public
        /// log), and in a steal between two other players the card taken is not named, as at a real table.
        /// AIs are not affected: they keep the engine's privileged information.
        /// </summary>
        public static GameEvent MaskForTable(GameEvent e, int viewer)
        {
            e = PublicEventLog.Mask(e, viewer);
            if (e.Type == EventType.Stole && e.Player != viewer && e.A != viewer)
                return new GameEvent(e.Type, e.Player, e.A, -1, e.C, e.Turn);
            return e;
        }

        private GameView _view;
        private int _viewAt = -1;
        private bool _viewOver;

        /// <summary>
        /// What the viewer may draw now. With a person playing: only that seat's knowledge (opponents' hands as
        /// counts) until the game ends, then everything is revealed. Without one: everything.
        /// </summary>
        public GameView View()
        {
            if (_view == null || _viewAt != StepsTaken || _viewOver != Game.IsOver)
            {
                _view = HumanSeat >= 0 && !Game.IsOver ? GameView.ForSeat(Game, HumanSeat) : GameView.Spectator(Game);
                _viewAt = StepsTaken; _viewOver = Game.IsOver;
            }
            return _view;
        }

        /// <summary>Whether the engine would accept this action from the deciding person (for any trade bundle).</summary>
        public bool IsLegalForHuman(GameAction a) => IsHumanTurn && Game.IsLegal(a);

        /// <summary>Text of the last `count` public log events, newest last.</summary>
        public List<string> RecentEvents(int count)
        {
            var list = new List<string>(count);
            var log = Game.Log;
            int start = Math.Max(0, log.Count - count);
            for (int i = start; i < log.Count; i++)
            {
                var e = HumanSeat >= 0 ? MaskForTable(log[i], HumanSeat) : log[i];
                list.Add(EventText.Describe(e, Game.Board, Names));
            }
            return list;
        }
    }
}
