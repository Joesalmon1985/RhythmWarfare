#!/bin/sh
# Gate G1 for CATAN and the diagnosis variants (RUN_PLAN stage 3 and its fallback list). Seed 2026121322.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; SA=unity/CatanViewer/Assets/StreamingAssets; O=docs/results/skill_m1/g1_catan.md
G="skill-gate --players 4 --seed 2026121322 --stream 2026121312 --net $SA/catan_nn.bin --candidates 6 --out $O"
# 1. as planned: balanced continuation, 16 rollouts, switch to the best estimate (already run first)
# 2. guarded switch
$C $G --pairs 600 --rollouts 16 --cont balanced --switch-z 1.645 2>/dev/null
# 3. guarded switch, 64 rollouts
$C $G --pairs 600 --rollouts 64 --cont balanced --switch-z 1.645 2>/dev/null
# 4. network as continuation, 200 pairs
$C $G --pairs 200 --rollouts 16 --cont nn:$SA/catan_nn.bin 2>/dev/null
$C $G --pairs 200 --rollouts 16 --cont nn:$SA/catan_nn.bin --switch-z 1.645 2>/dev/null
# 5. one skill at a time (planned rule), to see which decision types lose
for t in CAT-08 CAT-17 CAT-03 CAT-04 CAT-13 CAT-20; do $C $G --pairs 600 --rollouts 16 --cont balanced --tags $t 2>/dev/null; done
