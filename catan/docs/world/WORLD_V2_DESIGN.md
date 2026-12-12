# The three-game world, version 2 – design and plan (12 Dec 2026)

Two ways into a CATAN + Outbreak + Cradle match:

1. **Play** – the flat three-board viewer (`-game trio`), upgraded: the trained trio network as opponents, match
   rules v4 as the default, and the v3 links shown (healer actions from shields, hexes shut down by an outbreak).
2. **Watch** – a 3D world that starts as wilderness and fills with settlements, roads, capitals, monuments,
   shamans and demons, every one of them a consequence of the three games. It replaces the CATAN + Outbreak world
   of `WORLD_DESIGN.md` (kept as history; its tribe look, built-in-code art and porter ledger carry over).

The source brief is the owner's discussion of 12 Dec (geography first, settlements from production, a catalogue of
objects and actions, persistence across CATAN resets, acceptance checks).

## Owner decisions (12 Dec 2026)

| Question | Decision |
|---|---|
| Art | **Built in code**, as before: low-poly shapes and figures made procedurally, nothing downloaded |
| Geography | **Rebuild to the new rules**: only the 97 Outbreak links are walkable; lakes, canyons, cliffs and mountains block every other way; the layout is judged on real path length; a CATAN road between districts with no Outbreak link is drawn along existing Outbreak paths and never adds movement |
| Play mode | **Upgrade the flat trio viewer** |
| Pace | **Work through all phases** without stopping, committing each |
| Replays | **A new v4 dataset (trained network) plus the old 18**; all must reach their recorded final state in the world |
| Watch feed | **Replays and live AI matches** (a live match is saved as a replay) |
| Hidden information | **Public only by default, with a "reveal all" switch** |
| Camera | **Automatic director plus a free camera**, and follow-a-tribe / follow-a-shaman |

## Rules for turning the simulation into pictures

| Kind | Examples | Controlled by |
|---|---|---|
| Authoritative | settlement hall, city hall, road, shaman, demon, sanctuary, Cradle building, monument stage, leader | the engine state at this step; checked against it |
| Derived | production buildings, houses, roadside workshops, banners, corrupted ground, ruins | a deterministic function of the engine state (and, for ruins, of the history so far) |
| Temporary | workers, porters, caravans, rituals, battles, construction, invasion waves | the events of one action; never change anything |

The world only reads the session. Rewinding rebuilds the world from the state (and the history up to that step),
never from what was on screen, so speed, camera or skipped animations can never change the picture at rest.

## Phases

| # | Content | Done when |
|---|---|---|
| P0 | Play mode: trained network seats, v4 rules, shield actions and shut-down hexes shown | the trio self-test plays a human seat against network seats |
| P1 | v4 replay dataset with the trained network | every replay rebuilds |
| P2 | Geography: 48 districts, 97 walkable paths of about equal length, barriers everywhere else | a path-graph check finds exactly the 97 links and nothing else |
| P3 | CATAN terrain around settlement sites; procedural settlements from pips (1-5 production buildings per hex, doubled for a city) | terrain matches every hex; building counts match the pip rule |
| P4 | Roads (construction camps, completed roads, owners, routes along Outbreak paths), goods, trade and construction animations | roads never add links; goods ledger equals every hand |
| P5 | Shamans by role, demons per cube, corruption, sanctuaries, invasion waves, rituals, special movement | every demon is a cube; every shaman at its city |
| P6 | Cradle capitals by era, every Cradle building, seven monuments x 3 stages, leaders, military clashes, science breakthroughs | every built card has an object; every leader identifiable |
| P7 | CATAN resets (ruins, abandonment, persistent objects), director camera, live matches, reveal switch | persistent objects survive; hidden info stays hidden |
| P8 | Acceptance checks on all replays; screenshots; docs | every check below passes |

## Acceptance checks (from the brief)

* All 97 Outbreak connections are walkable; no other pair of districts is directly connected.
* CATAN roads never add movement links.
* Terrain matches the CATAN hexes; settlement buildings follow the pip rule.
* Every Cradle building, monument stage and recruited leader has a visible object.
* Every demon corresponds to a disease cube.
* CATAN resets keep exactly the persistent objects.
* Hidden choices are not shown before they are public (unless "reveal all" is on).
* Rewind and replay rebuild the same world; every recorded match reaches its final state whatever the speed, camera
  or animation setting.

