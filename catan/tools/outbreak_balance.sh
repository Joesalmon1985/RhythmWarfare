#!/usr/bin/env bash
# Outbreak balance grid (M3). Each cell: 1,000 games, players 2-4 cycling, fixed seed, one AI team.
# Usage (from catan/): bash tools/outbreak_balance.sh > docs/results/outbreak_m3/balance_grid.txt
CLI="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
GAMES=${GAMES:-1000}
printf "%-11s %-5s %-15s %-7s %7s %7s %7s %7s %7s %7s\n" team cure track surges win% p2 p3 p4 cures outbr
for team in balanced containment; do
 for cure in 5 4; do
  for track in 2/2/3/3/3/4/4 2/2/2/3/3/4/4; do
   for surges in 4 5 6; do
     out=$($CLI outbreak-batch --games $GAMES --players 2-4 --policies $team --surges $surges --seed 20261212 --set "CureCards=$cure,SpreadTrack=$track")
     win=$(echo "$out" | sed -n 2p | sed -E 's/.*won [0-9]+ \(([0-9.]+)%\).*/\1/')
     cures=$(echo "$out" | sed -n 3p | sed -E 's/.*cures ([0-9.]+),.*/\1/')
     outb=$(echo "$out" | sed -n 3p | sed -E 's/.*outbreaks ([0-9.]+),.*/\1/')
     p=$(echo "$out" | grep -E "^  [234] players" | sed -E 's/.*won ([0-9.]+)%.*/\1/' | tr '\n' ' ')
     printf "%-11s %-5s %-15s %-7s %7s %7s %7s %7s %7s %7s\n" $team $cure $track $surges $win $p $cures $outb
   done
  done
 done
done
