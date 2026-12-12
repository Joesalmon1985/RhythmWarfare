# CATAN + Outbreak + Cradle – the trio network (version 1, 12 Dec 2026)

One network plays every decision of the three-game match (docs/trio/RULES.md, match rules docs/match/RULES.md),
at 3-6 players and in any of the four tendencies (altruistic, self-interested, pragmatic, opportunistic;
docs/trio/AI.md). It is the shared `PolicyNetwork` class (sparse inputs, two hidden layers of 256, one logit per legal
action = per-action id weights + state-dependent weights for per-action features, a value head; file magic
`CATAN-NN 2`) with a new input and action layout. Code: `src/Trio.Engine/TrioNetwork.cs` (`TrioCodec`,
`TrioDecision`, `NeuralTrioPolicy`), training and evaluation `src/Catan.Cli/TrioTrainer.cs` (`trio-train-bc`,
`trio-nn-eval`), tests `tests/Trio.Tests/TrioNetworkTests.cs`. Trio.Engine stays netstandard2.1 / C# 9 (Unity).

## 1. Decisions and action ids

The match has four kinds of decision (`TStage`). One id space covers them all (`TrioCodec`, 1,676 ids):

| Range | Decision | Ids |
|---|---|---|
| CATAN + Outbreak (0-1,085) | `Combined` (a.C) | the combined network's ids: CATAN catalogue ids (incl. catalogue trade proposals), Outbreak ids, medical Knight district × strain |
| Cradle cards (1,086-1,546) | `Cradle` (a.D, not a leader) | the Cradle network's ids: action type (build, free build, stage, sell, discard-pile build) × card name (92), plus Skip; payment variants share an id and are told apart by features |
| Cradle leaders (1,547-1,666) | `Cradle` (a.D, `IsLeader`) | **own ids**: leader id (`Catalogue.Leaders`, 30) × {pick, recruit, stage, sell} = 120 |
| Science cure (1,667-1,670) | `Cure` | 4: the strain |
| Allocation (1,671-1,675) | `Industry` | 5: the CATAN resource that receives most either/or units in the allocation code (the full allocation is in the features) |

The policy is greedy by default (`#sample` draws from the distribution). Single-option Cradle, cure and allocation
decisions never reach a policy (the runner applies them); in CATAN the network may add up to 3 catalogue trade
proposals a turn, as the combined network does.

## 2. Inputs (6,316, sparse)

Every input comes from the deciding seat's `TrioObservation` (never from the game object):

* **Combined block** (every decision, 4,728 inputs): the combined network's encoder `CatanOutbreak.CDecision` – the CATAN observation
  encoder, the Outbreak encoder on Outbreak turns, and the combined block (stage, the seat's **tendency** one-hot, per
  district cubes/risk/hospital/buildings, per player losses, points, Outbreak hand size, cures, supplies, outbreaks,
  danger, turn). For Cradle, cure and allocation decisions it encodes the board with no legal CATAN actions.
* **Cradle block** (Cradle decisions only, 1,165 inputs): the Cradle network's encoder `Cradle.Training.CDecision` (own hand, the
  cards passed on, the visible discard pile, every city's built cards, coins, shields, monument, science, conflicts,
  production, score, whether each seat has chosen, prices, era, round, phase).
* **Leader block** (Cradle decisions only, 283 inputs): own leader hand while drafting, own reserve, the leader hand
  passed on last (30 each), each city's **recruited** leaders (6 relative seats × 30), every seat's reserve **count**,
  own leader abilities (cheap colours, toll, chain coins, stage coins, sell bonus, leader discount), module on/off.
* **Trio block** (every decision, 140 inputs): which stage is deciding (CATAN, Outbreak, Cradle card choice,
  discard-pile build, leader draft, leader play, science cure, allocation), match rules on, CATAN game 1/2/3 and
  whether it is the last (runs on), match turn and primary turns, cures done (one-hot), science cures, Cradle era
  (or over), round, drafting rounds left; per relative seat (6): science symbols (3), established sets, sets used,
  industry symbols per CATAN resource (5) and either/or units, best expected industry cards per turn, industry cards
  so far, **CATAN games won**, whose turn; own dice pips per resource (uninfected, not robbed); the CATAN bank; bias.

## 3. Per-action features (136)

* CATAN + Outbreak actions: the combined network's 62 features (CATAN action features, Outbreak features, and the four
  tendency AIs' votes plus district facts).
* Cradle actions (cards and leaders): the Cradle network's 40 features (the Cradle heuristic's 13 measurements,
  action type, payments, colour, chain, points, shields, era, and the six Cradle styles' votes).
