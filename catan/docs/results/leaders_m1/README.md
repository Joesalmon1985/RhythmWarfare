# Leaders module: checks (12 Dec 2026)

Rules: [docs/cradle/LEADERS.md](../../cradle/LEADERS.md). Owner decision: on by default in Cradle and the match.

| Check | Result | File |
|---|---|---|
| All tests (Catan 133, Outbreak 59, Combined 30, Cradle 68, Trio 49, World 28) | pass | – |
| Hash lists with the module off (`--cradle-set Leaders=false` for cradle/trio) | byte-identical to the lists before the module (`docs/results/skill_m1/hashes_before.txt`) | `hashes_leaders_off.txt` |
| New reference hash lists with the module on | recorded | `../skill_m1/hashes_leaders_on.txt` |
| `cradle-validate --games 10000`, `trio-validate --games 2000`, `trio-validate --games 1000 --match 3` with leaders | 0 failures | `validate.txt` |
| Heuristic tournament, 4 players, 3,000 games, with and without leaders | similar spread of styles; about +7 points per seat | `balance_4p.txt` |

Commands:

```
catan cradle-validate --games 10000
catan trio-validate --games 2000
catan trio-validate --games 1000 --match 3
catan cradle-tournament --games 3000 --players 4 --set Leaders=true|false
catan cradle-hashes --cradle-set "Leaders=false"; catan trio-hashes --cradle-set "Leaders=false"
```
