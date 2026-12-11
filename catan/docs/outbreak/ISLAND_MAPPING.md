# Outbreak on the CATAN island – district mapping (milestone M7)

The combined game plays Outbreak's 48-city network on the CATAN island. Each city owns a **district**: one or two
CATAN building vertices. The CATAN geometry is fixed per board size (only terrain and numbers are random), so the
mapping is fixed per board size and produced once by an optimiser:

```
dotnet run --project tools/IslandMapper -c Release
```

Run it from the repository root. It needs about 2.5–3 minutes on a 16-thread machine (measured: 164 s and
145 s wall clock for two consecutive runs, build included). It is deterministic: two runs produced byte-identical
`mapping_*.json` and SVG files; only the timing figures in `candidates_report.txt` change. Optional flags:
`--iters N` (annealing steps per restart, default 2 500 000), `--restarts N` (default 6), `--t0`, `--t1`
(start and end temperature, defaults 6 and 0.02).

Outputs (all in `outbreak/island/`):

| File | Content |
|---|---|
| `mapping_extended.json`, `mapping_base.json` | The selected layouts (schema below) |
| `candidates_report.txt` | Comparison table of all candidates and the written justification |
| `candidate_<board>_<n>.svg` | Diagram of each candidate (n = 1..6) |
| `selected_extended.svg`, `selected_base.svg` | Diagram of the selected layouts |

## 1. Board facts (measured by the tool from `Catan.Core.BoardTopology`)

| Board | Hexes | Vertices | CATAN edges | Coastal vertices | Districts |
|---|---|---|---|---|---|
| extended (5–6 players) | 30 | 80 | 109 | 38 | 32 of two vertices + 16 of one |
| base (3–4 players) | 19 | 54 | 72 | 30 | 6 of two vertices + 42 of one |

A two-vertex district always uses two vertices joined by a CATAN edge.

**Terms.** Two districts are *adjacent* if a CATAN edge joins one of their vertices. A **blocked connection** is an
adjacent pair whose cities are not linked in the network. A **transport connection** is a network link whose
districts are not adjacent. The medical graph (where disease spreads and players move) is unchanged: exactly the
97 network links, made of the adjacent linked pairs plus the transport connections.

**A structural fact that sets the limits.** The CATAN vertex graph has no triangles and no 4-cycles (its
shortest cycle is a hexagon). So two districts can never share more than one CATAN edge, and every CATAN edge that
is not inside a two-vertex district joins a different adjacent pair. That gives a fixed number of adjacent pairs,
whatever the layout: 109 − 32 = **77** on the extended board and 72 − 6 = **66** on the base board. Each of them
is either a realised link or a blocked pair, so:

* extended: transport connections = 97 − 77 + blocked = **20 + blocked**
* base: transport connections = 97 − 66 + blocked = **31 + blocked**

The tool checks this identity for every candidate. **At least 20 (extended) and 31 (base) transport
connections are unavoidable** even with zero blocked pairs. Minimising transport connections and minimising
blocked pairs are the same goal.

## 2. Method (`tools/IslandMapper`)

1. **Projection.** Each city gets a target position on the board from its real latitude and longitude, with north
   at the top: smaller board y, which is hex row 0 and the top of the SVG diagrams. Three projections are used:
   *Equirect* (longitude and latitude scaled linearly into the board's bounding box), *Rank* (the city's rank by
   longitude and by latitude, which spreads the crowded Europe / Middle East cluster and closes the oceans) and
   *Blend* (the average of the two).
2. **Start layout.** A random greedy matching picks the two-vertex districts. It takes edges with both ends inland
   first, so the leftover one-vertex districts lean towards the coast. Cities are then assigned to districts by
   the Hungarian algorithm, minimising squared distance to their targets.
