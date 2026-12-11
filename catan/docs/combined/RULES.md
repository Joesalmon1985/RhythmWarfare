# CATAN + Outbreak – combined rules (version 2, 2026-12-11)

Version history: version 1 joined the two games unchanged. Version 2 (after the balance experiments in
`docs/combined/BALANCE.md`) changes three Outbreak numbers for the combined game only: a cure needs **3** cards,
the number of surges depends on the player count, and **disease keeps spreading after all cures**. Version 1 is
`CureCards=4, Surges=5, SpreadAfterCures=false`.

The same 3-6 players play a game of CATAN (rules: `docs/RULES_CHECKLIST.md`) and a game of Outbreak (rules version 2:
`docs/outbreak/RULES.md`) on one island. Both rule engines are unchanged; this document defines how they are
joined and the three Outbreak settings the combined game uses (section 2). Every interaction below is a setting (`CombinedConfig`), so balance experiments can switch it off.

## 1. The island (two graphs)

* The 48 Outbreak cities are **districts** of the CATAN island (`docs/outbreak/ISLAND_MAPPING.md`). With 5-6 players
  (extended board, 80 vertices) there are 32 districts of two vertices and 16 of one; with 3-4 players (base board,
  54 vertices) 6 of two and 42 of one. Every vertex is in exactly one district; a two-vertex district's vertices are
  joined by a CATAN edge.
* **CATAN graph**: roads, settlements and the distance rule use the board's edges and vertices as usual.
* **Medical graph**: pawns move and disease spreads along the 97 Outbreak links only. A link between adjacent
  districts is drawn on the board; a link between districts that do not touch is a **transport connection**
  (extended board: 33; base: 40). Adjacent districts that are not linked are **blocked**: nothing moves or spreads
  between them (extended 13 pairs; base 9).

## 2. Setup

1. CATAN setup (board, initial settlements and roads, starting resources) as usual. Its first player is also
   Outbreak's first player.
2. Outbreak setup as usual (roles, pawns and the start hospital in New York, initial infections, hands, surges),
   with the combined game's settings: a cure needs **3 cards** of its colour (standalone: 4); surge cards by player
   count: **3 players 6, 4 players 5, 5 players 4, 6 players 3** (`Surges`; any value 1-8 may be chosen).
   Initial infections are on the board during CATAN placement, so players can see infected districts.
3. Starting resources from the second settlement are not affected by infection (rule 4 applies to dice production).

## 3. Turn sequence

A **primary turn** of player P is:

1. **P's CATAN turn**: roll, trade, build, development cards, as in CATAN. With 5-6 players this includes the paired
   player's action phase (paired players).
2. **P's Outbreak turn**, which starts when P ends the CATAN turn: 4 actions, draw 2 player cards (surges, hand
   limit), then spread, all as in Outbreak, including event windows for every event holder.
3. Play passes to the next player (CATAN and Outbreak turn order are the same).

The paired player's phase is part of P's CATAN turn; the paired player gets **no Outbreak turn** for it.
Outbreak events may be played only during Outbreak turns (as Outbreak defines them), never during CATAN turns.

## 4. Infection blocks production

When a number is rolled, a settlement or city in a district with **any cube** (any strain) produces nothing. The
resources it would have received stay in the bank and are recorded as lost to infection (per player). The robber
still blocks its hex as usual. Setting: `InfectionBlocksProduction`.

## 5. Cities are hospitals

* Every CATAN city is a hospital for its district (hospital hop, cures, Emergency Flight destinations).
* The supply of 6 hospitals counts **standalone** hospitals only (built with the Outbreak action or Field Clinic).
  When the supply is exhausted, only a standalone hospital may be moved; a city hospital never moves.
* Building a city in a district that already has a standalone hospital returns that hospital to the supply.
* New York starts with its neutral standalone hospital, which counts against the supply like any standalone one
  (and, like any other, returns to the supply if a city is built in New York).
* Setting: `CitiesAreHospitals`.

