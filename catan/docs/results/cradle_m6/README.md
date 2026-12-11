# Cradle M6 – Unity viewer (2026-12-11)

Build: `Unity.exe -batchmode -quit -nographics -projectPath <catan>\unity\CatanViewer -executeMethod CatanBuild.BuildWindows -catanOut <out>`
(Unity 6000.3.28f1; "Build Finished, Result: Success"). Engine DLL installed with `sh unity/sync_engine.sh`
(only `Cradle.Engine.dll` is new; the other engine DLLs were restored to their committed bytes) and the network
from M5 as `StreamingAssets/cradle_nn.bin`.

Self-test: `CatanVsAI.exe -game cradle -selftest <folder> -seed 4242 -screen-width 1600 -screen-height 1000 -screen-fullscreen 0`
→ [result.txt](result.txt):

```
seats human,balanced,nn,militaristic
winners Gold
scores Red=50 Blue=41 Gold=52 Green=40
human seat breakdown military -1, treasury 11, monument 2, civic 15, commerce 7, guilds 6, science 10 = 50
actions 72
human clicks 18, applied as the person's moves 18
illegal action refused True
other hands hidden while the person plays True
network installed True
network top suggestions shown 3
spectator shows every hand in the replay True
replay same final state True
back and step restore the state True
```

The human seat (Red) is played through the viewer's button path (`Click` → applied in the next `Update` →
`CradleSession.ApplyHuman`), choosing what the industrial AI would choose. The saved replay
([selftest_replay.txt](selftest_replay.txt)) also re-simulates in the CLI: `cradle-replay` → "final state matches".

Determinism, Unity (Mono) vs .NET: [determinism_cradle_unity.txt](determinism_cradle_unity.txt) (150 heuristic
games, 2-7 players) is byte-identical to `catan cradle-hashes --games 25` ([determinism_cradle_dotnet.txt](determinism_cradle_dotnet.txt));
[determinism_cradle_nn_unity.txt](determinism_cradle_nn_unity.txt) (30 games with network seats) is identical to
`catan cradle-hashes --games 5 --network cradle_nn.bin` ([determinism_cradle_nn_dotnet.txt](determinism_cradle_nn_dotnet.txt)).

Screenshots (1600 × 1000):

| File | Shows |
|---|---|
| [0_cradle_start.png](0_cradle_start.png) | start screen: players, monument sides, seats, seed, replay loading, links to the other games |
| [1_cradle_human_choice.png](1_cradle_human_choice.png) | era I round 1 from the person's seat: own hand face up, other hands as counts, the hand as cards |
| [2_cradle_era2_suggestion.png](2_cradle_era2_suggestion.png) | era II: the network's top three with probabilities, a selected card with every legal way to play it (payment splits, stage, sell), the hand passed on |
| [3_cradle_game_over.png](3_cradle_game_over.png) | final tableaus, score breakdown by category, winner |
| [4_cradle_replay_spectator_era2.png](4_cradle_replay_spectator_era2.png) | the replay in spectator mode: every hand visible |
| [5_cradle_replay_end.png](5_cradle_replay_end.png) | replay at its last action |

Tests added for the session the viewer drives (`tests/Cradle.Tests/SessionTests.cs`): a human seat waits and accepts
only legal actions; replay and rewind reproduce the game; an AI-only session equals the runner; every catalogue
effect has plain words (`CradleText.Describe`). 54 Cradle tests pass.
