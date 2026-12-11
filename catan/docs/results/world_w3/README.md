# W3 – animations from the action history (11 Dec 2026)

Design: `docs/world/WORLD_DESIGN.md`, "W3 as built". Viewer: `CatanVsAI.exe -game world`.

## Checks

| Check | Result |
|---|---|
| `tests/World.Tests` WorldAnimationTests: full AI games, 4 players seed 31 (945 actions) and 5 players seed 32 (1,375 actions). After every action: every new piece ends exactly one clip, every removed piece starts exactly one clip, and planning leaves the state hash unchanged. Walks start at the old spot and end at the new one, follow linked cities and are unwrapped. Bursts come from a neighbouring city that broke out with the same strain. Durations are 0-2.5 s. Walk, Rise, Sink, Descend, Dissolve and Shift all occur | pass. Clips in the 4p game: Walk 217, Shift 55, Rise 136, Sink 68, Descend 62, Burst 3, Dissolve 81, Swap 37. Clips in the 5p game: Walk 219, Shift 39, Rise 171, Sink 103, Descend 248, Burst 23, Dissolve 251, Swap 125 |
| Path helpers: position along a path by length; city paths between neighbours are one hop | pass |
| All .NET tests: CATAN 133, Outbreak 59, Combined 30, World 26 | 248 pass |
| Engines | unchanged: no source change in `src/Catan.Engine`, `src/Outbreak.Engine` or `src/Combined.Engine` |
| Unity self-test `-game world -selftest`: 4 players seed 4242, 5 players seed 4243, see below | 1,539 positions checked, 0 mismatches, 0 exceptions (`selftest_result.txt`) |
| `-game world -worldshots` with the W3 build | 17 files, 0 exceptions |

### What the Unity self-test does

After every action, the step is played with animation and the clips are stopped half way. Then:

* The scene's pieces are checked against the engine.
* The state hash must not change.
* The clips are ended. On odd actions they are played out; on even actions they are skipped.
* Every piece's position and size must then equal a hidden view of the same state drawn without animation.
* No ghost may remain.

Mid-game, Back is pressed five times. Each state must equal the recorded state hash and the un-animated picture. The game is then stepped five times.

### Self-test results

* 1,509 animated pictures were compared with the un-animated one; 759 of them were caught mid-animation.
* All 20 Back and step-again pictures matched.
* After stepping again, 5 states (all in the 4-player game) differed from the first course. The session restarts the AI seats on a rewind, so the AI may choose differently. The flat viewer's Back behaves the same way. This is why the 4-player game ended after 876 actions here, against 953 in the W2 run with the same seed.

## Screenshots

| File | What it shows |
|---|---|
| `docs/screenshots/world_w3_4p_shaman_walking.png` | A shaman of tribe P2 (blue robe) half way along a spirit route, frozen mid-walk |
| `docs/screenshots/world_w3_5p_shaman_walking.png` | A shaman crossing a desert route by Havana |
| `docs/screenshots/world_w3_4p_city_midgame.png` | Lagos mid-game: a fever sprite over the city, the Sentinel shaman beside it |
| `docs/screenshots/world_w3_5p_overview_end.png` | The overview at game end |

## Not done or not checked in W3

* Animations were checked only by the self-test and the screenshots taken half way through. No person has watched them play at normal speed with keyboard and mouse. How smooth they look on screen, beyond those frozen frames, is not verified.
* The bear does not walk between hexes; it sinks at the old hex and rises at the new one. Porters and goods are W4.
* A walk across the world's east-west seam jumps.
* Pieces are still drawn only in the main copy of the wrapping world.
