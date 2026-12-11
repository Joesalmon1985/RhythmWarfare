# Cradle M2 – rules engine (2026-12-11)

| Check | Command | Result |
|---|---|---|
| Unit tests | `dotnet test tests/Cradle.Tests -c Release` | 39 pass (catalogue 10, drafting/building 14, effects 11, validation 4) |
| Random-play integrity | `catan cradle-validate --games 10000 --threads 16` | 10,000 games (2-7 players, sides A/B/random, uniform and eager random players), 822,011 invariant checks, 266,710 illegal-probe rounds, every game replayed to the same state hash, **0 failures** ([validate_random_10000.txt](validate_random_10000.txt)) |

Coverage in that run shows every rule path was reached: 26,210 chain builds, 191,243 builds with purchases from
neighbours, 2,394 free-ability builds, 6,116 discard-pile builds, 5,850 last-card plays, 1,241 copied guilds, 5,206
science wildcards, 14,193 completed monuments, 12 shared wins. Random players are not strategies; AI-played
validation follows at M4.
