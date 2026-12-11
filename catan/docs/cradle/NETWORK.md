# Cradle – neural network (M5)

## Design

The Cradle network reuses the CATAN network code (`Catan.Training.PolicyNetwork`: sparse input, two hidden layers of
256, a policy head over action ids plus per-action features, and a value head) with Cradle inputs
(`src/Cradle.Engine/Training/CradleNetwork.cs`). Training code: `src/Catan.Cli/CradleTrainer.cs`.

* **Observation (1,165 sparse inputs)** built only from `CradleObservation`: the decider's own hand, the hand it
  passed on, the visible discard pile (only while it builds from it), every city's built cards by name, and per
  city: coins, shields, monument and side, stages, science symbols, conflict points, whether it has chosen this
  round, hand size, production by good, current score and monument abilities, with **seats placed relative to the
  decider** (slot 0 = me, 1 = right, ...), so one network plays every seat and 2-7 players; plus own prices, era,
  round, phase, player count and discard size. Other hands, other seats' choices this round, tucked stage cards and
  the deck order are never inputs (test `Inputs_do_not_change_when_hidden_information_changes`).
* **Legal-action mask**: only the engine's legal actions are scored (softmax over them).
* **Action ids (461)**: action type (build, free build, stage, sell, discard build) × card name, plus skip. Payment
  variants of one build share an id; **40 action features** tell them apart: the 13 heuristic measurements of the
  action (score changes by category, production, military, coins, trade paid, chains, denial, abilities), which of
  the six heuristic styles would choose it (advisor votes), action type, coins paid left/right, the card's colour,
  chain status, points, shields and era.
* **Deterministic inference**: plain scalar loops in a fixed order; greedy choice. The viewer and CLI produce the
  same games (`Greedy_network_play_is_deterministic_and_files_round_trip`; the Unity self-test's determinism list
  includes no network games, but the network code is the CATAN code already checked Mono = .NET).
  The Unity self-test plays 30 games with network seats (2-7 players) on Mono and the hashes match .NET exactly
  (`docs/results/cradle_m6/determinism_cradle_nn_*.txt`).

## Training (`catan cradle-train-bc`, `cradle-train-ppo`)

All in C# on the CPU (16 threads), about 17 minutes in total. Logs: `docs/results/cradle_m5/`.

1. **Behaviour cloning** (`train_bc.txt`): 30 rounds × 1,000 fresh games, 3-7 players, every seat a heuristic
   drawn from industrial, militaristic, balanced and monument (the four strongest styles in M4), 2 epochs per round
   (≈92,000 decisions per round), whole games held out. Held-out agreement 71% (the teachers disagree with each
   other, so 100% is not possible), value error 0.131. 3.5 minutes.
2. **PPO stage 1** (`train_ppo.txt`): from the cloned network, 200 iterations × 256 games, 3-7 players; one
   sampling network seat per game against heuristics drawn from all six styles, and in 25% of games every seat is
   the network (self-play, all seats trained). Reward = the seat's share of the win (1, 1/k when k share it, else 0),
   GAE λ 0.95, clip 0.2, entropy 0.003, lr 2e-4. Model selection every 10 iterations on 1,500 games with its own seed
   range: win ratio 1.54 → 3.07.
3. **PPO stage 2** (`train_ppo2.txt`): from stage 1's best, 600 iterations × 256 games, now 2-7 players, same
   settings. Selection (now including 2-player games, where the ratio cannot exceed 2) rose from 2.88 to a best of
   3.12 at iteration 460 and stayed at 2.9-3.1 afterwards. The best network is the shipped one
   (`unity/CatanViewer/Assets/StreamingAssets/cradle_nn.bin`, 1.9 MB).

## Results (fresh seeds never used in training or selection)

Win ratio = the candidate seat's share of wins × number of players (1.00 = a fair share; the maximum is the number
of players). One candidate seat per game; every candidate plays the identical games (same seeds, seat and opponents).
± is one standard error.

