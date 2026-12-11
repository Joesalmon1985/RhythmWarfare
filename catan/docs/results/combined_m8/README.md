# CATAN + Outbreak M8-M9 – integration and interactions

Recorded 2026-12-11. Rules: docs/combined/RULES.md.

* `validate_10000.txt`: `catan combined-validate --games 10000` — 3-6 players, 4-6 surges, seats from
  random and three CATAN+Outbreak heuristic pairs, both victory timings, endurance Outbreak limits in a third of
  games, one interaction switched off in a fifth. CATAN, Outbreak and combined invariants after every action
  (4.66 million checks), illegal-action probes every 5 actions, exact replay of every game: 0 failures.
* Tests: 15 combined rules tests (tests/Combined.Tests), 59 Outbreak, 133 CATAN; all pass.
* CATAN not regressed: `catan hashes --games 25` (100 AI games, 3-6 players) is byte-identical to the M0 baseline tag `catan-baseline-m0`.
