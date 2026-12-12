# skill_m1: skill benchmark and rollout-taught networks (12 Dec 2026)

Branch `skill-training` (from `back-to-basics` 05437da), local commits only. Plan: `docs/training/RUN_PLAN.md`,
instructions: `docs/training/RUN_PROMPT.md`. Running log with every command and seed: [LOG.md](LOG.md).

## Owner decisions needed (top of the list)

1. **Leaders module is on by default everywhere (your decision this morning, done).** Consequences you accepted, now
   measured: the Cradle and trio game-hash lists changed (new references in `hashes_leaders_on.txt`; with
   `Leaders=false` the old lists are reproduced byte for byte); the shipped `cradle_nn.bin` never saw leaders (it still
   takes 2.8x its fair share against the heuristics, which also play leaders); **the match calibration no longer holds**:
   on the same seeds the tendency-AI table loses 45.6% (4p) / 53.2% (6p) of matches with leaders off but only 35.4% /
   31.8% with leaders on (side agent's measurement, `docs/results/trio_nn/leaders_off_heuristic.txt`). The match rules in
   `docs/match/RULES.md` need re-tuning if the old difficulty is wanted.
2. **A bug in my leaders change is fixed here:** `trio-batch`, `trio-play` and `trio-balance` read an empty `--set` as
   an old saved replay and silently ran with leaders off. Only saved replays now use that rule. `trio-validate` and
   the hash lists were never affected.
3. **No shipped network should be replaced today.** CATAN: every fine-tune loses whole games (best: -0.075 ± 0.028 on the selection seed, -0.103 ± 0.012
   on the final seed). Outbreak: no measurable change. Cradle: not trained. Trio: the new networks are level with or
   slightly behind the tendency AIs (match defeat 37.8% vs 36.4%). Keep the four shipped `*_nn.bin`.
4. **CATAN resource hands are open** to every AI in the existing code (and so to the networks and the rollout
   teacher). Rollouts re-randomise the dice, the undrawn development deck and every seat's stream; opponents' unplayed
   development cards keep their identities in rollouts (a small leak in the teacher only; detectors and network inputs
   are unaffected). Decide whether hidden hands should be enforced before the next training round.
5. **Trio network (added today at your request):** two behaviour-cloned networks exist (`trio_bc_v1`, votes on;
   `trio_bc_noadv_v1`, trained without votes). They play the match about as well as the tendency AIs they copied and
   no better (final seeds, like for like: 37.8% collective defeat vs 36.4%); see the trio section. Whether to continue with PPO from `trio_bc_noadv_v1` is your call.

## Gate G1 per game

| Game | As planned | Outcome |
|---|---|---|
| CATAN, 4p, 600 pairs | network + rollouts at tagged decisions, 6 candidates x 16 rollouts, balanced continuation, switch to the best estimate: **-13.7 pts** (90% -18.2 to -9.2) | **No-go as planned.** Diagnosis (plan's fallback list): switching only when a paired test beats the network's choice and 64 rollouts: **+10.2 pts** (+6.1 to +14.2); confirmed on 600 fresh pairs: **+8.3 pts** (+4.2 to +12.4) -> **go** with the guarded 64-rollout teacher. Network as continuation: stopped after 10 min, not measured |
| Outbreak, 4p, 600 pairs | every seat picks the turn's plan (containment, balanced, research, network) by 4 x 16 rollouts, containment continuation | **Go:** rollout team 29.7% vs containment 21.0% (**+8.7 pts**, +5.3 to +12.1) and vs the network team 23.8% (**+5.8 pts**, +2.2 to +9.4) |
| Cradle | – | Cut (first in the plan's cut order) |

Raw: [g1_catan.md](g1_catan.md), [g1_outbreak.md](g1_outbreak.md).

## Stage 1: baseline (selection seed 2026121322)

Ratio = win share x players (1.0 = fair share); Outbreak = team win %. ± one standard error. Full tables:
[stage1_tables.md](stage1_tables.md), statements: [baselines.md](baselines.md).

| Game | Network | Votes zeroed | Best heuristic | Paired (zeroed - with votes) | Network departs from every advisor |
|---|---|---|---|---|---|
| CATAN, mixed seats, 3-6p, 16,000 games | 1.97 ± 0.02 | 0.71 ± 0.01 | development 1.25 ± 0.02 | -1.26 ± 0.02 | 28.6% of decisions |
| Outbreak, team, 2-6p, 10,000 games | 30.7 ± 0.5 | 0.0 ± 0.0 | containment 29.4 ± 0.5 | -30.7 pts ± 0.5 | 0.5% |
| Cradle, mixed seats, 3-7p, 20,000 games, leaders on | 2.80 ± 0.02 | 2.84 ± 0.02 | industrial 1.22 ± 0.02 | +0.044 ± 0.017 | 40.9% |

CATAN depends on the votes but is more than a vote picker; Outbreak is a selector between advisor plans; Cradle ignores
its votes. CATAN against copies of itself: 0.99 ± 0.03 (fair), 74.8 turns, no truncated games. The PPO
rollout/update timing split was not measured (no GPU trainer was built, so it would decide nothing).

## CATAN: benchmark, labels, training

**Benchmark** (stage 4; 4-player positions mined on 2026121302; 64 rollouts per candidate, best picked on 32 and
measured on the other 32, so regret is unbiased; candidates = network top 3, the three advisors, 2 random, each
policy's own choice; balanced continuation). Regret in win probability per decision, ± SE. A first pass with
32 rollouts that picked and scored on the same rollouts overstated every regret by about 0.03-0.05
([stage4_catan_selection_biased32.md](stage4_catan_selection_biased32.md)); it is not used.

| Skill (detector) | Positions | Network | Network, votes zeroed | development | Frequency (per seat per game) | Chosen |
|---|---|---|---|---|---|---|
| CAT-08 setup placement | 1,000 | 0.040 ± 0.004 | 0.045 ± 0.004 | 0.047 ± 0.004 | 4.0 | yes |
| CAT-04 turn end above 7 cards with a build legal | 1,317 | 0.023 ± 0.003 | 0.020 ± 0.003 | 0.028 ± 0.003 | 4.3 | yes |
| CAT-20 first main decision with 7+ points | 1,000 | 0.024 ± 0.003 | 0.022 ± 0.003 | 0.030 ± 0.004 | 2.5 | yes |
| CAT-13 Knight playable before rolling | 1,000 | 0.012 ± 0.003 | 0.003 ± 0.002 | 0.017 ± 0.003 | 2.9 | yes |
| CAT-03 robber move, 2+ hexes | 1,000 | 0.007 ± 0.003 | 0.009 ± 0.003 | 0.008 ± 0.003 | 4.7 | no (smallest total) |
| CAT-17 trade answers | 1,000 | 0.001 ± 0.002 | 0.001 ± 0.002 | 0.002 ± 0.002 | 25 | no: already competent |
| ordinary decisions | 994 | 0.015 ± 0.003 | 0.013 ± 0.002 | 0.017 ± 0.003 | – | – |

**Labels** (stage 5; positions mined on 2026121301, stream 2026121311): with 32 rollouts only 1,525 of 12,000 kept
(below 1,000 per skill); at 64 rollouts on 36,000 positions 6,398 kept (CAT-04 1,159, CAT-08 1,904, CAT-13 1,770,
CAT-20 1,565). Label-quality check on 500 kept positions with a second stream (2026121314): **78.4% agreement raw,
83.2% where the second run had the same candidate** (29 positions differed only because random candidates depend on
the stream). Below the 80% bar on the raw count; I went on, on the like-for-like count, and say so here.

**Training (stage 6) failed.** Fine-tuning copies of the network on labels mixed with its own decisions (retention):

| Network | Settings | Selection regret, trained skills (sum of 4) | Selection table vs baseline (2,000 games per count, paired) |
|---|---|---|---|
| baseline | – | 0.098 | – |
| rbc_a_e2 / a_e4 | dropout 0.25, lr 1e-4, retention 1:1 | 0.088 / 0.088 (CAT-13 0.012 -> 0.004-0.006, CAT-08 0.040 -> 0.036) | -0.275 ± 0.030 / -0.314 ± 0.031 |
| rbc_b_e4 | dropout 0.5 | 0.089 | -0.404 ± 0.031 |
| rbc_c_e1 (tuning 1 of 2) | dropout 0.25, lr 3e-5, retention 4:1 | – | -0.075 ± 0.028 (90% -0.121 to -0.029) |
| rbc_d_e1 (tuning 2 of 2) | c without the setup labels | – | -0.083 ± 0.028 |

Every fine-tuned network loses whole games, mostly at 3 players (4-player labels only; 1.64 -> 1.13-1.46). The
targeted gain is real for CAT-13 and small for CAT-08, nothing for CAT-04 and CAT-20; with the whole-game loss this is
a failure by the plan's rule, so CATAN has **no candidate network** and no stage 7. Likely causes, untested: the
teacher's balanced continuation values positions for a balanced player, not for the network; 4-player-only labels;
labels are a small, odd slice of the decisions, and even gentle changes to a PPO-tuned network cost it whole games.
The rollout player itself is strong (+8 to +10 points), so the teacher is worth keeping; the next try should label
with the network as continuation (too slow today) and at every player count.

## Outbreak: labels, training

**Labels** (positions from 400 games played by the network team, 3-5 players, seed 2026121301; stream 2026121311):
at the first action of each turn the four plans were valued by rollouts; a turn is kept when the best plan beats the
second by a paired test at 90%, and the kept plan's decisions in that turn are the labels. With 32 rollouts per plan
215 of 8,268 turns kept (2.6%, 858 decisions, below the bar); with 64 rollouts 274 turns (3.3%, **1,094 labelled
decisions**). In kept turns the best plan was research 68%, balanced 23%, network 5%, containment 4%; the network's
own plan was beaten in 260 of 274. The label-quality check with a second stream was not run for Outbreak (time).

**Training (stage 6): no effect.** Selection table, 2,000 games per player count, 2-6 players, paired:

| Network | Settings | Team win % | Paired vs baseline |
|---|---|---|---|
| baseline | – | 30.7 ± 0.5 | – |
| rbc_a_e1 | dropout 0.25, lr 3e-5, retention 4:1 | 30.8 ± 0.5 | +0.1 ± 0.2 (90% -0.3 to +0.4) |
| rbc_a_e3 | same, 3 epochs | 30.5 ± 0.5 | -0.3 ± 0.3 |
| rbc_b_e3 | dropout 0.5 | 30.5 ± 0.5 | -0.2 ± 0.3 |

Agreement with the labelled plan rose only from 41.6% to 42.3%, so the skill did not move, and the plan's acceptance
(selection regret falls) cannot be shown; Outbreak has **no candidate network**. The search itself is worth a lot:
plan choice by rollouts lifts a 4-player team by 6-9 points. But at the first action of a turn the plans differ
clearly in only about 3% of turns, which is too few labels for 1,000 decisions to shift a network trained on millions.
Next: label every decision of the rollout team (not only significant turns) or distil the rollout team by PPO
from its own games.

## Trio network (side agent, merged from branch trio-nn)

Built by the side agent in its own worktree (branch `trio-nn`, 4 commits, merged locally into skill-training), checked
here: tests pass, hash lists unchanged, network files' sha256 as reported. Design: [docs/trio/NETWORK.md](../../trio/NETWORK.md).
One input space (6,316) and action space (1,676: combined, Cradle cards, 30 leaders x 4, cures, allocations) over all
three games; per-action features include the four trio tendency AIs' votes; a hidden-information test (swapping hidden
cards, hands, deck orders leaves a seat's inputs unchanged). Behaviour cloning from the tendency AIs on match-rule games
(seeds 2026121401-16), leaders on.

Its own evaluation (500 paired matches per table, seeds 2026121450/51, collective defeat, lower is better):

| All seats | 4 players | vs tendency AIs | 6 players | vs tendency AIs |
|---|---|---|---|---|
| tendency AIs | 35.4% ± 2.1 | – | 31.8% ± 2.1 | – |
| trio_bc_v1 (votes) | 33.2% ± 2.1 | -2.2 ± 2.5 | 38.6% ± 2.2 | **+6.8 ± 2.4 (worse)** |
| trio_bc_v1, votes zeroed | 85.4% | +50.0 | 92.4% | +60.6 |
| trio_bc_noadv_v1 (trained without votes) | 32.0% ± 2.1 | -3.4 ± 2.8 | 31.0% ± 2.1 | -0.8 ± 2.5 |
| shipped networks played plain | 91.0% | +55.6 | 91.4% | +59.6 |

So the trio networks are as good as the tendency AIs and no better; the plain standalone networks do not cooperate at
all in the match. Final-seed match tables for both are in the final evaluation below. Not done: PPO, 3 and 5 players
in its evaluation; the value head never beat a constant.

## Final evaluation (stage 8: positions 2026121303, games 2026121323, used once)

No game produced a candidate, so the shipped networks were measured; the best failed CATAN fine-tune (`rbc_c_e1`) is
shown on the CATAN rows only, to test whether its selection result held. Raw: [final_catan_regret.md](final_catan_regret.md),
[final_tables.md](final_tables.md), [final_match.txt](final_match.txt), `final_match_trio_bc_*.txt`.

**CATAN regret on unseen positions** (6,955 positions, 64 rollouts split 32/32):

| Skill | Network | rbc_c_e1 | Votes zeroed | development |
|---|---|---|---|---|
| CAT-08 setup (trained) | 0.038 ± 0.004 | 0.035 ± 0.004 | 0.039 ± 0.004 | 0.049 ± 0.004 |
| CAT-04 (trained) | 0.015 ± 0.003 | 0.017 ± 0.003 | 0.015 ± 0.003 | 0.018 ± 0.003 |
| CAT-13 (trained) | 0.012 ± 0.003 | **0.007 ± 0.003** | 0.005 ± 0.002 | 0.015 ± 0.003 |
| CAT-20 (trained) | 0.019 ± 0.003 | 0.019 ± 0.003 | 0.017 ± 0.003 | 0.022 ± 0.003 |
| CAT-03 (untrained) | 0.009 ± 0.002 | 0.009 ± 0.002 | 0.009 ± 0.002 | 0.008 ± 0.002 |
| CAT-17 (untrained) | -0.004 ± 0.002 | -0.004 ± 0.002 | -0.004 ± 0.002 | -0.002 ± 0.002 |

The CAT-13 gain carries over to unseen positions, CAT-08 a little, untrained skills unchanged. Whole games decide it:

**Standalone tables** (seed 2026121323):

| Table | Network | Comparison | Paired difference (90% interval) |
|---|---|---|---|
| CATAN mixed, 10,000 games per count 3-6p | 1.99 ± 0.01 | rbc_c_e1 1.88 ± 0.01; votes zeroed 0.71; development 1.22 | rbc_c_e1 **-0.103 ± 0.012** (-0.124 to -0.083) |
| CATAN vs balanced / development / expansionist, 2,000 per count | 2.03 / 1.74 / 2.45 | rbc_c_e1 1.91 / 1.60 / 2.39 | -0.123 / -0.149 / -0.059, all intervals below 0 |
| CATAN head to head: rbc_c_e1 at a table of shipped networks | – | 0.93 ± 0.02 (network in its place 1.03) | -0.096 ± 0.024 |
| Outbreak team, 4,000 games per count 2-6p | 30.8% ± 0.3 | containment 30.1%; votes zeroed 0.0% | containment -0.7 ± 0.2 pts |
| Cradle mixed, 10,000 per count 3-7p, leaders on | 2.80 ± 0.01 | votes zeroed 2.82; industrial 1.23 | votes zeroed +0.024 ± 0.011 |

**CATAN + Outbreak** (2,000 games, 3-6p, seats drawn from the tendency AIs, the combined network and the plain
CATAN + Outbreak networks): collective defeat 42.0%. The plain network seat wins 22.5% of its seats (1.73x fair share)
but never plays a medical Knight for the team (0.000 per seat, the others 0.22-0.36); the combined network 12.6% (0.95x); tendency AIs 9.9-11.6%.

**Three-game match** (`--match 3`, 2,000 matches, 3-6p, leaders on), collective defeat (lower is better):

| All seats | Defeat | Like-for-like comparison |
|---|---|---|
| tendency AIs, four tendencies rotating | 36.4% | – |
| trio_bc_v1, same four tendencies | 37.8% | +1.4 vs the tendency AIs |
| trio_bc_noadv_v1, same four tendencies | 37.8% | +1.4 (per player count it differs from trio_bc_v1; the totals match by chance) |
| pragmatic tendency AI everywhere | 28.8% | – |
| trio_bc_v1, pragmatic (bare `nn:`) | 30.9% | +2.1 vs pragmatic AIs |
| trio_bc_noadv_v1, pragmatic | 29.9% | +1.1 |
| shipped standalone networks played plain | **95.4%** | they do not cooperate |

The trio networks are level with, or slightly behind, the tendency AIs they copied; nothing here suggests replacing
those AIs. (The first match tables compared bare `nn:` seats, which play the pragmatic tendency, with mixed-tendency
AIs and seemed to show the networks 6 points better; the like-for-like rows correct that.)

**Success criteria (plan section 8):** CATAN: regret fell on one trained skill, but whole games are worse by far more
than one standard error -> **failure**. Outbreak: no candidate (no effect) -> **failure of the training experiment**;
its gate passed. Cradle: not attempted.

## New networks (nets/skill/, git-ignored)

None of these is a candidate to replace a shipped network. Shipped networks untouched (sha256 checked at the end).

| File | sha256 |
|---|---|
| `catan_rbc_a_e1.bin` | `fc92b2ae4cd20a8d0b61258510f440f2ba0258227a7a8aa4e1ddecec1425d8a9` |
| `catan_rbc_a_e2.bin` | `de024451f5e41641f4ad79ccc296261a936bcf5bd48550bd8ebec88e102a2b47` |
| `catan_rbc_a_e3.bin` | `b9ffbd0a74bff377bd84673c7e8fc8c8c2e03a10c8efde0cf1c56bc0720abcc0` |
| `catan_rbc_a_e4.bin` | `d63ba4e191f90c2fdcca4cf8e4f4004d2d15390a269c8f228e07ffe4c4193b75` |
| `catan_rbc_b_e1.bin` | `33b210ebe3f343df35238908e195d4f3dfad0acb9bf6336498c139d38d27fcc4` |
| `catan_rbc_b_e2.bin` | `368a25feea7bbe5fe85096e5a62a9d460bcd67d3a9814331491edb46183567cc` |
| `catan_rbc_b_e3.bin` | `7729d55489b245f0fdd832435670f102f145c13dee9d302bf5647247f44db953` |
| `catan_rbc_b_e4.bin` | `cfc65ddb9dbcfc75012e7c50b6c3812677f537c3f845812d7b396190f18d6bea` |
| `catan_rbc_c_e1.bin` | `5743d85726a30f2b0a706671d9935f5ec6a3a6e6cbba269454114c7d00bf96f7` |
| `catan_rbc_c_e2.bin` | `f591c2198ec535d792e6965cd53d86806cc7e5edf8e2ff4c9c4bacc1bf25a6d5` |
| `catan_rbc_d_e1.bin` | `7fabe3c4a88b5266b58fcb537101ac1178fd4340fdf092a49438e7d43bb15098` |
| `catan_rbc_d_e2.bin` | `1f6b66dee909925f74fd2ebf3761f5a99da273b2cbcea46788b1416c8a82e08c` |
| `outbreak_rbc_a_e1.bin` | `888378c0c21d752a04a67cc9820d4411a2703d5cee03b2cf53f681c40380139e` |
| `outbreak_rbc_a_e2.bin` | `e1c44d5a6114d1bef2b0b3fb0cb6e8d7544ca59ed8ab87e26bbd54d23ac29a0a` |
| `outbreak_rbc_a_e3.bin` | `c5d87bc2cae76da079744d75c2510c71642052309ea5f199bb904998ca8f97fc` |
| `outbreak_rbc_b_e1.bin` | `aa9858c424de263d3d80763dc9c62d67b335b6a93d7976cb84916037d98c93df` |
| `outbreak_rbc_b_e2.bin` | `4d92dce16d43d2d375cbb7bd1534c3ad55f3d3ea63d7a62668574ba03ff547d2` |
| `outbreak_rbc_b_e3.bin` | `eec492f935262c80f5d6bb57193fe292bda650f10576ae4a9539bca14a6a4d44` |
| `trio_bc_noadv_v1.bin` | `84e7301c1c3d67cdb13e09592ebe9f5c3a198b4f7f78acb2e7539fbddd1f2f49` |
| `trio_bc_v1.bin` | `3a144be23dd1c0641eb33efd681e1181d8febbc49473be58e4b904d8494abff4` |
| `outbreak_r32/outbreak_rbc_a_e1.bin` | `6484cb16d2e78d405605d7a3a2d93db012d26d5507cd3f45e24c93b5e1fa77c5` |
| `outbreak_r32/outbreak_rbc_a_e2.bin` | `6f7dee54a7494ff706c5df0b83a0d8ff29c707799614eb694b6bb1b5498dd21e` |
| `outbreak_r32/outbreak_rbc_a_e3.bin` | `c05ae085c4c26ba73c782e3bc003635ba19c9f05aa31af4dc9ca92b2b7ea746d` |
| `outbreak_r32/outbreak_rbc_b_e1.bin` | `32a91ca79c8a1b2753ac63a482238694d32836bc0138667b9ab88dca8a915f5f` |
| `outbreak_r32/outbreak_rbc_b_e2.bin` | `6ab6b7a40b1fb0a94093950b69769849b6cc36ed6057f49ad0cd0911a48eb3b7` |
| `outbreak_r32/outbreak_rbc_b_e3.bin` | `25a0de63c75248299043238edffc7e16322b723af7c9bb9fa56e16bcfadabde8` |

`catan_rbc_*`: CATAN fine-tunes (a, b: planned variants; c, d: the two allowed tuning attempts). `outbreak_rbc_*`:
Outbreak fine-tunes on the 64-rollout labels; `outbreak_r32/`: trained on the 32-rollout labels that missed the
1,000 bar, set aside unused. `trio_bc_*`: the side agent's trio networks. Also in [nets_sha256.txt](nets_sha256.txt).

## Seeds

Mining 2026121301 (train), 2026121302 (selection), 2026121303 (final); rollout streams 2026121311 (labels),
2026121312 (benchmark and gates), 2026121314 (label-quality check, second stream); games 2026121321 (train /
retention), 2026121322 (selection and gates), 2026121323 (final, stage 8 only). Trio agent: 2026121401-16 (training),
2026121450/51 (its evaluation).

## Checks at the end

* Shipped networks, sha256 unchanged ([shipped_sha256_end.txt](shipped_sha256_end.txt)): catan a601ab54…, outbreak
  a65397ab…, cradle 251ed23c…, combined f09bd6d7… (full values as in RUN_PROMPT).
* Game hash lists ([hash_check_end.txt](hash_check_end.txt)): `hashes`, `outbreak-hashes`, `combined-hashes`
  identical to `hashes_before.txt`; `cradle-hashes` and `trio-hashes` identical to `hashes_before.txt` with
  `--cradle-set Leaders=false` and to `hashes_leaders_on.txt` with the default (leaders on).
* Tests: all pass. Catan 137, Outbreak 62, Combined 30, Cradle 68, World 28, Trio 53 (378), after the last code change.
* Nothing pushed, no pull request, no packages installed, nothing in `nets/` or `out/nn/` from before was written.

## What was cut or not done

* Cradle scenario tools, benchmark and gate (first item in the plan's cut order).
* Stage 7 (consolidation by PPO): no game passed stage 6.
* Network-as-continuation gate variant (stopped after 10 minutes), and the per-skill gate runs.
* Exact probes: CAT-20 wins missed, OUT-04 cures missed, OUT-07 cure cards burnt, CRA-10 last pick.
* Outbreak detectors other than the first action of a turn (OUT-07, OUT-09, OUT-06); Outbreak label-quality check.
* A `rollout:<base>` policy name usable in the existing batch commands: a policy only sees its observation, and the
  rollout player needs the game to restore from; the gate commands (`skill-gate`, `outbreak-gate`) play it instead.
* PPO rollout/update timing split; side tasks A (PyTorch trainer), B and C (notes). Side task B's subject, the trio
  network, was built instead at your request.
* "Restore exceeds 20% of rollout time" was not measured separately; restore by replay was fast enough that whole
  rollouts ran at about 15,000 a second on 16 threads (CATAN).

## Commands

All from `catan/`, `C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"`, `SA=unity/CatanViewer/Assets/StreamingAssets`.
Scripts: [run_stage1.sh](run_stage1.sh), [g1_catan.sh](g1_catan.sh), [stage4_catan.sh](stage4_catan.sh),
[stage8.sh](stage8.sh), [check_hashes.sh](check_hashes.sh); the rest are in [LOG.md](LOG.md).
