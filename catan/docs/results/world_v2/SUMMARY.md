# Play and Watch: summary (12 December 2026)

Branch `match-v3`, local commits from 8740afd on, not pushed. Design: `docs/world/WORLD_V2_DESIGN.md`.
Acceptance over every replay: `ACCEPTANCE.md` (this folder).

## For the owner to decide

1. **Crossings (geography).** The Outbreak network cannot be drawn on a flat island without crossings. There are
   two layouts:
   - **Built (default):** 50 crossings, each a gorge with a natural stone arch over it. The lower trail runs through
     the gorge; the upper one crosses the arch; neither can step onto the other. Walks between villages are fairly
     even: 102-530 m, mean 278 m, spread 0.27.
   - **Untangled:** about 10 crossings, but walks range from 0.3x to 3x the mean (`GeoOptions.PreservedSprings`).

   Keep the arches, or prefer fewer crossings with uneven walks?
2. **Long road detours.** A CATAN road between two districts that have no Outbreak link follows the shortest walk
   over existing trails, as the brief says. Some of these walks take up to 5 trails, so one CATAN road can be drawn
   a long way across the island. The alternative is to draw only the part near each end.
3. **Unity licence.** The editor on this machine reports "No valid Unity Editor license found", so the watch mode
   is compile-checked against the Unity assemblies but has not been run or screenshotted. After signing in to Unity
   Hub, run these from `catan/`:
   - `"C:/Users/joesa/UnityEditors/6000.3.28f1/Editor/Unity.exe" -batchmode -quit -projectPath unity/CatanViewer -executeMethod CatanBuild.BuildWindows -logFile out/build.log`
   - `out/player/CatanVsAI.exe -game watch -selftest out/watch_test` (writes report.txt and screenshots)
   - `out/player/CatanVsAI.exe -game trio -selftest out/trio_test` (play mode)
4. **Push.** Eleven commits since the pushed 7be260f (8740afd up to this summary) sit on local `match-v3`. Push, and/or open a PR?

## What was made

* **Play** (option 1): the three-board viewer (`-game trio`). Its seats can be the trained trio network
  (`StreamingAssets/trio_nn.bin`, a copy of `nets/skill/trio_v4_ppo2.bin`); v4 rules are shown (actions from shields,
  hexes shut by an outbreak); "Watch AI table" uses the trained network.
* **Watch** (option 2, `-game watch`, also reached from the play mode and start screens): the match plays out on a 3D
  island built in code.
  * **Island:** 48 districts, and exactly the 97 Outbreak trails are walkable. Lakes, mountains, canyon country and
    the sea fill everything else, with stone arches where trails cross. Each district has CATAN fields in the
    terrain of its hexes.
  * **CATAN:** settlements get production buildings by pips (one per pip, doubled for a city). Roads follow the
    trails, showing roadworks until joined. Goods are carried by porters, caravans, ships and carts.
  * **Outbreak:** shamans by role and demons (one cube per disease cube), plus sanctuaries, corruption and wards.
  * **Cradle:** each capital stands beside its player's first settlement and persists across resets. It has an era
    palace, a monument with stages, a building for every card, leaders' statues, a garrison and a treasury.
  * **Resets:** CATAN resets leave ruins.
  * **Viewer:** a director chooses what to show, with free and follow cameras as alternatives. The view is public
    by default, with a reveal toggle. Sources are replays or live AI matches, saved as replays when they end.
* **Replays:** the 16 new v4 matches in `out/replays/trio_v4_2026-12-12` (make.sh, README) and the earlier 18 in
  `out/replays/trio_2026-12-12`. All 34 rebuild to their final state and pass every world acceptance check.

## Checks

* Tests: Catan 137, Outbreak 63, Combined 32, Cradle 68, Trio 57, World 66 (the 28 earlier ones plus 38 new): all pass.
* Game hash lists identical (`docs/results/skill_m1/check_hashes.sh`). The shipped networks are unchanged
  (a601ab54 / a65397ab / 251ed23c / f09bd6d7).
* `docs/world/geography.png`: the island from above (1 px = 1 m) after 1,500 actions of a 4-player match.
