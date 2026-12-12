scenario-regret: 6994 positions from out/skill/catan_bench_2026121302.tsv, 64 rollouts per candidate, stream 2026121312, continuation balanced, up to 6 candidates + each policy's choice
rollouts 1,723,968 in 121s = 14217 rollouts/s on 16 threads
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree | nn:catan_rbc_a_e1.bin regret | agree | nn:catan_rbc_a_e2.bin regret | agree | nn:catan_rbc_a_e4.bin regret | agree | nn:catan_rbc_b_e1.bin regret | agree | nn:catan_rbc_b_e4.bin regret | agree |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| CAT-03 | 1000 | 0.0073 ± 0.0025 | 0.38 | 0.0079 ± 0.0025 | 0.36 | 0.0084 ± 0.0025 | 0.36 | 0.0080 ± 0.0025 | 0.36 | 0.0075 ± 0.0025 | 0.36 | 0.0084 ± 0.0025 | 0.36 |
| CAT-04 | 1317 | 0.0221 ± 0.0028 | 0.48 | 0.0228 ± 0.0029 | 0.49 | 0.0229 ± 0.0028 | 0.49 | 0.0229 ± 0.0028 | 0.49 | 0.0229 ± 0.0029 | 0.49 | 0.0226 ± 0.0029 | 0.49 |
| CAT-08 | 1000 | 0.0402 ± 0.0035 | 0.38 | 0.0401 ± 0.0036 | 0.37 | 0.0383 ± 0.0036 | 0.37 | 0.0363 ± 0.0035 | 0.39 | 0.0402 ± 0.0036 | 0.37 | 0.0367 ± 0.0035 | 0.39 |
| CAT-13 | 1000 | 0.0123 ± 0.0027 | 0.48 | 0.0059 ± 0.0025 | 0.47 | 0.0044 ± 0.0024 | 0.47 | 0.0062 ± 0.0025 | 0.46 | 0.0076 ± 0.0026 | 0.48 | 0.0076 ± 0.0026 | 0.46 |
| CAT-17 | 1000 | 0.0012 ± 0.0015 | 0.39 | 0.0010 ± 0.0015 | 0.38 | 0.0012 ± 0.0015 | 0.38 | 0.0011 ± 0.0015 | 0.38 | 0.0010 ± 0.0015 | 0.39 | 0.0010 ± 0.0015 | 0.38 |
| CAT-20 | 1000 | 0.0231 ± 0.0034 | 0.41 | 0.0219 ± 0.0033 | 0.43 | 0.0221 ± 0.0034 | 0.42 | 0.0222 ± 0.0034 | 0.43 | 0.0229 ± 0.0034 | 0.42 | 0.0224 ± 0.0034 | 0.42 |
| ordinary | 994 | 0.0142 ± 0.0028 | 0.39 | 0.0134 ± 0.0029 | 0.41 | 0.0122 ± 0.0028 | 0.41 | 0.0096 ± 0.0024 | 0.42 | 0.0138 ± 0.0029 | 0.41 | 0.0093 ± 0.0024 | 0.42 |

