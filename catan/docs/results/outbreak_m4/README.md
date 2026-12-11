# Outbreak M4 – neural network results

Recorded 2026-12-11; analysis in docs/outbreak/NETWORK.md.

* `bc_log.txt`: behaviour cloning from containment (10 rounds x 500 games).
* `ppo_log.txt`: PPO run 1 (self-play, entropy 0.003): degraded.
* `ppo2_selfplay_log.txt`: PPO run 2 (self-play, gentle settings): the shipped network is its best checkpoint.
* `ppo3_containment_mates_log.txt`: PPO run 3 (one network seat, containment teammates).
* `eval_fresh_seeds.txt`: every policy on seeds 20261215 (2,000 games each), whole team and one seat.
* `eval_confirm_seed20261299.txt`: containment vs the shipped network, 6,000 games on another seed set.
* `eval_5_6_players.txt`: 5-6 players (not trained on).
