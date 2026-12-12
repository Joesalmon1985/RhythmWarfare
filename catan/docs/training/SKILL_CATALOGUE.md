# Strategic skill catalogue (12 Dec 2026)

76 skills: CATAN (CAT, 26), Outbreak (OUT, 20), Cradle (CRA, 18) and cross-game skills of the combined modes (X, 12).
Sources and their keys are in [STRATEGY_RESEARCH.md](STRATEGY_RESEARCH.md); the audit behind every "Today" line is
[AI_CAPABILITY_AUDIT.md](AI_CAPABILITY_AUDIT.md); the methods are defined in
[TRAINING_APPROACH.md](TRAINING_APPROACH.md). Human advice is a hypothesis: a skill counts as real for our games only
when its measure shows that the recommended play wins more.

## How to read an entry

Heading: ID, name, **tier**, **importance** for winning (high, medium, low), **cost** to build its probe and a first
training round (S up to 2 hours, M half a day, L more than a day).

* **Tier.** B basic tactical; I intermediate strategic; A advanced (several turns ahead, or modelling other players).
* **Do / Why.** What a competent player does, the rationale, source keys, evidence grade (E measured or
  mathematical, C consensus, O one author).
* **Inputs.** What the skill needs and whether the network has it: *given* (an input today), *derivable* (computable
  from inputs but not provided, so the flat network must learn it slot by slot), *missing*.
* **Today.** H = heuristic players, N = networks. "Unknown" means nothing has tested it.
* **Measure.** REG rollout regret on tagged positions; EXACT an exact check; STAT a per-game statistic; H2H whole
  games.
* **Positions.** MINE(x) positions found in natural games by a detector that uses public information only; PHASE all
  decisions of a phase; BUILD a constructed position.
* **Train.** RBC rollout-labelled behaviour cloning; PPO-S full-game reinforcement learning started from tagged
  positions; AUX an auxiliary prediction target; OBS new inputs first; ACT needs an action-space change; FULL only
  through whole-game learning.

---

## CATAN

### CAT-01 Production valuation · B · high · S
* **Do.** Value a corner by its pips, weighted by resource. **Why.** Pips/36 is the chance of income per roll; one
  cost model weights wheat 1.22, ore 1.10, wood and brick 0.98, sheep 0.73 [RG][BRV][DZ] (E).
* **Inputs.** Hex pips given; per-action pips by resource given as action features.
* **Today.** H yes (weighted pips, three fixed weight sets). N yes through the features; weights by plan unknown.
* **Measure / train.** REG on setup and settlement decisions (shared with CAT-08). RBC. No separate work.

### CAT-02 Number and resource diversity · B · medium · S
* **Do.** Spread over numbers; duplicate a number only on resources that are spent together. **Why.** Covering 4, 5,
  6, 8, 9, 10 pays on 24 rolls of 36; duplicates give feast-or-famine hands [RG][NMS] (E, C).
* **Inputs.** Resource novelty given (action feature); number overlap derivable.
* **Today.** H resource diversity only. N unknown.
* **Measure / train.** REG on setup, split by number overlap of the chosen corner. RBC with CAT-08. OBS: one feature
  "new numbers added".

### CAT-03 Robber placement and steal target · I · high · S
* **Do.** Score hexes by (settlements + 2 x cities) x pips, mine excluded; hit the true leader's key hex and the
  resource their route needs; steal from the hand most likely to hold what I need [DZ][CB][RG] (E, C).
* **Inputs.** Given (board, exact hands, points). Action features carry buildings, pips, top points at the hex, the
  victim's hand size.
* **Today.** H part: pips x points weight, never my own hex; steals from the highest points, ignoring what the hand
  holds. N unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.007 ± 0.003 win probability per robber move (rollouts, balanced continuation, 1,000 selection positions, 4 players); development 0.008, N without votes 0.009. Small; not trained.
* **Measure / train.** REG on MINE(robber move, 2+ candidate hexes with opponents). STAT: share of robber moves on
  the leader. RBC. OBS (small): the victim's count of the resource my goal lacks.

### CAT-04 Seven-risk hand management · B/I · medium · S
* **Do.** End the turn at 7 cards or fewer when a build or supply trade allows; otherwise weigh the chance of a 7
  before my next turn [BP][JW] (E). An RL agent learned this unaided [HC].
