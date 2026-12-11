# CATAN + Outbreak M12 – Unity viewer

Recorded 2026-12-11 (Unity 6000.3.28f1, Windows player, 1600x900).

* Self-test `CatanVsAI.exe -game combined -selftest <dir> -seed 4242`, seats human, pragmatic, opportunistic,
  altruistic: 113 human CATAN and 328 human Outbreak decisions through the viewer's ApplyHuman path, illegal
  actions refused in both games, replay reload reaches the same final state, Back/Step and a rewind to action 253
  reproduce the recorded states (docs/screenshots/combined_selftest_result.txt; screenshots
  docs/screenshots/combined_*.png).
* Same build: the Outbreak and CATAN self-tests still pass (no regression).
* Determinism, Unity's Mono vs .NET: `sh unity/determinism/check.sh <Editor/Data> 25 combined` → IDENTICAL, 100
  combined AI games (3-6 players); `determinism_combined_dotnet.txt` is the .NET side.
* Engine: `CombinedSession` (AI seats seeded as in the runner, human seats, rewind, replays, event feed); tests in
  tests/Combined.Tests/CombinedSessionTests.cs.
* Not done by a person: every check above drives the viewer by script.
