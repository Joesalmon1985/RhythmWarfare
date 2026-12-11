# CATAN + Outbreak + Cradle – results (2026-12-11)

Scope note: after M11 the owner announced rule changes (harder Outbreak, Outbreak and Cradle paced to end together,
several CATAN games per match). M12 was therefore cut to the 10,000-game integrity validation and a short balance
baseline with the current defaults; **no default was tuned** and the network milestone (M14) was not started.

All runs: Release build, .NET 10, `src/Catan.Cli` (`catan`), 3-6 players.

## 1. Tests

`dotnet test Catan.slnx -c Release`: CATAN 133, Outbreak 59, CATAN + Outbreak 30, Cradle 54, World 28 (all unchanged
and green), Trio 40 (M8 13, M9 11, M10 9, M11 7).

## 2. Integrity validation (M12)

`catan trio-validate --games 10000` (seed 20261211; seats drawn from random, two `plain:` baselines and the trio
heuristics; settings varied by game: endurance Outbreak limits in every third game, draft every 1-3 turns or 2 rounds
per phase, IndustryBase 0.3/0.5/0.8, the three eligibility switches, industry or science cures off, RequireEras off,
turn cap 2, a different mapping, CuresToWin 2, the other victory timing, rules-v1 ending):

```
CATAN + Outbreak + Cradle validation: 10000 games in 120.6 s
actions 6,901,013, invariant checks 6,901,013, illegal-action probe rounds 1,376,229, replays verified 10000
outcomes: individual winner 7116, collective defeat 2884, truncated 0
coverage: Cradle completed 7977, drafting rounds 164,271, all four cures 7592, 5-6 player games 5000
          industry rolls 1,027,855, industry cards 561,266, successes lost to an empty bank 28, allocation decisions 196,952
          science cures 12275, science sets after every cure 4565, games cured by science alone 130
failures 0
```

After every action: CATAN invariants, Outbreak invariants, CATAN + Outbreak invariants, Cradle invariants and the trio
invariants (`TrioInvariants.Check`: winner conditions, conventional + science cures = cured strains, science sets all
counted outside drafting, stage consistency, industry counters); every 5th action an illegal-action probe (refused,
state hash unchanged); at the end the match is saved as text, parsed, rebuilt and its final state hash compared.

## 3. Existing modes unchanged

No file in `src/Catan.Engine`, `src/Outbreak.Engine`, `src/Combined.Engine` or `src/Cradle.Engine` was changed
(`git diff f5f94f0 -- <those folders>` is empty). The determinism lists made before the trio existed and after M11 are
byte-identical: `hashes --games 10` (40 games), `outbreak-hashes --games 10` (50), `combined-hashes --games 5` (20),
`cradle-hashes --games 10` (60). The test `Existing_modes_keep_their_hash_lists` freezes the first game per player
count of the combined and Cradle lists.

## 4. Balance baseline with the defaults

`catan trio-batch --games 4000 --players 3-6 --seed 20261211` (seats: the four trio tendencies, rotated):

```
games 4000: individual winner 85.6%, collective defeat 14.4%, truncated 0.0%
  defeat by Cubes: 5.3%, Outbreaks: 8.5%, PlayerDeck: 0.6%
means: CATAN turns 36.4, primary turns 35.6, actions 706, outbreaks 2.92, highest VP 9.2
economy: dice income 134.2/game, industry cards 73.0/game = 54.4% of dice income; successes lost to an empty bank 0.00/game (in 0.4% of games)
cures: 3.80/game, by science 39.6% (conventional 2.30, science 1.50); games with a science cure 87.9%, first science cure at CATAN turn 10.6; all cured 89.7%
Cradle: completed in 87.9% of games (at CATAN turn 19.3); of collective defeats, 16.1% after Cradle was complete; Cradle winner = overall winner in 25.3% of won games
  3 players: winner 80.0%, collective defeat 20.0%, turns 29.1, industry/dice 86.9%
  4 players: winner 79.5%, collective defeat 20.5%, turns 35.8, industry/dice 66.0%
  5 players: winner 88.2%, collective defeat 11.8%, turns 37.8, industry/dice 48.6%
  6 players: winner 94.7%, collective defeat  5.3%, turns 42.9, industry/dice 41.5%
  policy             seats   win rate/seat   wins vs fair   Cradle best/seat   final VP   industry/seat   Cradle score
  self-interested     5000   27.8% +/- 0.6       1.43x           19.4%            7.4          19.1           41.4
  opportunistic       4000   18.7% +/- 0.6       1.08x           16.9%            7.1          16.0           42.9
  pragmatic           5000   17.2% +/- 0.5       0.90x           22.5%            6.9          16.0           43.1
  altruistic          4000   10.6% +/- 0.5       0.53x           18.9%            6.3          13.2           41.7
```

