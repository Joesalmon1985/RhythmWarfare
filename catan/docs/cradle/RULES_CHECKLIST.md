# Cradle – rules-compliance checklist

Every rule in [RULES.md](RULES.md) and every effect type of the catalogue, with the code that implements it and the
test that checks it. Tests: `tests/Cradle.Tests` (68 tests, `dotnet test tests/Cradle.Tests -c Release`). Engine
files are under `src/Cradle.Engine/`. Campaign checks: 10,000 random-play games and 10,000 AI-played games with
invariants after every action, illegal-move probes and replay checks (`docs/results/cradle_m4/`, 0 failures).

## Card kinds and effect types (owner's breadth list)

| # | Kind / effect | Catalogue data | Code | Test(s) |
|---|---|---|---|---|
| 1 | Seven goods, two families: raw (Clay, Timber, Ore, Grain) and manufactured (Bronze, Dye, Ink) | `prod:` on raw and crafted cards | `Core/Types.cs` `Res`; `City.AddCard` | `Seven_goods_in_two_families_with_single_double_and_either_or_producers` |
| 1a | Raw producers: single, double, either/or | `prod:Cl`, `prod:2Ti`, `prod:Cl/Ti` | `City.OwnFixed/OwnChoice`, `Payment.Options` | same; `Own_production_pays_and_either_or_units_choose_per_use` |
| 1b | Manufactured producers, each a different good | `prod:Br`, `prod:Dy`, `prod:In` | same | same |
| 2 | Military 1 / 2 / 3 shields | `shield:1..3` (eras I/II/III) | `City.Shields` | `Military_cards_give_one_two_or_three_shields` |
| 2a | Conflicts at each era end with both neighbours; wins 2/3/5, loss −1/−1/−2, +1 coin per win; ties nothing | config `WinPoints`, `LossPoints`, `ConflictCoins` | `CradleGame.EndEra` | `Conflicts_at_each_era_end_win_more_in_later_eras_and_a_loss_costs_points` |
| 3 | Commerce: cheaper buying left / right / both, raw-only or manufactured-only | `trade:raw@L=1`, `trade:raw@R=1`, `trade:crafted@LR=2`, `trade:raw@LR=1` | `City.Price`, `Payment` | `Commerce_discounts_lower_prices_per_side_and_family` |
| 3a | Coin income: flat, or per card of a colour you and/or neighbours own | `coins:4`, `coins:1*raw@SLR`, `coins:2*crafted@SLR` | `Scoring.ImmediateCoins`, `CradleGame.ResolveRound` | `Coin_income_cards_pay_flat_or_per_card_counting_this_rounds_cards` |
| 3b | Commerce producing any one raw / any one manufactured good, not buyable by neighbours | `prod:Cl/Ti/Or/Gr`, `prod:Br/Dy/In` on commerce | `City.AddCard` (not added to `SellFixed/SellChoice`) | `Commerce_production_is_private_and_cannot_be_bought` |
| 3c | End-game points-per-thing commerce | `end:1*colours@S`, `end:1*commerce@S` etc. | `Scoring.Score` (Commerce) | `Commerce_covers_discounts_income_private_production_and_end_scoring` |
| 4 | Money: starting coins 4 | config `StartCoins` | `CradleGame.Setup` | `Setup_deals_seven_cards_distinct_monuments_starting_coins_and_players_plus_one_guilds` |
| 4a | Coin costs on cards | `$1` in cost | `CardDef.CoinCost`, `LegalFor` | `No_two_buildings_of_one_name_chains_are_free_and_coin_costs_are_paid` |
| 4b | Paying neighbours; the seller receives the coins (after all payments) | – | `ResolveRound` | `Buying_pays_the_seller_who_keeps_its_production_for_other_buyers`, `Coins_received_this_round_cannot_pay_...` |
| 4c | Selling (discarding) a card for coins: 2 + era | config `SellBase` | `ResolveRound` | `Selling_gives_two_plus_the_era_in_coins_and_discards_the_card` |
| 4d | Coins from commerce, monuments and conflicts | `coins:` on cards and stages | `ResolveRound`, `EndEra` | `Coin_income_cards_...`, `Conflicts_...`, M4 campaign coverage ("coin effects") |
| 4e | Treasury points: 1 per 3 coins | config `CoinsPerPoint` | `Scoring.Score` | `Treasury_scores_one_point_per_three_coins_and_the_breakdown_adds_up` |
| 5 | Building with own production plus purchases | – | `Payment.Options` | `Own_production_pays_...`, `Buying_pays_the_seller_...` |
| 5a | Coin-only and free cards | cost `$1` or empty | `LegalFor` | `No_two_buildings_of_one_name_...` |
| 5b | No two buildings with the same name | – | `City.HasName`, `LegalFor` | same; invariant "no duplicate names" |
| 5c | Chains: owning the named earlier card makes the build free | `chainsFrom` column | `CradleGame.ChainFree` | same; `Civic_science_and_military_have_chains_and_science_has_three_symbols` |
| 5d | Production gained this round cannot pay this round's other builds; a card built this round cannot be bought this round | – | payments computed against start-of-round state in `ResolveRound` | `Coins_received_this_round_cannot_pay_and_a_card_built_this_round_cannot_be_bought_this_round` |
| 5e | Monument stage: the card is tucked face down and gives nothing else | – | `CradleGame.StageCards`, `Stage` action | `A_monument_stage_uses_a_hidden_card_that_gives_nothing_else`, `Observations_hold_only_copies_and_no_other_hands_or_hidden_cards` |
| 6 | Civic: flat points, with chains | `vp:n` | `Scoring.Score` (Civic) | `Civic_science_and_military_have_chains_...` |
| 7 | Science: three symbols; per-symbol triangular score + 8 per set of three | `sci:stars/healing/mechanics` | `Scoring.ScienceScore` | `Science_scores_triangular_counts_plus_eight_per_set_and_reports_new_sets` |
| 7a | Science chains | `chainsFrom` on science | `ChainFree` | `Civic_science_and_military_have_chains_...` |
| 7b | New science set reported (needed by the combined game) | – | `CEventType.ScienceSet`, `City.ScienceSets` | `Science_scores_..._and_reports_new_sets` |
| 8 | Guilds scoring from neighbours' cards, conflict tokens and monuments | `1*raw@SLR`, `1*defeats@LR`, `1*stages@SLR` ... | `Scoring.Score` (Guilds) | `Guilds_score_from_neighbours_conflicts_and_monuments`, `Guilds_score_from_neighbours_conflicts_monuments_and_one_is_a_science_wildcard` |
| 8a | One guild is a wildcard science symbol chosen at final scoring | `sci:any` | `Scoring.BestScience` | `Wildcard_science_is_placed_for_the_best_score` |
| 9 | Monuments: three stages per side, built in order | `M` lines | `City.AddStage`, `LegalFor` | `Stages_are_built_in_order_and_a_finished_monument_offers_no_more`, `Monuments_have_two_sides_and_every_required_ability` |
| 9a | Stage effects: points, coins, shields, production, science symbol | `vp`, `coins`, `shield`, `prod`, `sci:any` | `City.AddStage` | `Monuments_have_two_sides_...`, M4 coverage |
| 9b | Free build once per era | `freebuild` | `BuildFree` action, `City.FreeBuildUsed` | `Free_build_is_once_per_era` |
| 9c | Build from the discard pile | `discardbuild` | `Phase.DiscardBuild`, `BuildFromDiscard` | `Discard_build_lets_the_seat_build_a_discarded_card_free_after_the_round` |
| 9d | Play the last card of the era | `lastcard` | round 7 in `NextRound`, `IsChooser` | `Last_card_ability_plays_the_seventh_card_while_others_discard_it` |
| 9e | Copy a neighbour's guild | `copyguild` | `Scoring.CopyGuild` | `Copy_guild_takes_the_neighbour_guild_worth_most_at_final_scoring` |
| 10 | Score breakdown by category: military, treasury, monument, civic, commerce, guilds, science | – | `ScoreSheet` | `Treasury_..._and_the_breakdown_adds_up`; viewer tableau; CLI `cradle-play` |

