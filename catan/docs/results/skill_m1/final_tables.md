skill-table catan, mode mixed, seed 2026121323, 10000 games per player count, players 3,4,5,6; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|
| nn:catan_nn.bin | 1.65 ± 0.01 | 2.04 ± 0.02 | 2.02 ± 0.02 | 2.23 ± 0.03 | 1.99 ± 0.01 | 62884 | 28.5% of 4,766,836 |
| nn:catan_rbc_c_e1.bin | 1.50 ± 0.02 | 1.95 ± 0.02 | 1.92 ± 0.02 | 2.16 ± 0.03 | 1.88 ± 0.01 | 63946 | 28.3% of 4,769,241 |
| nnnv:catan_nn.bin | 0.87 ± 0.01 | 0.94 ± 0.02 | 0.53 ± 0.02 | 0.50 ± 0.02 | 0.71 ± 0.01 | 63451 | – |
| development | 1.22 ± 0.01 | 1.31 ± 0.02 | 1.16 ± 0.02 | 1.17 ± 0.02 | 1.22 ± 0.01 | – | – |
Paired differences against nn:catan_nn.bin (same games and seats):
  nn:catan_rbc_c_e1.bin - nn:catan_nn.bin: -0.103 ± 0.012 (90% interval -0.124 to -0.083)
  nnnv:catan_nn.bin - nn:catan_nn.bin: -1.276 ± 0.013 (90% interval -1.297 to -1.255)
  development - nn:catan_nn.bin: -0.768 ± 0.014 (90% interval -0.791 to -0.744)

skill-table catan, mode vs:balanced, seed 2026121323, 2000 games per player count, players 3,4,5,6; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|
| nn:catan_nn.bin vs:balanced | 1.61 ± 0.03 | 2.17 ± 0.04 | 1.97 ± 0.05 | 2.38 ± 0.07 | 2.03 ± 0.03 | 64863 | 27.5% of 924,533 |
| nn:catan_rbc_c_e1.bin vs:balanced | 1.45 ± 0.03 | 2.06 ± 0.04 | 1.81 ± 0.05 | 2.31 ± 0.07 | 1.91 ± 0.03 | 61980 | 27.5% of 925,446 |
Paired differences against nn:catan_nn.bin vs:balanced (same games and seats):
  nn:catan_rbc_c_e1.bin vs:balanced - nn:catan_nn.bin vs:balanced: -0.123 ± 0.027 (90% interval -0.167 to -0.078)

skill-table catan, mode vs:development, seed 2026121323, 2000 games per player count, players 3,4,5,6; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|
| nn:catan_nn.bin vs:development | 1.33 ± 0.03 | 1.72 ± 0.04 | 1.83 ± 0.05 | 2.09 ± 0.06 | 1.74 ± 0.03 | 61178 | 33.8% of 952,743 |
| nn:catan_rbc_c_e1.bin vs:development | 1.13 ± 0.03 | 1.50 ± 0.04 | 1.77 ± 0.05 | 1.98 ± 0.06 | 1.60 ± 0.02 | 58898 | 33.8% of 952,072 |
Paired differences against nn:catan_nn.bin vs:development (same games and seats):
  nn:catan_rbc_c_e1.bin vs:development - nn:catan_nn.bin vs:development: -0.149 ± 0.028 (90% interval -0.195 to -0.103)

skill-table catan, mode vs:expansionist, seed 2026121323, 2000 games per player count, players 3,4,5,6; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|
| nn:catan_nn.bin vs:expansionist | 1.98 ± 0.03 | 2.64 ± 0.04 | 2.28 ± 0.06 | 2.92 ± 0.07 | 2.45 ± 0.03 | 60002 | 25.8% of 927,582 |
| nn:catan_rbc_c_e1.bin vs:expansionist | 1.82 ± 0.03 | 2.61 ± 0.04 | 2.28 ± 0.06 | 2.87 ± 0.07 | 2.39 ± 0.03 | 61385 | 25.6% of 924,989 |
Paired differences against nn:catan_nn.bin vs:expansionist (same games and seats):
  nn:catan_rbc_c_e1.bin vs:expansionist - nn:catan_nn.bin vs:expansionist: -0.059 ± 0.027 (90% interval -0.103 to -0.015)

