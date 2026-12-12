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
| 13:16 | Stage 3 G1 CATAN | `skill-gate --pairs 600 --seed 2026121322 --stream 2026121312 --cont balanced --candidates 6 --rollouts 16` (as planned) | NO-GO: -0.137 ± 0.027 (90% -0.182 to -0.092) |
| 13:18 | G1 CATAN diagnosis | same, `--switch-z 1.645` (switch only when a paired test beats the network's choice) | UNCLEAR +0.023 ± 0.023 |
| 13:20 | G1 CATAN diagnosis | same, guarded, `--rollouts 64` | GO +0.102 ± 0.025 (90% +0.061 to +0.142) |
| 13:25 | G1 CATAN diagnosis | network as continuation, 200 pairs | stopped after 10 min, not measured |
| 13:38 | G1 CATAN confirmation | guarded, 64 rollouts, fresh pairs `--first 600` | GO +0.083 ± 0.025 (90% +0.042 to +0.124) |
| 13:30 | Stage 4 mining | `scenario-mine --games 4000 --players 4 --seed 2026121302/2026121303 --max-per-tag 1000` | 6,994 / 6,955 positions (`mine_bench.txt`) |
| 13:42 | Stage 4 benchmark | `stage4_catan.sh` first with 32 rollouts (biased: pick and score on the same rollouts), then 64 split 32/32 | `stage4_catan_selection.md`; chosen CAT-08, CAT-04, CAT-20, CAT-13; CAT-17 already competent |
| 13:45 | Stage 5 mining | `scenario-mine --games 3000 --seed 2026121301 --max-per-tag 3000`, then 6000 games / 9000 | 12,000 + 24,000 positions of the four skills |
| 13:46 | Stage 5 labels | `scenario-label --rollouts 32 --stream 2026121311` | 1,525 of 12,000 kept: below 1,000 per skill |
| 13:48 | Stage 5 labels | `--rollouts 64` on 12,000 + 24,000 positions | 6,398 kept (CAT-04 1,159, CAT-08 1,904, CAT-13 1,770, CAT-20 1,565) |
| 13:59 | Label check | 500 kept positions, second stream 2026121314 | agreement 78.4% raw; 83.2% where the same candidate was available (471) |
| 14:00 | Stage 6 | `skill-train` variants a (dropout 0.25) and b (0.5), lr 1e-4, 4 epochs, retention 1:1 (first run discarded: retention features rebuilt with proposals always allowed; fixed to the network's own recorder) | selection regret: CAT-13 0.012 -> 0.004-0.006, CAT-08 0.040 -> 0.036, CAT-04 / CAT-20 unchanged |
| 14:03 | Stage 6 table | `skill-table --games 2000 --seed 2026121322` | all worse: a_e4 -0.314, a_e2 -0.275, b_e4 -0.404 (intervals exclude 0) |
| 14:05 | Stage 6 tuning 1 of 2 | variant c: lr 3e-5, retention 4:1, 2 epochs | c_e1 -0.075 ± 0.028, c_e2 -0.135 |
| 14:06 | Stage 6 tuning 2 of 2 | variant d: c without CAT-08 labels | d_e1 -0.083 ± 0.028, d_e2 -0.101 |
| 14:07 | Stage 6 decision | — | CATAN fails stage 6: no candidate network, no stage 7 |
| 14:07 | Stage 3 G1 Outbreak | `outbreak-gate --pairs 600 --players 4 --seed 2026121322 --stream 2026121312 --base containment --cont containment --rollouts 16` (as planned) | GO: rollout team 29.7% vs containment 21.0% (+8.7 ± 2.1, 90% +5.3 to +12.1) and vs network 23.8% (+5.8 ± 2.2, 90% +2.2 to +9.4) |
| 14:25 | Trio network | merged branch trio-nn (side agent: 914bdf9, 3a87360, 3cb15b0, e5cc422) | tests pass, hash lists unchanged |
| 14:27 | Bug fix | `trio-batch`/`trio-play`/`trio-balance` read an empty `--set` as an old replay and switched leaders off; now only saved replays use that rule (`TrioConfig.ParseSaved`) | test added; hash lists unchanged |
