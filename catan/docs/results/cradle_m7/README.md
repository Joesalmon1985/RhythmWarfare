# Cradle M7 – parity, documentation and regression check (2026-12-11)

* `dotnet test Catan.slnx -c Release` → [tests.txt](tests.txt): Cradle 54, Outbreak 59, CATAN 133, Combined 30,
  World 23 – all pass (the existing suites have the same counts as at M0).
* [determinism_and_catalogue.txt](determinism_and_catalogue.txt): the CATAN, Outbreak and combined determinism lists
  are byte-identical to their recorded baselines (their engines were not changed); the Cradle list equals the
  Unity self-test's; the catalogue has 0 problems.
* Documentation: `docs/cradle/` – DESIGN, RULES, RULES_CHECKLIST, CATALOGUE (+ catalogue.json), AI, BALANCE,
  NETWORK, PARITY, RESULTS; `docs/USAGE.md` §6c.