skill-table catan, mode vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin, seed 2026121323, 2000 games per player count, players 3,4,5,6; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|
| nn:catan_rbc_c_e1.bin vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin | 0.89 ± 0.03 | 0.90 ± 0.04 | 0.99 ± 0.04 | 0.95 ± 0.05 | 0.93 ± 0.02 | 60968 | 31.1% of 5,070,767 |
| nn:catan_nn.bin vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin | 0.98 ± 0.03 | 1.02 ± 0.04 | 1.07 ± 0.05 | 1.04 ± 0.05 | 1.03 ± 0.02 | 63013 | 31.3% of 5,017,487 |
Paired differences against nn:catan_rbc_c_e1.bin vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin (same games and seats):
  nn:catan_nn.bin vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin - nn:catan_rbc_c_e1.bin vs:nn:unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin: +0.096 ± 0.024 (90% interval +0.057 to +0.135)

skill-table outbreak, mode team, seed 2026121323, 4000 games per player count, players 2,3,4,5,6; value = team win %, ± 1 standard error
| policy | 2p | 3p | 4p | 5p | 6p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|---|
| nn:outbreak_nn.bin | 73.1 ± 0.7 | 50.7 ± 0.8 | 21.1 ± 0.6 | 7.2 ± 0.4 | 2.3 ± 0.2 | 30.8 ± 0.3 | 14326 | 0.5% of 3,564,045 |
| nnnv:outbreak_nn.bin | 0.1 ± 0.0 | 0.0 ± 0.0 | 0.0 ± 0.0 | 0.0 ± 0.0 | 0.0 ± 0.0 | 0.0 ± 0.0 | 10204 | – |
| containment | 71.0 ± 0.7 | 49.2 ± 0.8 | 20.6 ± 0.6 | 7.5 ± 0.4 | 2.2 ± 0.2 | 30.1 ± 0.3 | – | – |
Paired differences against nn:outbreak_nn.bin (same games and seats):
  nnnv:outbreak_nn.bin - nn:outbreak_nn.bin: -30.8 pts ± 0.3 pts (90% interval -31.4 pts to -30.3 pts)
  containment - nn:outbreak_nn.bin: -0.7 pts ± 0.2 pts (90% interval -1.1 pts to -0.3 pts)

skill-table cradle, mode mixed, seed 2026121323, 10000 games per player count, players 3,4,5,6,7; value = ratio (win share x players), ± 1 standard error
| policy | 3p | 4p | 5p | 6p | 7p | all | decisions/s | deviation from every advisor |
|---|---|---|---|---|---|---|---|---|
| nn:cradle_nn.bin | 2.40 ± 0.01 | 2.63 ± 0.02 | 2.83 ± 0.02 | 2.95 ± 0.03 | 3.18 ± 0.03 | 2.80 ± 0.01 | 50492 | 40.9% of 1,221,782 |
| nnnv:cradle_nn.bin | 2.45 ± 0.01 | 2.70 ± 0.02 | 2.90 ± 0.02 | 2.97 ± 0.03 | 3.10 ± 0.03 | 2.82 ± 0.01 | 51592 | – |
| industrial | 1.23 ± 0.01 | 1.25 ± 0.02 | 1.20 ± 0.02 | 1.25 ± 0.02 | 1.23 ± 0.03 | 1.23 ± 0.01 | – | – |
Paired differences against nn:cradle_nn.bin (same games and seats):
  nnnv:cradle_nn.bin - nn:cradle_nn.bin: +0.024 ± 0.011 (90% interval +0.006 to +0.041)
  industrial - nn:cradle_nn.bin: -1.569 ± 0.014 (90% interval -1.591 to -1.547)

