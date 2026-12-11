# CATAN + Outbreak M11 – combined validation and balance

Recorded 2026-12-11; analysis in docs/combined/BALANCE.md, rules in docs/combined/RULES.md (version 2).

* `validate_10000_rules_v2.txt`: `catan combined-validate --games 10000` under the final rules v2: 0 failures.
* `experiments.txt`: `sh tools/combined_balance.sh 2000` (seed 20261211): player counts, one change at a time,
  whole teams of one tendency, mixed tables with the baseline.
* The steps from rules v1 to v2 (3-card cures, surges by player count, disease after the cures) were measured with
  the same command line and seeds 1111, 5150-5151, 20261211-20261212 while choosing; their numbers are in the table in
  BALANCE.md.
* Plain Outbreak unchanged (`catan outbreak-hashes --games 100` identical to docs/results/outbreak_m6).