## Game flow and information

| Rule (RULES.md section) | Code | Test(s) |
|---|---|---|
| §3 card counts: 7 per seat per era for 3–7 seats; players + 1 guilds | `Catalogue.Validate`, `EraCards` | `Every_table_size_gets_seven_cards_per_seat_per_era`, `Catalogue_parses_and_passes_its_structural_checks` |
| §4 setup: distinct monuments, seeded sides, 7 cards, 4 coins, guild draw | `CradleGame.Setup` | `Setup_deals_...`, `Same_seed_same_deal_and_fixed_monuments_and_sides_are_respected` |
| §6 simultaneous secret choice; nothing applies until all have chosen | `Pending`, `AfterCommit` | `Choices_stay_hidden_and_unapplied_until_every_seat_has_chosen` |
| §6 hands pass left in eras I and III, right in era II | `NextRound` | `Hands_pass_left_in_eras_one_and_three_and_right_in_era_two` |
| §6 the last card is discarded after round 6 | `EndOfRound` | `Last_card_ability_...`; invariant "card conservation" |
| §10 winner: most points, then most coins, else shared | `EndGame` | campaign checks (shared wins counted); invariant "winners" |
| §11 a player sees only their own hand, the hand they passed, public cities; not other choices this round, tucked cards or deck order | `CradleObservation` | `Observations_hold_only_copies_...`, `Inputs_do_not_change_when_hidden_information_changes`; viewer self-test "other hands hidden" |
| §12 two players: a neutral third city that takes a seeded random card, never decides and never wins | `NeutralChoice` | `Two_players_share_the_table_with_a_neutral_seat_that_never_decides_or_wins` |
| Illegal actions refused with the state unchanged | `CradleGame.Apply` | `Illegal_actions_are_refused_without_changing_the_state`; 267k probe rounds per campaign |
| Determinism: same seed and actions give the same game, also across processes and runtimes | `Rng`, `StateHash` | `Same_seed_and_policies_give_the_same_game`, `State_hash_is_the_same_in_every_process`, `Replay_and_rewind_reproduce_the_game`; Unity self-test determinism list |

