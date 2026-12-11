# Outbreak – rules (original cooperative game, version 2, 2026-12-11)

Outbreak is an original cooperative game written for this project. It belongs to the same genre as other
cooperative disease-control board games (spreading cubes on a network, chain reactions, set collection for
cures). Its map, roles, events, numbers and name are this project's own. Every number marked (config) can be
changed in `OutbreakConfig`; the values here are the defaults.

## 1. Board

* **48 cities**, 12 in each of four regions, each region with its own strain:
  Green (Americas), Violet (Europe), Amber (Africa and the Middle East), Teal (Asia-Pacific).
* **97 links** between cities, generated from real geography by `tools/outbreak_network.py`, which also measures
  the network (`outbreak/world_network_report.txt`). Links are undirected. A city's neighbours are the cities it
  links to; most pairs of cities are not linked.
* The starting city is **New York**, which begins with a hospital. Measured on the network it is the most central
  city (the lowest total number of links to every other city, 120) and has the most links (7, shared with
  Istanbul and Cairo). The network's diameter is 7 links.

## 2. Components

| Component | Count |
|---|---|
| City cards (one per city, coloured by region) | 48 |
| Infection cards (one per city) | 48 |
| Event cards (section 8) | 5 |
| Surge cards (epidemics) | 4 / 5 / 6 by difficulty (config) |
| Roles (section 7) | 7 |
| Cubes per strain | 24 (config) |
| Hospitals | 6 (config) |
| Spread track | 2, 2, 2, 3, 3, 4, 4 (config; version 1: 2, 2, 3, 3, 3, 4, 4) |
| Outbreak track | 0 to 8; reaching 8 loses (config) |
| Cure markers / eradication markers | 4 / 4 |

## 3. Setup

1. Each player gets a random role. With 5–6 players roles are still all different (7 roles).
2. All pawns start in New York. New York has a hospital (one of the 6).
3. Shuffle the infection deck. Draw 3 cards and put 3 cubes on each; draw 3 and put 2 on each; draw 3 and put
   1 on each. These 9 cards go to the infection discard pile. Setup infections never cause outbreaks: each city
   receives its cubes only once.
4. Shuffle the 48 city cards with the 5 event cards. Deal starting hands: 2 players 4 cards each, 3 players 3,
   4–6 players 2 (config: 5–6 player hand sizes are an adaptation).
5. Split the rest into as many equal piles as there are surge cards (piles differ by at most one card, larger
   piles on top). Shuffle one surge card into each pile and stack the piles, so each part of the deck holds one
   surge.
6. The first player is chosen by the seed.

## 4. A turn

1. **Actions**: take up to 4 actions (config), in any order, possibly the same one more than once. Passing ends
   the action step early.
2. **Draw**: draw 2 player cards, one at a time. A surge card is resolved as soon as it is drawn (section 6) and
   then removed from the game. If the deck holds fewer cards than must be drawn, the team loses at once.
3. **Hand limit**: any player holding more than 7 cards (config) immediately discards or plays events until
   they hold 7. This applies whenever a hand exceeds the limit, including after sharing.
4. **Spread**: draw as many infection cards as the spread track shows. Add 1 cube of the card's strain to that
   city (section 5). Unless a spread is skipped (event 3).

## 5. Cubes and outbreaks

* A city holds 0–3 cubes of each strain.
* Adding a cube to a city that already has 3 of that strain is an **outbreak**: the outbreak marker moves up 1,
  and each neighbour receives 1 cube of that strain. A neighbour that would go above 3 outbreaks in turn (chain
  reaction). A city outbreaks at most once per chain for each strain.
