# Cradle M3 – heuristic AIs and the laboratory (2026-12-11)

| Check | Command | Result |
|---|---|---|
| Unit tests | `dotnet test tests/Cradle.Tests -c Release` | 47 pass (adds 7 AI/lab tests and a cross-process hash pin) |
| Tournament, 5,000 games, 3-7 players, seats drawn from all 7 policies | `catan cradle-tournament --games 5000 --players 3-7 --seed 7 --json tournament_5000.json` | [tournament_5000.txt](tournament_5000.txt), [tournament_5000.json](tournament_5000.json) |
| Speed, one thread | `catan cradle-bench --games 200 --players 3,5,7 --policies random,balanced,scientific` | random 1,244–2,424 games/s; balanced 77–129 games/s ([bench.txt](bench.txt)) |
| One game with explanations and a replay | `catan cradle-play --players 3 --seed 5 --policies balanced,monument,industrial --replay sample_replay.txt` | [sample_game.txt](sample_game.txt); `cradle-replay` reports "final state matches" in a new process |

Tournament ratios (win rate ÷ fair share, 1.00 = average): industrial 1.45, militaristic 1.27, balanced 1.24,
monument 1.21, civilian 0.90, scientific 0.90, random 0.01. Mean scores 46.5–48.6 for the heuristics, 22.2 for random.

Bug found and fixed here: `CradleGame.StateHash` mixed in `HashCode.Combine` (seeded per process), so a replay
saved by one process did not verify in another. The hash now mixes the pending choice's fields directly; the test
`State_hash_is_the_same_in_every_process` pins a value.
