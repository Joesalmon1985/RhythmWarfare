# Match rules: up to three CATAN games per match

Owner decisions are in [DECISIONS.md](DECISIONS.md). This file says how they are built.

Switch: `TrioConfig.CatanGames` (default 1 = the original three-game rules, unchanged).
`TrioConfig.WithMatchRules(n)` sets `CatanGames = n` and `SpreadAfterCures=false`.
In the CLI, add `--match 3` to `trio-batch`, `trio-validate` or anything else that takes `--set`.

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
  - `Catan` is now a property.
  - The invariant checker knows about the gap between two games.
- `Trio.Engine`:
  - Lifecycle seam: `StartNextCatanGame`, `BestSpots`, `FinishMatch`.
  - `CatanWins`, `CatanGameWinners`, `MatchTurn`.
  - Invariants for the match rules.

## Checks

- `trio-validate --games 3000 --seed 551 --match 3`: 0 failures, all replays exact.
  - 2,610 matches had one CATAN game, 387 had two, 3 had three.
  - Few matches reach a second game because, under today's pacing, cures and Cradle finish early. That is the pacing work that comes next.
- `tests/Trio.Tests/MatchRulesTests.cs`: every restart is checked when it happens:
  - spots, fresh state, starting goods, robber, hospitals, turn order;
  - that Outbreak and Cradle carry on;
  - that the last game runs on, the match winner, a defeat, replays, and that the original rules are untouched.
