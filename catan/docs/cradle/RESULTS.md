# Cradle – results and limitations (2026-12-11)

All numbers below were measured in this worktree; the raw outputs are under `docs/results/cradle_m0` … `cradle_m7`.

| Milestone | What was checked | Result |
|---|---|---|
| M0 baseline | existing suites and determinism lists before any change | CATAN 133, Outbreak 59, Combined 30, World 23 tests pass; CATAN/Outbreak/Combined hash lists identical to their recorded baselines |
| M1 catalogue | `cradle-catalogue`, CatalogueTests | 148 cards (92 names, 9 guilds), 7 monuments × 2 sides × 3 stages; 7 cards per seat per era for 3-7 seats; 0 problems |
| M2 rules engine | 10,000 random games, 2-7 players | 0 failures; 822,011 invariant checks, 266,710 illegal-move probe rounds, every replay re-simulated |
| M3 AIs and lab | 5,000-game tournament, 3-7 players | heuristic win ratios 0.90-1.45, random 0.01; balanced 77-129 games/s on one thread, random 1,244-2,424 |
| M4 validation | 10,000 AI-played games, 2-7 players | 0 failures; 823,651 invariant checks, 267,534 probe rounds, 10,000 replays; seat ratios 0.97-1.05; balance notes in BALANCE.md (two monument sides retuned) |
| M5 network | 10,000 fresh 3-7 player games, one network seat vs heuristics | win ratio 3.24 ± 0.03 (best heuristic 1.23 ± 0.02); 2 players 1.93 (1.27); vs industrial only 3.25; vs itself 1.02 |
| M6 viewer | `CatanVsAI.exe -game cradle -selftest` | human seat via button path (18 moves), illegal action refused, other hands hidden, replay identical, Back/Step restore, Mono = .NET for 150 heuristic and 30 network games |
| M7 parity and regression | full solution tests and hash lists | CATAN 133, Outbreak 59, Combined 30, World 23, Cradle 54 pass; all hash lists identical (docs/results/cradle_m7) |

## Limitations

* Original game, not playtested by people: balance comes from AI play only (BALANCE.md lists open points:
  Ember Forge above average, scientific play below average for the heuristics, Cedar Ark B's last stage rarely built).
* The heuristics are one-step evaluators; the network is clearly stronger than them on fresh seeds, but has only
  been measured against these heuristics and itself.
* The viewer is a 2D IMGUI tableau without card art, and one person per game.
* The network is tied to the version-1 catalogue (92 card names): changing cards needs retraining.
* Not done here (by instruction): integration into the combined game. The hooks it needs exist:
  `City.ProductionSymbols(resource)` and `City.ScienceSets` / event `ScienceSet`.
