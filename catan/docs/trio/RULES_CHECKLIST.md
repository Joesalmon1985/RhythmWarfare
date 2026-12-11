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
| 6 | Collective defeat unchanged | `CombinedGame` (unchanged) → `TrioGame.Finish` | `An_outbreak_defeat_is_a_defeat_for_everyone` |
| 6 | Three-game win: survival + three eras + 10 VP on an eligible turn; may exceed 10 while waiting | `Combined.Catan.VictoryGate` replaced in the `TrioGame` constructor (cures ≥ `CuresToWin` and, with `RequireEras`, `Cradle.IsOver`) | `Ten_points_and_every_cure_do_not_win_until_all_three_cradle_eras_are_complete`; `Whole_matches_keep_every_invariant_and_winners_meet_all_three_conditions`; `TrioInvariants` (a winner implies the three conditions) |
| 6 | Cradle winner and score sheets recorded separately | `TrioGame.CradleWinners`, `CradleScore(p)`, `CradleFinished` event | `Eras_change_after_six_rounds…` |
| 7 | Information: observations expose only permitted information | `TrioObservation` (wraps `CombinedObservation`, `CradleObservation`) | `Drafting_choices_stay_hidden…` |
| – | Deterministic replays, state hash, rewind | `TrioReplay`, `TrioGame.StateHash`, `TrioSession.Rewind` | `Replays_rebuild_the_exact_state_and_sessions_match_the_runner`, `The_same_seed_gives_the_same_match` |
| – | Illegal actions change nothing | `TrioGame.Apply` / `IsLegal` | `Rejected_actions_change_nothing`; `TrioInvariants.ProbeIllegal` in validation |
| – | Existing modes unchanged | no source change in Catan/Outbreak/Combined/Cradle engines | `Existing_modes_keep_their_hash_lists`; full hash lists compared in `docs/trio/RESULTS.md` |
