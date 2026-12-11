# Cradle – AI players and the laboratory

## Players

All players implement `ICradlePolicy` (`src/Cradle.Engine/AI/CradlePolicies.cs`): they receive a
`CradleObservation` (RULES.md section 11: the table, their own hand, the hand they passed, nothing chosen this round
by others) and the engine's legal actions, and return one of them with a short explanation.

| Name | What it is |
|---|---|
| `random` | uniformly random legal action (baseline, no strategy) |
| `balanced` | the one-step heuristic below with every weight 1 |
| `industrial` | production ×1.8, commerce ×1.6, coins ×1.4, dislikes paying neighbours (×2), little science |
| `scientific` | science ×1.6 and science potential ×0.9 (values early symbols for the sets they lead to) |
| `militaristic` | military ×2.2 |
| `civilian` | civic points ×1.8, guilds ×1.3 |
| `monument` | monument points ×2, monument abilities ×2, production ×1.3 |
| `heuristic:<file>` | any weights file (`catan cradle-weights --preset balanced > w.txt`, edit, use) |
| `nn:<file>` | a trained network (NETWORK.md) |

### The heuristic (`CradleHeuristic`)

For every legal action it builds a copy of its own city as it would be after that action (using only the
observation), scores it with the real scoring code and measures 13 features:

`civic`, `commerce`, `guild`, `science`, `monument` – change in that score category;
`science potential` – extra value of the new symbol if about one more symbol of each kind arrives per remaining era;
`military` – change in expected conflict points against both neighbours' current shields (this era ×0.85, later eras
×0.35); `production` – new goods, worth more early, less if already produced or buyable next door, either/or units
valued as their best good plus a quarter of the rest; `coins` – coins gained minus spent, each worth ⅓ point plus a
liquidity bonus when short of coins early; `trade` – coins paid to neighbours (they gain them); `chain` – later cards
this one makes free; `deny` – a rough value of the card to the seat that receives the hand next; `ability` – value of
monument abilities (free build, discard build, last card, copy guild) by time left, and the cost of spending the
free build early.

The action value is the weighted sum (plus a tiny seeded noise for tie-breaking). The explanation lists the three
largest weighted reasons, e.g. `balanced: build Council Hall (civic +4.0, chain +1.1)`.

These are reasonable but simple players: one-step look-ahead, no modelling of what the neighbours will take, no
reading of the hand that will come back. They are the opponents and teachers for the network.

## Laboratory (CLI)

| Command | Purpose |
|---|---|
| `cradle-play` | one game: every event, every AI explanation, final score sheets; `--replay f` saves it |
| `cradle-batch` | many games with fixed seats (`--policies a,b,c` cycled; `--rotate` rotates them per game) |
| `cradle-tournament` | many games with every seat drawn from `--pool` (default all seven), players 3–7 |
| `cradle-replay` | re-simulates a replay and checks the final state hash |
| `cradle-bench` | single-thread games/s and decisions/s |
| `cradle-validate` | integrity campaign (random play, or `--policies` for AI games) |
| `cradle-hashes` | determinism list for comparing runtimes |

Options shared by batch and tournament: `--games N --players 4|3-7|2,4 --seed N --threads N --sides A|B|random
--set Name=value,... --csv f --json f --replays dir`.

Statistics reported: games, seats, decisions, shared wins, throughput; per policy: win rate, ratio to the fair
share (1/players), mean score and each score category; cards built by colour and by era; trade spent and received;
monument stages and completion rate; science sets; conflict wins and losses; sells (discards); chain builds; win
rate per policy for each player count; win ratio and score by monument and side; win ratio by seat. The CSV has one
row per seat per game with all of these per-seat values; the JSON has the per-policy summary.

Measured results: `docs/results/cradle_m3/` (tournament, speed), `docs/results/cradle_m4/` (10,000-game validation
and balance notes).
