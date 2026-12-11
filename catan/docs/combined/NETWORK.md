# CATAN + Outbreak – the combined network (M13)

One network plays every seat of CATAN + Outbreak, at 3-6 players and in any of the four tendencies
(altruistic, self-interested, pragmatic, opportunistic; docs/combined/AI.md). It is the CATAN network class
(`PolicyNetwork`: sparse inputs, two hidden layers of 256, a policy over the legal actions with per-action
features, a value head) with new inputs. Code: `src/Combined.Engine/CombinedNetwork.cs` (`CDecision`,
`NeuralCombinedPolicy`), training `src/Catan.Cli/CombinedTrainer.cs`, tests `tests/Combined.Tests/CombinedNetworkTests.cs`.

## What it sees (hidden information)

Everything is built from the seat's `CombinedObservation` and the legal actions:

* the CATAN observation encoder (own hand and development cards; others' card *counts* only, public points),
* on Outbreak turns, the Outbreak network's encoder (`ODecision`; deck orders are re-randomised by the observation),
* a combined block: stage, the seat's **tendency** (one-hot input: one network, four behaviours), per district its
  cubes, outbreak risk, hospital, my / others' / the leader's buildings and their production, per player resources
  lost to infection, points, Outbreak hand size and whose turn, cures, supplies, outbreaks, cures still needed for
  victory, the danger estimate and the turn.

Actions: CATAN catalogue ids (incl. up to 3 catalogue trade proposals a turn), Outbreak ids, and one id per
medical Knight target (district x strain): 1,086 in all. Per-action features: the CATAN action features, the Outbreak
action features, and a combined block – the four tendency AIs' votes (advisors) and, for placements, the robber and
medical Knights, the disease and the owners of the district concerned.

Tests: two games that differ only in an opponent's hidden development card (and, until the first draw, in both
Outbreak deck orders) give identical inputs, advisor votes and choices for every other seat, on CATAN and Outbreak
turns; every offered action is legal (or a catalogue proposal) and every id is in range; untrained networks play
3, 4, 5 and 6 players with all tendencies cleanly and their games replay; a saved network loads as
`nn:<file>@<tendency>` and plays identically.

## Training

All on CPU with the repository's own C# trainer (no PyTorch).

1. **Imitation (BC)**: 12 rounds x 400 fresh games at mixed tables (3-6 players, each seat a random tendency AI),
   30% of decisions recorded, value target = this seat won. Held-out agreement with the teacher (whole held-out
   games): **95.5%**, while the teacher's choice equals its own tendency advisor's vote (an input) in 96.4% of
   decisions – the network mostly learned to follow that vote. The value head does not beat a constant
   (mse 0.148 vs 0.152). `docs/results/combined_m13/bc.log`.
2. **Self-play (PPO)** from the BC network: 60 iterations x 96 games, every seat the sampling network with a random
   tendency, reward 1 for winning. Selection every 10 iterations on its own seeds (one network seat, 400 games per
   tendency): 0.493, 0.490, **0.516 (iteration 30, kept)**, 0.510, 0.462, 0.477 share of fair. Entropy rose from
   0.15 to 0.69: no steady improvement. `ppo.log`.
3. **Without advisor votes** (experiment): the same BC with the four votes removed reaches 84% held-out agreement.

## Results (fresh seeds 20261218, never used for training or selection)

One candidate seat per game at a table of tendency AIs; for each tendency the heuristic and the network play the
same 1,500 games. "Share of fair" = wins / (1/players); about 42% of games end in a collective defeat, so a seat
that plays exactly like the others scores about 0.58, not 1.

| candidate seat | altruistic | self-interested | pragmatic | opportunistic | mean |
|---|---|---|---|---|---|
| tendency AI | 0.578 | 0.606 | 0.524 | 0.602 | 0.578 |
| BC network | 0.530 | 0.587 | 0.501 | 0.568 | 0.547 |
| **PPO network (shipped)** | 0.531 | 0.522 | 0.538 | 0.629 | 0.555 |
| network without advisor votes | 0.151 | 0.255 | 0.166 | 0.233 | 0.201 |

Standard error of each cell ≈ 0.04 (0.02 for the last row).

Whole tables (1,500 games, every seat the network with the seat's drawn tendency vs every seat the AIs, same seeds):

| | games with a winner | collective defeat | mean VP | lost to infection |
|---|---|---|---|---|
| tendency AIs | 56.5% | 43.5% | 5.45 | 8.93 |
| BC network | 55.8% | 44.2% | 5.39 | 8.67 |
| PPO network | 59.5% | 40.5% | 5.54 | 8.70 |
| no advisor votes | 56.9% | 43.1% | 5.08 | 13.66 |

What this shows, and what it does not:

* The BC and PPO networks play about as well as the tendency AIs they learned from. No difference above is
  statistically clear (PPO's +3.0 points of winners at whole tables is about 1.6 standard errors). **The networks are
  not shown to be better than the AIs**, nor than each other.
* They depend on the advisors: without the tendency AIs' votes as inputs the same training gives a much weaker
  player (about a third of the AIs' win rate as one seat; its tables lose 50% more resources to infection).
* Tendencies stay distinguishable through the input (e.g. medical Knights per game follow the AIs: altruistic
  0.46, self-interested 0.24-0.27).

The shipped network is the PPO network (`unity/CatanViewer/Assets/StreamingAssets/combined_nn.bin`, sha256
f09bd6d7...), chosen on the selection seeds; the final table above was run once, after the choice.

## Use

* CLI: any combined command takes `nn:<file>@<tendency>` as a seat (`nn:<file>` = pragmatic), e.g.
  `catan combined-batch --policies nn:combined_nn.bin@opportunistic,pragmatic,altruistic,self-interested`.
* Train / evaluate: `combined-train-bc`, `combined-train-ppo`, `combined-nn-eval` (see `catan help`).
* Viewer: with `combined_nn.bin` installed (`sh unity/sync_engine.sh "" "" <file>`), seats can be `nn@<tendency>`.
