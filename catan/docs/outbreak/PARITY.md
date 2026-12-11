# Outbreak – parity with the CATAN simulation (M6)

Checked 2026-12-11. Each line says what CATAN has, what Outbreak has, and the evidence. "Gap" marks a difference.

| Capability | CATAN | Outbreak | Evidence |
|---|---|---|---|
| Written rules mapped to code and tests | `docs/RULES_CHECKLIST.md` | `docs/outbreak/RULES.md` (v2) + `RULES_CHECKLIST.md` | checklists |
| Authoritative engine, illegal actions refused without side effects | `Game.Apply` | `OutbreakGame.Apply` | probes in both validators |
| Unit tests | 133 | 59 | `dotnet test Catan.slnx` |
| 10,000-game random-play validation | `catan validate` | `outbreak-validate` (rules v2: 0 failures) | `docs/results/outbreak_m3/` |
| AI-played validation | in `validate` | `outbreak-validate --policies` 10,000 games, 0 failures | `docs/results/outbreak_m3/validate_ai_10000.txt` |
| Hidden information enforced for AIs | `Observation` + HiddenInfoTests | `OutbreakObservation` sandbox (decks re-randomised) + AITests | tests |
| Heuristic AIs with styles | random, balanced, expansionist, development | random, balanced, containment, research | `docs/outbreak/AI.md` |
| AIs explain their decisions | yes | yes (plan and reasons) | viewer, `outbreak-play` |
| Laboratory: one game, batches, tournaments (random line-ups), CSV, replays, benchmarks | play, batch, tournament, replay, bench | outbreak-play, outbreak-batch (`--pool` = tournament), outbreak-replay, outbreak-bench | `docs/USAGE.md` |
| Statistics: results, causes, duration, per-policy and per-role performance, throughput | yes | wins, defeat causes, turns, cures, eradications, outbreaks, cubes treated, actions by type, shares, hospitals, events, roles, policies, games/s | `outbreak-batch` output |
| Exact replays | yes | yes; every validation game replayed | validators |
| Determinism Unity Mono = .NET | `unity/determinism/check.sh ... catan` | `... outbreak`: 500 AI games identical | run 2026-12-11 (also 200 CATAN games re-checked) |
| Neural network: masks, observation, BC, PPO, saved weights, fresh-seed evaluation | train-bc, train-ppo, nn-eval | outbreak-train-bc, outbreak-train-ppo (configurable teammates), outbreak-nn-eval | `docs/outbreak/NETWORK.md` |
| Network stronger than the best heuristic | see CATAN docs | **no**: equal within noise | NETWORK.md |
| Unity viewer: board, state panels, events, controls, replays | Table and Lab modes | one setup screen (any seat human or AI), Pause/Step/Back/speed/Save/Load replay | `-game outbreak -selftest` |
| Human play of every legal action | yes | yes (engine legal list, grouped, map filter) | self-test plays a human seat; illegal action refused |
| Network advice for the person | top 3 moves, keys 1-3, board markers | top 3 with probabilities and the win-chance estimate, keys 1-3, ★ and map highlight for the first (on request: Suggest) | self-test "network top suggestions shown 3" |
| Build self-test | `-selftest` | `-game outbreak -selftest` (replay and Back/Step checks) | `out/st_outbreak/result.txt` |
| Art | 3D hex meshes | 2D map drawn with IMGUI (circles, squares, lines) | screenshots |

## Gaps left as they are

* The Outbreak network is not stronger than the containment heuristic.
* 5-6 player Outbreak is an adaptation; both the heuristics and the network find it much harder (4-13% wins).
