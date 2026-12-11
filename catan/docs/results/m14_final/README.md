# M14 – final verification and benchmarks (2026-12-11, commit after 5de60a4)

Release build, .NET 10, Windows, 16 hardware threads. Everything below was run on the final code.

| Check | Command | Result |
|---|---|---|
| CATAN unchanged since M0 | `catan hashes --games 25` vs `m0_baseline/hashes_25.txt` | identical (100 games, 3-6 players) |
| CATAN integrity | `catan validate --games 10000 --threads 8` | 4,171,778 invariant checks, 828,293 probe rounds, 10,000 replays, 0 failures – the same counts as M0 ([catan_validate_10000.txt](catan_validate_10000.txt)) |
| Outbreak unchanged since M6 | `catan outbreak-hashes --games 100` vs `outbreak_m6/determinism_outbreak_dotnet.txt` | identical |
| Outbreak integrity | `catan outbreak-validate --games 10000` | 0 failures ([outbreak_validate_10000.txt](outbreak_validate_10000.txt)) |
| Combined unchanged since M12 | `catan combined-hashes --games 25` vs `combined_m12/determinism_combined_dotnet.txt` | identical |
| Combined integrity (rules v2) | `catan combined-validate --games 10000` | 7,266,802 invariant checks, 1,449,323 probe rounds, 10,000 replays, 0 failures – identical to M11 ([combined_validate_10000.txt](combined_validate_10000.txt)) |
| Combined integrity with network seats | M13: `combined-validate --games 10000 --policies nn:...@<4 tendencies>,pragmatic,opportunistic,random` | 0 failures (`combined_m13/validate_nn_10000.txt`) |
| Unity Mono = .NET, combined | `sh unity/determinism/check.sh <Editor/Data> 25 combined` | IDENTICAL, 100 games ([mono_combined.txt](mono_combined.txt)); CATAN (200) and Outbreak (500) at M6 |
| Unit tests | `dotnet test Catan.slnx` | 222 pass: CATAN 133, Outbreak 59, combined 30 |
| Unity viewers | `CatanVsAI.exe -selftest` / `-game outbreak -selftest` / `-game combined -selftest` (build of M13) | all checks pass (`combined_m13/unity_selftest_network_seat.txt`; M12 README) |

## Speed, one thread

| Game | Players | Policy | games/s |
|---|---|---|---|
| CATAN | 3 / 4 / 5 / 6 | balanced | 1,476 / 1,202 / 804 / 738 ([bench_catan.txt](bench_catan.txt)) |
| Outbreak | 2 / 3 / 4 / 6 | random | 3,031 / 2,951 / 2,991 / 2,909 |
| Outbreak | 2 / 3 / 4 / 6 | balanced | 104 / 79 / 65 / 51 |
| Outbreak | 2 / 3 / 4 / 6 | containment | 99 / 72 / 60 / 44 ([bench_outbreak.txt](bench_outbreak.txt)) |
| CATAN + Outbreak | 3 / 4 / 6 | random | 970 / 958 / 753 |
| CATAN + Outbreak | 3 / 4 / 6 | balanced+containment | 17.7 / 15.5 / 10.3 |
| CATAN + Outbreak | 3 / 4 / 6 | pragmatic (tendency AI) | 30.7 / 25.6 / 15.4 |
| CATAN + Outbreak | 3 / 4 / 6 | network (pragmatic) | 3.8 / 2.5 / 1.5 ([bench_combined.txt](bench_combined.txt)) |

Combined benchmarks use 40 games each (small samples: a few percent of timing noise). The Outbreak heuristics
plan each action by simulating it, and the combined network also consults the four tendency AIs and the Outbreak
advisors on every decision, so it is about ten times slower than one tendency AI. Multi-threaded runs scale with
cores (the 10,000 network-seat validation took 6.6 minutes on 16 threads).
