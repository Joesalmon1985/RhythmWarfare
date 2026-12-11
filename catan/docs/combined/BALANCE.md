# CATAN + Outbreak – validation and balance (M11)

Recorded 2026-12-11. Raw output: `docs/results/combined_m11/` (`experiments.txt` from `tools/combined_balance.sh`,
2,000 games per cell unless stated; seats drawn from the four tendency AIs of `docs/combined/AI.md`).

## Integrity

`catan combined-validate --games 10000` (final rules v2): 3-6 players; seats from random play, two CATAN+Outbreak
heuristic pairs, the four tendencies and a variant; surges 4/5/6 or by player count; 3- and 4-card cures; with and
without disease after the cures; both victory timings; each interaction switched off in turn; endurance settings that
keep 10 VP waiting at the gate. CATAN, Outbreak and combined invariants after every action (7.27 million checks),
1.45 million illegal-action probe rounds, every game replayed exactly: **0 failures**
(`validate_10000_rules_v2.txt`). Outcomes in that mix: 3,213 winners, 5,902 collective defeats, 885 truncated (the
deliberately endless settings); 1,001 games had a player at 10+ VP held back by the gate; 13,188 medical Knights.

## Why the rules changed (version 1 → 2)

Rules v1 (Outbreak's 4-card cures, 5 surges, nothing after the cures):

* 4 players: winner **20%**, collective defeat 80%; 3/4/5/6 players: 49/20/8/2% winners. The Outbreak half
  decided almost every game; the highest CATAN score averaged 4.6 VP.
* The interactions barely mattered: once the last cure was found (about CATAN turn 18-23) the disease stopped, and
  the remaining ~50 turns were plain CATAN. Switching off production blocking, city hospitals or the medical Knight
  changed the winner rate by less than one point; medical Knights averaged 0.1 per game.

Steps (4 players unless stated):

| Change | Winner | Notes |
|---|---|---|
| v1 | 20.1% | |
| 3-card cures | 68.7% | deck defeats 2%; all four cures in 69% of games |
| 3-card cures, 3/4/5/6 players with 5 surges | 83/69/53/33% | player count matters a lot |
| + surges by player count (6/5/4/4) | 74/69/72/49% | |
| + disease after the cures | 60/51/60/38% | interactions start to matter (below) |
| + 6 players with 3 surges (**rules v2**) | **60/51/60/62%** | |

## Rules v2 – results

By player count (A): winner 59.6 / 51.1 / 60.5 / 61.9% for 3 / 4 / 5 / 6 players; games last 43-56 CATAN turns;
winning games find the last cure around turn 15-19 and end around turn 68-81.

One change at a time, 4 players (B; v2 = 51.1% winner, 2,000 games, ±1.1 points):

| Change | Winner | What else moved |
|---|---|---|
| no disease after the cures (v1 ending) | 68.7% | resources lost to infection 9 instead of 40; medical Knights 0.1 per game instead of 1.5 |
| infection does not block production | 56.3% | games 8 turns shorter: blocked production slows the CATAN race |
| CATAN cities are not hospitals | 52.4% | resources lost to infection 53 instead of 40 |
| no medical Knight | 49.7% | |
| 3 or 2 cures needed to win; victory also after own Outbreak turn | 51.1% (identical games) | see below |
| 1 player card a turn | 79.0% | |
| 4 / 6 surges | 75.0% / 30.4% | surges are the difficulty dial |
| 4-card cures | 9.4% | |

Whole teams of one tendency (C, 4 players): altruistic 52.3%, self-interested 49.1%, pragmatic 52.8%, opportunistic
52.3%, baseline heuristics side by side 56.4%.

Mixed tables (D, 8,000 games, 3-6 players, share of wins against the fair share, s.e. ≈ 0.03x):
opportunistic **1.11x**, self-interested **1.09x**, altruistic 0.94x, pragmatic 0.94x, baseline 0.91x.

Turn order: the first player wins slightly more often (4 players 27.0% of decided games against 25% fair; 6 players
20.4% against 16.7%), as in CATAN.

## Findings

* **The game now has a social dilemma, measured.** At a mixed table the self-interested and opportunistic AIs win
  about 10% more than their share and the cooperative ones about 6% less; but a table of self-interested players
  loses to the disease more often (50.9% collective defeat against 47.3-47.8% for the other tendencies). This needed
  disease after the cures: in v1 the tendencies made no measurable difference.
* **Interactions with an effect:** production blocking (−5 points of winners, +8 turns), the medical Knight
  (+1.4 points, within two standard errors), cities as hospitals (fewer resources lost; winner rate within noise).
* **The victory gate is almost never binding with these AIs.** Requiring 2, 3 or 4 cures, or the alternative
  timing, gave identical games: the last cure is found around turn 18 and nobody reaches 10 VP before turn ~60.
  Validation shows the gate works (1,001 games with a player held at 10+ VP under endurance settings), but in normal
  play it is a rule a player could only meet by racing CATAN while neglecting the disease, which the AIs never do.
  An opportunist's "hold back the last cure" consequently almost never triggers.
* **The baseline team (two heuristics unaware of each other) survives the disease best (56.4%).** The tendencies'
  extra weight on clearing districts with buildings costs a little team safety; it is a trade-off, not a strict
  improvement.
* Limits: all numbers are from heuristic AIs, not people; 2,000-game cells have ±1.1 points of noise.
