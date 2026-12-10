# Back to Basics – CATAN simulation: architecture

Everything lives in `catan/` on the `back-to-basics` branch. The rest of the Rhythm Warfare repository
(the Godot project on `main` and the other branches) is untouched.

```
catan/
  Catan.slnx
  src/Catan.Engine/        netstandard2.1, C# 9: loads unchanged in Unity 6 and in .NET 10
    Core/                  Simulation core: board graph, game state, rules, actions, events, observations, replays
    AI/                    Policies: Random, Heuristic (Balanced / Expansionist / Development presets), Neural
                           (a trained PolicyNetwork), Human (a marker: the person's moves come from the viewer)
    Training/              Neural-network interface: action codec, observation encoder, reward, environment;
                           PolicyNetwork (actor-critic MLP), DecisionFeatures/ActionFeatures (network inputs)
    Runner/                Running games with policies, batch statistics
  src/Catan.Cli/           net10.0 command-line app: play, batch, tournament, replay, bench, validate, train-server,
                           train-bc / train-ppo / nn-eval (Trainer.cs: imitation, PPO, paired evaluation)
  tests/Catan.Tests/       NUnit rules tests + invariant tests over many simulated games
  python/                  Python client for the training server + a small policy-gradient example
  unity/CatanViewer/       Unity 6 viewer; consumes Catan.Engine.dll, never enforces rules
  docs/                    This file, RULES_CHECKLIST.md, USAGE.md, results
```

## The five logical components

| Component | Where | Notes |
|---|---|---|
| Simulation Core | `Catan.Engine/Core` | `Game` is the only authoritative state. `Apply(action)` validates and returns `false` (state untouched) for an illegal action. |
| AI Players | `Catan.Engine/AI` | `IPolicy.Choose(Observation, legal actions, out explanation)`. Policies only ever see an `Observation`. |
| Headless Runner | `Catan.Engine/Runner` + `Catan.Cli` | `GameRunner` drives one game with one policy per seat; the CLI adds batches, tournaments, benchmarks and replays. |
| Training Interface | `Catan.Engine/Training` + `Catan.Cli train-server` + `python/` | Fixed action ids, legal masks, float observation vectors, rewards; Python talks to the C# engine over stdin/stdout JSON lines. |
| Unity Viewer | `unity/CatanViewer` | Draws a `Game` and advances it through `Runner/PlaybackSession` (a `GameRunner` for live games, or re-simulation of a replay). It only calls `Step()` and reads state. |

## The engine interface

```
var game = new Game(new GameConfig { Players = 4, Seed = 42 });   // CreateGame(configuration, seed)
Observation obs = Observation.For(game, player);                  // GetObservation(player)
game.GetLegalActions(list);                                       // GetLegalActions (for game.CurrentPlayer)
game.Apply(action);                                               // ApplyAction
game.CurrentPlayer / game.Phase                                   // GetCurrentDecision
game.IsOver / game.Winner / game.Truncated                        // GetGameResult
```

The game is a sequence of discrete decisions. At each point exactly one player decides (`CurrentPlayer`) in a
`Phase`. Multi-part decisions are sequential: discarding is one card per action, Year of Plenty is one
resource per action, Road Building places one road per action, and a domestic trade is propose → each eligible
player answers → proposer confirms one partner or cancels.

Domestic trade proposals carry arbitrary bundles, so they are not enumerated in `GetLegalActions`;
`CanProposeTrade(p)` says whether one may be made and `IsLegal` validates any bundle. The training codec exposes
a fixed catalogue of proposals (up to two cards each side); that is a limit of the encoding, not of the engine.

## Randomness and determinism

All randomness comes from a SplitMix64 generator (`Core/Rng.cs`), never `System.Random`, because .NET and
Unity's Mono implement `System.Random` differently. The engine's generator is seeded from the game seed and is
used for: board generation, starting player, deck shuffle, dice, and the card taken by the robber. Each AI seat
gets its own generator derived from (game seed, seat), so policy randomness never shifts engine randomness.
A replay is the configuration + seed + the list of actions; replaying re-simulates and must reproduce the
same `StateHash()`.

## Information

`Observation` is a copy built for one player. It contains the whole board, every player's exact resources
(this project's privileged variant), bank, public VP, played development cards, development card counts, own
development cards, piece counts, road lengths, Longest Road/Largest Army, phase and the public event log.
It does not contain: opponents' unplayed card identities, opponents' hidden VP, the deck order, or the RNG.
The public event log masks the type of development cards bought by other players.

## Simplicity choices

* One engine assembly, no frameworks, no ECS, no physics, no real-time ticking.
* Static board graph per board size (`BoardTopology`), dynamic per-game layout (`Board`).
* `GameAction` is a small struct; `GameEvent` is a small struct; the replay format is plain text.
