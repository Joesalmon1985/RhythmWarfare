# Cradle – rules (version 2: base rules + leaders module)

**Version 2 (12 Dec 2026):** the **leaders module** ([LEADERS.md](LEADERS.md)) is part of the rules and on by default:
a draft of 4 leaders per seat before era I, a leader round (recruit, monument stage or sell) at the start of each era,
3 extra starting coins, and a Leaders score category. Everything below is the base game, which the module extends;
`Leaders = false` plays version 1 exactly.

Cradle is an original card-drafting civilisation game for 2–7 players made for this project. It belongs to the
same genre as well-known drafting games (secret simultaneous picks, hands passed around the table, three eras,
production you keep, buying from neighbours, chains, a personal monument), but its name, goods, cards, costs,
counts, monuments, abilities and scoring formulas are its own. The engine is `src/Cradle.Engine`; the card list is
data in `src/Cradle.Engine/Core/CatalogueData.cs` (readable copies: [CATALOGUE.md](CATALOGUE.md),
[catalogue.json](catalogue.json)). Each rule below is mapped to code and tests in
[RULES_CHECKLIST.md](RULES_CHECKLIST.md).

## 1. Overview

Each player builds a city over three eras. In each era every player gets a hand of seven cards. Each round all
players secretly choose one card from their hand at the same time and then reveal: they build it, use it to build
the next stage of their monument, or sell it for coins. Then the hands are passed on, so every round each player
chooses from a smaller hand that another player has already chosen from. After six rounds the last card of each hand
is discarded and the era ends with conflicts between neighbours. After the third era the player with the most points
wins.

## 2. Goods and table

* Seven goods in two families. **Raw materials** (brown cards): Clay, Timber, Ore, Grain. **Manufactured goods**
  (grey cards): Bronze, Dye, Ink.
* Seats sit in a ring. A seat's **left neighbour** is the previous seat, its **right neighbour** the next seat.
* Coins come from the bank, which never runs out.
* Monuments: seven, each with a starting good and two sides (A, B) of three stages each (see the catalogue).

## 3. Cards and effect notation

148 cards: 49 in era I, 49 in era II, 41 in era III plus 9 guilds. Each copy has a minimum player count; a table of
*n* seats uses every copy with minimum ≤ *n*, which is exactly 7 cards per seat in eras I and II, and 6 per seat
minus 1 plus *n*+1 guilds (7 per seat) in era III.

Colours: Raw (brown), Crafted (grey), Civic (blue), Commerce (yellow), Military (red), Science (green), Guild (purple).

Effects (catalogue notation):

| Notation | Meaning |
|---|---|
| `prod:Cl` | produces one Clay every round, for ever (production is never used up) |
| `prod:2Or` | produces two Ore |
| `prod:Cl/Ti` | produces one Clay **or** one Timber, chosen each time it is used |
| `prod:Cl/Ti/Or/Gr`, `prod:Br/Dy/In` (commerce cards and monument stages) | any one raw / any one manufactured good, for the owner only: neighbours cannot buy it |
| `vp:n` | n points at the end |
| `shield:n` | n shields (military strength) |
| `sci:stars`, `sci:healing`, `sci:mechanics` | one science symbol; `sci:any` is a wildcard chosen at final scoring |
| `coins:n` | n coins once, when built |
| `coins:n*THING@SCOPE` | n coins per THING in the SCOPE cities, once, when built |
| `end:n*THING@SCOPE[/d]` | n points per (d) THING in the SCOPE cities at the end |
| `trade:raw@L=1` | buying raw goods from the left neighbour costs 1 coin each (`R` right, `LR` both; `crafted` = manufactured) |
| `freebuild` | once per era, build a card from your hand for free (monument) |
| `discardbuild` | when this stage is built, build one card from the discard pile for free (monument) |
| `lastcard` | play the last card of each era instead of discarding it (monument) |
| `copyguild` | at the end, copy one guild built by a neighbour (monument) |

THING: a colour (cards of that colour), `stages` (monument stages built), `victories` / `defeats` (conflict tokens),
`colours` (different colours in the city). SCOPE: `S` your city, `L` left neighbour, `R` right neighbour.

## 4. Setup

1. Seats: one per player (two players: three seats, the third is neutral, section 12).
2. Each seat gets a monument at random (all different); its side is A, B or random by agreement (engine: config
   `Sides`, default random per seat). The monument's starting good counts as production that neighbours can buy.
3. Each seat starts with **4 coins**.
4. *n*+1 of the 9 guilds are drawn at random and shuffled into the era III deck. Each era's deck is shuffled. All
   random draws come from the game's seed.
5. Era I begins: 7 cards are dealt to each seat.

## 5. Paying for a card or a stage

* A card may cost nothing, only coins (`$n`, paid to the bank), goods, or goods and coins. Monument stages cost goods.
* **Chains**: a card that names an earlier card under "chains from" is built **free** (no goods, no coins) if your
  city already contains a card of that name.
* **No duplicates**: a city never holds two cards of the same name.
* Goods are paid with your own production: every producing card and your starting good provide their goods each
  round; an either/or card gives one of its goods per use. Production is not used up.
