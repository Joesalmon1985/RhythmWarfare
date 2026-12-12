scenario-regret: 6994 positions from out/skill/catan_bench_2026121302.tsv, 32 rollouts per candidate, stream 2026121312, continuation balanced, up to 6 candidates + each policy's choice
rollouts 882,112 in 57s = 15532 rollouts/s on 16 threads
Regret = Q(best candidate) - Q(policy's choice), win probability of the deciding seat; ± 1 standard error; agree = share whose choice has the best win rate (ties count)
| skill | positions | nn:catan_nn.bin regret | agree | nnnv:catan_nn.bin regret | agree | development regret | agree |
|---|---|---|---|---|---|---|---|
| CAT-03 | 1000 | 0.0613 ± 0.0024 | 0.38 | 0.0620 ± 0.0024 | 0.39 | 0.0622 ± 0.0024 | 0.38 |
| CAT-04 | 1317 | 0.0491 ± 0.0025 | 0.55 | 0.0459 ± 0.0024 | 0.57 | 0.0541 ± 0.0027 | 0.54 |
| CAT-08 | 1000 | 0.0748 ± 0.0032 | 0.44 | 0.0772 ± 0.0033 | 0.44 | 0.0846 ± 0.0036 | 0.41 |
| CAT-13 | 1000 | 0.0424 ± 0.0024 | 0.61 | 0.0287 ± 0.0019 | 0.69 | 0.0458 ± 0.0025 | 0.58 |
| CAT-17 | 1000 | 0.0138 ± 0.0012 | 0.81 | 0.0139 ± 0.0012 | 0.81 | 0.0143 ± 0.0011 | 0.79 |
| CAT-20 | 1000 | 0.0415 ± 0.0030 | 0.63 | 0.0402 ± 0.0031 | 0.66 | 0.0460 ± 0.0033 | 0.62 |
| ordinary | 994 | 0.0308 ± 0.0030 | 0.73 | 0.0262 ± 0.0023 | 0.75 | 0.0332 ± 0.0031 | 0.72 |

