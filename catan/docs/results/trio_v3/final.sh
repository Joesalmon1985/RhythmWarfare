#!/bin/sh
# Final evaluation of the trained trio networks (fresh seeds 2026122003-06; match rules v4 = default). Run from catan/.
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; D=docs/results/trio_v3; N=nets/skill
team() { echo "$N/$1.bin" | awk -v f="$N/$1.bin" 'BEGIN{}{printf "nn:%s@pragmatic,nn:%s@altruistic,nn:%s@self-interested,nn:%s@opportunistic", f,f,f,f}'; }
{ echo "== A. team survival, match rules v4, every seat the network (four tendency inputs rotated), seed 2026122003"
  for n in 3 4 5 6; do echo "-- trio_v4_ppo2 (final), $n players, 2,000 matches"; $C trio-batch --match 3 --games 2000 --players $n --seed 2026122003 --threads 14 --policies "$(team trio_v4_ppo2)" | head -9; done
  for net in trio_v3_ppo1 trio_v3_bc_frozen; do for n in 3 4 5 6; do echo "-- $net, $n players, 1,000 matches"; $C trio-batch --match 3 --games 1000 --players $n --seed 2026122003 --threads 14 --policies "$(team $net)" | head -2; done; done
  for n in 3 4 5 6; do echo "-- tendency AIs, $n players, 1,000 matches"; $C trio-batch --match 3 --games 1000 --players $n --seed 2026122003 --threads 14 | head -2; done
} > $D/final_team.txt 2>&1
F=$N/trio_v4_ppo2.bin
{ echo "== B. head to head, match rules v4, seed 2026122004: the final network alternating seats with an earlier one (same tendency inputs)"
  for old in trio_v3_ppo1 trio_v3_bc_frozen; do O=$N/$old.bin
    echo "-- final vs $old, 4 players, 2,000 matches"; $C trio-batch --match 3 --games 2000 --players 4 --seed 2026122004 --threads 14 --policies "nn:$F@pragmatic,nn:$O@pragmatic,nn:$F@self-interested,nn:$O@self-interested" | sed -n '1,2p;/policy  /,$p'
    echo "-- final vs $old, 6 players, 2,000 matches"; $C trio-batch --match 3 --games 2000 --players 6 --seed 2026122004 --threads 14 --policies "nn:$F@pragmatic,nn:$O@pragmatic,nn:$F@altruistic,nn:$O@altruistic,nn:$F@opportunistic,nn:$O@opportunistic" | sed -n '1,2p;/policy  /,$p'
  done
} > $D/final_h2h.txt 2>&1
{ echo "== C. one network seat at a tendency-AI table, match rules v2 (the tendency AIs survive about half), seed 2026122005"
  for net in trio_v4_ppo2 trio_v3_bc_frozen; do for n in 4 6; do
    echo "-- $net in one seat (pragmatic input), $n players, 2,000 matches"
    $C trio-batch --match 3 --games 2000 --players $n --seed 2026122005 --threads 14 --set "MatchRules=2" --policies "nn:$N/$net.bin@pragmatic,altruistic,self-interested,opportunistic,pragmatic,altruistic" | sed -n '1,2p;/policy  /,$p'
  done; done
} > $D/final_individual.txt 2>&1
$C trio-validate --match 3 --games 2000 --seed 2026122006 > $D/final_validate.txt 2>&1