* **Inputs.** Own hand given; rolls until my next turn derivable (player count).
* **Today.** H no (ends the turn "saving" at any hand size). N unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.022 ± 0.003 at the first turn end above 7 cards with a build legal; development 0.028, N without votes 0.020. Trained by RBC: no regret change, and every fine-tune lost whole games.
* **Measure / train.** STAT: cards lost to 7s per game; turns ended above 7 with a legal build. REG on MINE(end of
  turn, hand above 7, a build or trade legal). RBC.

### CAT-05 Discard choice · B · low · S
* **Do.** Keep the cards of the next build; shed surplus. (C)
* **Inputs.** Given. **Today.** H yes (goal-aware). N unknown.
* **Measure / train.** REG on PHASE(discard). RBC only if the probe shows regret.

### CAT-06 Supply and harbour trades · B · medium · S
* **Do.** Convert surplus at 4:1, 3:1 or 2:1 to finish a build or to get under 7; check the bank first. **Why.** If
  every needed card costs 1.5 cards the cheapest victory rises from 30 to 46 cards [B2] (E).
* **Inputs.** Given. **Today.** H part (toward its one goal, 4 a turn). N unknown.
* **Measure / train.** EXACT: builds reachable by supply trades this turn and not made. RBC.

### CAT-07 Goal selection · B · high · S
* **Do.** Choose what to build or save for from the hand and the board. (C)
* **Inputs.** Given. **Today.** H yes (value / missing cards). N yes by imitation and PPO.
* **Measure / train.** REG on PHASE(main, 2+ affordable builds). RBC.

### CAT-08 Opening pair, starting hand and road direction · I · high · M
* **Do.** Choose the two settlements as a pair (complementary resources and ratios, about equal wood and brick, 3:2
  ore to wheat), take a useful starting hand from the second, point each road at a spot that will stay free, and
  allow for the snake order [NMS][CST][BFB] (E for the simulations, C).
* **Inputs.** Board given; "spots likely to remain" derivable.
* **Today.** H part: each settlement scored alone; road toward the best spot within 3 edges, no contest check. N
  unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.040 ± 0.004 per setup decision, the largest of the CATAN skills measured; development 0.047, N without votes 0.045. RBC lowered it to 0.036 but lost whole games (worst at 3 players).
* **Measure / train.** REG on PHASE(setup): candidates = top 8 corners, rollouts are whole games so use many seeds.
  RBC. The largest single CATAN decision; rollouts with heuristic continuations are cheap.

### CAT-09 Scarcity and harbour plans · I · medium · M
* **Do.** Take a resource that is scarce on this board; plan a 2:1 harbour for an over-produced resource [RG][CST]
  (C). Port starts won 6 of 33 in one small sample [VF] (weak E): treat as open.
* **Inputs.** Derivable (board-wide pips per resource; my production per resource is used inside features only).
* **Today.** H part (harbour bonus scaled by my production; no scarcity). N unknown.
* **Measure / train.** REG split by board scarcity. OBS: board pips per resource, my pips per resource. Then RBC.

### CAT-10 Archetype choice and switching · I/A · high · L
* **Do.** Pick road, city-and-cards, hybrid or harbour play from the board and from what others do; switch when a
  race is lost [RG][CVP][B2] (E for costs, C).
* **Inputs.** Derivable. **Today.** H no (style is fixed per seat). N unknown; its three votes let it mix styles.
* **Measure / train.** STAT: build mix against board type; H2H against each style. FULL; RBC helps because the three
  advisors are the candidate set ("which style is right here").

### CAT-11 Expansion races and contested spots · I · high · M
* **Do.** Build all the roads to a contested spot in one turn; do not start a race I will lose [NM17][NMS] (C).
* **Inputs.** Derivable (distances to open spots for each player); hands given.
* **Today.** H no (no opponent distance). N unknown; poorly represented.
* **Measure / train.** REG on MINE(open spot within 2 roads of two players). OBS: per open spot, my and the nearest
  rival's road distance. Then RBC.

### CAT-12 City timing · I · high · S
* **Do.** Upgrade the best settlement early unless a spot must be taken first. **Why.** 5 cards against 12; doubling
  the best settlement about equals the 3rd and 4th together [B3] (E).
* **Inputs.** Given. **Today.** H part (fixed bias per style). N unknown.
* **Measure / train.** REG on MINE(city and settlement both affordable). STAT: turn of first city. RBC.

### CAT-13 Development cards: buying and Knight timing · I · high · S
* **Do.** Buy toward Largest Army plus a point or two, then stop; keep a Knight to free a hex; play it before the
  roll when the robber sits on me [B2][RG] (E for the deck maths).