3. **Simulated annealing** over two moves that always keep the hard constraints (district sizes, paired vertices
   adjacent, bijection): (a) swap the districts of two cities, chosen locally (through a neighbouring vertex) or
   globally; (b) move one vertex of a two-vertex district onto an adjacent one-vertex district (`{u,v} + {w}` →
   `{u} + {v,w}`, or the other way round for the two cities). The objective is minimised:

   `wT·transport + wL·transport length + wX·crossings + wB·blocked + wR·(region components − 4)
    + wG·Σ(squared distance to target) + wO·Σ(max(0, distance − 2.5))² + wS·inland one-vertex districts
    + wE·CATAN edges between regions`

   The transport length is the straight line between district centres, in board units where a hex edge is 1.
   Crossings are counted between the straight chords of transport connections that share no city. Weightings
   (`T L X B R G O S E`): *balanced* 8 1 1.5 3 40 0.5 4 1 0.4; *topology-heavy* 12 1 2.5 3 40 0.15 1.5 1 0.4;
   *geography-heavy* 8 1 1.5 3 40 1.5 8 1 0.4; *clarity-heavy* 8 2 4 3 40 0.5 4 1 1.2.
   Schedule: 2.5 M steps with geometric cooling from 6 to 0.02. Then a deterministic local descent over every swap
   and vertex move, repeated until no single move improves the result. Six independent restarts per candidate, each
   with its own seed `Rng.Mix(seed, restart)`, run in parallel. The best restart is kept.
4. **Six candidates per board size:** (1) Equirect / balanced, (2) Rank / balanced, (3) Blend / balanced,
   (4) Blend / topology-heavy, (5) Blend / geography-heavy, (6) Blend / clarity-heavy, each with a different seed.
5. **Selection.** Each candidate is scored on a common yardstick, `Evaluator.SelectionScore`. The score does not
   depend on the candidate's own projection or weights:
   10·transport + 1·length + 1.5·crossings + 3·blocked + 40·(region components − 4) + 150·(2 − EW − NS)
   + 100·(1 − worst city) (+ 1 per inland one-vertex district on the extended board).
   **EW and NS** are projection-free geography measures: the fraction of city pairs whose east–west (north–south)
   order on the island matches the real world. **Worst city** is the lowest share, for any single city, of its
   east–west and north–south relations to the other 47 cities that match the real world.
   Only candidates with every region contiguous and the regions in the right places can be selected. "Right places"
   means: the Americas centroid west of Europe and Africa, Asia-Pacific east of both, and Europe north of Africa.
   The lowest score wins.
6. **Validation (the tool stops with an error if any check fails).** For every candidate:
   * every vertex is in exactly one district
   * district sizes are 32+16 / 6+42
   * paired vertices are joined by a CATAN edge
   * there are 48 districts for 48 cities
   * transport and blocked lists match an independent recomputation
   * adjacent linked pairs + transport = exactly the 97 links (as a set)
   * the transport identity in section 1 holds

   Each written `mapping_*.json` is read back and checked on its own terms:
   * districts are in city order
   * names and region numbers equal the network's
   * the vertices form a partition, with the right sizes and adjacent pairs
   * the blocked list = adjacent unlinked pairs
   * the transport list = links between non-adjacent districts
   * the medical graph = the 97 links

## 3. Candidate comparison (from `outbreak/island/candidates_report.txt`)

Columns:

* **T**: transport connections.
* **Len, Mean, Max**: their straight-line length (total, per connection, longest).
* **X**: crossings between transport connections.
* **B**: blocked pairs.
* **Adj**: adjacent district pairs.
* **Topo**: share of the 97 links realised as physical adjacency.
* **Comp**: connected components per region, Green/Violet/Amber/Teal (1 = contiguous).
* **Place**: region placement check.
* **EW, NS**: order agreement.
* **Disp, MaxDisp**: mean and largest distance from the candidate's own projected target.
* **Worst city**: see section 2, step 5.
* **SCoast**: one-vertex districts on the coast.
* **RBnd**: CATAN edges between regions.
* **Sel**: selection score.
* **Obj**: the candidate's own objective.

Extended board:

```
#  Proj     Weights            T    Len  Mean   Max   X   B Adj   Topo Comp     Place    EW    NS  Disp MaxDisp            Worst city         SCoast RBnd    Sel    Obj
1  Equirect balanced          34  119.8  3.52  7.26  18  14  77 64.9 % 1/1/1/1  ok     0.91  0.93  1.61 3.08 Nairobi       0.83 New York       12/16   18  573.5  550.1
2  Rank     balanced          33  122.3  3.70  6.95  20  13  77 66.0 % 1/1/1/1  ok     0.93  0.90  1.22 2.73 Bangkok       0.84 Bangkok        12/16   17  566.8  511.2
3  Blend    balanced          34  115.8  3.41  7.26  20  14  77 64.9 % 1/1/1/1  ok     0.91  0.92  1.26 2.88 Nairobi       0.84 New York       12/16   19  573.1  518.6
4  Blend    topology-heavy    33  114.3  3.47  7.50  18  13  77 66.0 % 1/1/1/1  ok     0.92  0.90  1.45 3.10 Karachi       0.80 Bangkok        10/16   20  563.9  627.8
5  Blend    geography-heavy   34  125.2  3.68  7.26  17  14  77 64.9 % 1/1/1/1  ok     0.92  0.93  1.20 2.64 New York      0.86 New York       11/16   17  573.8  605.4
6  Blend    clarity-heavy     35  121.5  3.47  7.26  11  15  77 63.9 % 1/1/1/1  ok     0.91  0.92  1.28 3.21 Dublin        0.77 Dublin         10/16   20  588.6  693.8
```

