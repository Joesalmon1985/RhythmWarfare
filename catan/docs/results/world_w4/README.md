# W4 – goods in stashes, carried by porters (11 Dec 2026)

Design: `docs/world/WORLD_DESIGN.md`, section 2 ("Resources are physical") and "W4 as built". Viewer: `CatanVsAI.exe -game world`.

## Checks

| Check | Result |
|---|---|
| `tests/World.Tests` WorldGoodsTests: five full AI games (3p seed 41, 4p seeds 46 and 47, 5p seed 43, 6p seed 44; 76-1,080 actions). After every action: every tribe's ledger total per resource equals its hand, no correction was ever needed, every stash lies at a camp of its owner, the ledger leaves the state hash unchanged, every movement starts at its stash, carries are unwrapped | pass, 0 corrections |
| Goods movements seen in those games (count of goods): gathered, starting goods, village, camp, trail, elders' fire, trade between tribes, traded at the landing / received at the landing, stolen, discarded on a 7, Year of Plenty. Example 6p seed 44: gathered 309, traded at the landing 111, village 70, trail 50, camp 44, received 32, elders' fire 27, trade 22, discarded 21, starting 16, stolen 11 | every kind needed by the test appears |
| A ledger rebuilt from the whole log after Back (rewind 3 actions) equals the hands with 0 corrections, and two rebuilds agree camp by camp | pass |
| All .NET tests (CATAN 133, Outbreak 59, Combined 30, World 28) | 250 pass |
| Engines | unchanged (no source change in `src/Catan.Engine`, `src/Outbreak.Engine`, `src/Combined.Engine`) |
| Unity self-test `-game world -selftest` (4p seed 4242, 5p seed 4243), with the W3 checks plus: after every action (half way through its animation, and after Back) the ledger equals every hand without corrections; after the clips end every drawn stash matches the ledger and no porter remains | 1,559 ledger checks, 0 mismatches; 163 steps caught with porters on the way; 0 exceptions (`selftest_result.txt`) |
| `-game world -worldshots` and the flat viewer self-test `-game combined -selftest -seed 4242` with the W4 build | 17 files, 0 exceptions; all flat-viewer checks true, 0 exceptions |

Screenshots: `docs/screenshots/world_w4_4p_porter.png` (a tribe P1 porter carrying grain stolen by P3, frozen half
way), `world_w4_4p_stash.png` (Dakar: a P4 village with its stores of hides and grain sheaves outside the gate; the
panel lists "stores: 1 hides, 4 grain"), `world_w4_5p_stash.png` (Dubai: a P1 camp's stash of logs, a hide and flint).

## Not done or not checked in W4

* Monopoly did not happen in any of the test games, so its carries are not exercised by a test.
* Porters walk in straight lines (not along trails), and a carry across the world's east-west seam jumps.
* Goods received in a harbour trade appear at the landing camp; no porter carries them home.
* The AI spends goods quickly, so stashes stay small (the biggest photographed held 5 goods); a pile shows at most
  7 items per good.
* No person has watched porters at normal speed; only frozen frames were looked at.
