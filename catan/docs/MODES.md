# The four ways to use the three-game match (CATAN + Outbreak + Cradle)

| # | Mode | Where | What you do |
|---|---|---|---|
| 1 | **Simulation** | command line: `src/Catan.Cli` (`catan trio-batch`, `trio-play`, `trio-replay`, `trio-train-ppo`, `trio-nn-eval`, ...) | Nothing: AI seats play whole matches as fast as possible for statistics, balance and training. |
| 2 | **Play (abstract)** | viewer `-game trio` (start screen "All three") | Take a seat (human) and make every decision in all three games on the three boards. **Suggest** shows the trained AI's top three moves with its confidence (★, ★2, ★3 on the buttons) and its survival estimate; **Do suggestion** plays the first. |
| 3 | **Watch (3D)** | viewer `-game watch` (start screen "Watch (3D)") | Watch a replay or a live AI match on the 3D island: a director picks the shots, F flies freely, 1-6 follow a player, R reveals hidden cards. |
| 4 | **Play in the world (3D)** | viewer `-game watch -faction 4` (start screen "Play in the world") | Lead one faction on the 3D island. The trained AI runs it for you; when a decision matters the world waits, the options stand as numbered beams of light where they would happen (gold: the AI's pick), and you choose with 1-3 or the panel, or Enter to let the AI decide. Questions: Rare (~4 per match), Some (~13), Often (~17). |

## Mode 4: which decisions are asked

The adviser (the trained trio network, `StreamingAssets/trio_nn.bin`) decides every one of your faction's decisions.
A decision is put to you only if it is one that matters and enough of your own decisions have passed since the last
question (Rare 40, Some 12, Often 4):

* always: founding your two villages, a science cure (which disease), a leader (not on Rare);
* even when the AI is sure (not on Rare): a cure ritual, a sanctuary, a city;
* when the AI is unsure (its top option below 60% / 90% / 99% for Rare / Some / Often): a new settlement, the
  robber and whom to rob, development cards, teleport rites, handing over scrolls, event cards, the capital's draft,
  where your shaman walks, which demons it banishes.

Rolling dice, trading, roads, passing and the like are never asked. Up to three options are offered, the AI's pick
first with its probability. Answering with the AI's pick every time plays exactly the match the network would have
played (tested). Code: `src/Trio.Engine/TrioGuide.cs`, places in the world `src/World.Layout/WorldChoices.cs`,
viewer `unity/CatanViewer/Assets/Scripts/Watch/WatchViewer.cs` and `WatchChoice.cs`. Numbers:
`docs/results/world_v2/GUIDE.md`.

## Self-tests (after building the player with `CatanBuild.BuildWindows`)

* `out/player/CatanVsAI.exe -game trio -selftest out/trio_test` (mode 2)
* `out/player/CatanVsAI.exe -game watch -selftest out/watch_test` (mode 3)
* `out/player/CatanVsAI.exe -game watch -faction 4 -selftest out/faction_test` (mode 4)

Each writes `report.txt` (ending in PASS or FAIL) and screenshots into its folder.
