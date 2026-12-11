# Outbreak M2 – heuristic AI and laboratory

Recorded 2026-12-11 (rules version 1).

* `validate_ai_2000.txt`: `catan outbreak-validate --games 2000 --policies random,balanced,containment,research`
  (seats drawn from the four policies, 2-6 players, 4-6 surges): 0 failures in 206,173 invariant checks and 40,055
  illegal-action probes; every game replayed to the same final state.
* `bench.txt`: `catan outbreak-bench --games 100` (one thread, 4 players).
* `policies_rules_v1.txt`: 1,000 games per team, 2-4 players, seed 20261211.
* Tests: 56 Outbreak tests (12 of them on the AIs and hidden information).

Win rates under rules version 1 are low (0.7-5.9%); see docs/outbreak/AI.md. Balancing is M3.
