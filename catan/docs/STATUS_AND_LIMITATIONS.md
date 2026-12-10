# Status and known limitations (2026-12-10)

## What is done and how it was checked

| Area | Status | Evidence |
|---|---|---|
| Rules engine (3–4 base, 5–6 extension with 2025 Paired Players) | Complete | 125 NUnit tests (`dotnet test`), `docs/RULES_CHECKLIST.md` maps each rule to code and test |
| Engine integrity | Complete | `validate`: 10,000 games, 4.17 million invariant checks after every action, 828,293 illegal-action probe rounds, every replay re-simulated: 0 failures (`docs/results/validate_10000.txt`) |
| Hidden information | Complete | `HiddenInfoTests`: observations, legal actions and the public log never reveal opponents' card identities, hidden VP or deck order |
| Heuristic AIs with trading, configurable weights | Complete | `AiTests`; tournaments: balanced 34%, development 32%, expansionist 23%, random 0.5% |
| Headless CLI: single game, batches, tournaments, stats, replays, benchmarks | Complete | `docs/results/benchmark.txt`: 805–1,474 games/s per thread (6 and 3 players), 6,471 games/s on 8 threads |
| Neural-network interface + Python | Complete (numpy example run) | `TrainingTests`; `python/train_reinforce_numpy.py` ran for 1-vs-random and self-play; exported trajectories read back in Python |
| Trained neural network that beats the heuristics | Complete | `docs/results/neural_network.txt`: on 10,000 fresh games it wins 1.93× its fair share (3–6 players) vs 1.22× for the best heuristic; 4-player head-to-head vs three copies of a heuristic it wins 54% (balanced), 43% (development), 67% (expansionist) against a fair 25%; 0 invalid actions. `NeuralTests`: gradient check, save/load, legal play 3–6 players, inputs identical when only hidden cards differ |
| Human player in the viewer (vs 2–5 AIs, with trading) | Complete, run in Unity 6000.3.28f1 | Full 4- and 5-player games played to a winner through the human seat in Play mode, covering placement, robber, steal, discard, supply trades, offers with confirm/withdraw and answering AI offers (screenshots `docs/screenshots/human_*.png`). `ViewerTests`: the human seat waits, plays only through the engine for 3 and 6 players, and the human's event text hides other players' cards |
| Advised game exe (you + network advice vs 3 × development) | Complete, Windows build from Unity 6000.3.28f1 | `ViewerTests`: always taking suggestion 1 reproduces exactly the network's own game (3, 4, 6 players); every suggestion 1–3 is accepted by the engine; no advice off-turn. The built exe played a full game in `-selftest` mode (seed 42: 173 human moves, 0 refused, Red won turn 75; screenshots `docs/screenshots/advised_*.png`), and real 1/2/3 key presses sent to the exe window each played a move |
| Unity viewer | Complete, run in Unity 6000.3.28f1 | Played 4- and 6-player live games to a winner in Play mode and loaded a CLI replay (screenshots in `docs/screenshots/`). `ViewerTests` show the session the viewer drives yields exactly the headless game, and that reading state each frame changes nothing |
| Unity vs headless identical outcomes | Verified | Inside the Unity Editor, Catan > Determinism Report (100 games, 3–6 players) is identical line by line to `catan hashes`; 1,000 games on Unity's bundled Mono vs .NET 10 also identical; a 5-player CLI replay loaded in the viewer ends with the same winner and final state hash (`docs/results/determinism.txt`) |

## Known limitations

1. **The Unity viewer was checked in the Editor's Game view at 1280×720 only.** Other window sizes and a
   standalone player build were not tried. The frame rate at the top speed (20,000 actions per second) was not measured.
2. **PyTorch was not installed**, so `python/train_reinforce_torch.py` has not been run. The numpy version
   (same algorithm, same environment) was run.
3. **The heuristic AIs are simple.** They are rule-of-thumb players with configurable weights, not strong
   players. Random play can take a very long time to finish (about 3 in 1,000 all-random 4-player games reach
   the 1,000-turn safety limit and are reported as truncated, never as wins).
4. **Rule modelling choices** are listed in `docs/RULES_CHECKLIST.md` ("Assumptions and deviations"): seeded
   choice of first player instead of a dice roll-off; fixed evenly spaced harbour positions with shuffled types;
   5–6 player number discs placed at random with no adjacent 6/8 (the official A–Z order could not be read from
   the rulebook text); sequential discards; trading as propose → answers → confirm.
5. **Without a human seat the viewer is a spectator view**: it shows hidden victory points and every player's
   development cards. With a human seat it shows only that seat's information until the game ends. AIs never see
   hidden information either way (that is enforced by `Observation`, not by the viewer).
6. **The Python training examples are smoke tests**; the trained network comes from the C# trainer
   (`train-bc`, `train-ppo`).
7. **Determinism relies on the engine's own RNG and integer rules.** The heuristic AIs use `double`
   arithmetic for scoring. .NET and Unity's Mono gave identical results on 1,000 games, but IL2CPP builds
   or other CPUs were not tested.
8. **The network leans on advisor votes.** Among its inputs are which action each heuristic style would pick
   (computed from the same Observation). Without them, a first version that saw only the raw board reached only
   0.6× its fair share, weakest at 5–6 players. The trained network is therefore "heuristic advisors plus
   learned judgement" rather than a player learned from nothing. It was trained and tested only against the three
   heuristic styles (and itself in tournaments), not against people. It plays greedily; its
   trade offers are limited to a fixed catalogue of 1-for-1 and 2-for-1 offers, at most 3 per turn.
9. **Human controls were driven by a script in testing.** The play-tests set the human's choice through the
   same field the buttons set (`HumanControls.Picked`) and checked every decision panel on screen. The IMGUI
   buttons were not physically clicked with a mouse. In the advised exe, keys 1–3 were tested with real
   key presses (sent to the window by script), not by a person.
10. **Neural-network games were not compared between Unity's Mono and .NET** (heuristic games were). The
   network uses plain float loops in a fixed order, so they are expected to match, but this is not verified.
11. **The advice is the network's own ranking, not an explained plan.** The percentages are how likely the
   network is to choose each move, not win chances; the single win-chance figure is its value estimate. Its
   trade suggestions come from the same fixed catalogue it plays with.