* **Inputs.** Deck size and played cards given. **Today.** H part (Knight only to take the Army or free a hex with 3+
  pips). N unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.012 ± 0.003 when a Knight is playable before rolling; N without votes 0.003. RBC lowered it to 0.004-0.006, but every fine-tuned network lost whole games.
* **Measure / train.** REG on MINE(Knight playable before the roll) and MINE(card or build affordable). RBC.

### CAT-14 Largest Army race · I · medium · S
* **Do.** Count Knights played and held; take or defend the 2 points when it decides the game [RG][CVP] (C).
* **Inputs.** Given. **Today.** H part (bias when one Knight short). N unknown.
* **Measure / train.** REG on MINE(two players within one Knight). RBC.

### CAT-15 Longest Road race and defence · A · medium · M
* **Do.** Count roads, see a one-turn takeover coming, cut a rival's road with a settlement, do not claim it too
  early [B2][BP][NM17] (C; early claim disputed).
* **Inputs.** Road lengths given; takeover threat and cut points derivable.
* **Today.** H part (pull when within 2). N unknown; poorly represented.
* **Measure / train.** REG on MINE(holder's lead of 1 or less). OBS: longest-road change per road action, rival's
  roads-to-overtake. Then RBC.

### CAT-16 Monopoly, Year of Plenty, Road Building timing · I · medium · S
* **Do.** Play them when they yield a point or secure a spot; Monopoly late on the most-held resource [RG][NM17] (O).
* **Inputs.** Given (exact hands make the Monopoly yield known).
* **Today.** H part (Monopoly at 3+ cards, Year of Plenty to finish a goal). N unknown.
* **Measure / train.** EXACT: Monopoly yield taken against the best available. REG on MINE(card playable). RBC.

### CAT-17 Trade answers · I · high · S
* **Do.** Accept when it helps me more than the proposer; refuse the leader; check whether the trade lets them win
  this turn [CB][BP] (C).
* **Inputs.** Given. **Today.** H part (value margin; refuses a proposer at 8+ points). N unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.001 ± 0.002 on trade answers: already competent against this teacher. Not trained.
* **Measure / train.** REG on PHASE(trade response): two candidates, so cheap and clean. RBC.

### CAT-18 Trade offers · I · medium · L
* **Do.** Offer on my own turn for cards I use at once, to players who are not my rival [CB][RG] (C).
* **Inputs.** Given. **Today.** H 1-for-1 only. N limited to 230 catalogue offers, 3 a turn.
* **Measure / train.** STAT: offers accepted, builds enabled per offer. ACT for richer offers. Every strong CATAN
  agent restricts trading [HC][GK]; low priority.

### CAT-19 True-leader assessment · A · high · M
* **Do.** Rank players by points, production, unplayed cards, and road and army swings, not visible points alone
  [CB][NM17] (C).
* **Inputs.** Derivable. **Today.** H no (visible points only). N unknown.
* **Measure / train.** AUX: predict each seat's final points and the winner; report calibration. Feeds CAT-03, 17, 21.

### CAT-20 Win this turn · A · high · S
* **Do.** Each turn check whether builds, supply trades, a Knight for the Army, a road for Longest Road and hidden
  points reach 10 now [BP][CVP] (C).
* **Inputs.** Given. **Today.** H no (one build at a time). N unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** N regret 0.023 ± 0.003 at the first main decision of a turn with 7+ points; development 0.030. RBC: no change. The exact probe (wins missed) was not run.
* **Measure / train.** EXACT: a small in-turn search finds positions with a forced win; count those missed. RBC on
  the search's line. Cheap, objective, decisive when it applies.

### CAT-21 Stop a win · A · high · M
* **Do.** Each turn check who can win on their next turn (assume an unknown card may be a point); redirect the
  robber, refuse trades, cut a road, contest the Army [CB][CVP] (C).
* **Inputs.** Derivable. **Today.** H part (robber weight on points, trade refusal). N unknown.
* **Measure / train.** REG on MINE(an opponent at 8+ visible points). RBC. Depends on CAT-19.

### CAT-22 Tempo and saving · A · medium · L
* **Do.** Decide between a small build now and a larger one in two turns; keep the initiative [C1v1][B3] (O).
* **Inputs.** Given. **Today.** H part (will not spend cards a much better goal needs). N unknown.
* **Measure / train.** REG on MINE(affordable small build conflicts with a goal one card short). FULL.

### CAT-23 Blocking and denial placement · A · medium · M
* **Do.** Between similar options take the one that removes a rival's best spot or cuts their route [NMS][C1v1] (O).
* **Inputs.** Derivable. **Today.** H no. N unknown; poorly represented.
* **Measure / train.** REG on MINE(a legal spot is within 2 roads of a rival). OBS as CAT-11. Then RBC.

### CAT-24 Development-card inference · A · low · M
* **Do.** Track what has been played; treat long-held cards as points or Monopoly [JW][RG] (C).
* **Inputs.** Played cards and counts given; "turns held" missing.
* **Today.** Absent. **Measure / train.** AUX: predict hidden points per seat (a target only, never an input). OBS:
  turns each unplayed card has been held (public).

### CAT-25 Negotiation, concealment, table politics · A · not applicable
* Resource hands are open and there is no free communication. Not expressible; recorded so it is not re-proposed.

### CAT-26 Player-count adaptation and paired turns · I · medium · S
* **Do.** Later settlements are worth more at 3 players, blocking more at 4 [B3]; at 5-6 use the paired action phase
  to build and to shed cards (our 2025 rule). No strategy data found for 5-6 (O).
* **Inputs.** Given. **Today.** H no. N: 1.62x at 3 players to 2.14x at 6.
* **Measure / train.** H2H per player count; STAT: builds in the paired phase. FULL.

---

## Outbreak

Numbers below are Outbreak's (cures of 4 cards standalone, 3 in CATAN + Outbreak, 5 in the match).

### OUT-01 Treat priority and chain prevention · B · high · S
* **Do.** Rank 3-cube cities by "card due soon", "next to another 3", then links; bring two adjacent 3s both to 2
  before taking one to 0; clean up after an outbreak [TTC][SE] (C; one player's 3,500 games: 22% wins when a splash
  city was redrawn, 59.7% overall [BGA-stats]).
* **Inputs.** Given. **Today.** H yes (danger x draw risk x chain size). N follows the vote.
* **Measure / train.** STAT: outbreaks and chain outbreaks per game. REG on MINE(two linked cities at 3). RBC.

### OUT-02 Movement and action economy · B · high · S
* **Do.** Plan all the turn's actions first; treat, move, treat beats treat, treat when the next city is worse; use
  hospital hops [MARK][AM][SE] (C).
* **Inputs.** Given. **Today.** H yes (beam search over the turn). N follows the vote.
* **Measure / train.** STAT: cubes treated and distance covered per action. REG at PHASE(first action of a turn).

### OUT-03 Hand limit and discards · B · medium · S
* **Do.** Shed the off-colour card; play an event to free a slot; keep a colour a teammate is collecting [SE] (O).
* **Inputs.** Given. **Today.** H yes (least evaluation loss). N follows the vote.
* **Measure / train.** REG on PHASE(discard). RBC if regret shows.

### OUT-04 Cure execution · B · high · S
* **Do.** With a full set, reach a hospital and cure at once. (C)
* **Inputs.** Given. **Today.** H yes (cure prospect shrinking with distance). N unknown.
* **Measure / train.** EXACT: turns in which a cure was reachable and not made. STAT: turns from full set to cure.

### OUT-05 Infection-deck model · I · high · S
* **Do.** Treat the known top set as the live threats, the discard pile as safe until the next surge, never-drawn
  cities as safe except as a surge's strike [LUD][KP] (E).
* **Inputs.** Given (known top, discard, surge chance). Nested sets after several surges: check.
* **Today.** H yes (draw-risk factor). N follows the vote.
* **Measure / train.** REG split by whether the threatened city is in the known top set. AUX: predict next spread
  cities (target only). A probe first: does `KnownTop` keep older known sets?

### OUT-06 Surge timing and insurance · I/A · high · M
* **Do.** When a surge is likely this draw, cut 3-cube cities in the discard pile to 2 before the turn ends; keep the
  struck city's neighbours low and hold Quarantine Order or Rapid Response for the redraw [KP][QS] (E: surge chance
  per turn 0.2 rising to 1 through a pile; the struck city is redrawn the same turn in 15-33% of surges).
