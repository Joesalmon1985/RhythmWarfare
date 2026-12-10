using System;
using System.Collections.Generic;
using Catan.AI;
using Catan.Core;
using Catan.Runner;

namespace Catan.Training
{
    public sealed class EnvConfig
    {
        public int Players = 4;
        /// <summary>How many seats are controlled externally (by the learner); the rest use <see cref="Opponents"/>.</summary>
        public int Agents = 1;
        /// <summary>Opponent policy specs, cycled over the non-agent seats.</summary>
        public string[] Opponents = { "balanced" };
        /// <summary>Shuffle which seats the agents occupy each episode (seat 0 is otherwise the first agent).</summary>
        public bool RandomizeSeats = true;
        public RewardConfig Reward = new RewardConfig();
        public int MaxTurns = 500;
        public int MaxActions = 20000;
        /// <summary>
        /// Agent-side limit on domestic proposals per turn (proposal ids are dropped from the agent's legal set once
        /// reached). Like the heuristic AIs' own limit this restricts the learner, not the rules. -1 = unlimited.
        /// </summary>
        public int MaxProposalsPerTurn = 3;
    }

    /// <summary>Win/loss is the primary signal; anything else is optional shaping and off by default.</summary>
    public sealed class RewardConfig
    {
        public float Win = 1f, Loss = -1f, Truncated = 0f;
        /// <summary>Reward per victory point gained (by the acting agent, including hidden VP). 0 = off.</summary>
        public float VictoryPointShaping = 0f;
    }

    /// <summary>
    /// A reinforcement-learning environment over the real engine. Agent seats decide via action ids; all other
    /// seats run in-process policies. Works for one learner vs heuristics, several learners, or full self-play
    /// (Agents = Players). The same <see cref="GameRunner"/> drives the game, so the rules are identical.
    /// </summary>
    public sealed class CatanEnv
    {
        public readonly EnvConfig Config;
        public GameRunner Runner { get; private set; }
        public Game Game => Runner.Game;
        public int[] AgentSeats { get; private set; }
        public bool[] IsAgent { get; private set; }
        public string[] SeatPolicies { get; private set; }

        private readonly List<int> _ids = new List<int>();
        private readonly List<GameAction> _scratch = new List<GameAction>();
        private readonly Observation _obs = new Observation();
        private float[] _vec;
        private float[] _pending;      // accumulated shaping reward per seat since its last decision
        private int[] _lastVp;
        private readonly int[] _propKey = new int[6], _propCount = new int[6];

        public CatanEnv(EnvConfig config) { Config = config; }

        /// <summary>Start a new episode. Returns the first agent decision (or a finished game if none).</summary>
        public StepResult Reset(ulong seed)
        {
            int n = Config.Players;
            if (Config.Agents < 0 || Config.Agents > n) throw new ArgumentException("Agents must be 0..Players");
            var rng = new Rng(Rng.Mix(seed, 0x5EA7));
            var seats = new List<int>();
            for (int i = 0; i < n; i++) seats.Add(i);
            if (Config.RandomizeSeats) rng.Shuffle(seats);
            AgentSeats = seats.GetRange(0, Config.Agents).ToArray();
            Array.Sort(AgentSeats);
            IsAgent = new bool[n];
            foreach (int s in AgentSeats) IsAgent[s] = true;
            var policies = new IPolicy[n];
            SeatPolicies = new string[n];
            int k = 0;
            for (int p = 0; p < n; p++)
            {
                if (IsAgent[p]) { policies[p] = new ExternalPolicy(); SeatPolicies[p] = "agent"; }
                else
                {
                    string spec = Config.Opponents[k++ % Config.Opponents.Length];
                    policies[p] = PolicyFactory.Create(spec); SeatPolicies[p] = spec;
                }
            }
            var cfg = new GameConfig { Players = n, Seed = seed, MaxTurns = Config.MaxTurns, MaxActions = Config.MaxActions, RecordEvents = true };
            Runner = new GameRunner(cfg, policies) { RecordExplanations = false };
            _pending = new float[n];
            System.Array.Clear(_propKey, 0, 6); System.Array.Clear(_propCount, 0, 6);
            _lastVp = new int[n];
            return Advance();
        }

