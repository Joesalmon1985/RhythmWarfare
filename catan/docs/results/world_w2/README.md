# W2 – pieces of a running game in the 3D world (11 Dec 2026)

Design: `docs/world/WORLD_DESIGN.md`, section 2 and "W2 as built". Viewer: `CatanVsAI.exe -game world`.

Before W2 the owner asked for one last geography pass: links between cities as similar in length as possible, real
geography no longer kept (`docs/results/world_w1/README.md`).

## Checks

| Check | Result |
|---|---|
| `tests/World.Tests` WorldPiecesTests: full AI games with 3, 4, 5 and 6 players (seeds 12, 11, 13, 14; 741, 851, 340 and 1,160 actions); after every action the pieces match the engine (`WorldPieces.Check`), keys are unique, reading the pieces leaves the state hash unchanged, camps stand on their camp sites, every other piece except trails stands on dry land, shamans, spirits, stone circles and totems stay by their city, shamans never stand on each other or on a camp; every kind of piece except totems and shrines appears in each game | pass |
| The check itself catches a missing camp, an extra spirit and a shaman in the wrong city | pass |
| All .NET tests (CATAN 133, Outbreak 59, Combined 30, World 23) | 245 pass |
| Engines | unchanged (no source change in `src/Catan.Engine`, `src/Outbreak.Engine`, `src/Combined.Engine`) |
| Flat CATAN + Outbreak viewer self-test with the W2 build (`-game combined -selftest`, seed 4242) | all checks true, 0 exceptions |
| Unity self-test `-game world -selftest` (4 players seed 4242, 5 players seed 4243): after every action the scene's piece objects are checked against the engine and the state hash must not change while drawing | 1,616 positions checked, 0 mismatches, 0 exceptions (`selftest_result.txt`) |

Screenshots: `docs/screenshots/world_w2_4p_city_midgame.png` (Dubai: a tribe P3 village with palisade and shrine,
shaman, a fever sprite), `world_w2_5p_city_midgame.png` (Havana: a Sentinel shaman under a forest wraith),
`world_w2_4p_overview_end.png` (game over panel).

## Not done or not checked in W2

* Pieces appear and vanish instantly; walking shamans, porters, building and banishing animations are W3.
* Pieces are drawn only in the main copy of the wrapping world, and are too small to see in the overview.
* Knight bands, the goods ledger and porters (W4) and a person playing a seat (W5) are not there yet.
* The controls (Play / Pause / Step / Speed, walking) were driven only by the self-test and screenshot runs, not by a
  person with keyboard and mouse.
