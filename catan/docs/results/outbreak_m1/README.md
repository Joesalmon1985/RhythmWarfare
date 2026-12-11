# Outbreak M1 – rules engine validation

Recorded 2026-12-11 on the build machine.

* `validate_10000.txt`: `catan outbreak-validate --games 10000` (seed 20261211). Player counts 2–6 and surges 4/5/6
  cycle; uniform and eager random players alternate; a third of games use the validation-only endurance limits.
  Result: 0 failures in 552,654 invariant checks and 104,525 illegal-action probes; all 10,000 games replayed to the
  same final state.
* Unit tests: 44 Outbreak tests pass (`dotnet test tests/Outbreak.Tests`); the 133 CATAN tests still pass.

These are correctness results only. Random players lose almost every game, so the win/loss counts say nothing
about difficulty. See `docs/outbreak/RULES_CHECKLIST.md` for what each rule is checked by and the known gaps.
