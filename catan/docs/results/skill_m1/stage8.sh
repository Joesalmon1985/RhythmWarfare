#!/bin/sh
# Stage 8: final evaluation, once, on seeds never used before: positions 2026121303, games 2026121323.
# No game produced a candidate network that passed stage 6, so the shipped networks are measured; the best failed
# CATAN attempt (catan_rbc_c_e1, NOT a candidate) is included on the CATAN rows only, to show whether its selection
# result held on unseen data.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; SA=unity/CatanViewer/Assets/StreamingAssets; N=nets/skill
D=docs/results/skill_m1; S=2026121323
# 1. regret on final positions (64 rollouts, 32 pick / 32 measure, stream 2026121312)
$C scenario-regret --scen out/skill/catan_bench_2026121303.tsv --policies nn:$SA/catan_nn.bin,nn:$N/catan_rbc_c_e1.bin,nnnv:$SA/catan_nn.bin,development \
   --rollouts 64 --stream 2026121312 --cont balanced --candidates 6 --out $D/final_catan_regret.md 2>/dev/null
# 2. standalone tables per player count
$C skill-table --game catan --policies nn:$SA/catan_nn.bin,nn:$N/catan_rbc_c_e1.bin,nnnv:$SA/catan_nn.bin,development --games 10000 --seed $S --out $D/final_tables.md
for st in balanced development expansionist; do $C skill-table --game catan --mode vs:$st --policies nn:$SA/catan_nn.bin,nn:$N/catan_rbc_c_e1.bin --games 2000 --seed $S --out $D/final_tables.md; done
$C skill-table --game catan --mode vs:nn:$SA/catan_nn.bin --policies nn:$N/catan_rbc_c_e1.bin,nn:$SA/catan_nn.bin --games 2000 --seed $S --out $D/final_tables.md
$C skill-table --game outbreak --policies nn:$SA/outbreak_nn.bin,nnnv:$SA/outbreak_nn.bin,containment --games 4000 --seed $S --out $D/final_tables.md
$C skill-table --game cradle --policies nn:$SA/cradle_nn.bin,nnnv:$SA/cradle_nn.bin,industrial --games 10000 --seed $S --out $D/final_tables.md
# 3. CATAN + Outbreak and the three-game match (shipped networks: plain network seats, and the tendency AIs)
{ echo "== combined-batch, 2,000 games 3-6p, seed $S, pool = tendency AIs + plain network seats"
  $C combined-batch --games 2000 --players 3-6 --seed $S --pool "pragmatic,altruistic,self-interested,opportunistic,nn:$SA/combined_nn.bin,catnn:$SA/catan_nn.bin+nn:$SA/outbreak_nn.bin"
  echo; echo "== trio-batch --match 3, 2,000 matches 3-6p, seed $S, tendency AIs (default pool)"
  $C trio-batch --match 3 --games 2000 --players 3-6 --seed $S
  echo; echo "== trio-batch --match 3, 2,000 matches 3-6p, seed $S, every seat plain shipped networks"
  $C trio-batch --match 3 --games 2000 --players 3-6 --seed $S --policies "plain:catnn:$SA/catan_nn.bin+nn:$SA/outbreak_nn.bin|nn:$SA/cradle_nn.bin"
  echo; echo "== trio-batch --match 3, 2,000 matches 3-6p, seed $S, every seat the trio network trio_bc_v1 (side agent, votes on)"
  $C trio-batch --match 3 --games 2000 --players 3-6 --seed $S --policies "nn:$N/trio_bc_v1.bin"
  echo; echo "== trio-batch --match 3, 2,000 matches 3-6p, seed $S, every seat the trio network trio_bc_noadv_v1 (trained without votes)"
  $C trio-batch --match 3 --games 2000 --players 3-6 --seed $S --policies "nn:$N/trio_bc_noadv_v1.bin"
} > $D/final_match.txt 2>&1
