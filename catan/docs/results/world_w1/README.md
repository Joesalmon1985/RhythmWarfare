# W1 – geography of the 3D world (11 Dec 2026)

Design: `docs/world/WORLD_DESIGN.md`, section 1. Viewer: `CatanVsAI.exe -game world`.

## What changed during W1

The first layout relaxed the CATAN hex board towards the real map. It kept every hex a proper territory, but cities
ended up to 7,000 km from their real places. The owner asked for the opposite direction: **cities first, CATAN
overlaid**. `hexes_as_city_rings_base.png` shows why a hex cannot be one place on the true map: its six corner
cities are often thousands of km apart (median spread about 6,000 km on the 3-4 player board). Owner decisions:
each hex appears as a **local patch** beside each of its corner cities; the land is **generated** (no downloaded
coastlines).

Then (same day) the owner asked for no bridges or flights between connected cities: every route walkable. Every
Outbreak link and CATAN trail between districts now runs over a land corridor (narrow land bridges across oceans),
spirit routes are paths on the ground instead of arcs in the sky, canoe-route markers are gone, and the world wraps
east-west so Pacific links are walked across the Pacific.

Then the owner asked for no thin strips of land: long routes now cross broad desert (dunes, at least 48 m wide),
and sea channels narrower than 80 m and enclosed seas smaller than 300 x 300 m are filled with desert.

Then the owner asked to make the last three big inland seas desert and to move distant cities closer: every enclosed
sea is now desert (one continent), and distant connected cities are pulled together (longest link 88° → 33°, world
3,741 → 2,101 m round) while regions keep their shape, no link gets longer, and linked cities keep their compass order.

Finally the owner dropped real geography and asked for links as similar in length as possible: the network is now laid
out so every connection (Outbreak link or CATAN trail between districts) is 0.6–1.3 x the mean length (spread 0.89 →
0.13); the land is one island about 1.2 x 1.3 km.

## Checks

| Check | Result |
|---|---|
| `tests/World.Tests` (18): every link and trail walked at 1 m steps is dry land at least 24 m from the coast (42,706 / 45,642 points); the world wraps without a seam; cities exactly at real positions with even links off; with it on, connection spread under 0.15, every connection 0.55–1.45 x the mean, cities at least 107 m apart; camps in their city's cluster, clusters never overlap; each hex patched beside each corner city and nowhere else; every edge a trail; deterministic; cities and camps on dry level land; patches show their hex's terrain; open ocean is sea | pass |
| All .NET tests (CATAN 133, Outbreak 59, Combined 30, World 18) | 240 pass |
| Engines | unchanged (no source change in `src/Catan.Engine`, `src/Outbreak.Engine`, `src/Combined.Engine`) |
| Combined viewer self-test with the W1 build (`-game combined -selftest`, seed 4242) | all checks pass |
| `-game world -worldshots`: both boards built (about 3.3 s each), overview, five cities and two long routes (New York–Dublin, Los Angeles–Tokyo across the seam) photographed | `worldshots_result.txt` |

Measured layout: 3-4 players: 105 patches for 19 hexes; 5-6 players: 127 patches for 30 hexes; city clusters
22–29 m across; island about 1.2 x 1.3 km, world 1,790 / 1,909 m round; trails between cities median about 260 m,
longest 324–339 m.

## Not done or not checked in W1

* No game pieces, shamans, spirits or goods yet (W2–W4); no game is played in the 3D viewer.
* Walking, Tab and overview-click were driven only by the screenshot run, not by a person with keyboard and mouse.
* Herd animals are plain boxes; some city labels overlap in the overview.
* Real geography is not kept: region names remain but say nothing about where a city is; wild ground still follows
  each city's projected latitude, which gives horizontal bands.
* Walking the world's east-west wrap was checked by the tests and a screenshot on the Los Angeles–Tokyo route, not by
  a person walking across.
