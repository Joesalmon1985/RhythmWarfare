# Stage 1: shipped networks, measured (selection seed 2026121322)

Raw tables: `stage1_tables.md` (made by `run_stage1.sh`). Values: CATAN and Cradle "ratio" = win share x players
(1.0 = fair share), Outbreak = team win %. ± one standard error; paired differences use the same games and seats.
`nnnv:` = the same network with its advisor-vote features zeroed (votes still decide nothing else).

| Game | Network | Without votes | Best heuristic | Paired (no votes - with) | Deviation from every advisor |
|---|---|---|---|---|---|
| CATAN (mixed, 3-6p, 16,000 games) | 1.97 ± 0.02 | 0.71 ± 0.01 | development 1.25 ± 0.02 | -1.26 ± 0.02 | 28.6% of decisions |
| Outbreak (team, 2-6p, 10,000 games) | 30.7 ± 0.5 | 0.0 ± 0.0 | containment 29.4 ± 0.5 | -30.7 pts ± 0.5 | 0.5% |
| Cradle (mixed, 3-7p, 20,000 games, leaders on) | 2.80 ± 0.02 | 2.84 ± 0.02 | industrial 1.22 ± 0.02 | +0.044 ± 0.017 | 40.9% |

One-line statements:

* **CATAN depends on the votes.** Without them it falls from 1.97 to 0.71, below every heuristic except
  expansionist. With them it beats every style it was never trained against in isolation (vs balanced 2.03,
  vs development 1.67, vs expansionist 2.46) and is fair against copies of itself (0.99 ± 0.03, 74.8 turns, no
  truncated games). It departs from all three advisors on 28.6% of its decisions, so it is more than a vote picker.
* **Outbreak is almost entirely the votes.** Without them the team never wins; with them it is 1.4 points above
  containment (interval -1.9 to -0.8 for containment minus network) and differs from every advisor on 0.5% of
  decisions. In practice it is a learned selector between advisor plans.
* **Cradle does not use the votes.** Zeroing them changes nothing measurable (+0.044, interval +0.016 to +0.071, so
  if anything the votes cost a little). Measured with the new leaders module on, which the network never saw (leader
  actions reach it as the Skip id); it still takes 2.8x its fair share against the heuristics, which also play
  leaders.
* Speed (whole tables, 16 threads, decisions per second of the network seat only): CATAN ~63,000, Outbreak ~14,000,
  Cradle ~46,000.
* **PPO rollout/update split: not measured (cut).** The GPU trainer (side task A) was not started, so the split
  would decide nothing today; the time went to the scenario tools.
