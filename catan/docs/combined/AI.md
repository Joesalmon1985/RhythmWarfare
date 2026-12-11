# CATAN + Outbreak – combined heuristic AI (M10)

Code: `src/Combined.Engine/CombinedAI.cs` (`CombinedHeuristic`, `Tendency`). Tests: `tests/Combined.Tests/CombinedAITests.cs`.

## How it decides

The combined AI plays CATAN with the CATAN heuristic (`balanced` by default) and Outbreak with the Outbreak
heuristic (`containment` by default), and links the two games through its **tendency**:

* **Outbreak turns.** The Outbreak planner's team evaluation (cures, disease danger, hospitals) is multiplied by
  how much the AI cares about the team *now*: `TeamBase + TeamPerDanger x danger`, where danger (0-1) rises as
  outbreaks near the limit, cubes run out or the player deck nears its end. An extra term values clearing the
  districts that hold buildings, because infected districts produce nothing: its own buildings weighted by
  `OwnDistricts`, other players' by `OtherDistricts`, the leader's by `LeaderDistricts` (all per expected
  resource a round).
* **Holding back the last cure** (`WithholdLastCure`). Cures unlock victory for everyone. An opportunist will not
  complete the last required cure while a rival shows at least 8 VP and more than it has, unless danger is above
  `WithholdMaxDanger`.
* **Knights.** Whenever a Knight is playable, each medical Knight is valued: production it unblocks (own and
  others', by the weights above; only if the strain was the district's only disease) plus outbreak danger
  removed (3 cubes, chains to neighbouring 3-cube cities), scaled by team care. If the CATAN heuristic wants to
  play a Knight, the medical Knight is used when worth more than `RobberValue`; otherwise it is played unprompted
  when worth at least `MedicalThreshold`.
* **CATAN placement.** The CATAN heuristic's value of an open intersection is multiplied by a factor that falls
  when its district has cubes or a linked city is at 3 cubes (`PlacementCaution`).

It sees only `CombinedObservation`: CATAN hidden information stays hidden, Outbreak deck orders are re-randomised
(test: decisions identical when an opponent's development cards and both Outbreak deck orders differ).

## Tendencies

| | altruistic | self-interested | pragmatic | opportunistic |
|---|---|---|---|---|
| team care (calm → danger) | 1.2 → 1.6 | 0.6 → 1.0 | 0.9 → 1.5 | 0.8 → 1.5 |
| own / others' / leader's districts | 4 / 4 / 4 | 8 / 0 / 0 | 5 / 2 / 2 | 6 / 1 / -1 |
| holds back the last cure | no | no | no | yes |
| medical Knight vs robber / unprompted | 1.0 / 2.0 | 4.0 / 4.0 | 2.5 / 3.0 | 3.0 / 3.5 |
| placement caution | 0.5 | 1.0 | 0.7 | 0.7 |

Names: `altruistic`, `self-interested`, `pragmatic`, `opportunistic`; with styles `pragmatic/development/research`;
with settings `pragmatic:OwnDistricts=8;RobberValue=1`. The baseline `balanced+containment` is the two heuristics
side by side, unaware of each other (never plays a medical Knight).

Behaviour tests: every tendency clears a 3-cube threat on its own district with a medical Knight; the altruist
spends a Knight on another player's lightly infected district and the self-interested AI does not; the opportunist
holds back the last cure while a rival shows 8 VP and the pragmatist and altruist complete it; the self-interested
AI moves its first settlement away from an infected district that the baseline still picks.

## Results under the final rules (version 2, from M11)

With disease continuing after the cures (combined rules v2), the tendencies separate (`docs/combined/BALANCE.md`,
8,000 mixed games, 3-6 players): share of wins against the fair share opportunistic **1.11x**, self-interested
**1.09x**, altruistic 0.94x, pragmatic 0.94x, baseline 0.91x (s.e. ≈ 0.03x). Whole 4-player teams: self-interested
49.1% winners against 52.3-52.8% for the other tendencies and 56.4% for the baseline. Selfish play pays for the
individual and costs the team: the social dilemma the combined game is meant to have. Medical Knights: 0.25-0.46 per
seat (the self-interested AI least).

## Results under rules v1 (M10, `docs/results/combined_m10/tournament.txt`)

8,000 games, 3-6 players, every seat drawn at random from the four tendencies and the baseline, seed 1010.

| | rules v1 (4-card cures) | with 3-card cures only |
|---|---|---|
| games with a winner | 19.5% | 60.8% |
| share of wins vs fair share, range over the five policies | 0.91x - 1.06x (s.e. ≈ 0.05x) | 0.98x - 1.02x |
| resources lost to infection per seat: tendencies / baseline | 2.2-2.6 / 5.0 | 2.0-2.5 / 4.8 |
| medical Knights per seat | 0.02-0.04 | 0.01-0.05 |
| cure-withholding decisions per seat | < 0.005 | < 0.005 |

Homogeneous teams, 4 players, 400 games each (rules v1): winner 19.3% (baseline) and 20.0-22.5% (tendencies) –
within noise.

**Honest reading.** The tendencies behave as designed in constructed positions, and in real games they halve the
resources lost to infection. They do **not** measurably change who wins: in mixed tables no tendency wins more than
its fair share beyond noise, and team outcomes are the same. The reasons are structural: the shared disease decides
most games, the Outbreak half of every tendency is the same containment planner, Knights are rare, and the last cure
is usually found (around CATAN turn 18) long before anyone has 8 VP, so withholding almost never applies.
