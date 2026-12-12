# CATAN + Outbreak + Cradle viewer: checks

Code: `unity/CatanViewer/Assets/Scripts/Trio/TrioViewer.cs` and `TrioSelfTest.cs`.
Engine side: `TrioSession.ViewSeat`, `ActionText`, a feed that follows new CATAN games, and texts for the match events.

The built player's self-test was run with `CatanVsAI.exe -game trio -selftest <folder>`, seed 31, 1600x900. Result: `selftest_result.txt`.

**The match it played**
- 4 players under the match rules; seat 1 is "human", driven through the same ApplyHuman path a click uses.
- The test follows the pragmatic AI's suggestion when that is an offered action; otherwise it ends the turn.
- Three CATAN games, all four cures (3 by science), Cradle complete.
- Human decisions: 215 CATAN, 86 Outbreak, 18 Cradle, 36 industry, 1 science cure.

**Checks**
- Wrong-kind actions refused in every stage: 5 of 5.
- The replay reproduces the final state.
- Back and step restore the state.
- A rewind into the second CATAN game reproduces the recorded state.
- 0 exceptions in the player log.

**Screenshots** (`docs/screenshots/trio_viewer_*.png`)
- A CATAN decision with the AI's suggestion.
- A Cradle decision, with the Cradle overlay and a selected card.
- An industry allocation.
- The first turn of the second CATAN game.

Not done: nobody has played a full match by hand yet.
