# CATAN + Outbreak + Cradle – rules checklist (rule → code → test)

Rules: `docs/trio/RULES.md`. Code: `src/Trio.Engine`. Tests: `tests/Trio.Tests` (`dotnet test tests/Trio.Tests`).
Integrity campaign: `catan trio-validate` (results in `docs/trio/RESULTS.md`).

| # | Rule | Code | Test(s) |
|---|---|---|---|
| 1 | Separate economies: no resource, coin or card crosses between the games except through sections 4-5 | `TrioGame` only touches CATAN through `Bank`/`Hand` in `RollIndustry` and Outbreak through `ApplyCure`; CATAN trades, Cradle payments and Outbreak actions go to their own engines unchanged | `TrioEngineTests.Existing_modes_keep_their_hash_lists`; `CombinedInvariants`/`CradleInvariants` (card and resource conservation) inside `TrioInvariants.Check` after every action of every validation match |
| 2 | Setup: CATAN + Outbreak setup, Cradle setup, seat i = player i, separate seeds | `TrioGame` constructor, `TrioConfig.ToCombined/ToCradle` | `Settings_round_trip_through_text` |
| 3.1 | Industry first, before the roll | `TrioGame.Advance` (Combined stage, new CATAN turn) → `BeginIndustry` | `A_primary_turn_is_catan_then_outbreak_then_one_drafting_round_for_every_seat` |
| 3.1.3 | Paired phase inside the CATAN turn, no industry or Outbreak turn for the paired player | `CombinedGame` (unchanged); industry only for `Catan.Player1` | `With_five_players_the_paired_phase_stays_inside_the_catan_turn…` |
| 3.2 | The primary player's Outbreak turn follows the CATAN turn | `CombinedGame.Apply` (unchanged) | `A_primary_turn_is_catan_then_outbreak…` (one Outbreak turn per primary turn) |
| 3.3 | One drafting round for all players after the Outbreak turn; every seat chooses once | `TrioGame.PrimaryTurnEnded` → `StartDraftRound`; `Advance` (round resolved when Cradle's era/round changes) | `A_primary_turn_is_catan_then_outbreak…` |
| 3.3.1 | Choices hidden until all have chosen | `CradleGame` stores choices in `Pending`; `TrioObservation.Cradle` = `CradleObservation` (only `Chosen`) | `Drafting_choices_stay_hidden_until_every_seat_has_chosen` |
| 3.3.4 | Eras, conflicts at the end of each era, final scoring after era III, drafting stops, cards keep producing | `CradleGame` (unchanged); `TrioGame.PrimaryTurnEnded` skips drafting once `Cradle.IsOver` | `Eras_change_after_six_rounds_conflicts_are_resolved_and_cradle_is_scored_after_era_three` |
| 3.x | Draft frequency and rounds per phase are settings | `TrioConfig.DraftEvery`, `DraftRounds` | `Draft_frequency_and_rounds_per_phase_are_settings` |
| 4.1 | Count built raw and crafted cards; double counts 2; either/or counts 1; nothing else (starting good, commerce, monument stages switchable; purchases, discards, tucked cards never) | `Industry.Count` (reads `City.Built` and, when switched on, `StageDefs[0..Stages)`, `MonumentDef.StartGood`) | `IndustryTests.Symbols_are_counted_on_built_raw_and_crafted_cards…`, `Starting_goods_commerce_and_monument_production_count_only_when_switched_on` |
| 4.1 | Either/or type chosen by the owner before the rolls (a decision, recorded; none when all goods map to one resource) | `Industry.Allocations`, `TStage.Industry`, `TAction.Allocate`, `IndustryAllocation` event | `An_either_or_card_is_allocated_by_its_owner_before_the_rolls` |
| 4.2 | Configurable mapping (default timber→wood, clay→brick, bronze→brick, ore→ore, ink→ore, dye→wool, grain→wheat) | `TrioConfig.Mapping`, `ParseMapping` | `The_default_mapping_sends_each_cradle_good_to_its_catan_resource` |
| 4.3 | One roll per resource with n ≥ 1 symbols, P = 1 − 0.5ⁿ, seeded generator in the state; 0.5 configurable | `TrioGame.RollIndustry`, `TrioConfig.SuccessChance` (repeated multiplication, no `Math.Pow`), `IndustryBase`; generator hashed in `StateHash` | `No_symbol_means_no_roll_and_success_chances_follow_one_minus_half_to_the_n`, `One_n_and_double_symbols_give_the_expected_success_rates` (600 trials), `Rolls_are_deterministic_and_neither_disease_nor_the_robber_blocks_them` |
| 4.4 | A success gives exactly one card from the finite bank; empty bank gives nothing; at most 5 per turn (setting) | `RollIndustry` (`Bank[r]--`, `Hand[p][r]++`), `IndustryMaxCards` | `A_success_gives_exactly_one_card_from_the_bank_and_is_logged`, `An_empty_bank_gives_nothing_and_the_turn_cap_is_a_setting` |
| 4.5 | Neither disease nor the robber blocks it | `RollIndustry` ignores both | `Rolls_are_deterministic_and_neither_disease_nor_the_robber_blocks_them` |
| 4.6 | Every roll and result logged | `IndustryRoll`, `IndustryNoCard`, `IndustryAllocation` events | `A_success_gives_exactly_one_card…`, `An_empty_bank…` |
| 4.7 | One check per resource per primary turn, before the dice; none in the paired phase | `Advance` runs `BeginIndustry` once per CATAN turn for `Player1` | `Each_resource_is_checked_once_per_primary_turn_and_never_in_the_paired_phase` |
| 4.x | Industry can be switched off | `TrioConfig.Industry` | `Industry_can_be_switched_off` |
| 5 | Completed sets = min of the three symbol counts established in play | `TrioGame.EstablishedSets` (`City.Science[0..2]`) | `ScienceTests.A_completed_set_gives_one_cure…` |
| 5 | Each new set gives one cure for an uncured disease the player chooses; no hospital, action, cards; no cubes removed | `QueueScience`, `TStage.Cure`, `TAction.Cure`, `ApplyCure` | `A_completed_set_gives_one_cure_for_an_uncured_disease_the_player_chooses` |
| 5 | Several new sets give several cures; used sets tracked, never trigger twice | `SetsUsed[]` | `Two_new_sets_give_two_cures_and_a_set_never_triggers_twice` |
| 5 | Symbols are not consumed and still score | `ApplyCure` touches only Outbreak | `Science_symbols_still_score_normally_in_cradle` |
| 5 | Simultaneous discoveries: primary player first, then seat order; cured diseases cannot be chosen | `QueueScience(DraftPrimary)`; `IsLegal` (uncured only) | `Simultaneous_discoveries_start_with_the_primary_player_then_go_in_seat_order_and_skip_cured_diseases` |
| 5 | Wildcards allocated only at final scoring do not trigger | `EstablishedSets` ignores `Science[Sci.Any]` | `Wildcards_allocated_only_at_final_scoring_do_not_trigger` |
| 5 | Normal Outbreak consequences, eradication included | `OutbreakGame.DebugSetCured` (= the Cure action's state change: `Cured`, eradication check) + `Cured` log event | `A_science_cure_has_the_normal_outbreak_consequences_including_eradication` |
| 5 | Once all are cured further sets do nothing; survival resolves normally (no more draws) | `Advance` (Cure stage drops entries when `AllCured`), `ScienceSetWasted` | `Once_every_disease_is_cured_further_sets_do_nothing_and_no_cards_are_drawn` |
| 5 | Infection still blocks dice production after a science cure | CATAN + Outbreak rule unchanged | `Infected_districts_still_produce_nothing_after_a_science_cure` |
| 5 | Science cures can be switched off | `TrioConfig.ScienceCures` | `Science_cures_can_be_switched_off` |
| 5 | Conventional + science cures = cured strains | `TrioInvariants.Check` | every validation match |
| 6 | Collective defeat unchanged | `CombinedGame` (unchanged) → `TrioGame.Finish` | `An_outbreak_defeat_is_a_defeat_for_everyone` |
| 6 | Three-game win: survival + three eras + 10 VP on an eligible turn; may exceed 10 while waiting | `Combined.Catan.VictoryGate` replaced in the `TrioGame` constructor (cures ≥ `CuresToWin` and, with `RequireEras`, `Cradle.IsOver`) | `Ten_points_and_every_cure_do_not_win_until_all_three_cradle_eras_are_complete`; `Whole_matches_keep_every_invariant_and_winners_meet_all_three_conditions`; `TrioInvariants` (a winner implies the three conditions) |
| 6 | Cradle winner and score sheets recorded separately | `TrioGame.CradleWinners`, `CradleScore(p)`, `CradleFinished` event | `Eras_change_after_six_rounds…` |
| 7 | Information: observations expose only permitted information | `TrioObservation` (wraps `CombinedObservation`, `CradleObservation`) | `Drafting_choices_stay_hidden…` |
| – | Deterministic replays, state hash, rewind | `TrioReplay`, `TrioGame.StateHash`, `TrioSession.Rewind` | `Replays_rebuild_the_exact_state_and_sessions_match_the_runner`, `The_same_seed_gives_the_same_match` |
| – | Illegal actions change nothing | `TrioGame.Apply` / `IsLegal` | `Rejected_actions_change_nothing`; `TrioInvariants.ProbeIllegal` in validation |
| – | Existing modes unchanged | no source change in Catan/Outbreak/Combined/Cradle engines | `Existing_modes_keep_their_hash_lists`; full hash lists compared in `docs/trio/RESULTS.md` |
