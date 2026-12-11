# CATAN + Outbreak M13 – combined network

Recorded 2026-12-11. Method and discussion: docs/combined/NETWORK.md.

| file | what |
|---|---|
| bc.log | imitation training, 12 rounds x 400 games (held-out agreement, value error) |
| ppo.log | self-play PPO from the BC network, 60 iterations; selection evaluations every 10 |
| bc_noadv.log | the same imitation without the tendency AIs' votes as inputs (experiment) |
| eval_bc_selection.txt | BC network on selection seeds 99001 (used while developing) |
| final_bc.txt, final_ppo.txt, final_noadv.txt | final evaluation, fresh seeds 20261218, 1,500 games per row |
| validate_nn_10000.txt | 10,000 integrity games, seats drawn from the network in all four tendencies, pragmatic, opportunistic and random: 7.07 M invariant checks, 1.41 M illegal-action probe rounds, 10,000 replays, 0 failures |
| unity_selftest_network_seat.txt | Unity combined self-test with seat 3 the network (opportunistic): all checks pass |

Commands (from out/m13, catan = src/Catan.Cli release build):

    catan combined-train-bc --rounds 12 --games 400 --record 0.3 --seed 13 --out combined_bc.bin --log bc.log
    catan combined-train-bc --rounds 12 --games 400 --record 0.3 --seed 13 --advisors 0 --out combined_bc_noadv.bin --log bc_noadv.log
    catan combined-train-ppo --init combined_bc.bin --iters 60 --games 96 --eval-every 10 --eval-games 400 --seed 17 --out combined_ppo.bin --log ppo.log
    catan combined-nn-eval --net combined_ppo_best.bin --games 1500 --whole 1500          (likewise the others; --advisors 0)

Shipped: combined_ppo_best.bin (iteration 30) as unity/CatanViewer/Assets/StreamingAssets/combined_nn.bin,
sha256 f09bd6d71ea356207bcf376456b36b65f38cdf3f99628e7946c06130fb833a66. It is not shown to be better than the
tendency AIs or than the BC network: every difference in the final tables is within noise.
