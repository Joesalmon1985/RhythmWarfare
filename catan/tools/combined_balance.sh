#!/bin/sh
# CATAN + Outbreak balance experiments (docs/combined/BALANCE.md). Run from catan/ after
#   dotnet build src/Catan.Cli -c Release
# Usage: sh tools/combined_balance.sh [games per cell (2000)] [seed (20261211)]
G=${1:-2000}; S=${2:-20261211}
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
T=altruistic,self-interested,pragmatic,opportunistic
cell() { echo "== $1"; shift; $C combined-batch --games $G --seed $S "$@" | grep -E "^games|defeat by|^means|winning games|players:|turn order"; echo; }
echo "# A. Rules v2 defaults by player count (seats drawn from the four tendencies)"
for n in 3 4 5 6; do cell "$n players" --players $n --pool $T; done
echo "# B. One change at a time, 4 players, tendencies"
cell "v2 defaults" --players 4 --pool $T
cell "rules v1 ending: no disease after the cures" --players 4 --pool $T --set SpreadAfterCures=false
cell "rules v1 cure size (4 cards)" --players 4 --pool $T --set CureCards=4
cell "rules v1 (4-card cures, 5 surges, no disease after the cures)" --players 4 --pool $T --set CureCards=4,Surges=5,SpreadAfterCures=false
cell "infection does not block production" --players 4 --pool $T --set InfectionBlocksProduction=false
cell "CATAN cities are not hospitals" --players 4 --pool $T --set CitiesAreHospitals=false
cell "no medical Knight" --players 4 --pool $T --set MedicalKnight=false
cell "victory also at the end of own Outbreak turn" --players 4 --pool $T --timing OwnCatanOrOutbreakTurn
cell "3 cures needed to win" --players 4 --pool $T --set CuresToWin=3
cell "2 cures needed to win" --players 4 --pool $T --set CuresToWin=2
cell "1 player card a turn" --players 4 --pool $T --set "OutbreakSet=DrawsPerTurn=1"
cell "surges one easier (4)" --players 4 --pool $T --surges 4
cell "surges one harder (6)" --players 4 --pool $T --surges 6
echo "# C. Whole team of one tendency, 4 players"
for p in altruistic self-interested pragmatic opportunistic balanced+containment; do cell "team: $p" --players 4 --policies $p; done
echo "# D. Mixed tables, 3-6 players, tendencies and the baseline"
$C combined-batch --games $((G * 4)) --seed $S --players 3-6 --pool $T,balanced+containment
