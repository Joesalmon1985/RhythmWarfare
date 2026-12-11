# Outbreak – neural network (M4)

## Design

The Outbreak network reuses the CATAN network code (`Catan.Training.PolicyNetwork`: sparse input, two hidden layers of
256, a policy head over action ids plus per-action features, and a value head), with Outbreak inputs
(`src/Outbreak.Engine/Training/OutbreakNetwork.cs`).

* **Observation (1,534 sparse inputs)** built only from `OutbreakObservation`: cubes per city and strain, hospitals,
  quarantines, the publicly known top of the infection deck, the infection discard, protected cities; each player's
  role, location and hand, **seated relative to the decider** (so one network plays every seat and every player count
  up to 6); cures, eradications, supplies, outbreaks, spread rate, surges drawn, player-deck size, phase, event
  window, actions left, spreads left, Lockdown pending and the surge chance of the next draw. The deck orders are
  never seen: the observation is a sandbox copy with the hidden parts re-randomised.
* **Legal-action mask**: only the engine's legal actions are scored (a softmax over them). Dominated duplicates are
  dropped before scoring (alternative card choices for the same cure; Rapid Response variants), unless an advisor
  chose them.
* **Action ids (311)**: move/direct/open flight/hospital hop per city, build, treat per strain, give, take, cure per
  strain, coordinator moves per city, swap, pass, each event, discard per card. Several legal actions can share an id;
  the **26 action features** tell them apart: whether each heuristic style (balanced, containment, research) would
  choose it ("advisor votes"), the change in the balanced evaluation after the action, the target city's cubes and
  danger and hospital, the card's cure progress, and hand size.
* **Teammates are configurable** in training and evaluation: every seat the network (cooperative self-play), or one
  network seat with heuristic teammates (`--teammates containment`).

## Training (`catan outbreak-train-bc`, `outbreak-train-ppo`)

1. **Behaviour cloning** from the containment team: 10 rounds x 500 fresh games (≈80,000 decisions per round),
   2 epochs each. Held-out agreement 100%: with the advisor-vote feature the network learns to follow the containment
   vote. (In this run the held-out set was split by decision, not by game, so its value error is optimistic; the code
   now holds out whole games.)
2. **PPO** with the team result as the only reward (win = 1), GAE, clipping, entropy bonus, from the cloned network.
   Three runs (`docs/results/outbreak_m4/*_log.txt`):
   * run 1, self-play, entropy 0.003, lr 2e-4: the greedy policy got worse (selection 46.7% → 37.5%) as the entropy
     bonus pulled it away from the advisor;
   * run 2, self-play, entropy 0.0003, lr 5e-5, clip 0.1, 100 x 256 games: selection 44-48%, best 47.8% at the end;
   * run 3, one network seat with containment teammates, same settings, 80 x 256 games: selection 44-45%.
   Model selection used its own seed range; the final evaluation used seeds never used in training or selection.

## Results (fresh seeds, `eval_fresh_seeds.txt`, `eval_confirm_seed20261299.txt`)

Team win rate, rules version 2, 5 surges, 2-4 players cycling, every seat playing the policy:

| Policy | seed set A (2,000 games) | seed set B (6,000 games) |
|---|---|---|
| containment heuristic | 48.0% ± 1.1 | 47.2% ± 0.6 |
| balanced heuristic | 38.8% ± 1.1 | |
| research heuristic | 21.7% ± 0.9 | |
| network, behaviour cloning | 48.0% ± 1.1 (identical games to containment) | |
| network, PPO run 1 best / final | 47.2% / 35.4% | |
| **network, PPO run 2 best (shipped)** | **51.4% ± 1.1** | **48.7% ± 0.6** |
| network, PPO run 3 best | 48.7% ± 1.1 | |

One network seat with containment teammates: containment 48.0%, PPO run 2 best 49.7%, BC 48.0%.
5-6 players (not trained on, `eval_5_6_players.txt`): containment 4.5%, PPO run 2 best 4.1% (1,000 games).

**Conclusion (honest):** the shipped network plays every role and player count 2-6 and is as strong as the best
heuristic team. Its margin over containment (+3.4 and +1.5 points on two fresh seed sets) is at the edge of the noise;
it is **not claimed to be better**. It mostly follows the containment advisor's choice; reinforcement learning with
a team-only reward changed it little, and an entropy bonus that was too large made it worse.

The shipped network is `unity/CatanViewer/Assets/StreamingAssets/outbreak_nn.bin` (the viewer's `nn` seat and
Suggest button); use it headless as `nn:<path>` in any `outbreak-*` command.

## Reproduce

```
dotnet build src/Catan.Cli -c Release
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
$C outbreak-train-bc --rounds 10 --games 500 --epochs 2 --seed 41 --out nets/outbreak_bc.bin
$C outbreak-train-ppo --init nets/outbreak_bc.bin --iters 100 --games 256 --entropy 0.0003 --lr 0.00005 --clip 0.1 \
   --eval-every 10 --eval-games 600 --seed 43 --out nets/outbreak_ppo2.bin
$C outbreak-nn-eval --policies containment,nn:nets/outbreak_ppo2_best.bin --games 2000 --seed 20261215
```
(About 2 + 10 minutes on 16 threads.)
