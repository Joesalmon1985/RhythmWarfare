# Run log, skill_m1 (12 Dec 2026)

Commands use `C=dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll`, `SA=unity/CatanViewer/Assets/StreamingAssets`.

| Time | Step | Command / seed | Result |
|---|---|---|---|
| 08:23 | Stage 0 | branch skill-training from 05437da; commit ed2216e (planning docs) | build 0 errors; all tests pass; four nn.bin sha256 match; `hashes_before.txt`; torch sees RTX 3060 |
| 08:24 | Stage 0 | validate, cradle-validate, combined/trio validate at 2,000 games | 0 failures (`validate_stage0.txt`) |
| 08:41 | Owner side request | Cradle leaders module, commit 51faa8b | 68 Cradle tests, 49 Trio tests pass; leaders-off hash lists identical to stage 0; `hashes_leaders_on.txt` |
| 08:50 | Owner side request | trio network agent started in its own worktree (4 threads, no GPU), seeds 2026121401+ | running |
| ~12:50 | Stage 1 | `sh run_stage1.sh`, seed 2026121322 | `stage1_tables.md`, `baselines.md` |
| 13:05 | Stage 2 | vote ablation `nnnv:` for CATAN, Outbreak, Cradle; `skill-table`; `Game.RerandomiseFuture` | hashes unchanged |
| 13:20 | Stage 2 | CATAN scenario tools (`Training/Scenario.cs`, `scenario-mine/-regret/-label`, `skill-gate`), 4 tests | tests pass; hash lists identical (`check_hashes.sh`) |
| 13:25 | Stage 2 | gate smoke test, 16 pairs seed 99 | first version looped (CAT-04 fired after every action, 1,521 tagged decisions per game); fixed: CAT-04 once per turn, no trade proposals as candidates, ties keep the network's choice. 2.2 s per pair |
