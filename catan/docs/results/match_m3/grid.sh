#!/bin/sh
# Match rules v3 tuning grid (outbreak hexes + shield actions, leaders on): default tendency pool, 1,000 matches per setting, tuning seed 2026121601.
# Usage: sh docs/results/match_m2/grid.sh "<players>" "<CombinedSet override>" ...
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
n=$1; shift
for s in "$@"; do
  out=$($C trio-batch --match 3 --games 1000 --players $n --seed 2026121601 --set "MatchRules=3 CombinedSet=$s")
  d=$(echo "$out" | grep -o "collective defeat [0-9.]*%" | head -1 | cut -d' ' -f3)
  cu=$(echo "$out" | grep -o "cures done at turn [0-9.]*" | head -1 | awk '{print $5}')
  sc=$(echo "$out" | grep -o "by science [0-9.]*%" | head -1 | cut -d' ' -f3)
  cr=$(echo "$out" | grep -o "completed in [0-9.]*% of games (at CATAN turn [0-9.]*" | head -1 | sed 's/completed in //;s/ of games (at CATAN turn / @/')
  g=$(echo "$out" | grep -o "started 1/2/3: [0-9. /%]*" | head -1 | cut -d' ' -f3-)
  printf "n=%s %-40s | defeat %-6s cures@%-6s science %-6s cradle %-14s games %s\n" "$n" "${s:-(v3 base)}" "$d" "$cu" "$sc" "$cr" "$g"
done
