# Cradle M0 – baseline before the new game (2026-12-11)

Reference commit: **1c6aeac** (`back-to-basics`, "W2: pieces of a running game in the 3D world"). Release build,
.NET 10.0.401, Windows, 16 hardware threads. Cradle (the drafting civilisation game, `docs/cradle/`) is added on
top of this commit without changing `src/Catan.Engine`, `src/Outbreak.Engine` or `src/Combined.Engine`.

| Check | Command | Result |
|---|---|---|
| Unit tests | `dotnet test Catan.slnx -c Release` | CATAN 133, Outbreak 59, Combined 30, World 23 – all pass |
| CATAN determinism | `catan hashes --games 25` | identical to `m0_baseline/hashes_25.txt` |
| Outbreak determinism | `catan outbreak-hashes --games 100` | identical to `outbreak_m6/determinism_outbreak_dotnet.txt` |
| Combined determinism | `catan combined-hashes --games 25` | identical to `combined_m12/determinism_combined_dotnet.txt` |
| CATAN network loads and plays | `catan nn-eval --policies nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin,development --games 1000 --seed 20261210` | ratio 1.94 (development 1.26) |
| Outbreak network loads and plays | `catan outbreak-nn-eval --policies nn:.../outbreak_nn.bin,containment --games 400` | team win 52.3% ± 2.5 (containment 49.3%) |
| Combined network loads and plays | `catan combined-nn-eval --net .../combined_nn.bin --games 40` | runs; small sample (40 games) |
| CATAN speed, 1 thread | `catan bench --games 1000 --players 4 --policies balanced` | 1,068 games/s ([bench_catan.txt](bench_catan.txt)) |
| Outbreak speed, 1 thread | `catan outbreak-bench --games 100 --players 4 --policies random,containment` | 2,329 / 32.6 games/s ([bench_outbreak.txt](bench_outbreak.txt)) |
| Combined speed, 1 thread | `catan combined-bench --games 20 --players 4` | random 379, pragmatic 9.5 games/s ([bench_combined.txt](bench_combined.txt)) |

Timings vary by roughly ±10–15% between runs; the hashes must match exactly. These same checks are repeated at
M7 (`docs/results/cradle_m7/`).
