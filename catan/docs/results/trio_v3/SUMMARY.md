# Trio training on match rules v3/v4 (12 Dec 2026, branch match-v3)

Owner request: Cradle shields give the Outbreak healer extra actions; an outbreak shuts down the CATAN hexes around it;
re-tune Outbreak (fifth disease only if needed); end with trained AI players that survive Outbreak about 50% of the
time, and that also push their own Cradle score and CATAN wins.

## Owner decisions needed

* **Which network to ship, if any.** The shipped networks were not touched. The final trio network is
  `nets/skill/trio_v4_ppo2.bin` (git-ignored; sha256 in `nets_sha256.txt`). The phase-3 league network
  `trio_v4_ppo3f.bin` plays about as well (see below), so it is an equal alternative.
* **Whether to push the branch** `match-v3` (local commits only).

## Rules

* Version 3: shield actions (1 per 2 own shields, at most 2) and outbreak hexes (a city stays in outbreak until treated
  below 3 cubes; every hex touching it produces nothing). See `docs/match/RULES.md`.
* Version 4 (the default now) has harder Outbreak numbers, tuned against the trained team: 8 surges, 6 cards per cure,
  outbreak limit 6, infection track 5..7 (3-4 players) or 6..8 (5-6 players), 15-16 cubes per strain, and hand limit 6
  at 3-4 players. A fifth disease was not needed.
* Fixed bug: with few cubes an Outbreak game can be lost during setup. The match now ends as a collective defeat;
  before the fix it crashed waiting for a player.

## Training

| phase | from | rules | iterations x matches | result (selection seeds) |
|---|---|---|---|---|
| behaviour cloning | tendency AIs | v3 | 16 x 400 | held-out agreement 82.8% |
| PPO 1 (`ppo1.log`) | BC | v3 | 100 x 96 | all-network defeat 54.7% -> 5.3% |
| PPO 2 (`ppo2.log`) | PPO 1 | v4 | 120 x 96 | 62.0% -> 40.3% (best, iter 110) |
| PPO 3 league (`ppo3.log`) | PPO 2 | v4 | 100 x 96 | survival unchanged; reward vs PPO 1 seat 0.287 -> 0.362 |

* Reward: 0 after a collective defeat. Otherwise 0.5 for surviving, plus a CATAN-win share and a Cradle score
  relative to the best Cradle score. The CATAN and Cradle weights were 0.25/0.25, then 0.35/0.25, then 0.6/0.3.
* In phase 3, frozen earlier networks took 40% of the seats.

## Final evaluation (fresh seeds 2026122003-06; `final_*.txt`)

**Team survival, v4, every seat `trio_v4_ppo2` (2,000 matches per player count):**

| players | collective defeat | CATAN wins per match | Cradle completed |
|---|---|---|---|
| 3 | 49.0% | 1.44 | 59.1% |
| 4 | 47.7% | 1.10 | 55.6% |
| 5 | 43.8% | 1.13 | 57.6% |
| 6 | 55.7% | 0.81 | 44.5% |

* Same rules, other teams:
  * PPO 1 network: 60-70% defeat.
  * Behaviour-cloned network: 99.5-99.9% defeat.
  * Tendency AIs: 99.3-100% defeat.
* The phase-3 network: 53.1 / 49.9 / 44.5 / 54.9%.
* `trio-validate` (2,000 matches): 0 failures.

**Individual play (`final_individual.txt`, `final_h2h.txt`, `final_ppo3.txt`):**

* **One network seat at a tendency table (v2 rules):**
  * The table survives far more often: 23% defeat instead of about 50% at 4 players, 17% at 6.
  * The network seat has the highest Cradle score at the table (52.8 vs 47.9-51.0 at 4 players; 50.6 vs 48.5-49.9 at 6).
  * But it wins the match only 0.46x / 0.39x its fair share. It spends its turns keeping everyone alive.
* **Head to head against PPO 1 under v4:** PPO 1 seats win more matches (1.1-1.7x fair against 0.6-0.9x). PPO 1 grew up
  on easy v3 rules and plays more for itself, while the v4 networks carry the curing.
* **PPO 2 vs the phase-3 network:** about even. PPO 2 is ahead at 4 players, the phase-3 network at 6.

**Honest reading:**
* The survival target is met: the trained team wins Outbreak about half the time at every player count, where no
  untrained team survives v4.
* The Cradle goal is met: the network has the best Cradle score at its table.
* CATAN wins are not: the network gives up its own CATAN wins for team survival, and a selfish player at the same
  table wins more often. A stronger CATAN game probably needs either a bigger CATAN reward with a curriculum, or the
  shipped CATAN network for pure CATAN moves (not tried).

## Checks

* All tests pass: Catan 137, Outbreak 63, Combined 32, Cradle 68, World 28, Trio 57.
* Game hash lists are identical to before.
* The shipped networks are unchanged (a601ab54 / a65397ab / 251ed23c / f09bd6d7).
* The 18 dataset replays rebuild to their recorded final state. They are v2 matches; saved matches keep their version.
