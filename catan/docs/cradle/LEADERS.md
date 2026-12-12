# Cradle – leaders module (rules version 2, 12 Dec 2026)

The leaders module adds one more layer of decisions to Cradle: a small draft of leader cards at the start, and a
leader round at the start of each era in which every seat recruits, stages or sells one of its leaders. It belongs to
the same genre as the leader expansions of well-known drafting games. Its leaders, names, costs and effects are
original to this project.

**On by default** in Cradle and in the three-game match (owner decision, 12 Dec 2026). `CradleConfig.Leaders = false`
(CLI `--set Leaders=false`, match `CradleLeaders=false` or `CradleSet=Leaders=false`) gives the base rules of
[RULES.md](RULES.md) exactly. With the module off, every hash list is byte-identical to the lists from before the module
existed (checked in `docs/results/leaders_m1`). Replays and match settings saved before the module have no `Leaders`
field and are read with the module off.

Code: `src/Cradle.Engine` (`CradleGame` leader phases, `City.AddLeader`, `Catalogue.Leaders`, `Scoring` leaders
category). Data: the `L |` lines in `Core/CatalogueData.cs`, listed in [CATALOGUE.md](CATALOGUE.md). Tests:
`tests/Cradle.Tests/LeaderTests.cs`; checklist rows L1-L12 in [RULES_CHECKLIST.md](RULES_CHECKLIST.md).

## 1. Components and setup

* **30 leader cards**, each with a coin cost (1-7) and effects (section 4). Leaders are not cards of any colour: they
  never count as a colour, a card name or a card of the city, and they cannot be built from hands or the discard pile.
* Each seat starts with **3 extra coins** (7 instead of 4; `LeaderCoins`).
* After the monuments, guilds and era decks, the leaders are shuffled from the game's seed and **4 are dealt to each
  seat** (`LeadersPerSeat`). The rest are not used this game and stay hidden.

## 2. Leader draft (before era I)

The era I hands are dealt, then the draft runs in picks, each like a drafting round:

1. Every seat secretly chooses one leader of the leader hand it holds and keeps it in its **reserve**.
2. When all have chosen, the choices are applied together and the rest of each leader hand is passed to the **right**
   neighbour.
3. When one leader is left in each hand, it is kept automatically. Each seat then has 4 leaders in reserve.

So a seat makes 3 draft choices. The neutral seat of a two-player game takes part with a seeded random pick.

## 3. Leader round (start of each era)

At the start of each era, after the era's hands are dealt and before round 1, every seat with a leader in reserve
secretly chooses one of these leader plays, revealed and resolved together:

* **Recruit** it: pay its coin cost to the bank (less any leader discount; never below 0) and place it face up beside
  the city. Its effects apply from now on.
* **Monument stage**: use it face down to build the next monument stage, paying the stage's goods as with a card
  (buying from neighbours allowed). The leader gives nothing else and stays hidden.
* **Sell** it for **3 coins** (`LeaderSellCoins`). It is hidden in the leader discard.

Timing is that of a drafting round (RULES.md section 6): payments come from the coins held when the round starts,
coins from neighbours' purchases arrive after every payment, and coin effects are counted with every leader and stage
placed this round. A discard-pile build granted by a stage happens before round 1. The neutral seat recruits the first
leader it can afford in a seeded random order of its reserve, else sells one.

Three leader rounds are played, so the fourth leader of each seat is never played: it is **lost** at the end.

## 4. Leader effects

Leaders use the card notation of RULES.md section 3 (`vp`, `shield`, `sci`, `coins`, `end`, `trade`; THING may also
be `leaders`, the leaders recruited by a city) plus these abilities, which only leaders have:

| Notation | Meaning |
|---|---|
| `cheap:COLOUR` | building a card of that colour costs one good less (one good of your choice is supplied for that payment) |
| `cheap:stage` | the same for monument stages |
| `toll:n` | n extra coins from the bank in each round in which a neighbour bought goods from you |
| `chaincoins:n` | n coins each time you build a card free by chain |
| `stagecoins:n` | n coins each time you build a monument stage |
| `sellplus:n` | n extra coins for each card you sell (not for selling leaders) |
| `leaderdisc:n` | leaders you recruit later cost n coins less |

Examples: Old Shield-Bearer (4 coins, two shields), Lamp Scholar (3, science cards cost one good less), Ford Toll-Keeper
(2, toll 1), Envoy of Peoples (3, one point per leader recruited by your neighbours), Wandering Sage (7, a science
wildcard). The full list is in [CATALOGUE.md](CATALOGUE.md).

## 5. Scoring

A new score category, **Leaders**: the flat points and end effects of recruited leaders. Shields, science symbols,
coins and abilities of leaders count in their usual places (military, science, treasury). A tie is still broken by
coins.

## 6. Information

Public: each city's recruited leaders, the number of leaders in each reserve, which seats have chosen. Private to a
seat: its leader hand while drafting, the leader hand it passed on last, its reserve. Hidden from everyone: other
seats' leader hands and reserves, this round's leader choices of others until the reveal, leaders used for monument
stages, sold and lost leaders, and the leaders not dealt. `CradleObservation` gives exactly this (`LeaderHand`,
`LeaderReserve`, `LeaderPassed`, `LeaderReserveCounts`, `City.Leaders`).

## 7. In the three-game match

The leader draft, the era I leader round and era I round 1 together form the **first** drafting phase of the match;
each later era's leader round is played inside the phase that holds that era's round 1. So the match pace (one Cradle
round per drafting phase) is unchanged. Science symbols from leaders are established in play and count for science
cures like card symbols; a leader's science wildcard, like other wildcards, does not trigger a cure.

## 8. AIs and networks

* The six heuristic styles value a leader play with the same one-step evaluator as cards (score change, coins, shields,
  science), plus a rough future value of the leader-only abilities and end effects; a draft pick is valued as if the
  leader were recruited at its price.
* The shipped Cradle network (`cradle_nn.bin`, trained before the module) still loads: leaders are not card names, so
  its input layout is unchanged. Leader decisions share one action id and are told apart by their action features
  (heuristic measurements and advisor votes). Recruited leaders reach its inputs only through their effects (coins,
  shields, science, score). This is a limitation until a network is trained with leader inputs.
