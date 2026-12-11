# CATAN + Outbreak + Cradle – rules of the three-game match (version 1, 2026-12-11)

The same 3-6 players play, on one table and in one turn order:

* **CATAN + Outbreak**, exactly as in `docs/combined/RULES.md` (rules v2): one island, infected districts produce
  nothing, CATAN cities are hospitals, the medical Knight, collective defeat, the paired-player phase at 5-6 players.
* **Cradle**, exactly as in `docs/cradle/RULES.md`: three eras of six drafting rounds, hidden simultaneous choices,
  renewable production, neighbour trading, monuments, military conflicts at the end of each era, science.

Outbreak stands in for a cooperative disease game and Cradle for a drafting civilisation game; both are original.
None of the three rule engines is changed: `src/Trio.Engine` wraps `CombinedGame` (CATAN + Outbreak) and
`CradleGame`. Every number below is a setting of `TrioConfig` (section 8).

## 1. Separate economies

The games keep their complete mechanics and their own economies. In particular:

* CATAN resources never pay for Cradle buildings, and Cradle goods or coins never pay for CATAN pieces;
* there is no conversion of coins into anything outside Cradle;
* Cradle cards and Outbreak cards cannot be offered in CATAN trades (CATAN trades only CATAN resources);
* there is no link between Cradle military (shields, conflicts) and CATAN (robber, Knights) or Outbreak.

Only two interactions are added: **industrial production** (section 4) and **science cures** (section 5).

## 2. Setup

1. CATAN + Outbreak setup as in `docs/combined/RULES.md` section 2 (board, initial settlements and roads, starting
   resources; Outbreak roles, pawns, infections, hands and surges). CATAN's first player is Outbreak's first player.
2. Cradle setup as in `docs/cradle/RULES.md` (monuments and sides, coins, the era I hands). Cradle seat *i* is
   CATAN/Outbreak player *i*, so Cradle neighbours are the players before and after in turn order.
3. Each game has its own seed derived from the match seed; the industry generator (section 4) has its own seed too.

## 3. Turn sequence

A **primary turn** of player P (the CATAN turn player) is:

1. **CATAN phase**
   1. **Industrial production** for P (section 4), before anything else in the turn (before the dice roll and before
      a Knight may be played).
   2. P's normal CATAN turn: dice (or the robber on a 7, discards), trades, building, development cards (including the
      medical Knight), all with the usual CATAN timing.
   3. With 5-6 players, the paired player's action phase, as in CATAN + Outbreak. The paired player gets no industrial
      production and no Outbreak turn for it.
2. **Outbreak phase**: P's normal Outbreak turn (4 actions, draws with surges and the hand limit, spread, event windows,
   defeat checks), exactly as in CATAN + Outbreak.
3. **Cradle phase**: one complete drafting round for **all** players (by default; see `DraftEvery`, `DraftRounds`):
   1. every player secretly chooses a card play (build, monument stage, sell). No seat can see another seat's committed
      choice before choosing; an observation only says *whether* a seat has chosen;
   2. once all have chosen, the choices are revealed and resolved by the Cradle engine: payments, construction,
      neighbour trading income, coin effects, a "build from the discard pile" choice where due;
   3. **science discoveries**: new science sets give cures (section 5), resolved starting with P, then in seat order;
   4. hands are passed; at the end of an era the military conflicts are resolved and the next era is dealt.
4. Play passes to the next player, whose primary turn starts with industrial production.

After era III the final Cradle scores are calculated and drafting stops (the Cradle phase is skipped). Built Cradle
cards keep producing industry for the rest of the match.

Every legal decision point of the three games is kept, and CATAN event and development-card timing is unchanged
(the industry happens before the turn's first CATAN decision; drafting happens after the Outbreak turn has ended, when
CATAN has already passed the turn on but the next player has not acted).

## 4. Industrial production

At the start of each primary player's CATAN turn, before the dice roll:

1. **Count** that player's production symbols on **built raw and crafted cards only**:
   * a single producer counts 1; a double producer (e.g. `2Ti`) counts 2;
   * an either/or card (e.g. `Cl/Ti`) counts 1, of a type the owner chooses before the rolls (an **allocation**, a real
     decision of the player, recorded in replays; if all its goods map to the same CATAN resource there is no choice);
   * never counted: the monument's starting good, production on commerce cards, production from monument stages,
     goods bought from neighbours, discarded cards, and cards tucked under monument stages. The first three can be
     switched on (`IndustryStartGood`, `IndustryCommerce`, `IndustryMonument`; default off).
2. **Map** each Cradle good to a CATAN resource (`Mapping`; default):

   | Cradle good | CATAN resource |
   |---|---|
   | timber | wood |
   | clay | brick |
   | bronze | brick |
   | ore | ore |
   | ink | ore |
   | dye | wool |
   | grain | wheat |

3. **Roll** once for each CATAN resource with n ≥ 1 mapped symbols: success with probability P = 1 − 0.5ⁿ
   (`IndustryBase` = 0.5): 1 symbol 50%, 2 symbols 75%, 3 symbols 87.5%, ... The generator is seeded, deterministic and
   part of the match state; resources are rolled in CATAN order (brick, wood, wool, wheat, ore). A resource with no
   symbol is not rolled.