* Cubes are taken from the strain's supply. If a cube must be placed and the supply is empty, the team loses.
* No cubes of an **eradicated** strain are ever placed.
* Protection (the Sentinel's city, a Quarantine Order) cancels a placement and anything it would cause, including
  outbreaks.

## 6. Surges (epidemics)

1. **Rise**: move the spread track forward one step.
2. **Strike**: draw the bottom card of the infection deck and add 3 cubes of its strain to that city (cubes
   beyond 3 cause one outbreak). Put the card in the infection discard pile.
3. **Recycle**: shuffle the infection discard pile and put it on top of the infection deck.

Events may be played between step 1 and step 3 (between Strike and Recycle).

## 7. Roles

| Role | Ability |
|---|---|
| Field Surgeon | **Treat** removes up to 2 cubes of the chosen strain instead of 1 (all of them once that strain is cured). |
| Geneticist | When discovering a cure, may use one city card of any colour in place of one of the 4 required. |
| Courier | **Share** also works with a player in a neighbouring city (not only the same city). |
| Coordinator | Action: move another player's pawn to a neighbouring city. Action: swap places with any other pawn. |
| Builder | **Build hospital** by discarding any card of the current city's colour, not only that city's card. |
| Sentinel | No cubes can be placed in the Sentinel's current city, including by outbreaks. |
| Navigator | **Direct flight** may discard any card of the destination's colour, not only that city's card. |

## 8. Actions

| Action | Rule |
|---|---|
| Move | To a neighbouring city. |
| Direct flight | Discard a city card; move to that city. |
| Open flight | Discard the card of your current city; move to any city. |
| Hospital hop | From a city with a hospital to any other city with a hospital. |
| Build hospital | Discard the card of your current city; place a hospital there. If all hospitals are placed, first move one from another city. |
| Treat | Remove 1 cube of one strain from your city (all of that strain if cured). |
| Share | Give your current city's card to a player in your city, or take it from them. The receiver must not exceed the hand limit afterwards without immediately discarding. |
| Discover a cure | In a city with a hospital, discard 4 cards of one colour (config; version 1: 5); that strain is cured. |
| Pass | End the action step. |

A cured strain with no cubes left on the board is **eradicated**. Eradication can happen at any moment (after a
Treat, an event or a cure).

## 9. Events

Events are not actions and cost none. The active player may play events before any of their action choices. Every
player holding an event, in turn order from the active player, may play events at each **intervention point**: after
the action step (before the first draw), between the two card draws, between Strike and Recycle of a surge, and before
each spread card. A player above the hand limit may play an event instead of discarding. Played events go to the
player discard pile. Lockdown played during a spread step reduces that step; played earlier, the next one.

| Event | Effect |
|---|---|
| Emergency Flight | Move any pawn to any city with a hospital. |
| Field Clinic | Place a hospital in any city that holds a pawn (moving one from another city if all are placed). |
| Lockdown | The next spread step draws one card fewer than the track shows (minimum 0). |
| Quarantine Order | Choose a city: no cubes can be placed there until the start of the next turn. |
| Rapid Response | Remove up to 2 cubes (any strains) from one city. |

## 10. End of the game

* **Victory**: all four strains cured. This is checked as soon as a cure is discovered.
* **Defeat**, checked immediately:
  * the outbreak marker reaches 8;
  * a cube must be placed and its strain's supply is empty;
  * a player must draw a player card and the deck is empty.

## 11. Information

All hands are visible to every player (it is cooperative). Hidden: the order of the player deck and of the
infection deck. Players and AIs may see both discard piles. A safety limit (config, default 400 turns) ends a
game as truncated if it ever stalls; it should never trigger.

## Version history

* **Version 2 (2026-12-11, M3)**: cures need 4 cards (was 5); spread track 2, 2, 2, 3, 3, 4, 4 (was 2, 2, 3, 3, 3,
  4, 4). Reason: with version 1, competent AI teams won 1.5-6% at standard difficulty and the card system, not the
  AI's weights, was the limit. Measurements and the choice are in `docs/outbreak/BALANCE.md`.
* **Version 1 (2026-12-11, M1)**: first rules.

## Five and six players (adaptation)

The game is designed for 2-4 players. With 5-6 players each starts with 2 cards (the same as 4); roles stay
distinct. Measured with the balanced AI at 5 surges, 5-6 players are harder than 4 (`docs/outbreak/BALANCE.md`);
4 surges gives a comparable challenge.

