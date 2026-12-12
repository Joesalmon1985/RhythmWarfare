scenario-regret: 12000 positions from out/skill/catan_train.tsv, 32 rollouts per candidate, stream 2026121311, continuation balanced, up to 6 candidates + each policy's choice
rollouts 1,511,648 in 112s = 13451 rollouts/s on 16 threads
labels: 1525 of 12000 kept (best beats second, paired, 90%) -> out/skill/catan_labels32.tsv
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree |
|---|---|---|---|
| CAT-04 | 3990 | 0.0120 ± 0.0017 | 0.47 |
| CAT-08 | 3000 | 0.0309 ± 0.0024 | 0.38 |
| CAT-13 | 3000 | 0.0150 ± 0.0020 | 0.46 |
| CAT-20 | 3000 | 0.0133 ± 0.0020 | 0.39 |

scenario-regret: 12000 positions from out/skill/catan_train.tsv, 64 rollouts per candidate, stream 2026121311, continuation balanced, up to 6 candidates + each policy's choice
rollouts 3,023,296 in 208s = 14550 rollouts/s on 16 threads
labels: 2093 of 12000 kept (best beats second, paired, 90%) -> out/skill/catan_labels64.tsv
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree |
|---|---|---|---|
| CAT-04 | 3990 | 0.0158 ± 0.0015 | 0.47 |
| CAT-08 | 3000 | 0.0349 ± 0.0020 | 0.38 |
| CAT-13 | 3000 | 0.0190 ± 0.0017 | 0.46 |
| CAT-20 | 3000 | 0.0187 ± 0.0018 | 0.39 |

scenario-regret: 24000 positions from out/skill/catan_train2.tsv, 64 rollouts per candidate, stream 2026121311, continuation balanced, up to 6 candidates + each policy's choice
rollouts 6,009,152 in 409s = 14710 rollouts/s on 16 threads
labels: 4305 of 24000 kept (best beats second, paired, 90%) -> out/skill/catan_labels64b.tsv
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree |
|---|---|---|---|
| CAT-04 | 7939 | 0.0182 ± 0.0011 | 0.47 |
| CAT-08 | 6000 | 0.0391 ± 0.0014 | 0.38 |
| CAT-13 | 6000 | 0.0188 ± 0.0012 | 0.46 |
| CAT-20 | 6000 | 0.0230 ± 0.0014 | 0.39 |

