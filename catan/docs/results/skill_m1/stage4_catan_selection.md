scenario-regret: 6994 positions from out/skill/catan_bench_2026121302.tsv, 64 rollouts per candidate, stream 2026121312, continuation balanced, up to 6 candidates + each policy's choice
rollouts 1,764,224 in 114s = 15492 rollouts/s on 16 threads
Regret = Q(best) - Q(policy's choice) in win probability of the deciding seat, best picked on the first half of the rollouts and both measured on the second half (unbiased, can be negative); ± 1 standard error; agree = share choosing the first-half best
| skill | positions | nn:catan_nn.bin regret | agree | nnnv:catan_nn.bin regret | agree | development regret | agree |
|---|---|---|---|---|---|---|---|
| CAT-03 | 1000 | 0.0073 ± 0.0025 | 0.38 | 0.0091 ± 0.0025 | 0.34 | 0.0077 ± 0.0025 | 0.35 |
| CAT-04 | 1317 | 0.0226 ± 0.0028 | 0.47 | 0.0200 ± 0.0027 | 0.40 | 0.0278 ± 0.0031 | 0.42 |
| CAT-08 | 1000 | 0.0402 ± 0.0035 | 0.38 | 0.0445 ± 0.0036 | 0.37 | 0.0469 ± 0.0039 | 0.35 |
| CAT-13 | 1000 | 0.0123 ± 0.0027 | 0.48 | 0.0026 ± 0.0023 | 0.44 | 0.0166 ± 0.0028 | 0.48 |
| CAT-17 | 1000 | 0.0012 ± 0.0015 | 0.39 | 0.0010 ± 0.0015 | 0.35 | 0.0015 ± 0.0015 | 0.45 |
| CAT-20 | 1000 | 0.0244 ± 0.0034 | 0.39 | 0.0219 ± 0.0033 | 0.26 | 0.0300 ± 0.0038 | 0.36 |
| ordinary | 994 | 0.0150 ± 0.0030 | 0.39 | 0.0125 ± 0.0023 | 0.30 | 0.0173 ± 0.0032 | 0.39 |