## P2 as built: geography (`src/World.Layout/Geography.cs`, `GeographyData.cs`, `tests/World.Tests/GeographyTests.cs`)

* **One island for every player count**, about 2.0 x 1.8 km. 48 districts (ground radius 42 m, village clearing 18 m),
  97 paths (8 m wide); every region enclosed by paths is a barrier: 24 lakes, 68 mountain massifs, 7 canyon countries,
  and the sea all round. Walkable ground is only districts and paths.
* **Layout**: stress by hop count from the real map, springs that pull every link to 320 m, annealing against crossings
  and for clearances (no path within 14 m of another path or of a district it does not serve), then a repair pass.
  The centres are baked into `GeographyData.cs` (the layout takes about 12 s; the explicit test `Bake` regenerates it,
  and a test checks the baked data equals a fresh layout).
* **Separation holds by construction**: a path cell is never laid next to another path's cell (outside their crossing)
  or next to a district the path does not serve; where the layout is tight the path narrows instead.
* **Checked on the raster alone** (`Topology`): each of the 97 paths leads from one of its districts to the other over
  its own ground; no two paths touch outside their crossing; no path touches a district it does not serve; no two
  districts touch.
* **Compromise (owner review)**: the Outbreak network cannot be drawn on a flat island both without crossings and with
  equal paths. Untangling first leaves about 10 crossings but walks from 0.3x to 3x the mean; the springs layout chosen
  keeps walks closer (village to village 102-530 m, mean 278 m, spread 0.27; paths shorter than the mean wind where there
  is room) and leaves **50 crossings, each a gorge with a natural stone arch over it**: the lower path runs through the
  gorge, the upper one over the arch, so neither can be left for the other. Switching to the untangled layout is one
  option (`GeoOptions.PreservedSprings`).

## P3 as built: CATAN over the geography (`WorldPlan.cs`, `TrioPieces.cs`, `tests/World.Tests/WorldPlanTests.cs`)

* A district's settlement sites are its CATAN vertices, standing in its clearing (one at the centre, or two facing their
  own fields). Each hex the district's vertices touch is a field of its terrain in the ring of district ground round the
  clearing, in the board's order round the district; boundaries sit on trail exits where one is near the equal share, and
  the trails run across the fields. The same hex appears in every district at its corners (one number, robber, output).
* Production buildings: one per pip of the hex's number for a settlement, twice that for a city (2/12 one ... 6/8 five,
  desert none), on the district's own ground in that field (never on a trail), nearest the hall first, at least 1.6 m
  apart. A building is shown idle while the hex produces nothing for its owner (infection, an outbreak's shutdown, the
  robber).
* `TrioPieces.From(game, plan)` is a pure function of the match state (rewinding gives the same objects); keys stay the
  same while an object exists.
* `docs/world/geography.png`: the island from above (1 px = 1 m) after 2,500 actions of a 4-player match: fields in
  terrain colours, halls and cities as squares, production buildings as dots. Regenerate with the explicit test
  `WorldMapPicture.Picture` (MAP_OUT=folder) and `tools/rgb_to_png.ps1`.

## P4-P7 as built (`WorldPlan`, `TrioPieces`, `WorldStory`, `WorldHistory`, `WorldDirector`, `WorldHud`)

