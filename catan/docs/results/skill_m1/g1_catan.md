skill-gate catan: 600 pairs (games 0..599), 4p, seed 2026121322, rollout stream 2026121312, continuation balanced, up to 6 candidates x 16 rollouts
  tags used: CAT-03,CAT-04,CAT-08,CAT-13,CAT-17,CAT-20; base = nn:catan_nn.bin in one seat (rotating), others from balanced/development/expansionist
  rollout player win rate 0.415 ± 0.020; base 0.552 ± 0.020
  paired difference -0.137 ± 0.027 (90% interval -0.182 to -0.092) -> NO-GO
  final VP: rollout 8.21, base 8.85; tagged decisions per game 38.5, changed from the network's choice 43.1%
  67s wall, 1.7s per pair on one thread

skill-gate catan: 600 pairs (games 0..599), 4p, seed 2026121322, rollout stream 2026121312, continuation balanced, up to 6 candidates x 16 rollouts, switch only when best beats the network's choice at z=1.65
  tags used: CAT-03,CAT-04,CAT-08,CAT-13,CAT-17,CAT-20; base = nn:catan_nn.bin in one seat (rotating), others from balanced/development/expansionist
  rollout player win rate 0.575 ± 0.020; base 0.552 ± 0.020
  paired difference 0.023 ± 0.023 (90% interval -0.014 to 0.061) -> UNCLEAR
  final VP: rollout 8.88, base 8.85; tagged decisions per game 41.0, changed from the network's choice 6.5%
  71s wall, 1.8s per pair on one thread

skill-gate catan: 600 pairs (games 0..599), 4p, seed 2026121322, rollout stream 2026121312, continuation balanced, up to 6 candidates x 64 rollouts, switch only when best beats the network's choice at z=1.65
  tags used: CAT-03,CAT-04,CAT-08,CAT-13,CAT-17,CAT-20; base = nn:catan_nn.bin in one seat (rotating), others from balanced/development/expansionist
  rollout player win rate 0.653 ± 0.019; base 0.552 ± 0.020
  paired difference 0.102 ± 0.025 (90% interval 0.061 to 0.142) -> GO
  final VP: rollout 9.10, base 8.85; tagged decisions per game 41.3, changed from the network's choice 8.8%
  289s wall, 7.2s per pair on one thread

(network-as-continuation variant, 200 pairs x 16 rollouts: stopped after 10 minutes without finishing; not measured)

skill-gate catan: 600 pairs (games 600..1199), 4p, seed 2026121322, rollout stream 2026121312, continuation balanced, up to 6 candidates x 64 rollouts, switch only when best beats the network's choice at z=1.65
  tags used: CAT-03,CAT-04,CAT-08,CAT-13,CAT-17,CAT-20; base = nn:catan_nn.bin in one seat (rotating), others from balanced/development/expansionist
  rollout player win rate 0.618 ± 0.020; base 0.535 ± 0.020
  paired difference 0.083 ± 0.025 (90% interval 0.042 to 0.124) -> GO
  final VP: rollout 8.96, base 8.70; tagged decisions per game 40.6, changed from the network's choice 8.7%
  277s wall, 6.9s per pair on one thread

