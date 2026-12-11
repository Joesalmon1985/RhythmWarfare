# M0 – CATAN baseline (2026-12-11)

Reference commit: **6711f80** (`back-to-basics`, viewer step 2), local tag `catan-baseline-m0`.
Any later work is compared with the numbers below. Re-run them with the same commands; seeded results must
match exactly, and timings may vary by about ±10%.

| Check | Command | Result | Matches the earlier record? |
|---|---|---|---|
| Unit tests | `dotnet test tests/Catan.Tests -c Release` | 133 passed, 0 failed | 120 at M7, plus 4 viewer and 9 `GameViewTests` since then |
| Integrity | `catan validate --games 10000 --threads 8` | 4,171,778 invariant checks, 828,293 illegal-action probe rounds, 10,000 replays re-simulated, 0 failures ([validate_10000.txt](validate_10000.txt)) | Identical to `docs/results/validate_10000.txt` (timings excluded) |
| Trained network | `catan nn-eval --policies nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin,balanced,development,expansionist --games 10000 --seed 20261210` | ratio 1.93 (best heuristic: development, 1.22) ([nn_eval_10000.txt](nn_eval_10000.txt)) | Identical, every percentage, to `docs/results/neural_network.txt` |
| Throughput, one thread | `catan bench --games 3000 ...` | 709–1,447 games/s with balanced AIs (6 and 3 players) ([benchmark.txt](benchmark.txt)) | Within about 12% of the 2026-12-10 numbers (805–1,474) |
| Seeded tournament | `catan tournament --games 10000 --players 4 --pool random,balanced,expansionist,development --seed 99 --threads 8` | 9,999 winners, 1 truncated, 66.1 turns, 0 invalid actions | Identical to a fresh run at M7 (0128042). The older `docs/results/benchmark.txt` line (62.0 turns, 0 truncated) was recorded at M4 (641e8ba), before later AI changes |
| Determinism list | `catan hashes --games 25` | 100 games, 3–6 players ([hashes_25.txt](hashes_25.txt)) | Reference for later Unity/CLI comparisons |

Not re-checked at M0: the Unity Editor and player build. Batch mode reported "No valid Unity Editor license
found" on 2026-12-11, so the licence must be refreshed in Unity Hub. The viewer scripts were compiled against
Unity's own assemblies with `dotnet build` instead. The last successful player build and `-selftest` ran on
2026-12-10, at the code committed in 6711f80 apart from the replay-Restart fix.