* A trio block (34): the four **trio tendency AIs' votes** (`TrioHeuristic`, for Cradle, cure and allocation
  decisions); kind flags; for a card: change in expected industry cards per turn (plain and need-weighted), science
  progress and "completes a set" (an immediate cure), the industry and the science set it denies the next seat; for a
  leader: its cost to me, points, shields, science, coins, leader-only abilities, end effects; for a cure: the strain's
  cubes on the board, districts at 3 cubes, my buildings it blocks, eradicated at once, most and total cards of its
  colour in Outbreak hands (public); for an allocation: units per resource, expected cards, need-weighted value minus
  the best.

**Advisor switch**: `TrioDecision.UseAdvisors` (default on) zeroes every vote feature (combined, Cradle-style and trio
votes). Policy name option `#noadv`; trainer option `--advisors 0`.

## 4. Information rules

`TrioDecision.Build` reads only `TrioObservation`: the seat's `CombinedObservation` (other players' development cards
hidden; Outbreak deck orders re-randomised by the Outbreak observation), its `CradleObservation` (own hand, own leader
hand/reserve/passed hand; others' hands, reserves and this round's choices hidden; only *whether* a seat has chosen)
and the public trio facts. The advisors it consults (`CombinedHeuristic`, `TrioHeuristic`) also see only these
observations. CATAN resource hands are open to every AI, as in the existing CATAN code (unchanged here).

Test `Inputs_of_a_seat_do_not_depend_on_other_seats_hidden_state`: two copies of a 4-player match-rules game; in the
copy, seat 0 commits a *different* Cradle choice, and two other seats that have not chosen swap their Cradle hands,
leader hands and leader reserves; development cards are swapped when the counts allow; both Outbreak deck orders are
reversed. Seat 1's inputs, action ids and action features (advisor votes included) are identical, in the leader draft,
in an era I card round, and at a CATAN decision. (A control run that also changed a public coin count made the test
fail, so it does detect a difference.) Future dice and the industry generator are not part of any observation.

## 5. Commands

```
dotnet catan/src/Catan.Cli/bin/Release/net10.0/catan.dll trio-train-bc --match 3 --players 3-6 --rounds 16 --games 400 \
    --record 0.25 --record-trio 1 --epochs 2 --lr 0.001 --lr-end 0.0002 --hidden 256 --threads 4 --seed 2026121401 \
    --advisors 1 --out nets/skill/trio_bc_v1.bin --log docs/results/trio_nn/bc_v1.log
# the same with --advisors 0 --out nets/skill/trio_bc_noadv_v1.bin --log docs/results/trio_nn/bc_noadv_v1.log
dotnet ... trio-nn-eval --net nets/skill/trio_bc_v1.bin --net2 nets/skill/trio_bc_noadv_v1.bin --label2 noadv-trained \
    --match 3 --players 4 --games 500 --seed 2026121450 --threads 4 --out docs/results/trio_nn/eval_4p.txt
# 6 players: --players 6 --seed 2026121451 --out docs/results/trio_nn/eval_6p.txt
trio-batch --match 3 --set CradleLeaders=True --policies nn:<file>@altruistic,nn:<file>@self-interested,nn:<file>@pragmatic,nn:<file>@opportunistic
```

Policy names: `nn:<file>` or `trionn:<file>`, then optionally `@<tendency>` (default pragmatic), `#noadv`, `#sample`.
They are recognised by `TrioPolicyFactory.Create` directly (Trio.Engine holds the network, so no registration hook is
needed). `trio-nn-eval` tables: `heuristic` (the four trio tendency AIs, tendencies rotated by match index as
`trio-batch --policies` rotates them), `network` (the network in every seat with that seat's tendency input), `noadv`,
`one` (the network in seat i mod n, compared with the same seat of the heuristic table), `plain` (default: the shipped
`combined_nn.bin` + `cradle_nn.bin` played plain), `net2` (a second network). All tables use the same seeds
(Mix(seed, i)) and tendencies, so differences are paired.

Note: `trio-batch` builds its settings with `TrioConfig.Parse(--set)`, which reads a text without `CradleLeaders=` as an
old match (leaders module **off**). Pass `--set CradleLeaders=True` for the current default rules. `trio-train-bc` and
`trio-nn-eval` keep the module on unless `--set` names it.

## 6. Training (behaviour cloning, CPU, 4 threads)

Teachers: the four trio tendency AIs (`TrioHeuristic`, Cradle style balanced) at mixed tables, 3-6 players, match
rules (`--match 3`: up to three CATAN games, a Cradle round every 6th primary turn) with the leaders module on. Each
seat's tendency is drawn from the seed and is an input. 16 rounds × 400 fresh matches (seeds 2026121401-2026121416,
match g of round r: Mix(2026121400 + r, g)); 25% of CATAN + Outbreak decisions and every Cradle, cure and allocation
decision recorded (about 154,000 decisions per round); 2 epochs per round; Adam, lr 0.001 falling linearly to 0.0002;
every 10th match held out. Value target: team survival (1 unless collective defeat).

