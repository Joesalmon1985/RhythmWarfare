# CATAN + Outbreak M10 – combined AI tendencies

Recorded 2026-12-11; analysis in docs/combined/AI.md.

* `tournament.txt`: `catan combined-batch --games 8000 --players 3-6 --pool altruistic,self-interested,pragmatic,opportunistic,balanced+containment --seed 1010`,
  first with rules v1, then with `--set OutbreakSet=CureCards=3`.
* Plain CATAN unchanged by the AI hooks: `catan hashes --games 25` is byte-identical to docs/results/m0_baseline/hashes_25.txt;
  plain Outbreak unchanged: `catan outbreak-hashes --games 100` is byte-identical to docs/results/outbreak_m6.