4. A success gives **exactly one card** of that resource from the finite CATAN bank. If that bank pile is empty, nothing
   is given. At most `IndustryMaxCards` = 5 extra cards per primary turn (with one roll per resource the limit is never
   binding at the default).
5. Neither disease (infected districts) nor the robber blocks industrial production.
6. Every allocation, roll and result is logged (`IndustryAllocation`, `IndustryRoll`, `IndustryNoCard` events).
7. There is no industrial production in the paired player's phase.

## 5. Science cures

Cradle science has three symbols (stars, healing, mechanics). A player's **completed sets** are the minimum of their
three symbol counts, from symbols **established in play** (cards built, monument stages built). Wildcard symbols, which
Cradle allocates only at final scoring, never count here.

* When a player's completed sets rise above the number that has already triggered, **each new set gives one Outbreak
  cure** for a currently **uncured** disease the player chooses.
* The cure needs no hospital, no action and no cards. It removes no cubes and consumes no science symbols: the symbols
  still score normally in Cradle.
* The normal Outbreak consequences of a cure apply: a cured strain is treated whole, it is **eradicated** at once if no
  cube of it is on the board (and later when its last cube is removed), cured strains count for collective survival,
  and once all four are cured no more player cards are drawn (spread continues under CATAN + Outbreak rules v2).
* Used sets are tracked per player, so a set never triggers twice. Once every disease is cured, further sets do nothing.
* Sets are counted after each drafting round has been resolved (including a discard-pile build in it). Simultaneous
  discoveries in one round are resolved starting with the current primary player, then in seat order; a player with
  two new sets chooses twice in a row. A player cannot choose a disease that is already cured (including one cured a
  moment earlier by another player in the same round). If all diseases become cured, survival is resolved normally.

Implementation note: Outbreak.Engine has no public call that grants a cure from outside. The wrapper uses the engine's
public hook `OutbreakGame.DebugSetCured(strain)`, whose body is exactly the state change of Outbreak's own Cure action
without the card discard (`Cured = true`, then the engine's own eradication check, which logs any eradication), and
adds the usual `Cured` event to the Outbreak log. The Outbreak engine itself is unchanged; Outbreak's
`CuresDiscovered` keeps counting conventional cures, and the trio counts science cures separately (an invariant checks
conventional + science = cured).

## 6. Victory and defeat

* **Collective defeat** is unchanged: if Outbreak's defeat conditions are met (8 outbreaks, a strain's cubes run out,
  the player deck cannot supply a draw) before collective survival is secured, everyone loses. Science cures count
  towards survival exactly like normal cures.
* **The three-game win** (default) needs all of:
  1. collective survival secured: the CATAN + Outbreak cure requirement (`CuresToWin`, default all 4 cures);
  2. all three Cradle eras completed (`RequireEras`, default on);
  3. a player meeting the normal CATAN victory requirement (10 VP) at a moment the CATAN + Outbreak timing allows
     (default: during that player's own CATAN turn, checked after every CATAN action).
  Players may exceed 10 points while waiting for the other conditions.
* The **Cradle winner** (highest Cradle score, ties by coins, as in Cradle) and every seat's full Cradle score sheet
  are recorded separately from the overall winner. Cradle points are never converted into CATAN points.
* The CATAN turn limit (`MaxTurns`, default 400) ends a match with no winner (truncated).

## 7. Information

As in each game: CATAN hands' contents are as in CATAN + Outbreak (counts public), development cards hidden, decks
hidden; Outbreak hands, roles, infection, cures and hospitals public, deck orders hidden; Cradle cities (built cards,
coins, shields, monument progress, conflict tokens) public, Cradle hands private (only the cards a seat passed on are
known to it), the card tucked under a monument stage hidden, committed choices hidden until the reveal. Industry
symbols, their probabilities, science sets, used sets and science cures are public. AI policies receive a
`TrioObservation` that exposes exactly this.

## 8. Settings (`TrioConfig`)

| Setting | Default | Meaning |
|---|---|---|
| `Players` | 4 | 3-6 |
| `Industry` | true | industrial production on/off |
| `IndustryBase` | 0.5 | P = 1 − base^n |
| `Mapping` | see section 4 | `Good=resource,...` (goods Cl Ti Or Gr Br Dy In; resources brick wood wool wheat ore; `-` = unmapped) |
| `IndustryStartGood`, `IndustryCommerce`, `IndustryMonument` | false | also count starting good / commerce production / monument stages |
| `IndustryMaxCards` | 5 | extra cards per primary turn |
| `ScienceCures` | true | science cures on/off |
| `DraftEvery` | 1 | a drafting phase after every n-th primary turn |
| `DraftRounds` | 1 | drafting rounds per phase |
| `RequireEras` | true | the individual win needs all three Cradle eras |
| `MaxTurns` | 400 | CATAN turn limit |
| `CombinedSet` | – | CATAN + Outbreak settings, `Name=value;Name=value` (e.g. `CuresToWin=4;Surges=5;OutbreakSet=CureCards=4`) |
| `CradleSet` | – | Cradle settings, `Name=value;Name=value` |

The rule → code → test map is `docs/trio/RULES_CHECKLIST.md`; experiments are in `docs/trio/RESULTS.md`.