* **Inputs.** Given. **Today.** H part (discard counted "before a surge"; events between Strike and Recycle by rule).
  N unknown.
* **Measure / train.** REG on MINE(surge chance 0.33 or more, a 3-cube city in the discard). STAT: outbreaks within
  one turn of a surge. RBC.

### OUT-07 Card conservation · I · high · S
* **Do.** Fly or build only with cards that do not reduce any colour's cure prospects; count discards per uncured
  colour [SE][BGA-tips] (C; the failure that stopped generic search agents [TAGT]).
* **Inputs.** Hands and discard given; "cards of this colour left" derivable.
* **Today.** H part (evaluation penalty, and a penalty when a colour can no longer be cured). N unknown.
* **Measure / train.** EXACT: cards of an uncured colour spent on flights or hospitals per game; games where a colour
  became incurable. REG on MINE(flight with a needed colour is legal). RBC.

### OUT-08 Colour assignment · A · high · M
* **Do.** Settle who collects which colour by mid-game; funnel cards to that seat [SE][KP] (E for the arithmetic:
  with 4 players each draws about 3 cards of a colour, so transfers are required).
* **Inputs.** Given. **Today.** H part (convex "best holder" term). N unknown.
* **Measure / train.** STAT: holder concentration per colour over time; cards given toward the top holder. REG on
  PHASE(share decisions). RBC.