From the per-game CSV of the same run:

| | value |
|---|---|
| won matches: length | mean 40.2, median 40 CATAN turns |
| collective defeats: length | mean 13.7, median 12 CATAN turns |
| won matches: Cradle complete at | turn 19.3 on average, 20.9 turns before the win |
| all four cures complete at | turn 14.2 on average |
| science share of cures by player count | 3p 25.8%, 4p 41.5%, 5p 41.2%, 6p 49.3% |
| era III completed, by player count | 3p 82.3%, 4p 82.4%, 5p 90.9%, 6p 96.1% |
| defeats before era III was complete | 483 of 576 (during era I 78, era II 236, era III 169) |

Reference, same seeds and tendencies, **CATAN + Outbreak alone** (`combined-batch --games 4000 --players 3-6`):
individual winner 58.3%, collective defeat 41.8% (Outbreaks 24.5%, PlayerDeck 9.7%, Cubes 7.6%), mean 52.9 CATAN turns,
winners at turn 71.2.

### What the baseline says (not acted on, per the scope change)

* **Game length**: 36 CATAN turns on average (40 for wins), much shorter than CATAN + Outbreak (53; wins at 71).
  Industry adds about half of the dice income (87% at 3 players, 42% at 6), so CATAN victories come much sooner.
* **Science vs conventional cures**: 40% of cures come from science (26% at 3 players, 49% at 6); conventional cures
  remain the majority, and 130 of the 10,000 validation matches were cured by science alone.
* **Collective defeat**: 14% against 42% in CATAN + Outbreak: science cures make survival much easier. Most defeats
  are early (median turn 12), before Cradle is complete.
* **Era III**: completes in 88% of matches (turn 19.3 at one drafting round per primary turn); in won matches it is
  never the binding condition (Cradle ends about 21 turns before the win), so with the current pacing the
  RequireEras condition rarely matters. This matches the owner's plan to pace Outbreak and Cradle to end together.
* **Bank shortages** from industry are negligible (0.4% of matches ever lose a success to an empty pile).
* **Strategy**: the Cradle winner is the overall winner in only a quarter of won matches, so Cradle stays its own
  contest; dice income still exceeds industry income at every player count.
* The settings for the planned changes already exist: Outbreak difficulty (`CombinedSet=OutbreakSet=...`, `Surges`,
  `CureCards`), draft pacing (`DraftEvery`, `DraftRounds`), victory (`RequireEras`, `CuresToWin`); the experiments
  harness is `catan trio-balance` (one row per setting variant; not run at scale here).

## 5. The combined AI (M11)

`catan trio-batch --games 2000 --players 3-6 --policies "pragmatic,plain:pragmatic|balanced"` (seats alternated): the
pragmatic tendency with the trio incentives wins **29.6% ± 0.6** of its seats (1.59x fair), the same tendency with the
standalone Cradle heuristic and no trio incentives **4.2% ± 0.3** (0.23x); Cradle scores are equal (41.6 each);
industry cards per seat 18.9 vs 8.3. Among the four trio tendencies (section 4) self-interested wins most and
altruistic least, as in CATAN + Outbreak.

## 6. Not done

* M14 (combined network) was not started (scope change). No standalone network was touched.
* The full balance programme of M12 (draft frequency, the 0.5 factor, the eligibility switches) was not run; only the
  default baseline above. No default was changed.
* No Unity viewer work (out of scope).
