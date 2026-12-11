# CATAN + Outbreak as a prehistoric 3D world – design

An alternative Unity viewer for the combined game. It draws the same game as the flat viewer
(`docs/combined/RULES.md`) as one walkable 3D world of hunter-gatherer tribes. **It changes nothing in the
simulation**: it reads a `CombinedSession` (the engine's state, events and action history) and turns them into
terrain, buildings, figures and animations. Every picture comes from engine state; nothing the viewer does is
fed back into the game except, later, a person's chosen actions through the same `ApplyHuman` path as today.

Owner decisions (2026-12-11):

| Question | Decision |
|---|---|
| Geography | **Cities first** (revised the same day after seeing a relaxed CATAN board): the Outbreak network is laid out so every connection between cities is about the same length; real geography is only the starting point (owner, same day: "don't worry about holding anything like the actual geography"). CATAN is overlaid on the cities. Resource hexes appear as **local patches** beside each corner city. Land is **generated** around the cities (no downloaded coastlines) |
| Tribes | **Players are tribes**: each player is a tribe in their colour; their Outbreak pawn is their shaman, specialised by their Outbreak role; evil spirits come in the four strain colours |
| Walking | **Spectator first, shaman control later** |
| Art | **Built in code**: simple low-poly shapes made procedurally, nothing downloaded |

## 1. Geography: cities first, CATAN overlaid

The engine fixes the *topology*: which CATAN vertices form each city's district, which vertices surround each
resource hex, and which districts are adjacent (`IslandMap`, `docs/outbreak/ISLAND_MAPPING.md`). The viewer
chooses only positions and shapes, starting from the Outbreak network:

1. **Cities** – laid out so **every connection is about the same length** (owner: "make the links between the
   different cities as similar in length as possible"; `LayoutOptions.EvenLinks`, off puts each city at its real
   latitude and longitude, projected x = longitude x cos 30°, z = latitude at 12 m per degree). A connection is an
   Outbreak link or a CATAN trail between two districts (106 on the 3-4 player board, 110 on 5-6). Starting from the
   real map, a stress layout places every pair of cities (hops between them) x 264 m apart, then springs pull every
   connection towards 264 m while other cities push apart below 119 m (a hard minimum at the end). This is tried for
   circumferences of 10 to 16 connection lengths and the most even result is kept; no connection then crosses the
   widest east-west gap, so that open ocean is cut to 528 m. Result: connections' spread (standard deviation / mean)
   0.89 → 0.13, every connection 0.6–1.3 x the mean (before: 0.2–4.5 x). The land is one island about 1.2 x 1.3 km.
   Region names (Europe, Americas) and city names remain but no longer say where a city is.
2. **Camps (CATAN vertices)** – a city's district has one or two settlement spots; they stand in a small cluster
   around the city, arranged as on the CATAN board (two-spot districts: two camps 12 m apart joined by their trail).
3. **Resource patches (CATAN hexes)** – a hex has six corners, usually in six different cities thousands of km
   apart, so a hex cannot be one place. Instead each hex appears as a **patch of its terrain beside each of its
   corner cities** (the same forest, with the same number stone, at each of them): every camp stands where the
   1–3 patches it gathers from meet, as on the CATAN board. The robber (a cave bear) appears on every patch of its hex.
   Clusters are shrunk where cities are close (Berlin–Vienna), so no two clusters overlap.
4. **Trails (CATAN edges)** – an edge inside a district is a short path between its two camps; an edge between
   districts is a long footpath between cities (median about 1,800 km).
5. **Spirit routes (network links)** – every Outbreak link is a pale spirit path on the ground beside the footpaths,
   with a small cairn every 20 m (dashed where it is a transport link with no CATAN trail).
6. **Everything is walkable** (owner, same day: "no bridges or flights between connected cities"): every link and
   every trail between districts runs over dry land, with no boats or arcs through the sky. The world **wraps
   east-west** (1,790 m round on the 3-4 player board, 1,909 m on 5-6): no route crosses the seam, so walking east past
   the island's edge crosses open sea and comes back to its west coast.

### Land (`WorldTerrain`)

Generated in code: a disc of land around every city, wide land bridges along routes shorter than 30° and the
triangles between mutually bridged cities, which give recognisable continents. Every longer route crosses **broad
desert** (dunes, at least 48 m ≈ 450 km wide, normally 90 m) instead of a thin land bridge (owner: "use deserts instead
of large patches of water where required so we don't have these thin strips of land"). Then the land is rasterised
(6 m cells) and closed: sea channels narrower than 80 m and **every enclosed sea** (owner: "make those last 3 big
patches of water deserts") become desert too, so the land is one island with open ocean only around it. Wild ground
   still follows the projected latitude (tundra in the north, jungle and steppe in the south), which now gives bands across the island. Coastlines are warped by
seeded noise, but never into a city's cluster and never within 24 m of a route's centre line.

Ground: the CATAN patches beside camps (terrain from the game's board), dunes on the added desert, wild land elsewhere
by latitude (tundra above 58°, grassland, steppe, jungle below 14°), beaches at the coast. Heights: gentle noise
hills, raised mountains and hills patches, camps on level ground.

### Measured (`tests/World.Tests`, 18 tests)

| Board | Patches | Cluster radius | Trails between cities |
|---|---|---|---|
| 3-4 players (19 hexes) | 105 | 22–29 m | median 261 m, longest 339 m; 163 walkable routes (97 links + 66 trails) |
| 5-6 players (30 hexes) | 127 | 22–29 m | median 258 m, longest 324 m; 174 walkable routes (97 links + 77 trails) |

Trail lengths are camp to camp.

Tests: with even links off, every city exactly at its real position; with it on, connection spread under 0.15 and every
connection 0.55–1.45 x the mean, no two cities closer than 107 m; every camp inside its city's cluster and no clusters overlapping;
every hex has a patch beside each of its corner cities and nowhere else, and every camp's hexes are in its cluster;
every edge is a trail; deterministic; every city and camp on dry level land; every patch shows its hex's terrain;
open ocean stays sea; **every link and trail walked at 1 m steps is on dry land at least 24 m from the coast and
above the sea** (42,706 points on the 3-4 player map, 45,642 on 5-6); the world wraps without a seam.

The first attempt (relaxing the CATAN board towards the real map) kept the hex grid but left cities up to 7,000 km
from their real places and pinched territories; it was replaced at the owner's request.

## 2. What each game element looks like

### CATAN

| Game | World |
|---|---|
| Hills / brick | clay banks: red-brown ground, clay pits |
| Forest / lumber | forest: dense conifers and broadleaf trees |
| Pasture / wool | open grassland with grazing herds (hides) |
| Fields / grain | wild grain meadows (gathered seeds) |
| Mountains / ore | rocky outcrops with flint quarries |
| Desert | barren badlands |
| Number token | a carved standing stone on each patch with the number in dots |
| Robber | a prowling cave bear on every patch of its hex |
| Settlement | a **camp**: one hide hut with a fire, in the tribe's colour (one building type) |
| City | the same spot **upgraded** to a larger longhouse with a palisade |
| Road | a trodden trail with marker stones in the tribe's colour |
| Harbour | a canoe landing on the shore |
| Knight / medical Knight | a band of hunters; the medical Knight band carries torches into an afflicted district |

**Resources are physical.** When a hex produces, the goods (logs, clay, hides, grain sheaves, flint) appear
as a pile at the camp that collected them, and stay there until used. When spent they are carried by porters:

* building a trail, camp or village: from the tribe's stores to the construction site;
* development card: to the tribe's elders' fire (its first camp);
* harbour trade: to the canoe landing (or the coast nearest the stores), with the received goods carried back;
* trade between tribes: from one tribe's camp to the other's;
* the robber's theft and Monopoly: from the victim's camp to the taker's; discards on a 7: left to rot (they fade);
* production blocked by infection: no goods appear and the camp is dimmed.

The engine records production per player, not per camp, and hands without locations. The viewer keeps its own
**stash ledger**: it recomputes which camps produced from the roll and the board (the same rules the engine uses,
checked against the engine's per-player totals), and when a tribe spends, it takes goods from the camps nearest the
destination. The ledger is pictures only; if it ever disagrees with a hand, the hand wins and the ledger is
corrected (and the self-test reports it).

### Outbreak

| Game | World |
|---|---|
| Player | a tribe (player colour) |
| Pawn | the tribe's shaman, with a staff and headdress showing the role: Field Surgeon (healer's satchel), Geneticist (bone charms), Courier (runner's sandals), Coordinator (drum), Builder (stone hammer), Sentinel (warding mask), Navigator (star staff) |
| Strain colours | four kinds of evil spirit: Green (forest wraiths), Violet (night shades), Amber (fever sprites), Teal (drowned spirits) |
| Cubes | spirits hovering over the district, one figure per cube |
| Outbreak | the spirits burst out along the spirit routes to the neighbouring districts |
| Treat | the shaman performs a banishing at the district and spirits dissolve |
| Hospital | a stone circle; a village counted as a hospital shows a shrine inside the palisade |
| Quarantine | a ring of warding totems around the district |
| Cure | the tribes learn a rite: a carved stone for that spirit kind is raised at a central sacred site |
| Eradication | that spirit kind no longer appears anywhere |
| Moves | the shaman walks the trail or spirit route (transport links too: every route is on land) |
| Player cards | painted pebbles in the shaman's pouch (shown in the panel) |
| Spread rate / outbreaks | the sky darkens and storms gather as they rise |

## 3. Camera and walking

* **Walk**: a first-person spectator on the ground (WASD, mouse look with the right button, Shift to run), always
  on the terrain.
* **Overview**: a high view of the whole world (M); click a place name to walk from there.
* **Jump**: Tab / Shift+Tab steps through the districts.
* **Shaman control (later)**: on a person's Outbreak turn their shaman walks the legal routes and arriving makes the
  move.

## 4. Steps

| Step | Content | Done when |
|---|---|---|
| W1 Geography (done) | layout + land + tests, cities, camps, resource patches from the game's board, trails, spirit routes, district names, number stones, walking and overview cameras | the 3-4 and 5-6 player worlds can be walked; solver tests pass; screenshots |
| W2 Pieces (done) | camps, villages, trails, robber bear, harbours, shamans, spirits, stone circles, totems drawn from the current game state; spectator watches a game (AI seats) with play / pause / speed | every piece matches the engine state at every step of a full game (self-test) |
| W3 Animations (done) | an animation queue driven by the action history: walking shamans and porters, building, banishing, outbreak bursts, bear moves; time can still be paused, stepped and rewound | animations never change state; skipping them gives the same picture |
| W4 Goods (done) | stash ledger and porters | ledger totals equal every hand at every step of full games |
| W5 Play | the flat viewer's decision panel over the world; a person plays a seat | the self-test plays a human seat in the 3D world |
| W6 Shaman control | walking the shaman as the Outbreak move | |

### W2 as built

`WorldPieces` (in `src/World.Layout`, no Unity) turns the current `CombinedGame` into a list of pieces, each with a key
naming it and its look (`camp v12 P2 dimmed`, `shaman P3 Courier c17`, `spirit c5 Amber 2`):

| Piece | Where | Look (`WorldPiecesView`, built in code) |
|---|---|---|
| Camp (settlement) | its camp site | hide hut with a band and flag in the tribe's colour, a lit fire; **dimmed** with a cold fire while its district has spirits (no gathering) |
| Village (city) | its camp site | longhouse with a ridge in the tribe's colour inside a palisade of stakes, banner, fire; dimmed the same way |
| Trail (road) | along its CATAN edge | marker stones in the tribe's colour beside the footpath |
| Robber | on every patch of its hex | a cave bear |
| Shaman (pawn) | a free spot beside its city, clear of camps and other shamans | robe in the tribe's colour, feathered headdress and staff in the role's colour, the role's mark (satchel, bone charms, sandals, drum, stone hammer, mask, star staff) |
| Spirits (cubes) | a ring hovering over the city, one per cube | glowing wisps in the strain's colour, bobbing and turning |
| Hospital | a free spot beside the city | a circle of standing stones |
| Village counted as a hospital | beside the village | a stone shrine with a golden cap |
| Quarantine | around the city | a ring of eight warding totems |
| Cures | the sacred site beside the start city | a plinth per spirit kind; the carved stone is raised once cured and capped with gold once eradicated |

The sky, sun and ambient light darken as outbreaks and the spread rate rise. Harbours stay the canoes of W1.
`WorldPieces.Check` compares a set of keys with the engine state directly (counts and owners of camps, villages,
trails, bears, shamans, spirits per city and strain, shrines, stone circles, totems, cure stones).

The viewer plays a game between AI seats (pragmatic, opportunistic, altruistic, self-interested, ...) with Play / Pause
(Space), Step (full stop) and six speeds; the panel shows whose turn it is, cures, outbreaks and the last events.
`WorldPiecesView.Sync` keeps one object per key: unchanged keys stay, new keys are built, vanished keys removed.

Not in W2: pieces move instantly (animations are W3); pieces are drawn only in the main copy of the wrapping world, not
in the east and west copies (they are beyond the fog from the island); pieces are too small to see in the overview;
Knight bands and the goods ledger are later steps.

### W3 as built

`WorldAnimation.Plan` (in `src/World.Layout`, no Unity) compares the pieces before and after one action, together with
the Outbreak events of that action, and plans one clip per change:

| Change | Clip |
|---|---|
| A shaman's key changes (it moved city, or its role or spot changed) | **Walk** along the spirit routes: the shortest chain of linked cities from the old city to the new one (flights and hospital hops walk the same way) |
| A piece keeps its key but its spot changes (shamans making room, spirits re-forming the ring) | **Shift** to the new spot |
| New camp, village, trail, bear, stone circle, shrine, totems; a cure stone raised or capped | **Rise** out of the ground |
| A piece removed (a camp replaced by its village, the bear leaving a hex, a hospital moved) | **Sink** into the ground |
| New spirit in a city next to one that broke out with that strain this action | **Burst**: it arcs over from the outbreak city |
| Any other new spirit (infection) | **Descend** from the sky |
| Spirit removed (treated) | **Dissolve** upwards |
| A camp dimmed or restored by spirits | **Swap** (new look at once, no movement) |

Clips last 0.3-2.5 s (a walk 0.3 s + 0.55 s per hop). `WorldPiecesView` keeps every piece's object at its rest pose
(its spot, full size) and only moves it while a clip plays; a removed piece stays as a ghost until its Sink or Dissolve
ends. Every new action first ends the running clips, so an action never starts from a half-played picture. At speeds
above 1 action per second clips are sped up to end within 0.9 of the gap between actions; at 25 actions per second
and faster, and whenever more than one action happens in a frame, the picture jumps to the new state. **N** (Anim
button) switches animations off; **Back** (B) rewinds one action (the session replays the game up to the action
before) and shows it without animation.

Back rewinds exactly to the recorded state. Stepping on afterwards asks the AI again, and the session restarts the AI
seats on a rewind (as in the flat viewer), so the game can continue differently from the first time.

Not in W3: porters and goods (W4); the bear jumps between hexes as Sink + Rise instead of walking; walks cut across
the world's east-west seam as a jump; Knight bands are not drawn.

### W4 as built

`WorldGoods` (in `src/World.Layout`, no Unity) is the stash ledger. It reads only the CATAN event log and keeps its own
copy of camp owners, villages and the robber from the events, so a ledger can be rebuilt from any game's log (Back
does that). Where goods are:

| Event | Goods |
|---|---|
| Starting resources | appear at the tribe's second camp |
| Production (roll) | appear at each camp that produced them: the engine's rule (hexes with the rolled number, not the robber's, camp 1 / village 2) recomputed camp by camp, minus camps that lost the good to spirits |
| Year of Plenty | appear at the elders' fire (the tribe's first camp) |
| Building a camp, village or trail | porters carry the cost from the stashes nearest the site to the site, where it is used |
| Development card | carried to the elders' fire |
| Harbour trade | carried to the tribe's camp on a harbour of the rate used (2:1 of that good, 3:1 any), or for 4:1 to the camp holding most of it; the good received appears there |
| Trade between tribes, theft, Monopoly | carried from the giver's stash nearest the taker to the taker's nearest camp |
| Discard on a 7 | rots where it lies (from the largest pile) |

After every update each tribe's ledger total per resource is compared with its hand; a difference would be corrected
(the hand wins) and counted. `WorldGoodsView` draws each non-empty stash as a mat in the tribe's colour just outside the
camp (south, beyond a village's palisade gate) with one item per good (logs, clay blocks, hides, grain sheaves, flint;
up to 7 per row), plays porters (a short figure in the carrying tribe's colour with the goods on its back), goods
dropping onto a pile and discarded goods shrinking; the left panel lists each camp's stores.

Not in W4: porters walk straight lines (not along trails) and cross the world's east-west seam as a jump; harbour
trades do not show the received goods being carried back (they appear at the landing camp, which is where the trade
happened); a pile shows at most 7 items per good (one extra item on top marks more).

## 5. Checks

* Layout: deterministic; cities at real positions with even links off; connections evenly long with it on; clusters never overlap; each hex patched beside each corner city.
* The world viewer only reads the session; the self-test compares the session's state hash with and without the
  world viewer attached.
* Screenshots of each step under `docs/screenshots/world_*`.
