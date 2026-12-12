# Strategy research summary (12 Dec 2026)

Human strategy advice for CATAN, Pandemic and 7 Wonders, read as **hypotheses to test** against our own engines.
Outbreak and Cradle are original games; section "Does it apply to us?" under each game lists what transfers and
what does not. The skills themselves are in [SKILL_CATALOGUE.md](SKILL_CATALOGUE.md); source keys in square brackets
are defined at the end of each section.

Evidence grades: **E** measured or mathematical, **C** agreement between experienced players, **O** one author.

Reading limits: the Reddit thread was read as its post body only (a link list); the boardgame.business Pandemic
primer is a parked domain and could not be read; BoardGameGeek threads were blocked; the Robilliard MCTS paper for
7 Wonders was read only through secondary descriptions.

## 1. CATAN

### What the sources agree on

* **Initial placement decides most.** Sum the pips, weight them by resource, spread across numbers, plan the pair of
  settlements together and point the road at a spot that will still be free (E for the arithmetic, C for the rest)
  [RG][NMS][CST][B3][BRV]. Mean pips of a player's 1st to 5th building fall 11.95, 9.15, 6.73, 5.27, 4.07 in a
  4-player model, so good spots go quickly [B3].
* **Resource weights depend on the plan.** One cost model gives wheat 1.22, ore 1.10, wood and brick 0.98, sheep 0.73
  [BRV]; ore and wheat are worth about three times more on an army route than on a road route.
* **Cities early, and a mixed route wins fastest.** A city costs 5 cards against 12 for two roads and two
  settlements; doubling the best settlement roughly equals the 3rd and 4th settlements together [B3]. The cheapest
  expected victory is about 30 cards: Longest Road, two cities, one settlement and three development points [B2].
* **Development cards have a sweet spot.** The base deck is 14 Knights, 5 points, 2 each of Road Building, Year of
  Plenty and Monopoly. Three Knights take 5.2 draws on average; cost per development point is lowest at 2-3 points
  and rises after that [B2].
* **The robber and the 7.** Robber damage per roll is (settlements + 2 x cities) x pips / 36; aim at the true leader's
  key hex [DZ][CB]. A 7 comes on 6 rolls in 36, so ending a turn above 7 cards is a priced risk; champions model it
  explicitly [BP][JW].
* **The leader is not the player with the most visible points.** Count production, unplayed development cards, road
  and army swings and ports; check each turn who can win next turn, and whether you can win now [CB][NM17][CVP].
* **Trading is leverage.** Trade on your own turn for cards you use at once, refuse the leader, price scarce cards
  high [CB][RG]. Card tracking is called the mark of top players [NM17].

### Where they disagree

* Wheat first [BRV] or ore first [NMS]. Longest Road as a fast route [NM17][B2] or an early mistake that draws fire
  [BP]. Fair trades [RG] or trades tilted your way [CV]. Early cities [B3] or early development cards to hide
  strength [NM17].
* Port starts: one top-level guide says a good port is nearly required [CB]; a 50-game sample found port starts won 6
  of 33 [VF]. The winner had the best starting pips in only 24 of 50 games [VF].

### Does it apply to us?

| Advice | In our CATAN |
|---|---|
| Placement, valuation, archetypes, cities, development-card maths, robber, 7 risk, win and block checks | Applies in full |
| Hand tracking | Not needed: every AI sees exact resource hands (recorded project rule). Only development-card inference remains |
| Hiding resources, bluffing, table talk, paying to avoid a block, objecting to others' trades | Not expressible: no free communication; trades are propose, answer, confirm |
| Rich offers and counter-offers | Engine accepts any bundle, but the network offers from 230 fixed bundles (1-2 cards a side, 3 a turn); heuristics offer 1 for 1 |
| 5-6 player special building phase | We use the 2025 paired-player rule: the paired player builds, trades with the supply and may play one development card, without rolling |
| 1v1 advice [C1v1] | We play 3-6 players; use only its general points (scarcity, blocking, win checks) |
| Turn-order roll-off, harbour geometry | Seeded first player; fixed harbour positions with shuffled types |

### Prior AI work and what it suggests

* **Search on top of a policy works.** Rollout search on a trained policy won 47 of 100 games against three copies of
  the same policy [HC]. Expert Iteration improved each round (second iteration 58% against the first) and a
  move-level network was easier to learn than a whole-board value [DC].
* **Trading is the unsolved part.** Every strong result removes or restricts player trading [HC][GK][DC].
* **Spatial encodings matter.** Board tensors or attention over tiles, not flat slots [CTR][HC][GK].
* **Training against one fixed opponent over-fits** [GK]. Our CATAN network was trained only against three heuristics.
* Nobody found used scenario-based training or auxiliary targets for CATAN.

