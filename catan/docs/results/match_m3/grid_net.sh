#!/bin/sh
# Match rules tuning against a trained trio team (the network in every seat, the four tendency inputs rotated),
# 300 matches per setting, seed 2026121901. Usage: NET=file sh grid_net.sh <players> "<CombinedSet>" ...
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"; F=${NET:-nets/skill/trio_v3_ppo1.bin}
P="nn:$F@pragmatic,nn:$F@altruistic,nn:$F@self-interested,nn:$F@opportunistic"
n=$1; shift
for s in "$@"; do
  out=$($C trio-batch --match 3 --games ${GAMES:-300} --players $n --seed 2026121901 --threads 14 --policies "$P" --set "MatchRules=3 ${EXTRA:-} CombinedSet=$s")
  d=$(echo "$out" | grep -o "collective defeat [0-9.]*%" | head -1 | cut -d' ' -f3)
  cu=$(echo "$out" | grep -o "cures done at turn [0-9.]*" | head -1 | awk '{print $5}')
  w=$(echo "$out" | grep -o "CATAN wins per match [0-9.]*" | head -1 | awk '{print $5}')
  ob=$(echo "$out" | grep -o "outbreaks [0-9.]*," | head -1)
  printf "n=%s %-55s %s | defeat %-6s cures@%-6s CATAN wins %-5s %s\n" "$n" "${s:-(v3)}" "${EXTRA:-}" "$d" "$cu" "$w" "$ob"
done
