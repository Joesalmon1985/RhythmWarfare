# Cradle M4 – validation and balance (2026-12-11)

| Check | Command | Result |
|---|---|---|
| Random-play integrity, 10,000 games, 2–7 players | `catan cradle-validate --games 10000 --threads 16` | 0 failures; 822k invariant checks, 267k illegal-move probe rounds, every replay re-simulated ([validate_random_10000.txt](validate_random_10000.txt)) |
| AI-played integrity, 10,000 games, 2–7 players, seats drawn from all 7 players | `catan cradle-validate --games 10000 --threads 16 --policies random,balanced,industrial,scientific,militaristic,civilian,monument` | 0 failures; 823,651 invariant checks, 267,534 probe rounds, 10,000 replays verified ([validate_ai_10000.txt](validate_ai_10000.txt)) |
| Unit tests | `dotnet test tests/Cradle.Tests -c Release` | 47 pass |

Invariants checked after every action: card conservation (21 per seat), guild count, coins never negative, no
duplicate names, colour/shield/stage counters consistent, conflict tokens per era, hand sizes per round, prices,
game-over consistency (winners, neutral never wins). Probes try illegal actions (unowned cards, unaffordable
payments, duplicates, wrong phase) and require rejection with the state unchanged.

Coverage in the AI run: 614,670 builds (195,205 with purchases from neighbours, 90,222 by chain, 2,159 with the
free-build ability, 7,862 from the discard pile), 79,889 monument stages (17,466 monuments completed), 158,993
sells, 5,756 last-card plays, 2,376 copied guilds, 4,610 science wildcards, 13,611 science sets, 120,364 conflict
wins, 39,250 ties, 10 shared wins.

Balance notes and the one tuning step (two monument sides): [docs/cradle/BALANCE.md](../../cradle/BALANCE.md).