* **Roads** (P4): a CATAN edge inside one district is a lane across its clearing; between linked districts it runs
  along their trail; between districts with no Outbreak link it follows the shortest walk over existing trails (fewest
  trails, then shortest; up to 5 trails), in its own lane where several roads share a trail. Roads never open a way:
  the walkable ground is the geography alone. A road shows roadworks (rough earth, surveyors' stakes) until both its
  ends join the owner's network (a building or another road of theirs), then a paved road edged in the owner's colour.
* **Goods** (P4): the W4 ledger now runs on the new map (`WorldGoods(board, players, sites)`), takes the Cradle
  industry's cards (they arrive by cart from the capital), starts afresh with each CATAN game and counts a v4 outbreak's
  shut hex per hex. No corrections over all 34 replays.
* **Outbreak** (P5): one shaman per player at their city, regalia by role; one demon per cube, a cube in its strain's
  colour; standalone sanctuaries (Outbreak hospitals) and sanctuaries built onto CATAN cities that serve as hospitals
  (gone with the city at a reset); corrupted ground by the worst strain (full during an outbreak); a ward where no
  demon can be placed (Sentinel, Quarantine Order). Moments: invasions, surge waves, an outbreak spilling along every
  trail, walks along trails, teleport rites (card, open, sanctuary hop, coordinator's swap, emergency rite), banishing,
  cures, eradication, scrolls handed over, wards holding, event rites.
* **Cradle** (P6): each capital stands beside its player's first settlement of the match, on terraces in the barrier
  land beyond the district (never on or within 6 m of a trail, never walkable), and keeps its place across CATAN
  resets. Palace in the era's architecture (timber hall, colonnade, domes, golden domes once complete), the monument
  with built stages and scaffolding for the rest, one building per Cradle card (shape by colour, height by era), a
  statue per recruited leader, the garrison (tents by shields, trophies by conflicts won) and the treasury. Moments:
  military clashes along the walk between capitals, science breakthroughs, era dawns, industry carts.
* **Resets** (P7): roads, cities and city sanctuaries go; terrain, trails, capitals, monuments, leaders, shamans,
  demons and standalone sanctuaries stay; every building the reset took away is a ruin until something is built on
  its spot (`WorldHistory`).
* **Director** (P7): each step's moments are ranked (reset, era dawn, eradication, cure, outbreak, wave, clash, palace
  or monument, city or sanctuary, breakthrough, settlement, teleport, caravan, ...); a shot is held for its time unless
  something more important happens, and the camera drifts back to the whole island when nothing does.
* **Public view** (P7): CATAN card counts but not their kinds, development card counts, public victory points,
  Outbreak hands (open in that game), Cradle cities and hand sizes. Reveal shows CATAN hands, development cards, hidden
  points, Cradle hands and leader reserves; goods in camps and stolen goods are plain sacks unless revealed.

## Watch mode in Unity (`Assets/Scripts/Watch`, `-game watch`)

`WatchTerrain` builds the island (heights by ground and distance to the walkable ground, fields in their hex's
terrain, water, arches, props, number stones, names); `WatchObjects` keeps one object per world key with code-built
art; `WatchMoments` animates moments and draws goods in the camps; `WatchViewer` runs a replay or a live AI match
(trained network in every seat when installed; saved as a replay when it ends), with director, free and follow
cameras, the public view and reveal toggle, a players panel, and a self-test (`-selftest folder`: checks objects,
demons and Cradle buildings against the world library, rewinds and jumps, saves screenshots, writes report.txt).

## P8 acceptance (`tests/World.Tests/WorldAcceptanceTests.cs`, `docs/results/world_v2/ACCEPTANCE.md`)

Over the 18 earlier and 16 v4 replays: every replay reaches its recorded final state; roads only on trails; the pip
rule; demons equal cubes; every Cradle card shown; resets keep what persists; the public view names no hidden card;
the world rebuilt at the midpoint from the history equals the world reached step by step; the goods ledger never
needs a correction. The geography: 97 of 97 links walkable, no touches, no stray ground.

## Play mode 4: a faction in the world (`TrioGuide`, `WorldChoices`, `WatchChoice`)

One seat is the person's; the adviser (trained network) plays its routine decisions and puts the decisions that
matter to the person, rarely, sometimes or often (docs/MODES.md lists which). While a question is open the match
waits; each option is a numbered beam of light at the place it concerns (a village site, a road's middle, a hex's
fields, a district, or the capital for Cradle decisions), the adviser's pick in gold, and the camera flies there (the
free camera hands control back after a moment; the director stays). The faction's own cards are shown; the others'
stay public. Tests (`GuideTests`): the adviser's pick every time reproduces the network's match exactly; the three
frequencies are ordered; questions come from all three games; every option has a place on the island; a rewind to the
start replays the same match.
