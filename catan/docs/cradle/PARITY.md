# Cradle – parity with CATAN and Outbreak (M7)

Checked 2026-12-11. Each line says what CATAN and Outbreak have, what Cradle has, and the evidence. "Gap" marks a
difference.

| Capability | CATAN / Outbreak | Cradle | Evidence |
|---|---|---|---|
| Written rules mapped to code and tests | `docs/RULES_CHECKLIST.md`, `docs/outbreak/RULES_CHECKLIST.md` | `docs/cradle/RULES.md` + `RULES_CHECKLIST.md` (every effect type of the owner's breadth list) | checklists |
| Card data kept as data, validated | – / city and card tables in code | `CatalogueData.cs` text, `Catalogue.Validate`, JSON and Markdown exports | `cradle-catalogue`; CatalogueTests |
| Authoritative engine, illegal actions refused without side effects | `Game.Apply`, `OutbreakGame.Apply` | `CradleGame.Apply` | probes in all validators |
| Unit tests | 133 / 59 | 54 | `dotnet test Catan.slnx` |
| 10,000-game random-play validation | `validate`, `outbreak-validate` | `cradle-validate`: 0 failures | `docs/results/cradle_m4/validate_random_10000.txt` |
| AI-played validation | 10,000 games each | `cradle-validate --policies` 10,000 games, 0 failures | `docs/results/cradle_m4/validate_ai_10000.txt` |
| Hidden information enforced for AIs | `Observation`, `OutbreakObservation` | `CradleObservation` (own hand, passed hand, public cities; not others' hands, this round's choices, tucked cards, deck order) | `Observations_hold_only_copies_...`, `Inputs_do_not_change_when_hidden_information_changes` |
| Simultaneous decisions | – (turn-based games) | hidden pending choices, resolved together | `Choices_stay_hidden_and_unapplied_until_every_seat_has_chosen`; seat win ratios 0.97–1.05 |
| Heuristic AIs with styles | 4 / 4 | random + balanced, industrial, scientific, militaristic, civilian, monument; weights files | `docs/cradle/AI.md` |
| AIs explain their decisions | yes / yes | yes (top three weighted reasons) | `cradle-play`, viewer |
| Laboratory: one game, batches, tournaments, CSV/JSON, replays, benchmarks | yes / yes | cradle-play, -batch, -tournament, -replay, -bench, -weights, -hashes | `docs/USAGE.md` §6c |
| Statistics | results, per-policy performance, throughput | wins, scores by category, cards by colour and era, trade spent/received, monument stages and completion, science sets, conflicts, sells, chains, by player count, by monument side, by seat, games/s | `cradle-batch` output, CSV |
| Exact replays | yes / yes | yes; every validation game replayed; replays verify in a new process | validators, `cradle-replay` |
| Determinism Unity Mono = .NET | 1,000 / 500 games identical | 150 AI games (2-7 players) identical | viewer self-test `determinism_cradle_unity.txt` vs `cradle-hashes --games 25` |
| Neural network: masks, observation, BC, PPO, saved weights, fresh-seed evaluation | yes / yes | cradle-train-bc, cradle-train-ppo, cradle-nn-eval | `docs/cradle/NETWORK.md` |
| Network stronger than the best heuristic | CATAN: yes; Outbreak: no (equal within noise) | yes: win ratio 3.24 ± 0.03 vs 1.23 ± 0.02 for the best heuristic, 10,000 fresh games, 3-7 players; 1.93 vs 1.27 at 2 players | `docs/results/cradle_m5/` |
| Unity viewer with state panels, events, controls, replays | yes / yes | tableau per seat, Pause/Step/Back/speed/Save/Load replay | `-game cradle -selftest` |
| Human play of every legal action | yes / yes | yes (engine legal list per hand card, payment splits shown) | self-test plays a human seat; illegal action refused |
| Hidden information in the viewer | own cards only (CATAN table) / everything public (Outbreak) | other hands, choices, tucked cards hidden while a person plays; spectator shows all | self-test "other hands hidden ... True", "spectator shows every hand ... True" |
| Network advice for the person | top 3, keys 1-3 | top 3 with probabilities and win-chance estimate, keys 1-3, ★ | self-test "network top suggestions shown 3" |
| Build self-test | `-selftest` / `-game outbreak -selftest` | `-game cradle -selftest` | `docs/results/cradle_m6/result.txt` |
| Art | 3D hex meshes / 2D IMGUI map | 2D IMGUI tableaus with colour swatches (gap: no card art) | screenshots |

## Gaps left as they are

* No card art; the viewer is text and colour swatches.
* One person per game in the viewer (hot-seat with hidden hands for several people is not offered).
* Balance measured with AI players only.
