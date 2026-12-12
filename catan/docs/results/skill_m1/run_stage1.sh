#!/bin/sh
# Stage 1 baseline tables (docs/training/RUN_PLAN.md stage 1), selection seed 2026121322.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; SA=unity/CatanViewer/Assets/StreamingAssets
O=docs/results/skill_m1/stage1_tables.md; : > $O
S=2026121322
$C skill-table --game catan --policies nn:$SA/catan_nn.bin,nnnv:$SA/catan_nn.bin,balanced,development,expansionist --games 4000 --seed $S --out $O
for st in balanced development expansionist; do $C skill-table --game catan --mode vs:$st --policies nn:$SA/catan_nn.bin,nnnv:$SA/catan_nn.bin,$st --games 2000 --seed $S --out $O; done
$C skill-table --game catan --mode self --policies nn:$SA/catan_nn.bin --games 1000 --seed $S --out $O
$C skill-table --game outbreak --policies nn:$SA/outbreak_nn.bin,nnnv:$SA/outbreak_nn.bin,containment,balanced,research --games 2000 --seed $S --out $O
$C skill-table --game cradle --policies nn:$SA/cradle_nn.bin,nnnv:$SA/cradle_nn.bin,balanced,industrial,monument --games 4000 --seed $S --out $O
