# Outbreak – validation and balance (M3)

All numbers are measured with the heuristic AI teams (docs/outbreak/AI.md). They show how hard the game is for these
players, not for people; good human teams will usually do better. Raw outputs are in `docs/results/outbreak_m3/`.

## Integrity validation (rules version 2)

| Run | Games | Checks | Failures |
|---|---|---|---|
| `outbreak-validate --games 10000` (uniform and eager random players, a third with endurance limits) | 10,000 | invariants after every action, illegal probes, replay of every game | 0 |
| `outbreak-validate --games 10000 --policies random,balanced,containment,research` (2-6 players, 4-6 surges) | 10,000 | 1,044,815 invariant checks, 202,909 illegal-action probes, 10,000 replays | 0 |

No crashes, deadlocks, refused AI actions or truncated games.

## Why the rules changed (version 1 → version 2)

Version 1 (5-card cures, track 2,2,3,3,3,4,4) was too hard to be interesting: at 5 surges the balanced team won 4-6%
and the containment team 6-8% (2-4 players); with 4 players, 0-1.5%. Diagnosis (M2): a full set of 5 cards of one
colour appeared in under one hand per game, because shares need both players in the card's city. Changing AI weights
moved results by less than the noise; the cure size moved them a lot.

Grid (`tools/outbreak_balance.sh`, `balance_grid.txt`): 1,000 games per cell, 2-4 players cycling, seed 20261212.

| Team | Cure | Track | 4 surges | 5 surges | 6 surges |
|---|---|---|---|---|---|
| balanced | 5 | 2,2,3,3,3,4,4 (v1) | 16.0% | 4.1% | 1.5% |
| balanced | 5 | 2,2,2,3,3,4,4 | 18.7% | 6.1% | 2.8% |
| balanced | 4 | 2,2,3,3,3,4,4 | 58.9% | 33.5% | 19.0% |
| balanced | **4** | **2,2,2,3,3,4,4 (v2)** | **64.9%** | **41.4%** | **25.0%** |
| containment | 5 | v1 | 14.3% | 6.2% | 2.6% |
| containment | **4** | **v2** | **65.9%** | **47.8%** | **28.8%** |

**Chosen (version 2): 4-card cures, track 2,2,2,3,3,4,4, 5 surges standard.** It gives a clear difficulty ladder
(introductory / standard / heroic ≈ 65% / 41-48% / 25-29% for these AIs), keeps defeat common (outbreaks remain the
main cause), and keeps 5-card cures available as a setting (`--set CureCards=5`) for a harder game.

## Version 2, fresh seeds (`policies_rules_v2.txt`, 3,000 games per team, seed 20261214, 5 surges)

| Team | Win | 2 players | 3 players | 4 players | Cures | Outbreaks | Main defeat |
|---|---|---|---|---|---|---|---|
| containment | 47.1% | | | | | | outbreaks 30% |
| balanced | 40.1% | 59.1% | 39.9% | 21.2% | 2.89 | 5.91 | outbreaks 44% |
| mixed (seats drawn from the three) | 36.4% | | | | | | outbreaks 46% |
| research | 21.6% | | | | | | outbreaks 56% |
| random | 0.0% | | | | 0 | | outbreaks 55% |

(Blank cells: see the raw file for every breakdown.) The containment style is the strongest of the three; the
research style under-treats and loses to outbreaks. All three beat random play by a wide margin.

**Player count.** More players is harder for these AIs (each player gets fewer turns, cards spread over more hands):
59% → 40% → 21% for 2 → 3 → 4 players, balanced team. 5-6 players (adaptation, `five_six_players.txt`): 11% and 4.4%
with a starting hand of 2; a starting hand of 3 changed little (13.4%, 4.7%), so 2 is kept. For 5-6 players, 4 surges is
the comparable difficulty.

**Roles.** Win rate of games that include each role (balanced team, all player counts pooled): Sentinel 42.8%,
Geneticist 40.3%, Field Surgeon 36.4%, Navigator 35.1%, Courier 34.5%, Coordinator 31.6%, Builder 30.1%. These are
confounded by player count (2-player games include fewer roles and win more) and by how well this AI uses each role;
they are not a clean measure of role strength.

## Known limits

* The heuristic AIs are the only measuring instrument; a stronger AI (or people) would shift every number.
* 4-player and larger games are noticeably harder than 2-player games for these AIs.
