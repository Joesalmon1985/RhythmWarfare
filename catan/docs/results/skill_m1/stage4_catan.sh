#!/bin/sh
# Stage 4, CATAN: skill benchmark on the selection positions (mined on 2026121302, 4 players), 64 rollouts per
# candidate (32 to pick the best, 32 to measure), benchmark stream 2026121312, balanced continuation, up to 6 candidates + each policy's own choice.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; SA=unity/CatanViewer/Assets/StreamingAssets
$C scenario-regret --scen out/skill/catan_bench_2026121302.tsv --policies nn:$SA/catan_nn.bin,nnnv:$SA/catan_nn.bin,development \
   --rollouts 64 --stream 2026121312 --cont balanced --candidates 6 --out docs/results/skill_m1/stage4_catan_selection.md