| Network | file (sha256) | wall clock | held-out agreement with the teacher, round 16 |
|---|---|---|---|
| `trio_bc_v1` (advisor votes on) | `nets/skill/trio_bc_v1.bin` (`3a144be23dd1c0641eb33efd681e1181d8febbc49473be58e4b904d8494abff4`) | 28 min | 92.8% (CATAN 95.6, Outbreak 96.0, Cradle 81.2, cure 100, allocation 100); the teacher's choice is its own tendency's vote in 93.1% |
| `trio_bc_noadv_v1` (votes off, `--advisors 0`) | `nets/skill/trio_bc_noadv_v1.bin` (`84e7301c1c3d67cdb13e09592ebe9f5c3a198b4f7f78acb2e7539fbddd1f2f49`) | 17 min | 83.2% (CATAN 75.9, Outbreak 94.1, Cradle 79.9, cure 96.2, allocation 99.9) |

Logs: `docs/results/trio_nn/bc_v1.log`, `bc_noadv_v1.log` (`nets/` is not in git). The wall clock includes heavy
contention from other jobs on the machine (rounds took 45 s unloaded, up to 140 s loaded).

* With votes the network mostly learns to follow its own tendency's vote (as the combined network did); Cradle
  agreement stays near 81% because the Cradle heuristic adds a little random noise to near-equal values.
* Without votes CATAN is the hard part (76%); Outbreak, cures and allocations are learned almost exactly, Cradle to 80%.
* The value head never beats a constant on held-out matches (mse 0.29-0.34 vs 0.20-0.22): survival is decided late
  and by the whole table, and BC gives it nothing to work with. It is not used for play.

## 7. Results (fresh seeds, 500 matches per table)

`trio-nn-eval --match 3 --games 500 --threads 4`, 4 players seed 2026121450, 6 players seed 2026121451
(`docs/results/trio_nn/eval_4p.txt`, `eval_6p.txt`). Every table plays the same 500 seeds with the same seat
tendencies (rotated by match index), so "diff" is a paired difference. ± is one standard error.

**Collective defeat (lower is better)**

| Table (all seats) | 4 players | diff vs heuristic | 6 players | diff vs heuristic |
|---|---|---|---|---|
| Trio tendency AIs, mixed (re-measured, leaders on) | **35.4% ± 2.1** | – | **31.8% ± 2.1** | – |
| `trio_bc_v1` (votes on) | 33.2% ± 2.1 | −2.2 ± 2.5 | 38.6% ± 2.2 | **+6.8 ± 2.4** |
| `trio_bc_v1` with votes zeroed at play (`#noadv`) | 85.4% ± 1.6 | +50.0 ± 2.5 | 92.4% ± 1.2 | +60.6 ± 2.3 |
| `trio_bc_noadv_v1` (trained without votes) | 32.0% ± 2.1 | −3.4 ± 2.8 | 31.0% ± 2.1 | −0.8 ± 2.5 |
| One `trio_bc_v1` seat, tendency AIs elsewhere | 36.4% ± 2.2 | +1.0 ± 2.0 | 32.6% ± 2.1 | +0.8 ± 1.7 |
| Shipped networks played plain (`plain:nn:combined_nn.bin\|nn:cradle_nn.bin`) | 91.0% ± 1.3 | +55.6 ± 2.4 | 91.4% ± 1.3 | +59.6 ± 2.4 |

**Per seat (mean over seats, ± over matches)**

