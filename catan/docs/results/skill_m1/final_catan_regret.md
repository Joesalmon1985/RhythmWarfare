scenario-regret: 6955 positions from out/skill/catan_bench_2026121303.tsv, 64 rollouts per candidate, stream 2026121312, continuation balanced, up to 6 candidates + each policy's choice
rollouts 1,753,536 in 79s = 22080 rollouts/s on 16 threads
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree | nn:catan_rbc_c_e1.bin regret | agree | nnnv:catan_nn.bin regret | agree | development regret | agree |
|---|---|---|---|---|---|---|---|---|---|
| CAT-03 | 1000 | 0.0090 ± 0.0024 | 0.37 | 0.0088 ± 0.0024 | 0.37 | 0.0088 ± 0.0024 | 0.32 | 0.0081 ± 0.0024 | 0.36 |
| CAT-04 | 1325 | 0.0149 ± 0.0025 | 0.46 | 0.0165 ± 0.0025 | 0.47 | 0.0149 ± 0.0026 | 0.38 | 0.0175 ± 0.0026 | 0.42 |
| CAT-08 | 1000 | 0.0380 ± 0.0037 | 0.38 | 0.0349 ± 0.0036 | 0.37 | 0.0388 ± 0.0037 | 0.35 | 0.0493 ± 0.0041 | 0.36 |
| CAT-13 | 1000 | 0.0118 ± 0.0026 | 0.44 | 0.0068 ± 0.0025 | 0.43 | 0.0048 ± 0.0023 | 0.41 | 0.0154 ± 0.0026 | 0.47 |
| CAT-17 | 1000 | -0.0042 ± 0.0015 | 0.39 | -0.0042 ± 0.0015 | 0.39 | -0.0040 ± 0.0015 | 0.35 | -0.0023 ± 0.0015 | 0.46 |
| CAT-20 | 1000 | 0.0188 ± 0.0031 | 0.39 | 0.0193 ± 0.0031 | 0.40 | 0.0166 ± 0.0032 | 0.26 | 0.0219 ± 0.0032 | 0.38 |
| ordinary | 955 | 0.0124 ± 0.0026 | 0.37 | 0.0116 ± 0.0025 | 0.37 | 0.0101 ± 0.0024 | 0.29 | 0.0134 ± 0.0026 | 0.40 |

