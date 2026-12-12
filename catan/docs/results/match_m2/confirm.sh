#!/bin/sh
# Match rules v2 confirmation (leaders on): fresh seed 2026121602, 2,000 matches per player count, default tendency pool;
# then other tables (1,000 matches, 4 and 6 players) and an integrity run. Run from catan/.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; SA=unity/CatanViewer/Assets/StreamingAssets; D=docs/results/match_m2
PLAIN="plain:catnn:$SA/catan_nn.bin+nn:$SA/outbreak_nn.bin|nn:$SA/cradle_nn.bin"
{ for n in 3 4 5 6; do echo "== $n players"; $C trio-batch --match 3 --games 2000 --players $n --seed 2026121602; done; } > $D/confirm.txt 2>&1
{ for t in altruistic pragmatic "$PLAIN" nn:nets/skill/trio_bc_noadv_v1.bin; do for n in 4 6; do
    echo "== $n players, every seat $t"; $C trio-batch --match 3 --games 1000 --players $n --seed 2026121603 --policies "$t" | head -6; done; done; } > $D/teams.txt 2>&1
$C trio-validate --match 3 --games 2000 --seed 2026121604 > $D/validate.txt 2>&1