## Leaders module ([LEADERS.md](LEADERS.md), on by default since 12 Dec 2026)

Tests: `tests/Cradle.Tests/LeaderTests.cs` (14), `tests/Trio.Tests` (`With_leaders_the_first_drafting_phase_...`).
Campaign: `docs/results/leaders_m1/validate.txt` (10,000 random-play Cradle games, 2,000 + 1,000 match-rule trio matches, 0 failures).

| # | Rule | Code | Test(s) |
|---|---|---|---|
| L1 | 30 original leaders with costs and effects; leader-only effects never on cards or stages; card names unchanged | `Catalogue.AddLeader`, `ParseEffects` (`cheap`, `toll`, `chaincoins`, `stagecoins`, `sellplus`, `leaderdisc`, THING `leaders`), `Validate` | `Catalogue_has_enough_original_leaders_with_valid_effects` |
| L2 | Setup: 4 leaders dealt per seat from the seed, 3 extra coins, era I hands dealt, draft begins | `CradleGame.Setup`, constructor | `Setup_deals_four_leaders_each_and_three_extra_coins_then_the_draft_starts` |
| L3 | Draft: keep one per pick, simultaneous; rest passed right; last one kept automatically; then the leader round | `ResolveDraft` | `The_draft_keeps_one_leader_per_pick_passes_the_rest_right_...` |
| L4 | Draft and leader choices hidden until all have chosen | `Pending`, `AfterCommit`, `CradleObservation` | `Draft_and_leader_choices_stay_hidden_until_every_seat_has_chosen` |
| L5 | Leader round at the start of each era: recruit (coins to the bank), stage, or sell for 3; payments before income; one play per seat per era; fourth leader lost | `BeginLeaderRound`, `ResolveLeaderRound`, `EndGame` | `Recruiting_pays_the_bank_...`, `A_leader_can_build_a_monument_stage_face_down_...`, `Every_era_starts_with_a_leader_round_...` |
| L6 | Leader discount; unaffordable leaders cannot be recruited | `City.LeaderCost`, `LegalFor` | `A_leader_discount_lowers_later_leader_costs_...` |
| L7 | `cheap:COLOUR` / `cheap:stage`: one good of the owner's choice off that payment only | `CradleGame.PayOptions` (wild either/or unit added for the payment) | `Cheap_leaders_take_one_good_off_a_colour_and_off_monument_stages` |
| L8 | `toll`, `chaincoins`, `stagecoins`, `sellplus` pay as described | `Income`, `LeaderBonus`, `ResolveRound` | `Toll_chain_and_sale_abilities_pay_extra_coins`, `A_leader_can_build_a_monument_stage_...` |
| L9 | Leaders score in their own category; shields, science, coins in theirs | `Scoring.Score` (`ScoreSheet.Leaders`), `City.AddLeader` | `Recruiting_pays_the_bank_...`; invariant "shields" |
| L10 | Inputs of a seat do not depend on other seats' hidden leaders | `CradleObservation`, `CDecision` | `Inputs_of_a_seat_do_not_depend_on_other_seats_hidden_leaders` |
| L11 | Every leader in exactly one place; abilities match recruited leaders; nothing left at the end | `CradleInvariants` | campaign (every action) |
| L12 | Determinism and replays; module off = old rules exactly; old replays read with the module off | `StateHash` (leader state only when on), `CradleConfigText.Read`, `TrioConfig.Parse` | `Leader_games_replay_exactly_...`, `Without_the_module_nothing_changes`, `State_hash_is_the_same_in_every_process` (module off, old constant), `Existing_modes_keep_their_hash_lists`; hash lists with `--cradle-set Leaders=false` identical to `docs/results/skill_m1/hashes_before.txt` |
