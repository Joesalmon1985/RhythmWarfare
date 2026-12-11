# CATAN + Outbreak + Cradle – the combined heuristic AI

Code: `src/Trio.Engine/TrioAI.cs` (`TrioHeuristic`, `TrioWeights`). Tests: `tests/Trio.Tests/TrioAITests.cs`.

## Composition (nothing replaced)

* **CATAN and Outbreak decisions** go to the CATAN + Outbreak tendency AI (`CombinedHeuristic`, `docs/combined/AI.md`)
  with its tendency (altruistic, self-interested, pragmatic, opportunistic) and cooperation/selfishness weights.
* **Drafting** scores every legal Cradle action with the standalone Cradle heuristic (`CradleHeuristic.Features` and
  the weights of a Cradle style: balanced, industrial, scientific, militaristic, civilian, monument) and adds the trio
  incentives below. The standalone policies are untouched and still work in their own modes.
* **Science cures** and **either/or allocations** are new decisions with their own small rules.

Policy names: `<tendency>[/<catan style>/<outbreak style>][:<tendency settings>][|<cradle style>][#<trio weights>]`,
e.g. `self-interested/expansionist|industrial#Industry=1.5;Science=0.5`. The baseline without trio incentives is
`plain:<combined policy>|<cradle policy>` (science cure: first uncured strain; allocation: first code).

## Trio incentives (values in Cradle-heuristic points)

| Incentive | How | Weight (`TrioWeights`) |
|---|---|---|
| Industry | change in need-weighted expected extra CATAN cards per turn (Σ need_r · (1 − 0.5^n_r), best allocation of either/or units) × my estimated remaining turns × `CardPoints` | `Industry`, `CardPoints` |
| Need | need_r = 1 + `Need` / (1 + pips_r / 3), pips from my uninfected, unrobbed buildings: a resource my dice do not give is worth more | `Need` |
| Diminishing returns, diversification | come from the P curve: a first symbol adds 0.5 expected cards, a second 0.25, a third 0.125, so a new resource beats a third symbol | – |
| Science | 1 for a symbol that completes a set (an immediate cure), 0.45 when it leaves one symbol missing for the next set, 0.225 for two, 0.05 for a surplus; × `Science` × (0.5 + 0.5·uncured/4) × (1 + `ScienceDanger`·danger) × 4; 0 when nothing is left to cure | `Science`, `ScienceDanger` |
| Rivals' industry | taking a raw/crafted card denies the next seat (who receives this hand) its expected extra cards; doubled if that seat leads in CATAN | `RivalIndustry` |
| Rivals' science | taking a card that would complete the next seat's set: positive = deny (selfish), negative = let the cure through (cooperative) | `RivalScience` |
| Science cure choice | 0.3·cubes on the board + 1.5·districts at 3 cubes + `OwnCure`·my buildings blocked by it + 2 if eradicated at once − 0.6·most cards of its colour one player holds (a conventional cure is near anyway) | `OwnCure` |
| Allocation | maximise Σ need_r · P(n_r), need raised for resources missing from my hand | – |

Danger is the combined AI's measure (outbreaks, cube supply, cards left; 0 calm to 1 about to lose).

| Preset | Industry | Science | ScienceDanger | RivalIndustry | RivalScience | OwnCure |
|---|---|---|---|---|---|---|
| altruistic | 0.8 | 1.5 | 2.0 | 0 | −0.5 | 0.5 |
| self-interested | 1.4 | 0.6 | 1.0 | 0.6 | 0.3 | 2.0 |
| pragmatic | 1.0 | 1.0 | 1.5 | 0.3 | 0 | 1.0 |
| opportunistic | 1.2 | 0.8 | 1.5 | 0.5 | 0.2 | 1.5 |

Every Cradle explanation names the Cradle action and the trio terms that mattered, e.g.
`[pragmatic] build Log Flume (industry +1.4, rival P3 +0.3)`; cures and allocations explain their choice.

## Evidence

* `The_trio_heuristic_beats_the_same_tendency_without_the_trio_incentives` (160 four-player matches, seats alternated).
* `catan trio-batch --games 2000 --players 3-6 --policies "pragmatic,plain:pragmatic|balanced"`: pragmatic with trio
  incentives wins 29.6% ± 0.6 of its seats, the same tendency without them 4.2% ± 0.3 (equal Cradle scores, 41.6 each;
  industry cards per seat 18.9 vs 8.3). See `docs/trio/RESULTS.md`.