## 6. The medical Knight

When a player may play a Knight (CATAN timing: once per turn, not the turn it was bought, before or after rolling,
including the paired phase), they may instead play it as a **medical Knight**: remove every cube of one strain from
any one district (any district, any strain present there). It counts as a played Knight for Largest Army. It does not
move the robber and steals nothing. Cubes go back to the supply; this can eradicate a cured strain. Setting:
`MedicalKnight`.

## 7. Victory and defeat

* **Collective defeat**: if Outbreak's defeat conditions are met (8 outbreaks, a strain's cubes run out, or the player
  deck cannot supply a draw) before every strain is cured, the game ends and **everyone loses**.
* **All cured**: once all four strains are cured, no more player cards are drawn (so no surges and no running out of
  cards), but **each Outbreak turn still ends with the spread step** (`SpreadAfterCures`, rules v2): infection cards
  at the current spread rate, outbreaks and chains, as in Outbreak. Cured strains are still removed whole by a treat
  and eradicated strains place nothing. The game can still be lost to outbreaks or running out of cubes, and infected
  districts still produce nothing, so the medical Knight, cities as hospitals and treating stay useful until someone
  wins. (Rules v1: after all cures there were no draws and no infections.)
* **Individual winner**: a player wins when they have **10 victory points and all four cures have been discovered**,
  at a moment their timing rule allows:
  * Default `OwnCatanTurn`: the CATAN rule. The check is made after every CATAN action during that player's own CATAN
    turn (including actions by others in it, such as discards on a 7). A player who already has 10 points when the
    last cure is found (in any Outbreak turn) therefore wins at the first CATAN action of their next own turn, unless
    another player wins first. With paired players, the paired player may win in their action phase, as in CATAN.
  * Alternative `OwnCatanOrOutbreakTurn`: additionally checked at the end of that player's own Outbreak turn.
* Settings: `CuresToWin` (default 4; 0 = plain CATAN victory, for comparison) and `Timing`.
* The CATAN turn limit (`MaxTurns`, default 400) ends a game with no winner (recorded as truncated).

## 8. Information

As in each game: CATAN hands are private (counts public), development cards hidden, decks hidden; all Outbreak hands
and roles are public, the deck orders are hidden. Infection, cures and hospitals are public. AI policies receive a
`CombinedObservation` that exposes exactly this.

## 9. Implementation map

| Rule | Code | Tests (`tests/Combined.Tests`) |
|---|---|---|
| 1 districts, graphs | `IslandMap` (from `outbreak/island/mapping_*.json` via `tools/island_mapping_cs.py`) | `Both_island_mappings_cover_the_board…` |
| 3 turn sequence | `CombinedGame.Apply` (the primary `EndTurn` starts the Outbreak turn) | `Each_catan_turn_is_followed…`, `With_five_players_the_paired_phase…` |
| 4 production | `Game.ProductionBlocked` hook in CATAN `Produce` | `An_infected_district_produces_nothing…`, `Production_blocking_can_be_switched_off` |
| 5 hospitals | `OutbreakGame.AddCityHospital`, `CityHospital[]` | `A_catan_city_is_a_hospital…`, `Building_a_city_returns…`, `A_city_hospital_is_never_offered…` |
| 6 medical Knight | `Game.PlayKnightWithoutRobber` + `OutbreakGame.MedicalKnight` | `The_medical_knight_clears…`, `Three_medical_knights_win_largest_army` |
| 7 victory/defeat | `Game.VictoryGate` hook, `OutbreakConfig.EndOnAllCures = false`, `SpreadAfterAllCures`, `CureCards`, `CombinedConfig.EffectiveSurges` | `Ten_points_do_not_win…`, `With_every_cure_found…`, `Under_the_default_timing…`, `After_every_cure_no_cards…`, `Rules_v2_…`, `Games_end_cleanly…` |
| integrity | `CombinedInvariants` | `catan combined-validate` (docs/results/combined_m8/) |