Base board:

```
#  Proj     Weights            T    Len  Mean   Max   X   B Adj   Topo Comp     Place    EW    NS  Disp MaxDisp            Worst city         SCoast RBnd    Sel    Obj
1  Equirect balanced          42  112.8  2.68  7.55  28  11  66 56.7 % 1/1/1/1  ok     0.95  0.88  1.45 2.77 Nairobi       0.81 Bangkok        24/42   15  652.4  607.7
2  Rank     balanced          40  112.4  2.81  5.29  29   9  66 58.8 % 1/1/1/1  ok     0.91  0.93  1.02 2.58 New York      0.80 New York       23/42   16  626.0  562.0
3  Blend    balanced          42  114.4  2.72  7.00  23  11  66 56.7 % 1/1/1/1  ok     0.94  0.91  1.07 3.03 Dublin        0.73 Dublin         23/42   17  651.1  580.9
4  Blend    topology-heavy    41  108.0  2.63  6.08  29  10  66 57.7 % 1/1/1/1  ok     0.92  0.94  1.14 2.12 Sydney        0.83 Kyiv           22/42   14  629.5  739.4
5  Blend    geography-heavy   42  115.7  2.75  6.24  26  11  66 56.7 % 1/1/1/1  ok     0.94  0.93  1.10 2.18 Dublin        0.83 Dublin         23/42   16  644.2  652.6
6  Blend    clarity-heavy     43  115.7  2.69  6.93  12  12  66 55.7 % 1/1/1/1  ok     0.91  0.91  1.24 2.48 Vancouver     0.80 Vancouver      26/42   15  646.5  738.5
```

All 12 candidates have every region contiguous (one component each) and pass the placement check.

## 4. Selected layouts

**Extended board: candidate #4 (Blend projection, topology-heavy weights, seed 41).** Lowest selection score
(563.9). It is tied for the fewest transport connections (33) and the fewest blocked pairs (13) with #2. Its total
transport length is the lowest (114.3). Its geography is in line with the others (EW 0.92, NS 0.90, worst city
Bangkok 0.80). Candidate #2 is a close second (566.8): longer transport (122.3) and 2 more crossings.

| Metric | Value |
|---|---|
| Links realised as physical adjacency | 64 / 97 (66.0 %) |
| Transport connections | 33: total length 114.3, mean 3.47, max 7.50 board units |
| Crossings between transport connections | 18 |
| Adjacent district pairs / blocked | 77 / 13 |
| Region components G/V/A/T | 1/1/1/1 |
| Region centroids (x, y; north = −y) | Americas (−3.21, 0.23), Europe (0.22, −3.21), Africa+ME (0.36, 2.33), Asia-Pacific (3.79, 0.15) |
| EW / NS order agreement, worst city | 0.918 / 0.899, Bangkok 0.80 |
| One-vertex districts on the coast | 10 / 16 |
| CATAN edges between regions | 20 |

**Base board: candidate #2 (Rank projection, balanced weights, seed 1023).** Lowest selection score (626.0). It has
the fewest transport connections (40, against 41–43 for the others), the fewest blocked pairs (9) and the highest
topology preservation (58.8 %). Its geography is good: NS 0.93, and the lowest mean distance from its projection
(1.02). The price is visual: 29 transport crossings, the highest along with #4. Candidate #6 (clarity-heavy) has
only 12 crossings but needs 3 more transport connections.

| Metric | Value |
|---|---|
| Links realised as physical adjacency | 57 / 97 (58.8 %) |
| Transport connections | 40: total length 112.4, mean 2.81, max 5.29 board units |
| Crossings between transport connections | 29 |
| Adjacent district pairs / blocked | 66 / 9 |
| Region components G/V/A/T | 1/1/1/1 |
| Region centroids (x, y; north = −y) | Americas (−2.74, 1.21), Europe (−0.07, −2.96), Africa+ME (0.04, 1.10), Asia-Pacific (2.81, 1.08) |
| EW / NS order agreement, worst city | 0.912 / 0.931, New York 0.80 |
| One-vertex districts on the coast | 23 / 42 |
| CATAN edges between regions | 16 |