**Against a mix of the six heuristics, 3-7 players, 10,000 games** (`eval_mixed_3to7.txt`, seed 20261219):

| Candidate | Win ratio | Mean score | Margin vs best opponent | 3p | 4p | 5p | 6p | 7p |
|---|---|---|---|---|---|---|---|---|
| **network (final)** | **3.24 ± 0.03** | 57.7 | +5.5 | 2.58 | 3.03 | 3.32 | 3.55 | 3.73 |
| network after PPO stage 1 | 2.99 ± 0.03 | 56.5 | +4.0 | 2.50 | 2.79 | 3.06 | 3.32 | 3.28 |
| network after cloning only | 1.21 ± 0.02 | 46.8 | −7.8 | 1.29 | 1.24 | 1.17 | 1.13 | 1.22 |
| industrial (best heuristic) | 1.23 ± 0.02 | 46.0 | −7.9 | 1.32 | 1.25 | 1.21 | 1.26 | 1.13 |
| militaristic | 1.09 ± 0.02 | 46.1 | −8.5 | 1.30 | 1.17 | 1.02 | 0.99 | 0.98 |
| balanced | 1.11 ± 0.02 | 46.5 | −8.7 | 1.13 | 1.10 | 1.10 | 1.11 | 1.10 |
| monument | 1.06 ± 0.02 | 46.1 | −9.3 | 1.01 | 1.09 | 1.06 | 1.05 | 1.08 |
| scientific | 0.75 ± 0.02 | 46.0 | −12.2 | 0.56 | 0.76 | 0.76 | 0.81 | 0.86 |
| civilian | 0.72 ± 0.02 | 44.2 | −12.0 | 0.71 | 0.76 | 0.68 | 0.77 | 0.69 |
| random | 0.00 | 20.7 | −40.4 | 0 | 0 | 0 | 0 | 0 |

In win rates: at 3 players the network wins 86% of games (fair share 33%), at 4 players 76%, at 5 players 66%,
at 6 players 59%, at 7 players 53%; the best heuristic in the same seat wins 44%, 31%, 24%, 21% and 16%.

**Against the strongest heuristic only** (every other seat industrial, 5,000 games, `eval_vs_industrial.txt`):
network 3.25 ± 0.04 (score 52.9) against industrial 1.00, militaristic 1.05, balanced 1.00 in the same seat.

**Two players** (with the neutral city, 4,000 games, `eval_2p.txt`): network 1.93 ± 0.01 (wins 96.5%; maximum 2),
stage-1 network 1.80, militaristic 1.27, industrial 1.18, balanced 1.06.

**Sanity check, against itself** (every other seat the network, 3,000 games, `eval_vs_network.txt`): network 1.02 ±
0.04 (a fair share, as it should be); industrial 0.14, militaristic 0.21, balanced 0.16 in that seat.

## What it learned (from `cradle-batch`, 1,000 five-player games, network vs four heuristics)

Compared with the heuristics, the network builds more raw production (3.6 cards vs 1.9-2.9) and military (4.2 vs
2.5-3.9; conflict record 4.0 wins / 1.3 losses), takes guilds far more often (1.5 vs 0.5-0.8; 12.4 guild points vs
3-6), completes its monument more often (63%) and rarely sells cards. It scores less from civic cards. The one-step
heuristics cannot see that a guild's value grows with the neighbours' later cards, nor that early production saves
coins for the rest of the game; the network learned both.

## Limitations

* Strength is measured only against this project's heuristics and itself; there is no human or external opponent.
  "Stronger than the heuristics" is shown above with fresh seeds; nothing more is claimed.
* Selection and final evaluation use the same opponent pool the network trained against; the separate
  industrial-only and self-play checks reduce but do not remove that bias.
* The network was trained on the version-1 rules and catalogue; any change to cards or rules needs retraining
  (input and action sizes are tied to the catalogue's 92 names).