* Goods you lack may be **bought from your two neighbours**: from their raw and manufactured cards and their
  starting good only (not from commerce cards or monument stages). Each good costs **2 coins (raw) or 3 coins
  (manufactured)** unless one of your cards lowers that price for that side. The coins go to the neighbour who
  produces the good, who keeps its production: buying never stops it using its goods, and several neighbours may buy
  the same good in the same round. You may buy several goods from the same neighbour, and either/or goods from a
  neighbour count once each.
* The engine offers every cheapest way of paying (coins to the left, coins to the right); you choose one. Paying more
  than a cheapest split is not allowed.
* You pay from the coins you hold when the round starts. Coins you receive this round (sales, neighbours' purchases,
  card effects) arrive only after every payment, so they cannot pay this round's card. Likewise goods produced by a
  card built this round cannot be used, or bought, this round: all choices are paid against the table as it was when
  the round began.

## 6. A round

1. **Choose** (simultaneous, secret): every seat picks one card from its hand and one use for it:
   * **Build** it (section 5), placing it face up in its city;
   * **Stage**: use it face down to build the next stage of its monument, paying the stage's cost. The card is
     hidden from the others and gives nothing else;
   * **Sell** it to the discard pile (face down) for **2 + era** coins (3, 4, 5).
   The engine asks seats in turn but keeps every choice hidden until all have chosen; no seat can see another's
   choice of this round.
2. **Reveal and resolve**: all payments are made; then every chosen card is placed at once; then coins from
   neighbours' purchases arrive; then cards' coin effects pay, counting every card placed this round. A seat that
   completes a science set is announced.
3. **End of round**: in round 6, every seat without the last-card ability discards its last card. Then each seat
   that built a `discardbuild` stage this round (in seat order) may build one card from the discard pile for free (not
   a name it already has), or skip.
4. **Pass**: in rounds 1–5 every hand is passed to the left neighbour in eras I and III and to the right neighbour in
   era II, and play continues with the next round.
5. After round 6, seats with the last-card ability play their last card in a round 7 of their own (Choose, Reveal,
   End of round as above). Then the era ends.

## 7. Conflicts (end of each era)

Each seat compares its shields with each neighbour separately:

* more shields: a **win** token worth **2 / 3 / 5 points** in era I / II / III, and 1 coin from the bank;
* fewer shields: a **loss** token worth **−1 / −1 / −2 points**;
* equal: nothing.

With *n* seats there are 2*n* comparisons per era (each pair of neighbours is compared from both sides).

## 8. Science

Three symbols: Stars, Healing, Mechanics. At the end each symbol scores 1 + 2 + … + *k* = *k*(*k*+1)/2 points for
*k* symbols of that kind, plus **8 points for each complete set** of all three symbols. Each wildcard (Sages' Circle,
Star Archive monument stages) becomes whichever symbol gives the highest total.

## 9. Monuments

Stages are built in order (stage 1, then 2, …), one per round at most, by using a card from the hand (section 6).
A stage's effect applies at once (production, shields, trade prices, science, abilities) and its coins are paid when
it is revealed. Abilities:

* **Free build** (Cedar Ark A): once in each era, build a card from your hand for free instead of paying.
* **Discard build** (Bronze Gate A and B): after the round in which the stage is built, build a card of your choice
  from the discard pile for free.
* **Last card** (Great Granary B, Saffron Pavilion A): from now on, play the seventh card of each era instead of
  discarding it.
* **Copy guild** (Saffron Pavilion B): at final scoring, copy the one guild built by a neighbour that adds the most
  points to your score (points, end effects and a science wildcard; not shields), but not a guild name you own.

## 10. Scoring and winner

Categories: **Military** (conflict tokens), **Treasury** (1 point per 3 coins, rounded down), **Monument** (stage
points), **Civic** (blue card points), **Commerce** (yellow cards' points and end effects), **Guilds**, **Science**
(section 8). The engine reports each category (`ScoreSheet`). The highest total wins; a tie is broken by more coins;
if still tied, the tied players share the win.

## 11. Information

Everyone sees every city (built cards, coins, monument stages built, shields, tokens), hand sizes, the discard pile's
size, and which seats have already chosen this round. A seat sees its own hand and remembers the hand it passed on.
Hidden: other hands, this round's choices of others until the reveal, the cards used for monument stages, the
undealt decks (including which guilds are in play) and the discard pile's contents, except while a seat chooses a
discard-pile build. AIs and networks receive only this (`CradleObservation`).

## 12. Two players

Two players use three seats: the third is a **neutral city** with its own monument, hand and coins. It takes part in
drafting (hands pass through it), trade (players may buy its goods; it receives the coins) and conflicts, but it
never wins. Each round it acts by a fixed rule using the game's seeded generator: in a random order of its hand, it
builds the first card it can pay for with its own production and coins (or by chain); otherwise it builds its next
monument stage with its own production; otherwise it sells a card. A neutral discard-pile build picks a random card.

## 13. Engine settings

Leaders module settings: `Leaders` (default true), `LeaderCoins` 3, `LeadersPerSeat` 4, `LeaderSellCoins` 3.


`CradleConfig` holds every number above (starting coins, prices, sale value, coins per point, conflict tokens,
conflict coins, monument sides) so variants can be tested with `--set Name=value` in the CLI.