Sources:
[NM17] https://medium.com/@noahmiller400/17-advanced-tactics-to-win-more-settlers-of-catan-2d9280b7fa4b ·
[NMS] https://readmedium.com/ultimate-strategy-guide-to-starting-settlements-in-catan-2a55be1819be ·
[RG] https://remptongames.com/2021/08/08/the-ultimate-catan-strategy-guide-top-tips-to-win-more-at-catan/ ·
[B1] https://boardgameanalysis.com/the-102-ways-to-win-at-catan-part-i ·
[B2] https://www.boardgameanalysis.com/the-143-ways-to-win-at-catan-part-ii/ ·
[B3] https://www.boardgameanalysis.com/the-143-ways-to-win-at-catan-part-iii/ ·
[BRV] https://www.boardgameanalysis.com/what-is-the-strategic-value-of-each-catan-resources/ ·
[BFB] https://www.boardgameanalysis.com/the-fair-catan-board-quest/ ·
Reddit link list https://www.reddit.com/r/Catan/comments/1jp0z7e ·
[CB] https://blog.colonist.io/catan-strategies-beginner-intermediate-advanced ·
[C1v1] https://blog.colonist.io/ranked-1v1-comprehensive-strategy-guide-colonist-io ·
[CST] https://blog.colonist.io/guide-to-catan-starting-strategies ·
[CVP] https://blog.colonist.io/how-to-gain-victory-points-in-catan ·
[BP] https://blog.colonist.io/bo-peng-interview ·
[CV] https://catanvanguard.substack.com/p/how-i-became-a-catan-national-champion ·
[JW] https://vaultgames.com.au/blogs/news/3-strategies-for-success-in-competitive-catan-insights-from-2022-qld-champion-joshua-wright ·
[VF] https://vbfelix.github.io/posts/0005-settlers-of-catan ·
[DZ] https://divisbyzero.com/2010/01/06/playing-the-probabilities-in-settlers-of-catan/ ·
[HC] https://settlers-rl.github.io/ ·
[GK] https://arxiv.org/abs/2008.07079 ·
[DC] https://www.lamsade.dauphine.fr/~cazenave/papers/DeepCatan.pdf ·
[CTR] https://github.com/bcollazo/catanatron ·
HexMachina https://arxiv.org/html/2506.04651v2

## 2. Pandemic (for Outbreak)

### What the sources agree on

* **Only cures win, and the player deck is the fixed clock.** A simulation of 9 million decks gives 25-26 team turns
  at every player count [KP]. Treat only what threatens an outbreak or a chain [SE][KP].
* **Play the infection deck, not the cubes.** After an epidemic the discard pile goes back on top: those cities are
  the live threats, the current discard is safe until the next epidemic, never-drawn cities are safe except as the
  epidemic's bottom card. About 80% of infection draws hit a city that is already infected [KP][LUD].
* **Epidemic timing is countable.** With 10-card piles the chance of an epidemic on a turn rises 0.2, 0.25, 0.33, 0.5,
  1 through the pile [QS]. The city struck by an epidemic is redrawn in the same turn in 15-33% of epidemics,
  depending on the discard size and the rate [QS][KP].
* **Chains lose games.** Rank 3-cube cities by "card due soon", then "next to another 3", then links; bring two
  adjacent 3s both to 2 before taking one to 0 [TTC].
* **Do not burn cure cards.** Flying on a card of an uncured colour is the classic error; count discards per colour
  [SE][BGA-tips]. Generic search agents could not win until the cure cost was cut to 2-3 cards, because they spent
  cards for short-term gain [TAGT].
* **Sharing is the costliest operation** and has to be planned across several players' turns [SE]. Winning agent play
  used the share action 96% more than the scripted baseline [RHEA1].
* **A team needs one cure accelerator and one containment role** [PAI][BGA-stats].

### Where they disagree

* Clear a city fully or just remove the third cube. Accept an isolated outbreak to save two turns, or delay the first
  outbreak as long as possible. Eradication: never at a cure's expense, or undervalued. Hold events for emergencies
  or spend them early. Whether 2 or 4 players is easier (agents: 2 players clearly easier [PAI]).

### Does it apply to us?

