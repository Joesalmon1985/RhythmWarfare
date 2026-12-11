# Cradle – design

Cradle is the project's third standalone game: an original card-drafting civilisation game for 2–7 players, built
to the same standard as CATAN and Outbreak (authoritative C# engine, written rules mapped to tests, heuristic AIs
with explanations, a headless laboratory, large validation campaigns, a neural network, and a Unity viewer with a
self-test). It is a genre game: simultaneous secret drafting, passing hands, three eras, production, buying from
neighbours, chains and a personal monument. Its name, goods, card list, costs, counts, monuments, abilities and
scoring formulas are its own; nothing was taken from any published game's catalogue or rulebook.

## Goals

1. The full range of card kinds of the genre (seven goods in two families; military; commerce discounts, income,
   private production and end scoring; coins and treasury; chains; civic; science sets; guilds; monuments with
   special abilities; a full score breakdown) – each effect type tested (RULES_CHECKLIST.md).
2. Hidden information handled properly: simultaneous choices, private hands, tucked stage cards, deck order.
3. Deterministic and replayable: every game reproduces from seed + actions, on .NET and in Unity (Mono).
4. Later use in a combined game: production symbols by good (`City.ProductionSymbols(r)`), completed science sets
   (`City.ScienceSets`, event `ScienceSet`).

## Structure

| Part | Where | What |
|---|---|---|
| Catalogue (data) | `src/Cradle.Engine/Core/CatalogueData.cs` | 148 cards and 7 monuments as text lines; parsed and validated by `Catalogue` |
| Rules | `Core/CradleGame.cs`, `City.cs`, `Payment.cs`, `Scoring.cs` | the only place rules live; `Apply` refuses illegal actions without side effects |
| Information | `Core/CradleObservation.cs` | copies of exactly what one seat may know; AIs and the network see only this |
| AIs | `AI/CradlePolicies.cs`, `AI/CradleHeuristic.cs` | random + six heuristic styles from one weighted evaluator (AI.md) |
| Running | `Runner/` | runner, replays, invariants, validator, statistics, session for viewers, text |
| Network | `Training/CradleNetwork.cs`; trainer `src/Catan.Cli/CradleTrainer.cs` | inputs, action ids, neural policy (NETWORK.md) |
| CLI | `src/Catan.Cli/CradleCommands.cs` | `cradle-*` commands (USAGE.md §6c) |
| Viewer | `unity/CatanViewer/Assets/Scripts/Cradle/` | IMGUI tableau viewer + self-test (`-game cradle`) |
| Tests | `tests/Cradle.Tests` | 54 tests |

## Key decisions

* **Simultaneous choice in a sequential engine.** The engine asks the choosing seats one after another
  (`CurrentPlayer`), stores each choice hidden in `Pending`, and resolves the round only when all have chosen.
  Payments are checked against the start-of-round state, coins received arrive after all payments, and coin
  effects count after all cards are placed, so the order of asking never matters (seat win ratios 0.97–1.05 over
  10,000 AI games).
* **Payment options are enumerated by the engine.** Each legal `Build`/`Stage` action carries how many coins go
  left and right; the engine lists the Pareto-minimal splits (no option that pays at least as much on both sides as
  another). A person or AI picks one; the engine re-checks it.
* **Two players** use a neutral third city that takes a seeded random card each round (build if possible, else
  stage, else sell), never decides and never wins – a fixed rule, so 2-player games stay deterministic.
* **One evaluator, many styles.** All six heuristics are the same one-step evaluator with different weights,
  which also feed the network as per-action features and advisor votes.
* **Viewer reuse.** The viewer follows the Outbreak viewer's pattern (IMGUI, session with Step/ApplyHuman/Rewind,
  replays, self-test) so all three games behave the same way for a person.

## Limitations

* No human playtesting; balance is measured with AI players only (BALANCE.md).
* The heuristics are one-step evaluators; the network beats them clearly (NETWORK.md) but has not been tested
  against strong human players.
* The viewer is a 2D IMGUI tableau with coloured swatches; there is no card art.
* One person per game in the viewer (the screen takes that seat's point of view); hot-seat play with hidden hands
  for several people is not supported.
