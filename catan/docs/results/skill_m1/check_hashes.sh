#!/bin/sh
# Re-creates the game hash lists and compares them with the stage 0 file (base rules) and the leaders-on file.
# Usage: sh docs/results/skill_m1/check_hashes.sh [cli.dll]
C="dotnet ${1:-src/Catan.Cli/bin/Release/net10.0/catan.dll}"; D=docs/results/skill_m1; T=${TMPDIR:-/tmp}/skill_hash_check.$$
{ for c in hashes outbreak-hashes combined-hashes; do echo "== $c"; $C $c; done
  for c in cradle-hashes trio-hashes; do echo "== $c"; $C $c --cradle-set "Leaders=false"; done; } > $T.off
{ for c in cradle-hashes trio-hashes; do echo "== $c (leaders on)"; $C $c; done; } > $T.on
ok=0
if cmp -s $T.off $D/hashes_before.txt; then echo "base-rule hash lists: identical to hashes_before.txt"; else echo "base-rule hash lists: DIFFER"; diff $T.off $D/hashes_before.txt | head; ok=1; fi
if cmp -s $T.on $D/hashes_leaders_on.txt; then echo "leaders-on hash lists: identical to hashes_leaders_on.txt"; else echo "leaders-on hash lists: DIFFER"; diff $T.on $D/hashes_leaders_on.txt | head; ok=1; fi
rm -f $T.off $T.on; exit $ok