| Advice | In Outbreak |
|---|---|
| Clocks, cure first, deck model, surge timing, chains, card discipline, colour assignment, meetings, turn order, endgame | Applies. Numbers differ: cures need 4 cards (3 in CATAN + Outbreak, 5 in the match), spread track 2,2,2,3,3,4,4, 4-6 surges (6 or 8 in the match), 24 cubes, 8 outbreaks, 6 hospitals |
| Deck memory as a memory skill | Given: the observation carries the known top set, the discard pile and the surge chance. The skill is using it. Whether nested sets after several surges are fully represented needs a probe |
| Free card passer (give any card) | No such role. The Courier shares the current city's card with a neighbouring city |
| Medic (treat all, auto-clear cured) | Field Surgeon treats 2 (all once cured); nothing is cleared automatically |
| Cheap curer (4 of 5) | Geneticist swaps one off-colour card into the set |
| Blocker covering neighbours | Sentinel protects only its own city |
| Mover | Coordinator moves another pawn one link, or swaps places with any pawn |
| Free builder | Builder still discards a card, of the city's colour |
| Event recycler, forecast, removing an infection card | No such role or events. Our events: Emergency Flight (to a hospital city), Field Clinic, Lockdown (one spread card fewer), Quarantine Order (one city, one turn), Rapid Response (2 cubes). Events may be played between a surge's Strike and Recycle |
| Player-count effects | Stronger here: standalone 5-6 players win about 4%. The match rules give 5-6 players 5 actions |
| Table talk and consensus | Not relevant: hands are open and each seat decides alone |

### Prior AI work and what it suggests

* **Planning beats evaluation.** The same heuristic won 2.27% as a greedy one-step player and up to 34% inside a
  planner that scored goal states by 100 sampled rollouts [PAI].
* **Repeated stochastic evaluation beats long horizons.** Best horizon 3-5 player turns; 15 turns was 33-42% worse
  [RHEA2]. Macro-actions (move and treat, move and cure, meet and share) and a fixed "never reduce cure ability" card
  rule were needed [RHEA1].
* **Deck sampling must respect the pile structure** [RHEA2]. Our `Sandbox` does this.
* **More players hurt agents** because short horizons ignore teammates' plans [PAI].
* No published neural or reinforcement-learning Pandemic agent with results was found.

Sources:
required primer (unreadable, parked domain) https://boardgame.business/2013/10/25/pandemic-strategy-primer/ ·
[TTC] https://tickettocarcassonne.com/pandemic/ ·
[BGA-tips] https://en.doc.boardgamearena.com/Tips_pandemic ·
[SE] https://boardgames.stackexchange.com/questions/2372/what-are-good-general-strategies-for-pandemic ·
[LUD] https://theludarium.com/articles/pandemic-strategy/ ·
[QS] https://www.quantifyingstrategy.com/2023/08/will-i-draw-epidemic-card-in-pandemic.html ·
[KP] https://www.kingpandagames.com/pandemic-strategy/ ·
[BGA-stats] https://forum.boardgamearena.com/viewtopic.php?t=25373 ·
[MARK] http://boardgamestrategy.blogspot.com/2011/01/pandemic.html ·
[AM] https://assortedmeeples.com/how-to-win-pandemic-board-game ·
[DBC] https://diceboardcards.wordpress.com/2013/08/16/how-to-win-pandemic-on-hard-mode-heroic-a-review/ ·
[UBG] https://ultraboardgames.com/pandemic/tips.php ·
[JB] https://jboger.substack.com/p/pandemic ·
[PAI] https://cdn.aaai.org/ojs/7443/7443-52-10775-1-2-20200923.pdf ·
[RHEA1] https://arxiv.org/abs/2103.11388 ·
[RHEA2] https://arxiv.org/abs/2103.15090 ·
[TAGT] https://www.diva-portal.org/smash/get/diva2:1669877/FULLTEXT02 ·
[DDD] https://github.com/uozuAho/pandemic_ddd

## 3. 7 Wonders (for Cradle)

### What the sources agree on

* **Size the economy to need.** Access to every good, own what the neighbours lack, buy what they have; one of each
  manufactured good at most [CM][KP][BGA7]. Too many raw cards go with losing in top-player data, though weakly
  [SBG21].
* **Military by the minimum margin.** The margin is worth nothing; three cards for 18 points is 6 a card, five or six
  cards is 3-3.6 a card [BYP][CM]. In 3-player top play, zero shields averages -5.83 net and one shield -2.97
  [SBG21].
* **Science is all or nothing.** Two green cards in era I and a path to about six, or stop at 0-2; science totals are
  bimodal [CM][KP][SBG21]. Complete sets come first.
* **Deny through the monument.** Bury the card the next player needs under a stage; weight denial toward the player
  who receives your hands in two eras of three [TBW][KP][TG10].
* **Track hands.** At three players every hand returns, so after one round you know where most cards are; take what
  will not return and defer what opponents cannot afford [VF][ZT].
* **Era III is arithmetic.** Count each option's net points including what it denies [BYP][CM].
* **Two winning profiles at the top of 3-player play:** military + civic + guild, and near-pure science [SBG21].

### Where they disagree

* How many resource cards (3-4 or 6-7). Military in era I or not. Finish the monument early or late. Whether chains
  are worth planning. Whether science is weak or strong at three players.

### Does it apply to us?