On both boards the Americas are in the west, Europe in the north-centre, Africa and the Middle East in the
south-centre and Asia-Pacific in the east (see `selected_*.svg`).

## 5. Diagrams

Each SVG shows:

* the hexes on a sea background
* every vertex coloured by its city's region
* a thick region-coloured bar joining the two vertices of a two-vertex district
* the city name beside each district
* realised links: solid dark CATAN edges
* blocked pairs: a thin dashed CATAN edge with a short red bar across it
* transport connections: dashed blue curves between district centres

A side panel holds the legend, the metrics and the full list of transport connections. The diagrams were checked
by eye in a browser: at native size the city names are readable and the four regions are distinct blocks.

## 6. JSON schema

```json
{"board": "extended", "vertexCount": 80, "hexCount": 30, "edgeCount": 109, "generator": "...",
 "regions": ["Green", "Violet", "Amber", "Teal"],
 "districts": [{"city": 0, "name": "Vancouver", "region": 0, "vertices": [16, 17]}, ... 48 entries in city order],
 "transport": [[cityA, cityB], ...], "blocked": [[cityA, cityB], ...],
 "metrics": {"realisedLinks": 64, "transportConnections": 33, "blockedPairs": 13, "transportCrossings": 18, ...}}
```

Vertex numbers are `BoardTopology.Get(extended)` vertex indices. City indices are `Network.World` indices. Pairs in
`transport` and `blocked` are written with the lower city index first.

## 7. Limitations (honest)

* **Many links must be transport connections.** At least 20 (extended) and 31 (base) are forced by the geometry
  (section 1). The selected layouts have 33 and 40, i.e. 13 and 9 above that floor, one for each blocked pair.
  Getting closer would mean adjacent districts whose cities are linked almost everywhere. The 4-region structure
  makes that hard: the CATAN edges between regions (20 and 16 here) have to be covered by the 17 cross-region
  links, which seldom sit next to each other geographically.
* **Long-haul links.** 10 of the 18 links of 4000 km or more are transport connections in each selected layout.
  Vancouver–Tokyo and Los Angeles–Tokyo cross the Pacific. A flat island with the Americas in the west and
  Asia-Pacific in the east cannot make them adjacent, so they become the longest transport chords and cross most
  other ones. On the extended board the other long-haul transport links are New York–São Paulo, New York–Dakar,
  São Paulo–Johannesburg, Johannesburg–Cairo, Johannesburg–Dubai, Delhi–Singapore, Singapore–Tokyo and
  Tokyo–Sydney. On the base board they are New York–São Paulo, New York–Dublin, New York–Amsterdam,
  Johannesburg–Cairo, Johannesburg–Dubai, Delhi–Singapore, Singapore–Tokyo and Tokyo–Sydney. The hubs (New York 7
  links, Istanbul and Cairo 7) cannot be adjacent to all their neighbours: a one-vertex district touches at most 3
  others, a two-vertex district at most 4.
* **Most transport connections are short, within one region.** That is 27 of 33 (extended) and 33 of 40 (base).
  The base board has only 6 two-vertex districts, so most cities touch at most 3 neighbours on the island.
* **Crossings are counted on straight chords.** The diagrams draw slightly bowed curves, so a drawn crossing can
  differ from the count. Crossings stay high on the base board (29), the price of selecting by transport count
  first.
* **The search is a heuristic.** Candidates with the same weights but different seeds end 1–3 transport
  connections apart. The results are local optima: annealing plus exhaustive single-move descent, with no proof of
  optimality. In development runs with an earlier version of the objective, 4–6 M steps per restart did not
  clearly beat 2–3 M, so the default keeps the run under about 3 minutes.
* **Geography is approximate.** The worst single city still has only 80 % of its compass relations right
  (Bangkok on the extended board, New York on the base board, both pulled by their many links). The region
  placement check uses centroids only.
* **Visual clarity is measured only indirectly**, through one-vertex districts on the coast, CATAN edges between
  regions, and crossings. The rules (docs/outbreak/RULES.md) do not yet say how transport connections are shown on
  the physical board.
