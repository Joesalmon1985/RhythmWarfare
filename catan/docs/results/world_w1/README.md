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

## Checks

| Check | Result |
|---|---|
| `tests/World.Tests` (17): every link and trail walked at 1 m steps is dry land at least 24 m from the coast (48,315 / 52,855 points); the world wraps without a seam; cities exactly at real positions; camps in their city's cluster, clusters never overlap; each hex patched beside each corner city and nowhere else; every edge a trail; deterministic; cities and camps on dry level land; patches show their hex's terrain; open ocean is sea | pass |
| All .NET tests (CATAN 133, Outbreak 59, Combined 30, World 17) | 239 pass |
| Engines | unchanged (no source change in `src/Catan.Engine`, `src/Outbreak.Engine`, `src/Combined.Engine`) |
| Combined viewer self-test with the W1 build (`-game combined -selftest`, seed 4242) | all checks pass |
| `-game world -worldshots`: both boards built (about 3.7 s each), overview, five cities and two long routes (New York–Dublin, Los Angeles–Tokyo across the seam) photographed | `worldshots_result.txt` |

Measured layout: 3-4 players: 105 patches for 19 hexes; 5-6 players: 127 patches for 30 hexes; city clusters
22–29 m across (Berlin and Vienna shrunk because they are close); world 2.9 x 1.1 km at 12 m per degree; trails
between cities median 1,800–2,000 km, longest 11,800–13,500 km (across oceans).

## Not done or not checked in W1

* No game pieces, shamans, spirits or goods yet (W2–W4); no game is played in the 3D viewer.
* Walking, Tab and overview-click were driven only by the screenshot run, not by a person with keyboard and mouse.
* Herd animals are plain boxes; labels in crowded Europe overlap in the overview.
* Walking the world's east-west wrap was checked by the tests and a screenshot on the Los Angeles–Tokyo route, not by
  a person walking across.
