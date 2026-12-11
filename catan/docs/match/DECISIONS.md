# The three-game match: owner decisions (11 Dec 2026)

These decisions shape the work that follows the CATAN + Outbreak + Cradle integration (M8-M12, built on its own
branch). They apply to the three-game match. Standalone CATAN and Cradle are unchanged.

## Outbreak difficulty

* **Target:** the best AI teams lose collectively about **50%** of the time, at every player count. The game should not get much harder than it is now.
* **Measured before the change:**
  * Standalone Outbreak: the best network's team survives about 49% at 2-4 players, but only about 4% at 5-6 players.
  * CATAN + Outbreak: about 42% of games end in collective defeat.
* **What changes:** the rules for **5-6 players**. For example, shamans get more actions per turn there. The exact numbers will be chosen from measurements and recorded as an Outbreak rules version.
* Science cures from Cradle count when tuning the three-game match.

## When Outbreak ends

* Outbreak ends as it does now. Either all four diseases are cured (survival), or the team hits a collective failure point (defeat):
  * too many outbreaks;
  * too many cubes;
  * the player deck runs out.
* Outbreak and Cradle should end at about the same time. Cradle's drafting pace (draft rounds per turn) is tuned so that era III usually ends around the time Outbreak ends.

## Several CATAN games in one match

* When a player reaches 10 points, that CATAN game ends and a **new CATAN game** starts on the same board.
* **Fresh start:**
  * every road is removed, and so are all other settlements and cities;
  * hands, development cards, knights, Longest Road and Largest Army are reset;
  * the robber goes back to the desert;
  * starting resources come from the second settlement, as in setup;
  * cities that served as hospitals stop being hospitals, but stand-alone hospitals stay.
* **Settlements:** each player starts the new game with 2 settlements.
  * One goes on the spot whose camp **gathered the most goods** during the last CATAN game.
  * The other goes on the player's **second most productive** spot.
  * Clashes are resolved by rank: a clash is the same spot, or two spots too close under the distance rule. The player who ranked the spot higher gets it, and the other takes their next best spot.
* **At most 3 CATAN games.** The third game does not end at 10 points. It runs on until Outbreak and Cradle have ended, and the player with the most points when the match ends wins it.

## Who wins the match

* If the team is defeated in Outbreak, everyone loses.
* Otherwise the winner is the player with the **most CATAN games won**, with ties broken by Cradle score.
* Cradle's own winner and score breakdown are recorded separately.

## Training plan

1. Make Outbreak hard enough, as above.
2. Train the networks to survive Outbreak reliably (team objective).
3. Train them to survive Outbreak and also win the other games (individual objective: the match winner; collective defeat is a loss for all).

Training runs on the GPU with PyTorch (owner approved the install, 11 Dec). The software is installed in `catan/.venv`, which git ignores; the GPU is an RTX 3060 with 12 GB. Games are still simulated in C#.
