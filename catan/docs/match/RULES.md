# Match rules: up to three CATAN games per match

Owner decisions are in [DECISIONS.md](DECISIONS.md). This file says how they are built.

Switch: `TrioConfig.CatanGames` (default 1 = the original three-game rules, unchanged).
`TrioConfig.WithMatchRules(n)` sets `CatanGames = n` and a Cradle round every 6th primary turn.
In the CLI, add `--match 3` to `trio-batch` or `trio-validate`; `trio-validate --combined "..."` adds CATAN + Outbreak settings.

## Match rules version 4 (default since 12 Dec 2026): version 3 tuned against the trained team

Version 3's two links (below) with harder Outbreak numbers, set so that the **trained trio network team survives about
half its matches** (owner decision). Version 3 stays available (`MatchRules=3`) and is the version its saved matches
replay with.

| players | infection track | surges | cards per cure | outbreak limit | cubes per strain | hand limit |
|---|---|---|---|---|---|---|
| 3 | 5,5,5,6,6,7,7 | 8 | 6 | 6 | 16 | 6 |
| 4 | 5,5,5,6,6,7,7 | 8 | 6 | 6 | 15 | 6 |
| 5 | 6,6,6,7,7,8,8 | 8 | 6 | 6 | 16 | 7 |
| 6 | 6,6,6,7,7,8,8 | 8 | 6 | 6 | 15 | 7 |

A fifth disease was not needed. Under these numbers an Outbreak game can be lost during setup (the initial
infections run a strain out); the match then ends at once as a collective defeat.

Calibration (`docs/results/match_m3/grid_net.txt`, `v4_ppo2_check.txt`; fresh-seed result in
`docs/results/trio_v3/final_team.txt`, seed 2026122003, 2,000 matches per player count), every seat the final network:
collective defeat **49.0% / 47.7% / 43.8% / 55.7%** at 3-6 players. Under the same rules the tendency AIs and the
behaviour-cloned network lose 99-100% of matches: the version 4 numbers are only survivable with trained play.

## Match rules version 3 (12 Dec 2026, owner request)

Two new links between the games, and harder Outbreak numbers to match them:

* **Shields give the healer actions.** At the start of a player's Outbreak turn, their healer gets **one extra action for
  every 2 shields** in their Cradle city, **at most 2** (`TrioConfig.ShieldsPerAction`, `MaxShieldActions`).
* **An outbreak shuts down CATAN production around it.** A city that has an outbreak stays **in outbreak** until it is
  treated below 3 cubes of that strain. While it is, every CATAN hex touching its district produces nothing for anyone;
  the goods count as lost to infection (`CombinedConfig.OutbreakBlocksHexes`; the outbreak status is public).
* **Outbreak numbers:** infection track **3,3,3,4,4,5,5** (3 cards turned over from the start), **7 surges** at every
  player count, **hand limit 6** at 3-4 players; Outbreak turn every 6th primary turn and 5 cards per cure as before.
* A fifth disease was not needed (owner: only if the other levers could not reach the target).

The tendency AIs know both rules: the CATAN + Outbreak planner counts a city in outbreak against the production it
blocks around it, and values a medical Knight that ends one; Cradle drafting values shields for the Outbreak actions
they unlock over the player's remaining Outbreak turns (weight `ShieldAction`: altruistic 1.5, pragmatic and
opportunistic 1.0, self-interested 0.5).

Tuning grid (seed 2026121601, 1,000 matches per setting, tendency table; `docs/results/match_m3/grid.txt`): the two
rules on version 2's numbers made the game much easier (collective defeat 26-32%; shields alone about -20 points; the
hex shutdown costs about 8% of dice income and barely changes survival). Version 3's numbers bring the tendency table
to 56.6% / 47.4% / 55.6% / 48.9% at 3-6 players. The final numbers are set after training, so that the trained team
survives about half its matches (owner decision).

## Pace and difficulty, versions 1-2 (applied whenever CatanGames > 1)

Given CombinedSet entries override these. OutbreakSet entries add up. `TrioConfig.MatchRules` picks the version:
**2** is the default since 12 Dec 2026 (calibrated with Cradle's leaders module on); **1** is the first calibration
(leaders off). A saved match without `MatchRules=` is read as version 1, so older replays rebuild exactly.

| Setting | 3 players | 4 players | 5 players | 6 players | Why |
|---|---|---|---|---|---|
| Outbreak turn | every 6th primary turn, next healer in Outbreak order | same | same | same | Outbreak lasts as long as the match (`OutbreakEvery=6`) |
| Cradle round | every 6th primary turn | same | same | same | era III ends at about match turn 110 (`DraftEvery=6`) |
| Cards per cure | 5 | 5 | 5 | 5 | slower cures, so Outbreak ends with Cradle |
| Surges | 7 | 7 | 7 | 8 | difficulty |
| Other | hand limit 6 | hand limit 5 | – | outbreak limit 9 | difficulty |
| After all cures | no more spread | same | same | same | Outbreak is won |

Version 1 (leaders off): 3-4 players 6 surges and hand limit 6; 5-6 players 8 surges and 5 actions per Outbreak turn.
Why version 2: with leaders on, Cradle gives more science, so version 1 became too easy (the tendency table lost only
33-44% of matches). The Outbreak engine allows at most 8 surges, so 5-6 players went back to 4 actions per turn
instead.

A CATAN game lasts about 50 primary turns here. So a match of about 110 turns has two CATAN wins, and a third game that is still running when the match ends.

Calibration of version 2 (leaders on; fresh seeds 2026121602, 2,000 matches per count; the default table rotates
pragmatic, altruistic, self-interested and opportunistic seats; `docs/results/match_m2/confirm.txt`, grid on seed
2026121601 in `grid.txt`):

| Players | Collective defeat | Cures done (turn) | Cradle ends (turn) | Matches with 3 CATAN games | Cures from Cradle science |
|---|---|---|---|---|---|
| 3 | 51.8% | 103.2 | 111.3 | 79% | 69% |
| 4 | 45.9% | 100.5 | 111.8 | 72% | 84% |
| 5 | 47.7% | 96.1 | 112.4 | 70% | 89% |
| 6 | 53.9% | 90.0 | 112.7 | 49% | 94% |

± about 1.1 points. Known gap: with leaders, cures come earlier than before (6 players: turn 90, Cradle ends at 113), so
at 5-6 players Outbreak no longer ends together with Cradle; slowing science cures would be the next change.

Other tables (1,000 matches, seed 2026121603, `docs/results/match_m2/teams.txt`):

| Table | 4 players | 6 players |
|---|---|---|
| All altruistic heuristic | 27.9% defeat | 37.6% |
| All pragmatic heuristic | 40.0% | 49.4% |
| Trio network `trio_bc_noadv_v1` (behaviour-cloned from the tendency AIs, pragmatic tendency) | 42.9% | 43.1% |
| Shipped networks, played plain | 98.9% | 99.2% |

Integrity: `trio-validate --match 3 --games 2000 --seed 2026121604`, 0 failures (`validate.txt`).

Version 1 calibration (leaders off; seeds 20261231; `docs/results/match_m1/confirm.txt`): collective defeat 45.9% /
49.2% / 51.9% / 51.2% at 3-6 players; all altruistic 29.5% / 31.0% (4/6 players); shipped networks plain 93.6% / 95.1%.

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