| Table | 4p CATAN wins/seat | 4p Cradle score | 6p CATAN wins/seat | 6p Cradle score | cures (4p / 6p) |
|---|---|---|---|---|---|
| Tendency AIs | 0.53 ± 0.01 | 47.4 ± 0.7 | 0.33 ± 0.01 | 44.5 ± 0.7 | 3.33 / 3.35 |
| `trio_bc_v1` | 0.54 ± 0.01 | 48.8 ± 0.6 | 0.31 ± 0.01 | 43.2 ± 0.8 | 3.36 / 3.18 |
| `trio_bc_v1` votes zeroed | 0.01 ± 0.00 | 23.3 ± 0.8 | 0.00 ± 0.00 | 15.3 ± 0.6 | 1.58 / 1.23 |
| `trio_bc_noadv_v1` | 0.50 ± 0.01 | 48.0 ± 0.7 | 0.30 ± 0.01 | 44.3 ± 0.8 | 3.37 / 3.25 |
| Shipped networks plain | 0.44 ± 0.01 | 41.7 ± 0.6 | 0.26 ± 0.01 | 38.0 ± 0.7 | 1.86 / 1.66 |

**One network seat against the tendency AI it replaces** (same seed, seat and tendency; `trio_bc_v1`):

| | 4 players | 6 players |
|---|---|---|
| CATAN wins of that seat (network vs AI) | 0.386 vs 0.412, diff −0.026 ± 0.022 | 0.204 vs 0.214, diff −0.010 ± 0.018 |
| Cradle score of that seat | 47.7 vs 47.3, diff +0.4 ± 0.4 | 44.0 vs 44.4, diff −0.4 ± 0.6 |
| Match won by that seat | 11.0% vs 12.2%, diff −1.2 ± 1.4 points | 5.8% vs 7.0%, diff −1.2 ± 1.2 points |

`trio-batch --match 3 --set CradleLeaders=True --players 4 --games 500 --seed 2026121450` reproduces the heuristic
row (35.4%) and, with `--policies nn:<v1>@altruistic,nn:<v1>@self-interested,nn:<v1>@pragmatic,nn:<v1>@opportunistic`,
the network row (33.2%) exactly (`trio_batch_network_4p.txt`).

**Leaders module and calibration.** The same seeds with the leaders module off give 45.6% (4p) and 53.2% (6p)
collective defeat for the heuristic table, close to the 49-51% calibration of docs/match/RULES.md. With the module on
(the default since 12 Dec) the heuristic table loses only 35.4% / 31.8%: the match is easier than it was calibrated
for.

**Speed.** Network decisions per second, whole-table wall clock including the engine and the advisors: about 1,100
(`trio_bc_v1`) and 1,200 (`trio_bc_noadv_v1`) on one thread, 5,500-7,800 with 4 threads (4 players; lower under the
machine's load at 6 players). A network match takes about 0.5 s on 4 threads at 4 players; a heuristic match 0.04 s.

**Checks.** All 370 tests pass (`dotnet test catan/Catan.slnx -c Release`), including the three new ones. `hashes`,
`outbreak-hashes` and `combined-hashes` are byte-identical to `docs/results/skill_m1/hashes_before.txt`, `cradle-hashes`
and `trio-hashes` to `hashes_leaders_on.txt`: no rule behaviour changed (the only engine-side additions are read-only
`TrioObservation` properties for the match turn and CATAN games/wins, and the `nn:`/`trionn:` names in
`TrioPolicyFactory`).

## 8. What this says, and limitations

* **Survival.** The behaviour-cloned networks keep the team alive about as well as the heuristics they imitate:
  4 players −2.2 ± 2.5 (v1) and −3.4 ± 2.8 (no votes) points of collective defeat; 6 players +6.8 ± 2.4 for v1 (worse)
  and −0.8 ± 2.5 for the network trained without votes. Neither is better than its teachers beyond noise; v1 is
  significantly worse at 6 players. Both are far better than the shipped networks played plain (91% defeat), which
  have no trio strategy for science, cures or industry.
* **Winning.** One network seat at a heuristic table wins about as often as the AI it replaces (−1.2 ± 1.4 points), and
  scores the same in Cradle. BC can at best match the teachers; improving needs reinforcement learning (PPO with team
  survival first, then survival + win), which was not done here.
* **Advisor votes.** `trio_bc_v1` depends on the votes completely: zeroed at play it collapses to 85-92% defeat. The
  network trained without votes (`trio_bc_noadv_v1`) is the honest learned policy and, on these measurements, at
  least as good as v1, while being cheaper per decision. It is the better starting point for PPO.
* **Value head**: no better than a constant after BC (see section 6).
* **Information**: CATAN resource hands are open to every AI in the existing code (CATAN observation), so the
  network sees them too; everything else follows section 4. Allocation ids name only the dominant resource (the full
  allocation is in the features); payment variants of Cradle actions share ids (as in the Cradle network).
* **Not done**: PPO; evaluation at 3 and 5 players; per-tendency breakdowns; the network in the Unity viewer.
