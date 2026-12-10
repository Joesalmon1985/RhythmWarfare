# Rules compliance checklist

Sources read: *CATAN – The Game* rulebook (2025, CN3081, "6th edition") and *CATAN 5–6 Player Extension*
rulebook (2025, CN3082, with the new **Paired Players** rule that replaces the Special Building Phase), plus
the catan.com FAQ. Where the FAQ still describes the old Special Building Phase, the 2025 5–6 rulebook wins.

Code: `G` = `src/Catan.Engine/Core/Game.cs`, `B` = `Core/Board.cs`. Tests are in `tests/Catan.Tests/`.

## Board and components

| Rule | Implemented | Tested |
|---|---|---|
| 19 hexes (3 hills, 4 forest, 4 pasture, 4 fields, 3 mountains, 1 desert) | `B: BaseTerrainCounts` | `BoardTests.Base_board_components_match_the_rules` |
| 30 hexes for 5–6 (5/6/6/6/5/2) | `B: ExtTerrainCounts` | `BoardTests.Extended_board_components_match_the_5_6_rules` |
| 18 number discs; 28 for 5–6 | `B: BaseNumberSequence`, `ExtNumbers` | same two tests |
| Variable setup: discs in A–R order counterclockwise from a corner, skipping the desert | `B: Generate`, `BoardTopology.SpiralOrder` | `Base_numbers_follow_the_official_spiral_sequence` |
| 9 harbours (4×3:1 + one 2:1 each); 11 for 5–6 (5×3:1, 2×wool, one each other) | `B: BaseHarbours`, `ExtHarbours` | component tests, `Harbours_are_coastal_and_never_share_an_intersection` |
| Graph with ids for hexes, vertices, edges; independent of Unity | `BoardTopology` | `Topology_has_expected_counts`, `Topology_is_a_consistent_graph` |
| Beginner (fixed) layout | `B: BoardLayout.Beginner` | `Beginner_layout_has_correct_components` |
| 19 cards per resource; 24 for 5–6 | `G: ctor` | `InventoryTests.Supply_and_pieces_match_the_rules` |
| 25 dev cards (14 K, 5 VP, 2 RB, 2 YoP, 2 Mono); 34 for 5–6 (20/5/3/3/3), shuffled finite deck | `G: ctor` | same test, `Deck_is_shuffled_per_seed` |
| 15 roads, 5 settlements, 4 cities per player | `G: RoadPieces…` | same test, `Cannot_upgrade_an_opponents_settlement_or_exceed_piece_limits` |
| Robber starts on the desert | `B: InitialRobberHex` | `Supply_and_pieces_match_the_rules` |

## Setup

| Rule | Implemented | Tested |
|---|---|---|
| Highest roll starts (modelled as a uniform seeded draw) | `G: ctor FirstPlayer` | `Setup_is_snake_order_from_the_first_player` |
| Settlement + road clockwise, then reverse order | `G: _setupOrder` | same |
| Distance rule in setup; road must touch the new settlement | `G: IsLegal` | `Setup_settlements_obey_the_distance_rule_and_roads_touch_the_new_settlement` |
| Starting resources from the second settlement only (also in 5–6, FAQ Q1) | `G: Execute PlaceSettlement` | `Only_the_second_settlement_yields_starting_resources` |

## Turn

| Rule | Implemented | Tested |
|---|---|---|
| Production phase: optional dev card, then roll | `Phase.PreRoll` | `Only_one_development_card_per_turn_and_knight_before_rolling` |
| Settlement 1, city 2 cards; robber hex produces nothing | `G: Produce` | `Settlements_produce_one_and_cities_two`, `Robber_blocks_production_of_its_hex` |
| Shortage: nobody gets it, unless only one player is affected (gets what remains) | `G: Produce` | `Shortage_for_several_players…`, `Shortage_for_a_single_player…` |
| 7: no production; more than 7 cards → discard half rounded down | `G: StartSevenResolution` | `Rolling_seven_produces_nothing_and_requires_discards_above_seven` |
| Robber must move to a new hex (desert allowed); steal 1 random card; choose victim if several; skip empty hands | `G: MoveRobber/StealFrom` | `RobberTests.*` |
| No trading before the robber is resolved (FAQ Q54) | phase order | `No_trading_or_building_before_the_robber_is_resolved` |
| Action phase: trade, build, play a dev card, any order | `Phase.Main` | building/trade tests |
| Domestic trade only with the turn player; no gifts, no like-for-like | `G: IsLegal ProposeTrade` | `TradeTests.*` |
| Maritime 4:1, 3:1 generic harbour, 2:1 matching harbour; only own harbours | `G: MaritimeRate` | `Maritime_rates_are_four_three_and_two`, `Opponents_harbours_do_not_help` |
| Costs: road, settlement, city, dev card | `Core/Types.cs: Costs` | `Costs_are_paid_to_the_supply`, `Cannot_build_without_resources` |
| Roads connect; cannot build past an opponent's building | `G: RoadConnects` | `Roads_must_connect_and_cannot_pass_an_opponent_building` |
| Settlements need own road + distance rule | `G: CanPlaceSettlementAt` | `Settlements_need_a_road_and_the_distance_rule` |
| City replaces own settlement; piece returns | `G: BuildCity` | `Costs_are_paid_to_the_supply` |
| Piece limits | `G: *Left` | `Cannot_upgrade_an_opponents_settlement_or_exceed_piece_limits` |

