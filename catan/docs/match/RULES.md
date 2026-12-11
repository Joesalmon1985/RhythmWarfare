# Match rules: up to three CATAN games per match

Owner decisions are in [DECISIONS.md](DECISIONS.md). This file says how they are built.

Switch: `TrioConfig.CatanGames` (default 1 = the original three-game rules, unchanged).
`TrioConfig.WithMatchRules(n)` sets `CatanGames = n` and a Cradle round every 6th primary turn.
In the CLI, add `--match 3` to `trio-batch` or `trio-validate`; `trio-validate --combined "..."` adds CATAN + Outbreak settings.

## Pace and difficulty (applied whenever CatanGames > 1)

Given CombinedSet entries override these. OutbreakSet entries add up.

| Setting | 3-4 players | 5-6 players | Why |
|---|---|---|---|
| Outbreak turn | every 6th primary turn, next healer in Outbreak order | same | Outbreak lasts as long as the match (`OutbreakEvery=6`) |
| Cradle round | every 6th primary turn | same | era III ends at about match turn 110 (`DraftEvery=6`) |
| Cards per cure | 5 | 5 | slower cures, so Outbreak ends with Cradle |
| Surges | 6 | 8 | difficulty |
| Other | hand limit 6 | 5 actions per Outbreak turn | difficulty; your 5-6 player suggestion |
| After all cures | no more spread | same | Outbreak is won |

A CATAN game lasts about 50 primary turns here. So a match of about 110 turns has two CATAN wins, and a third game that is still running when the match ends.

Calibration (fresh seeds 20261231, 2,000 matches per count; the mixed heuristic table rotates altruistic, self-interested, pragmatic and opportunistic seats; `docs/results/match_m1/confirm.txt`):

| Players | Collective defeat | Cures done (turn) | Cradle ends (turn) | Match length | Matches with 3 CATAN games | Cures from Cradle science |
|---|---|---|---|---|---|---|
| 3 | 45.9% | 109.6 | 110.1 | 113 | 85% | 59% |
| 4 | 49.2% | 107.2 | 110.4 | 117 | 81% | 74% |
| 5 | 51.9% | 104.5 | 110.7 | 111 | 78% | 79% |
| 6 | 51.2% | 97.9 | 110.8 | 104 | 63% | 87% |

Other tables (1,000 matches, `teams.txt`):

| Table | 4 players | 6 players |
|---|---|---|
| All altruistic heuristic | 29.5% defeat | 31.0% |
| Shipped networks, played plain (combined network + Cradle network, no trio strategy for science, cures or industry) | 93.6% | 95.1% |

Before the pacing changes the match ended at turn 18-19, when Cradle finished. The best CATAN player then had about 5 points, and a second CATAN game never started (`before_pacing.txt`). The tuning grid is in `tuning_grid.txt`.

## What happens

- **A CATAN game is won with 10 points**, as plain CATAN. No cures or Cradle eras are needed, unlike the original rules.
- **The next CATAN game starts at once**, on the same board:
  - Each player gets 2 settlements, on the two of their own buildings whose camps gathered the most goods in the game just won.
    - Goods gathered = what the dice gave that camp: 1 for a settlement, 2 for a city, per matching hex.
    - Hexes under the robber and infected districts give nothing.
    - Ties: more pips, then the lower vertex.
    - A player's own buildings never break the distance rule against each other, so two players can never clash.
  - Everything else is a fresh start: no roads or cities; empty hands except the starting goods from the second settlement; full development deck; no Longest Road or Largest Army; robber on the desert.
  - CATAN cities stop being Outbreak hospitals.
    - Standalone hospitals stay.
    - A standalone hospital that a city had replaced comes back if the supply still has it.
    - If no hospital is left at all, one goes back to the start city.
  - The winning turn's Outbreak turn is still played. The new game's first turn then belongs to the next player.
- **The last CATAN game runs on.** No one can win it by points; it goes on until the match ends.
- **Outbreak is won** when every disease is cured. After that it spreads no more (no draws, no infections).
- **The match ends** when every disease is cured and Cradle's third era is scored.
  - The CATAN game in progress goes to the player with the most points; on a tie, nobody wins it.
  - **The match winner** has the most CATAN wins. Ties go to the Cradle score, then to points in the last CATAN game.
- **An Outbreak defeat** (outbreak track, cubes or player deck) at any time is a defeat for everyone.

## Engine changes (additive)

None of these changes alters an existing mode. The `hashes`, `outbreak-hashes`, `combined-hashes`, `cradle-hashes` and `trio-hashes` lists are byte-identical before and after.

- `Catan.Engine`: `Game.StartFromPreset(spots, firstPlayer, stream)` and `Rng.Reseed`.
- `Outbreak.Engine`: `OutbreakGame.RemoveCityHospitals()` and the `CityHospitalRemoved` event.
- `Combined.Engine`:
  - `CombinedGame.StartNextCatanGame(spots)`, `CatanGames` and `BetweenCatanGames`.
  - `CombinedConfig.OutbreakEvery` (the cadence) and `PrimaryTurnsCompleted`.
  - `Catan` is now a property.
  - The invariant checker knows about the gap between two games.
- `Trio.Engine`:
  - Lifecycle seam: `StartNextCatanGame`, `BestSpots`, `FinishMatch`.
  - `CatanWins`, `CatanGameWinners`, `MatchTurn`.
  - Invariants for the match rules.

## Checks

- `trio-validate --games 4000 --seed 553 --match 3` (tuned settings): 0 failures, all replays exact.
  - 310 matches had one CATAN game, 1,033 had two, 2,657 had three.
- `trio-validate --games 1500 --seed 554` (original rules): 0 failures.
- `tests/Trio.Tests/MatchRulesTests.cs`: every restart is checked when it happens:
  - spots, fresh state, starting goods, robber, hospitals, turn order;
  - that Outbreak and Cradle carry on;
  - that the last game runs on, the match winner, a defeat, replays, and that the original rules are untouched.