        /// <summary>Apply an action id for the agent that must decide now, then run other seats until the next agent decision.</summary>
        public StepResult Step(int actionId)
        {
            if (Game.IsOver) throw new InvalidOperationException("Episode is over; call Reset.");
            int p = Game.CurrentPlayer;
            if (!IsAgent[p]) throw new InvalidOperationException("No agent decision pending.");
            var a = ActionCodec.Decode(actionId, p, Game.N);
            if (a.Type == ActionType.ProposeTrade && Config.MaxProposalsPerTurn >= 0 && ProposalsUsed(p) >= Config.MaxProposalsPerTurn)
                return Current(invalid: true);
            if (!Runner.ApplyExternal(a)) return Current(invalid: true);
            if (a.Type == ActionType.ProposeTrade) _propCount[p]++;
            return Advance();
        }

        private StepResult Advance()
        {
            while (!Game.IsOver && !IsAgent[Game.CurrentPlayer])
            {
                Runner.Step();
                Shape();
            }
            Shape();
            return Current(invalid: false);
        }

        private void Shape()
        {
            if (Config.Reward.VictoryPointShaping == 0f) return;
            for (int p = 0; p < Game.N; p++)
            {
                int vp = Game.TotalVictoryPoints(p);
                if (vp != _lastVp[p]) { _pending[p] += (vp - _lastVp[p]) * Config.Reward.VictoryPointShaping; _lastVp[p] = vp; }
            }
        }

        private StepResult Current(bool invalid)
        {
            var r = new StepResult { Invalid = invalid, Done = Game.IsOver, Winner = Game.Winner, Truncated = Game.Truncated };
            if (Game.IsOver)
            {
                r.Seat = -1;
                r.FinalRewards = new float[Game.N];
                for (int p = 0; p < Game.N; p++)
                {
                    float term = Game.Truncated ? Config.Reward.Truncated : Game.Winner == p ? Config.Reward.Win : Config.Reward.Loss;
                    r.FinalRewards[p] = term + _pending[p];
                    _pending[p] = 0;
                }
                return r;
            }
            int s = Game.CurrentPlayer;
            r.Seat = s;
            r.Reward = _pending[s];
            _pending[s] = 0;
            _obs.Fill(Game, s);
            _vec = ObservationEncoder.Encode(_obs, _vec);
            r.Observation = _vec;
            ActionCodec.LegalIds(Game, _ids, _scratch);
            if (Config.MaxProposalsPerTurn >= 0 && ProposalsUsed(s) >= Config.MaxProposalsPerTurn)
                _ids.RemoveAll(id => id >= ActionCodec.ProposeBase);
            r.Legal = _ids.ToArray();
            return r;
        }

        private int ProposalsUsed(int seat)
        {
            int key = Game.Turn * 2 + (Game.InPairedPhase ? 1 : 0);
            if (_propKey[seat] != key) { _propKey[seat] = key; _propCount[seat] = 0; }
            return _propCount[seat];
        }

        /// <summary>Placeholder policy for agent seats; the environment never asks it to choose.</summary>
        private sealed class ExternalPolicy : IPolicy
        {
            public string Name => "agent";
            public void Reset(int seat, int players, ulong seed) { }
            public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
                => throw new InvalidOperationException("Agent seats are driven by CatanEnv.Step.");
        }
    }

    public sealed class StepResult
    {
        public int Seat;                 // agent seat that must act next, -1 when done
        public float[] Observation;      // encoded observation for that seat (buffer reused between steps)
        public int[] Legal;              // legal action ids for that seat
        public float Reward;             // shaping reward accrued for Seat since its previous decision
        public bool Done, Truncated, Invalid;
        public int Winner = -1;
        public float[] FinalRewards;     // per seat, when Done
    }
}