## Development cards

| Rule | Implemented | Tested |
|---|---|---|
| Not on the turn bought; one per turn; before rolling or in the action phase | `G: HasPlayableDevCard`, `CanPlayDev` | `Bought_cards_cannot_be_played_the_same_turn`, `Only_one_development_card_per_turn…` |
| Knight: move robber, steal; no discards | `PlayKnight` | `Knight_does_not_trigger_discards` |
| Road Building: 2 free roads (fewer if out of pieces) | `PlayRoadBuilding` | `Road_building_places_two_free_roads`, `…with_one_piece_left…` |
| Year of Plenty (Invention): 2 cards from the supply (as many as it holds) | `PlayYearOfPlenty` | `Year_of_plenty_*` |
| Monopoly: all cards of one type from every player | `PlayMonopoly` | `Monopoly_takes_every_card_of_the_type` |
| VP cards hidden, count when you reach 10 (even if bought this turn) | `TotalVictoryPoints` | `Victory_point_cards_are_hidden_but_count…` |
| Cannot buy from an empty deck | `IsLegal BuyDevCard` | `Development_cards_cannot_be_bought_from_an_empty_deck` |

## Longest Road (Longest Route) and Largest Army

| Rule | Implemented | Tested |
|---|---|---|
| ≥ 5 continuous roads; longest single route (branches, loops) | `G: ComputeLongestRoad` | `Needs_five_roads`, `Branches_count…`, `Loops_count…` |
| Opponent buildings interrupt; own don't | `G: Dfs` | `Opponent_settlement_interrupts…` |
| Must have more to take it; ties don't | `G: UpdateLongestRoad` | `Ties_do_not_take_the_tile_but_more_does` |
| Broken: holder keeps it if still (tied) longest; else unique longest ≥5 takes it; else back to supply | `G: UpdateLongestRoad` | `Broken_holder_still_tied…`, `Broken_holder_overtaken…` |
| Breaking via a real settlement build | `G: PutSettlement` | `Building_a_settlement_with_Apply_breaks_an_opponents_road` |
| Largest Army: 3 knights, more to take it | `G: UpdateLargestArmy` | `Largest_army_needs_three_knights…` |

## Victory

| Rule | Implemented | Tested |
|---|---|---|
| 10 VP at any point during your turn wins immediately | `G: CheckWin` | `Reaching_ten_on_your_turn_wins_immediately` |
| Only on your own turn; starting a turn with 10 wins before rolling (FAQ Q74/Q75) | `G: CheckWin` after `StartTurn` | `A_player_with_ten_points_off_turn_wins_only_when_their_turn_starts` |

## 5–6 players: Paired Players (2025)

| Rule | Implemented | Tested |
|---|---|---|
| Player 2 is the third player to the left of player 1; markers pass left | `G: StartTurn` | `Paired_player_is_third_to_the_left_and_markers_pass_left` |
| Player 1 takes a normal turn; a win ends the game before player 2 acts | `G: EndTurn`, `CheckWin` | `Player_one_win_ends_the_game_before_player_two_acts` |
| Player 2 takes an Action phase: build, trade with the supply, play 1 dev card; may not trade with players; does not roll | `InPairedPhase`, `CanProposeTrade` | `Player_two_builds_and_trades_with_the_supply_but_not_with_players` |
| Dev cards bought as player 2 are playable as player 1 and vice versa | `BoughtTurn < Turn` | `Player_two_may_play_one_development_card…` |
| Player 2 can win during their part | `CheckWin` uses `TurnOwner` | `Paired_player_can_win_during_their_action_phase` |

## Engine integrity

| Property | Tested |
|---|---|
| Illegal actions / wrong player rejected, state unchanged | `LegalityTests.*`, invariant tests |
| Every listed legal action is legal | `Every_listed_legal_action_is_accepted_by_IsLegal` |
| Hidden information never in observations or the public log | `HiddenInfoTests.*` |

## Assumptions and deviations

1. **Starting player**: "highest roll starts" is modelled as a uniform seeded choice (statistically identical).
2. **Harbour positions** are fixed, evenly spaced coastal edges (gaps of 3–4 edges, as on the printed frame);
   harbour *types* are shuffled. The 2025 rules print harbours on frame pieces; exact frame geometry is not reproduced.
3. **5–6 number discs** are placed randomly and re-drawn until no 6 and 8 are adjacent. The official 5–6 A–Z
   disc order could not be read from the rulebook text, so the spiral is used for the base board only.
4. **Beginner layout** is the classic starter board of earlier editions (only offered for 3–4 players).
5. **Domestic trading** is modelled as: the turn player proposes a bundle; each player who holds the requested
   cards accepts or rejects in seat order; the proposer confirms one acceptor or cancels. Players who lack the
   requested cards cannot accept and are skipped (resource hands are public in this variant). Counter-offers are
   modelled as new proposals by the turn player. The engine places no limit on proposals; AI policies limit themselves.
6. **Discarding** is one card per action, players in seat order from player 1 (simultaneous in the real game;
   all hands are public here, so the order leaks nothing).
7. **VP cards** are never "played"; they count automatically toward a win on your own turn, which is equivalent
   to revealing them when you reach 10.
8. **Privileged information**: all resource hands are visible to every AI (project requirement).
