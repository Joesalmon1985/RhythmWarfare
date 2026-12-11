# Outbreak – AI players and the laboratory

## What a player sees

`OutbreakObservation` (src/Outbreak.Engine/Core/OutbreakObservation.cs) is everything a person at the table may
know: the board, every hand (hands are open in this cooperative game), both discard piles, deck sizes, the publicly
known set of infection cards on top after a surge, and the surge chance implied by the public pile structure. Deck
orders are hidden: the observation's `Game` is a copy whose hidden cards are sorted and then re-shuffled, so it does not
depend on the real order at all. Tests check this exactly (`Observations_do_not_depend_on_hidden_deck_order`,
`Heuristic_decisions_are_the_same_whatever_the_hidden_order`).

## Policies (`src/Outbreak.Engine/AI`)

| Name | What it does |
|---|---|
| `random` | Uniformly random legal action. Testing baseline. |
| `balanced` | Heuristic planner, general weights. |
| `containment` | Same planner, weights favour treating threatened cities and keeping cube supplies up. |
| `research` | Same planner, weights favour collecting cards, meeting to share and reaching hospitals to cure. |
| `balanced:Name=value:...` | Any preset with weight overrides (experiments), e.g. `balanced:Danger=0.5:Beam=16`. |

How the heuristic decides:

* **Action step**: beam search (width 8) over the rest of its actions, on a planning copy that stops when the action
  step ends (nothing is drawn, so no hidden card is ever used). It follows its plan while the state stays as expected
  and re-plans otherwise. It never ends the action step early while another action exists.
* **Evaluation** (team view, `OEvaluator`): cures; card progress for each uncured colour (convex in the best holder's
  count, plus every other hand's own concentration, so spending cards on flights is never free); a cure prospect for a
  full set that shrinks with distance to a hospital; a share prospect that shrinks with the meeting distance for the
  nearest card a teammate holds (shares require both players in the card's city, or a linked city with the Courier);
  cube danger by cubes per city (1/3/8) times a public draw-risk factor (known top set, discard pile before a surge,
  rest of the deck) and chain size; distance of the nearest player to likely outbreaks; low cube supplies; hospitals and
  hospital coverage; events held; a penalty when too few cards of a colour remain to ever cure it.
* **Roles**: handled by the engine's legal actions (Navigator flights, Courier shares, Coordinator moves and swaps,
  Builder hospitals, Geneticist cures, Field Surgeon treatment) and by the evaluation (the Sentinel's city counts as
  protected; the Geneticist's off-colour card counts toward a set).
* **Teammates**: the evaluation is for the whole team: positions, hands and roles of everyone count (meeting distances,
  who is best placed to cure each colour, who is nearest a threat). The Coordinator's planner moves teammates.
* **Events**: explicit timing rules. Rapid Response or Quarantine Order on an unprotected 3-cube city when its chance of
  being drawn this turn (from public information) times its chain size is high; Lockdown when the expected number of
  threatened cities among this turn's spread cards is at least 0.5; Field Clinic or Emergency Flight to get a full set to
  a hospital; Rapid Response instead of discarding at the hand limit.
* **Discards**: the card whose loss lowers the evaluation least.

## Measured (M2, rules version 1: 5-card cures, spread track 2,2,3,3,3,4,4)

`docs/results/outbreak_m2/`: 1,000 games per team, 2–4 players cycling, 5 surges, fresh seed 20261211.

| Team | Win | Cures/game | Main defeat |
|---|---|---|---|
| containment | 5.9% | 1.60 | outbreaks 54% |
| balanced | 4.9% | 1.55 | outbreaks 69% |
| research | 0.7% | 1.02 | outbreaks 69% |
| random | 0.0% | 0.00 | outbreaks 54% |

The heuristics are far better than random (1–1.6 cures against none), but under the version-1 rules they rarely win,
especially with 4 players (0–0.9%). Measured causes: a full set of 5 cards of one colour is rare without many shares,
and shares need both players in a particular city. Experiments (M2 notes, `--set`) showed the rules, not the weights,
dominate: 4-card cures raised the balanced team from 0% to 12% at 4 players; with the gentler track 2,2,2,3,3,4,4 as
well, 22.5%. Weight changes moved results by less than the noise. The rules are re-balanced in M3.

Speed (one thread, 4 players): random 1,800 games/s, heuristics 45–75 games/s; batches scale across cores
(about 230 games/s on 16 threads).

## Laboratory commands

```powershell
catan outbreak-play --players 4 --seed 3 --policies balanced [--hands] [--roles Builder,Courier,...] [--replay f.txt]
catan outbreak-batch --games 1000 --players 2-4 --policies balanced,research [--pool a,b] --surges 5 --csv out.csv --replays dir --set CureCards=4
catan outbreak-replay --file f.txt [--print]
catan outbreak-bench --games 100 --policies random,balanced
catan outbreak-validate --games 10000 [--policies random,balanced,containment,research]
```

`--set name=value,...` changes any `OutbreakConfig` field (e.g. `CureCards=4,SpreadTrack=2/2/2/3/3/4/4,CubesPerStrain=30`).
The CSV has one row per game (seed, players, surges, policies, roles, outcome, cause, turns, cures, eradications,
outbreaks, cubes treated, actions, shares, hospitals built, events played, cubes prevented, surges drawn, ms). The batch
summary also reports win rate by player count, surges, team and role present.