| Advice | In Cradle |
|---|---|
| Economy, neighbour reading, minimum-margin military, denial, monument timing, hand tracking, era III counting | Applies |
| Science arithmetic (squares + 7 a set) | **Different.** Cradle scores k(k+1)/2 per symbol and 8 per set: 1/1/1 = 11, 2/2/2 = 25, 3/3/3 = 42, four of one symbol = 10. Depth pays less and sets pay more than in the source game, so "sets first" is stronger here. In the match a completed set is also a cure |
| Military values (+1/+3/+5, -1) | **Different.** Wins 2/3/5 plus a coin, losses -1/-1/-2. Era I military is worth more here; an era III loss costs double |
| Sell for 3 coins | 3, 4, 5 coins by era; coins score 1 per 3 |
| Buy any good for 2 | Raw 2, manufactured 3: owning manufactured goods is worth more here |
| Choosing which neighbour to pay | Expressible: the engine offers every cheapest left/right split |
| Remembering every hand seen | Not in the inputs: the observation holds the current hand and the last hand passed |
| Looking at the discard pile | Hidden except during a discard-pile build |
| 2-player variant | Different: a neutral third city plays by a fixed seeded rule |
| Specific cards, wonders, guild counts | Not applicable: own catalogue (148 cards, players + 1 of 9 guilds, 7 monuments with 3 stages a side) |

### Prior AI work and what it suggests

* **Search needs a set-aware value.** In another drafting game, one-step look-ahead with a score heuristic beat MCTS
  using the same heuristic [TAG-SG]. Our Cradle network's value head is the natural leaf evaluator.
* **Self-play gains are slow.** A PPO self-play agent's new versions won only 27-29% against three copies of the
  previous version (25% is parity) [BJ]. Its authors also found that showing the face-down discard pile leaked
  information.
* **Memory of past hands helps reward** (+14 points in a drafting-game DQN) [RW].
* **Board assignment contributes more outcome variance than deck order**, so evaluate with mirrored seeds and seats
  [SFS]. Our paired evaluations already do this.
* **Set-collection rewards are discovered late** (about 100,000 games for a science victory in a self-play system for
  the two-player game) [ZEUS]. This matters for science cures in the match.
* MCTS with determinised hands beat rule-based players and experienced people [ROB] (secondary description only).

Sources:
[CM] https://cardboardmountain.com/7-wonders-strategy/ ·
[BYP] https://boostyourplay.com/7-wonders-intermediate-strategy-gameplay-guide/ ·
[7WG] https://7wondersgame.com/strategy/ ·
[BGA7] https://en.doc.boardgamearena.com/Tips_sevenwonders ·
[SBG21] https://www.sbgames.org/proceedings2021/ComputacaoFull/216981.pdf ·
[SBG19] https://www.sbgames.org/sbgames2019/files/papers/ComputacaoShort/196631.pdf ·
[VF] https://vivafringe.wordpress.com/2018/10/26/7-wonders-tips-for-3-player/ ·
[TG10] https://thethoughtfulgamer.com/2020/05/05/10-strategy-tips-for-7-wonders/ ·
[KP] https://www.kingpandagames.com/7-wonders-strategy/ ·
[ZT] https://zatu.com/blogs/features/7-wonders-tips-tricks ·
[TBW] https://theboardgamingway.com/?p=6332 ·
[MC] https://meeplescorner.co.uk/blogs/meeple-musings/how-to-win-7-wonders-a-pro-players-strategy-guide ·
[JK] https://jefftkaufman.substack.com/p/squared-scoring-in-games ·
[ROB] https://link.springer.com/doi/10.1007/978-3-319-14923-3_5 ·
[ZEUS] https://arxiv.org/abs/2406.00741 ·
[BJ] https://github.com/Bjonze/seven_wonders ·
[SFS] https://arxiv.org/abs/2503.02686 ·
[TAG-SG] https://ludii.games/citations/COG2021-4.pdf ·
[RW] https://arxiv.org/abs/2310.20654

## 4. What the research changes in our approach

1. **Use search as the teacher, not more scripted rules.** In all three genres the measured gains came from rollouts
   or planning on top of an existing policy, then (in CATAN) distilling the result. Our networks already give a
   policy to roll out; our engines replay exactly. This is the core of
   [TRAINING_APPROACH.md](TRAINING_APPROACH.md).
2. **Short horizons, many samples.** Three to five turns with repeated sampling beat long plans in the cooperative
   game; rollouts must re-randomise hidden order the way `Sandbox` does.
3. **Card discipline in Outbreak and science sets in Cradle are the delayed-payoff skills** that greedy players and
   plain reinforcement learning both miss. They get explicit probes.
4. **Do not try to learn negotiation.** Nobody has, and our action space does not express it. Trade answers (accept or
   reject) are a clean two-way decision and stay in scope.
5. **Evaluate against more than the training opponents**, with paired seeds and seats.
