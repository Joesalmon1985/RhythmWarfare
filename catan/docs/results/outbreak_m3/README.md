# Outbreak M3 – validation and balance

Recorded 2026-12-11. See docs/outbreak/BALANCE.md for the analysis.

* `balance_grid.txt`: `bash tools/outbreak_balance.sh` (rules grid, seed 20261212).
* `five_six_players.txt`: 5-6 player starting-hand variants (seed 20261213).
* `policies_rules_v2.txt`: every team under rules version 2, 3,000 games each, fresh seed 20261214.
* `validate_random_10000.txt`: `catan outbreak-validate --games 10000` (rules v2): 0 failures.
* `validate_ai_10000.txt`: `catan outbreak-validate --games 10000 --policies random,balanced,containment,research`: 0 failures.
* Tests: 57 Outbreak tests pass; 133 CATAN tests pass.