### OUT-09 Share logistics · A · high · M
* **Do.** Plan the meeting over both players' turns; a receiver needing one card and the cure has two moves spare
  [SE] (E). Winning agents shared 96% more than a scripted baseline [RHEA1].
* **Inputs.** Given. **Today.** H part (meeting-distance term; one player's turn only). N unknown.
* **Measure / train.** STAT: shares per game, turns from "both hold the pieces" to the cure. REG on MINE(giver and
  receiver within 3 links). RBC; rollouts capture the two-turn effect the beam search cannot.

### OUT-10 Hospital network · I · medium · S
* **Do.** Build 2-4 hospitals far apart and where the curer will stand [SE][RHEA1] (C; disputed how many).
* **Inputs.** Given. **Today.** H yes (hospital and coverage terms). N follows the vote.
* **Measure / train.** STAT: hospitals built, mean distance to the nearest hospital. REG on MINE(build legal).

### OUT-11 Role use · I · high · M
* **Do.** Use the ability every turn it pays: Field Surgeon starts on a 3-cube city, Geneticist receives cards,
  Sentinel parks on the hub of the threat, Courier stays linked to the collector, Coordinator moves the treater,
  Navigator and Builder spend off-city cards [MARK][BGA-tips][PAI] (C).
* **Inputs.** Given. **Today.** H yes for single actions (legal actions and evaluation). N unknown.
* **Measure / train.** STAT: win rate by role present (the CSV has it) and ability uses per turn. REG split by role.

### OUT-12 Event timing · I/A · medium · S
* **Do.** Quarantine Order or Rapid Response on the struck city between Strike and Recycle; Lockdown on a hot stack
  at a high rate; flights and Field Clinic to finish a cure [SE][LUD] (O; hold or spend disputed).
* **Inputs.** Given. **Today.** H yes (explicit rules). N follows the vote.
* **Measure / train.** STAT: events unplayed at defeat; cubes prevented per event. REG on PHASE(event windows).

### OUT-13 Cure-versus-contain balance · I · high · M
* **Do.** Work on cures unless a cube threatens an outbreak or chain [SE][KP]. **Why.** In agents, cure-only lost
  fast, survive-only rarely won, the mix won 29% against 8% [RHEA1] (E).
* **Inputs.** Given. **Today.** H part (three fixed weightings: containment 48%, balanced 39%, research 22%). N can
  arbitrate between the three votes; unknown.
* **Today, measured (12 Dec, [skill_m1](../results/skill_m1/SUMMARY.md)).** Choosing the turn's plan among containment, balanced, research and the network by rollouts lifts a 4-player team from 21.0% (containment) and 23.8% (network) to 29.7% wins. Fine-tuning the network on 1,094 rollout labels (274 turns) changed nothing measurable.
* **Measure / train.** REG at PHASE(first action of a turn) with the three advisors' choices as candidates: "which
  style is right now". RBC. The clearest route to a network above its teacher.

### OUT-14 Eradication judgement · A · low · S
* **Do.** Finish a cured strain only if it costs a turn or two and no cure is delayed [SE][TTC] (O, disputed).
* **Inputs.** Given. **Today.** H no explicit rule. N unknown.
* **Measure / train.** REG on MINE(cured strain with 3 or fewer cubes left).

### OUT-15 Cube-supply watch · I · medium · S
* **Do.** Watch the lowest supply; it was the best defensive term in agent work [RHEA1] (E).
* **Inputs.** Given. **Today.** H yes (low-supply term). N unknown.
* **Measure / train.** STAT: defeats by cubes (5% of trio games, 8% in CATAN + Outbreak).

### OUT-16 Turn order and team planning · A · high · L
* **Do.** Plan around who acts before the next spread and the next surge; do not walk into a 3-cube city at the end
  of a turn; plan only as far as the next likely surge [MARK][SE][RHEA2] (E: best horizon 3-5 player turns;
  randomising turn order cut a scripted baseline 68%).
* **Inputs.** Whose turn given; "teammates acting before the next surge" derivable.
* **Today.** H no (one player's turn). N unknown; poorly represented.
* **Measure / train.** REG with rollouts 3-5 turns long. RBC. OBS: per seat, turns until it acts.

### OUT-17 Deck clock and endgame · A · high · M
* **Do.** Turns left = deck / 2; near the end, plan every remaining turn; after the last surge ignore safe cities
  [UBG][LUD] (C). Better agents lose to the deck, not to outbreaks [RHEA2].
* **Inputs.** Deck size and surges drawn given. **Today.** H no explicit clock. N unknown.
* **Measure / train.** STAT: defeats by empty deck (10% in CATAN + Outbreak); cures missing at that point. REG on
  MINE(deck of 12 or fewer). RBC.

### OUT-18 Calculated risk · A · medium · M
* **Do.** Accept an isolated outbreak when servicing it costs about two turns; never accept a chain [SE] (O,
  disputed).
* **Inputs.** Given. **Today.** H implicit in weights. N unknown.
* **Measure / train.** REG on MINE(isolated 3-cube city 3+ moves away, a cure step available).

### OUT-19 Role combinations · A · medium · L
* **Do.** Coordinator carries the Field Surgeon; Courier feeds the Geneticist; a team needs one cure accelerator and
  one containment role [PAI][BGA-stats] (E).
* **Inputs.** Given. **Today.** Absent as plans. **Measure / train.** STAT: win rate by role pair. FULL; depends on
  OUT-16.

### OUT-20 Player-count adaptation · I · high · M
* **Do.** With more players expect fewer turns each, thinner hands and more meetings [KP][PAI] (E).
* **Inputs.** Given. **Today.** H no. N: 49% at 2-4 players, 4% at 5-6 (never trained there).
* **Measure / train.** H2H per player count. FULL, with 5-6 players in training.

---

## Cradle

Cradle's own numbers: science scores k(k+1)/2 per symbol plus 8 per set; conflicts 2/3/5 for a win and -1/-1/-2 for
a loss; selling gives 3/4/5 coins; buying costs 2 (raw) or 3 (manufactured).

### CRA-01 Payment and coin floor · B · medium · S
* **Do.** Keep enough coins to open era II; do not buy in era I without a discount [CM][ZT] (C).
* **Inputs.** Given. **Today.** H part (liquidity bonus). N unknown.
* **Measure / train.** STAT: rounds in which nothing was affordable. REG.

### CRA-02 Marginal points · B · high · S
* **Do.** Compare each pick with the era's baseline points per card; justify anything below it [CM][VF] (E).
* **Inputs.** Given (score changes by category are action features). **Today.** H yes. N yes.
* **Measure / train.** REG on PHASE(all). RBC.

### CRA-03 Chains · B/I · medium · S
* **Do.** Prefer a prerequisite when its successor is otherwise expensive; do not take a weak card for a chain alone
  [CM][TG10] (C, disputed).
* **Inputs.** Given. **Today.** H yes. N yes (builds chains more often).
* **Measure / train.** STAT: chain builds per game. REG.

### CRA-04 Build, stage or sell · B · medium · S
* **Do.** Sell rarely: when nothing is affordable, for the coin floor, or to deny [SBG21][KP] (E: top players sell
  0.71 cards a game).
* **Inputs.** Given. **Today.** H yes. N yes (rarely sells).
* **Measure / train.** STAT: sells per game. REG.

### CRA-05 Era I economy · I · high · S
* **Do.** Get access to every good; own what neighbours lack, buy what they have; one of each manufactured good
  [CM][KP] (C; how many cards disputed). Buying manufactured goods costs 3 here, so owning them is worth more.
* **Inputs.** Given. **Today.** H yes. N yes (3.6 raw cards against 1.9-2.9).
* **Measure / train.** REG on PHASE(era I). STAT: coins paid to neighbours.

### CRA-06 Military posture · I · high · S
* **Do.** Win by one shield; contest eras II and III; concede a neighbour who out-commits me and beat the other
  [BYP][SBG21] (E). Era I wins are worth 2 plus a coin here.
* **Inputs.** Given. **Today.** H part (expected conflict points against current shields). N yes (4.0 wins to 1.3
  losses); margin unknown.
* **Measure / train.** STAT: winning margin in shields, shields per conflict point. REG on MINE(shields within 1 of a
  neighbour, rounds 4-6).

### CRA-07 Science commitment and sets · I · high · M
* **Do.** Commit early or abstain; complete sets first. **Why (Cradle maths).** The nth copy of a symbol adds n; a set
  adds 8: 1/1/1 = 11, 2/2/2 = 25, 3/3/3 = 42, four of one symbol = 10 (E). Totals are bimodal in the source game
  [SBG21].
* **Inputs.** Given. **Today.** H part (potential term; the scientific style scores 0.75x, the weakest). N unknown;
  it wins without visible science, which is a problem in the match, where a set is a cure.
* **Measure / train.** STAT: sets per game, games with 0 against 4+ symbols. REG on MINE(a card completes a set).
  RBC.

### CRA-08 Monument timing and abilities · I · medium · S
* **Do.** Build stages when the hand is weak or a denial is available; keep a stage for a dead final hand; use the
  free build on an expensive card [BYP][KP] (O, disputed).
* **Inputs.** Given. **Today.** H yes. N yes (63% completion).
* **Measure / train.** REG on MINE(stage affordable). STAT: card value tucked.

### CRA-09 Coin management and who to pay · I/A · medium · S
* **Do.** Spend coins on cards worth more than 1 point per 3; when both neighbours sell a good, pay the one who
  benefits least [CM][7WG] (O).
* **Inputs.** Given (left/right payment splits are separate actions). **Today.** H part (dislikes paying, no choice
  of whom). N unknown.
* **Measure / train.** EXACT: among equal-cost splits, share paid to the higher-scoring neighbour. REG.

### CRA-10 Guilds and era III counting · I · high · S
* **Do.** In era III count each option's net points, including growth still to come next door [BYP][CM] (C).
* **Inputs.** Given. **Today.** H part (one step). N yes (12.4 guild points against 3-6).
* **Measure / train.** EXACT: last pick of era III against the best immediate score. REG on PHASE(era III).

### CRA-11 Commerce cards · I · low · S
* **Do.** Take them as support; era III ones only at a high multiplier [CM][SBG21] (E, O).
* **Inputs.** Given. **Today.** H yes. N unknown. **Measure / train.** REG.

### CRA-12 Reading neighbours · A · high · M
* **Do.** Adapt to what the neighbours produce, fight over and collect [KP][TG10] (C).
* **Inputs.** Given (every city, relative seats). **Today.** H part (production "buyable next door", shields). N
  unknown.
* **Measure / train.** H2H against tables of one style (all militaristic, all scientific). AUX: predict each
  neighbour's final score by category.

### CRA-13 Denial · A · medium · M
* **Do.** Value a pick as my gain plus the loss to contenders; bury or sell the card the next seat needs; weight the
  seat that receives my hands in two eras [VF][TBW][TG10] (E argument: at 3 players a point denied to both equals a
  point scored; weaker at larger tables).
* **Inputs.** Given. **Today.** H part (weight 0.2, next seat). N unknown.
* **Measure / train.** REG on MINE(a card in hand is worth 6+ to the next seat and 2 or less to me). RBC.

### CRA-14 Hand tracking and returning hands · A · medium · M
* **Do.** Remember each hand; at small tables take the card that will not return and defer what others cannot afford
  [VF][ZT] (O; exact at 3 players).
* **Inputs.** **Missing** beyond the last hand passed. **Today.** Absent.
* **Measure / train.** OBS first: cards seen this era by the hand they were in (legitimate memory). Then REG at 3-4
  players with and without the inputs. Memory raised reward in a drafting-game agent [RW].

### CRA-15 Anticipating simultaneous picks · A · medium · L
* **Do.** Predict what neighbours take this round (a late military snipe, a set-completing symbol) [BYP][KP] (O).
* **Inputs.** Cities given; who passed which hand derivable. **Today.** Absent.
* **Measure / train.** AUX: predict the next seat's pick from the hand I pass (target only). Depends on CRA-14.

### CRA-16 Cross-era planning and flexibility · A · medium · L
* **Do.** Stay open in era I, read what comes back, pivot [MC][SBG21] (O).
* **Inputs.** Given. **Today.** H no. N part (learned that production saves coins later). **Measure / train.** FULL.

### CRA-17 Player-count adaptation · I · medium · S
* **Do.** Military and denial count most at 3 players [BYP][SBG19] (weak E).
* **Inputs.** Given. **Today.** N 2.58x at 3 players to 3.73x at 7; 96.5% at 2 players.
* **Measure / train.** H2H per player count.

### CRA-18 Balanced versus specialised portfolio · A · medium · L
* **Do.** Focus on two or three categories; expect two attractors, military-civic-guild and science [SBG21] (E, 3
  players).
* **Inputs.** Given. **Today.** N sits in the first attractor. **Measure / train.** STAT: score by category of winners.
  FULL with self-play, which needs both profiles in the opponent pool.

---

## Cross-game skills (CATAN + Outbreak, and the three-game match)

No human sources: these come from our rules. Rationale and baselines are from `docs/combined`, `docs/trio`,
`docs/match`.

### X-01 Industry or science in the draft · I · high · M
* **Do.** Choose between a production card (extra CATAN cards for the rest of the match) and a science symbol (toward
  a cure) by danger and by what is still uncured. **Why.** Science gives 59-87% of cures under match rules; the
  trio incentives lift a tendency from 4.2% to 29.6% of seats won.
* **Inputs.** Public; no trio network inputs exist. **Today.** H yes (weights per tendency). N none: shipped networks
  played plain lose 94%.
* **Measure / train.** REG on PHASE(draft in a match) with team survival and with match win as two scores. RBC, then
  PPO-S.

### X-02 Science cure: timing and strain choice · I · high · S
* **Do.** Cure the strain that removes the most danger, or the one a conventional cure is furthest from.
* **Today.** H yes (formula). N none. **Measure / train.** REG: at most 4 candidates, cheap.

### X-03 Knight: medical or competitive · I · medium · S
* **Do.** Clear a district when it frees production or removes a 3-cube threat; otherwise robber and Army.
* **Today.** H yes (0.24-0.46 medical Knights a seat by tendency). N follows the tendency vote.
* **Measure / train.** REG on MINE(Knight playable, a district at 3 cubes or holding my building).

### X-04 Protecting productive districts · I · medium · S
* **Do.** Weigh my districts, others' and the leader's when treating. **Today.** H yes (tendency weights). N follows.
* **Measure / train.** STAT: resources lost to infection (8.7-8.9 a seat). REG on Outbreak turns.

### X-05 Placement that survives infection and resets · A · medium · M
* **Do.** Avoid infected districts; under match rules concentrate production on two spots, because the next CATAN
  game starts from the two that gathered most. **Today.** H part (placement caution); the reset incentive is absent.
* **Inputs.** Goods gathered per spot: missing. **Measure / train.** STAT: goods gathered by the two best spots. OBS.

### X-06 Cities as hospitals · I · low · S
* **Do.** Prefer a city where a hospital helps the cure route. **Today.** Absent. **Measure / train.** REG.

### X-07 Danger-aware effort · A · high · M
* **Do.** Shift effort to the shared threat as defeat nears and back to the race when it recedes.
* **Today.** H yes (team care rising with danger). N unknown (the combined value head is no better than a constant).
* **Measure / train.** AUX: predict collective defeat; report calibration. REG split by danger level.

### X-08 Cooperation dilemmas · A · high · L
* **Do.** Not prescribed. Observe free-riding, withholding the last cure, reciprocity, specialisation.
* **Today.** Tendency AIs only: opportunistic 1.11x and self-interested 1.09x of fair share against 0.94x for
  altruistic and pragmatic.
* **Measure.** STAT per seat: medical Knights on others' districts, treats away from own buildings, cures
  contributed, wins; contribution against win share. No training target.

### X-09 Match planning across three CATAN games · A · high · L
* **Do.** Most CATAN wins takes the match, Cradle score breaks ties, the third game runs to the end.
* **Inputs.** Missing (no match inputs). **Today.** Absent. **Measure / train.** H2H matches. FULL after a trio
  network exists.

### X-10 Industry allocation · B · low · S
* **Do.** Point either/or goods at the resource I lack. **Today.** H yes. **Measure / train.** REG; few candidates.

### X-11 Tempo across the three clocks · A · medium · L
* **Do.** The match ends when every strain is cured and era III is scored: a leader wants it to end, a trailer does
  not. **Today.** Absent except last-cure withholding. **Measure / train.** STAT: cure timing against the leader's
  CATAN wins. FULL.

### X-12 Cross-game denial · A · low · M
* **Do.** Deny a rival's industry or science in the draft. **Today.** H part (next seat). **Measure / train.** REG.
