# Status and known limitations (2026-12-10)

## What is done and how it was checked

| Area | Status | Evidence |
|---|---|---|
| Rules engine (3–4 base, 5–6 extension with 2025 Paired Players) | Complete | 113 NUnit tests (`dotnet test`), `docs/RULES_CHECKLIST.md` maps each rule to code and test |
| Engine integrity | Complete | `validate`: 10,000 games, 4.17 million invariant checks after every action, 828,293 illegal-action probe rounds, every replay re-simulated: 0 failures (`docs/results/validate_10000.txt`) |
| Hidden information | Complete | `HiddenInfoTests`: observations, legal actions and the public log never reveal opponents' card identities, hidden VP or deck order |
| Heuristic AIs with trading, configurable weights | Complete | `AiTests`; tournaments: balanced 34%, development 32%, expansionist 23%, random 0.5% |
| Headless CLI: single game, batches, tournaments, stats, replays, benchmarks | Complete | `docs/results/benchmark.txt`: 805–1,474 games/s per thread (6 and 3 players), 6,471 games/s on 8 threads |
| Neural-network interface + Python | Complete (numpy example run) | `TrainingTests`; `python/train_reinforce_numpy.py` ran for 1-vs-random and self-play; exported trajectories read back in Python |
| Unity viewer | Written and compiled; **not yet run in Unity** | Scripts compile against Unity 6000.3.28f1's own `UnityEngine`/`UnityEditor` DLLs with no errors or warnings. `ViewerTests` show the session the viewer drives yields exactly the headless game, and that reading state each frame changes nothing |
| Unity vs headless identical outcomes | Verified on Unity's runtime | 1,000 games run on Unity's bundled Mono runtime and on .NET 10: every seed, winner, action count, turn count and final state hash identical (`docs/results/determinism.txt`) |

## Known limitations

1. **The Unity viewer has not been opened in the Editor.** This machine's Unity Editor has no active licence
   (`unity license status`: signed in, no licence), so the Editor would not start. The project was
   therefore written as plain files (scripts, package manifest, project version) rather than created by the
   Editor. Everything that can be checked without the Editor was checked (see above). What has *not* been
   seen: the actual picture (colours, sizes, label placement, camera fit), the IMGUI layout at different window
   sizes, and the frame rate at top speed. The first time it is opened, Unity will generate `.meta` files,
   `ProjectSettings` defaults and the `Library` folder; those `.meta` files should then be committed.
2. **PyTorch was not installed**, so `python/train_reinforce_torch.py` has not been run. The numpy version
   (same algorithm, same environment) was run.
3. **The heuristic AIs are simple.** They are rule-of-thumb players with configurable weights, not strong
   players. Random play can take a very long time to finish (about 3 in 1,000 all-random 4-player games reach
   the 1,000-turn safety limit and are reported as truncated, never as wins).
4. **Rule modelling choices** are listed in `docs/RULES_CHECKLIST.md` ("Assumptions and deviations"): seeded
   choice of first player instead of a dice roll-off; fixed evenly spaced harbour positions with shuffled types;
   5–6 player number discs placed at random with no adjacent 6/8 (the official A–Z order could not be read from
   the rulebook text); sequential discards; trading as propose → answers → confirm.
5. **The viewer is a spectator view**: it shows hidden victory points and every player's development cards.
   AIs never see these (that is enforced by `Observation`, not by the viewer).
6. **The training example is a smoke test**, not a trained agent: it shows the loop works end to end and
   reports win rates, but 30–40 episodes do not produce a useful network.
7. **Determinism relies on the engine's own RNG and integer rules.** The heuristic AIs use `double`
   arithmetic for scoring. .NET and Unity's Mono gave identical results on 1,000 games, but IL2CPP builds
   or other CPUs were not tested.
