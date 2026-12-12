# Using the CATAN simulation

All commands run from the `catan/` folder. Requirements: the .NET 10 SDK; Python 3.9+ with `numpy` for the
training example; Unity 6000.3 (6.3) for the viewer.

```powershell
dotnet build Catan.slnx -c Release        # engine, CLI, tests
dotnet test tests/Catan.Tests -c Release  # all rules, invariant, AI, training and viewer tests
```

The CLI is `src/Catan.Cli/bin/Release/net10.0/catan.dll`. Below it is written `catan`; in PowerShell use
`dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll <command> ...`. `catan help` lists every option.

## 1. One game

```powershell
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll play --players 4 --policies balanced,expansionist,development,random --seed 7
```

Prints every event with each AI's explanation and the final result. Add `--replay game7.txt` to save a replay,
`--quiet` to print only the result, `--layout beginner` for the fixed starter board (3–4 players).

Policies: `random`, `balanced`, `expansionist`, `development`, or `heuristic:<weights file>`.
Make a weights file with `catan weights --preset balanced > my.txt`, edit the numbers, and use
`--policies heuristic:my.txt,balanced,...`.

## 2. Many games, tournaments and statistics

```powershell
# 10,000 games, player counts cycling 3..6, policies cycled per seat, 8 threads, per-game CSV
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll batch --games 10000 --players 3-6 --policies balanced,development,expansionist,random --threads 8 --csv games.csv

# Tournament: every seat drawn at random from a pool, so seating and line-ups are randomised (reproducibly)
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll tournament --games 4000 --players 4 --pool random,balanced,expansionist,development --seed 99 --threads 8
```

The report gives: games, wins and win rate per policy, win rate by seat position relative to the first player,
average turns and decisions, truncated games, invalid actions, resources produced/spent/stolen, cards bought and
played, trades proposed/completed, maritime trades, Longest Road and Largest Army frequency, and throughput.
`--replays dir` writes one replay per game. `--max-turns N` sets the safety limit (a game that reaches it is
*truncated*, never given a winner).

Every game's seed is derived from `--seed` and the game index, so a batch is reproducible.

## 3. Replays

```powershell
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll play --seed 7 --players 6 --replay game7.txt --quiet
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll replay --file game7.txt          # re-simulates; checks the final state hash
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll replay --file game7.txt --print  # prints the events
```

A replay is a text file: configuration, seed, policy names, then one action per line with the AI's explanation.
Replays are re-simulated from the seed, so the board, dice and deck come out the same.

## 4. Validation and benchmarks

```powershell
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll validate --games 10000 --threads 8   # invariants after every action, illegal-action probes, replay checks
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll bench --games 3000 --players 4 --policies balanced
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll hashes --games 25                    # determinism report (see section 7)
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll outbreak-validate --games 10000      # the Outbreak game's rules engine (docs/outbreak/)
```

The Outbreak game has its own laboratory commands (`outbreak-play`, `outbreak-batch`, `outbreak-replay`,
`outbreak-bench`, `outbreak-validate`); see `docs/outbreak/AI.md`.

Results recorded on the build machine are in `docs/results/`.

## 5. Training a neural network

### In C#, no extra installs (the network the viewer ships)

The CLI trains a network itself, with no Python or GPU needed:

```powershell
# 1. Imitation: learn to copy the heuristic players (12 rounds x 1,000 games, about 6 minutes on 16 threads)
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll train-bc --rounds 12 --games 1000 --out out/nn/bc.bin
# 2. Reinforcement (PPO): one network seat against random heuristic opponents, 3-6 players, reward = win.
#    Saves the best evaluation as out/nn/ppo_best.bin (300 iterations, about 40 minutes)
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll train-ppo --init out/nn/bc.bin --iters 300 --games 512 --out out/nn/ppo.bin --log out/nn/ppo.log
# 3. Compare policies on identical games (same seeds, seats and opponents for every candidate)
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll nn-eval --policies nn:out/nn/ppo_best.bin,balanced,development,expansionist --games 10000
# Use it like any other AI
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll play --players 4 --policies nn:out/nn/ppo_best.bin,balanced,development,expansionist
```

`nn-eval` reports, for 3, 4, 5 and 6 players, how often the candidate wins from one random seat against
randomly drawn heuristic opponents, and the mean of win rate ÷ fair share ("ratio": 1.0 = an average player).
To put a network in the Unity viewer: `sh unity/sync_engine.sh out/nn/ppo_best.bin` (or
`powershell -File unity/sync_engine.ps1 -Network out/nn/ppo_best.bin`). The shipped one is
`unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin`.

What the network sees: the encoded Observation (as for the Python interface below) and, for each legal
action, 24 numbers computed from that same Observation (corner pips per resource, harbours, how good the corners
a road leads to are, how many opponent buildings a robber hex blocks, what a trade gives and gets relative to
your hand and production) and three **advisor votes**: whether the Balanced, Development and Expansionist
heuristics would choose that action. The network learns when to follow which advisor and when to do something
else. It never sees anything an Observation hides.

### From Python

See `python/README.md` for the observation and action spaces and the JSON-lines protocol.

```powershell
dotnet build src/Catan.Cli -c Release
cd python
python train_reinforce_numpy.py --episodes 40 --players 3 --opponents random   # 1 network vs heuristics/random
python train_reinforce_numpy.py --selfplay --players 4                          # self-play: every seat is the network
python train_reinforce_torch.py --episodes 200                                  # same with PyTorch (needs torch)
```

`catan_env.CatanEnv(players=..., agents=[seats], opponents=[...], randomize_seats=True)` covers one network
against heuristics, several networks, self-play and randomised seating. Evaluation against the baselines is
`evaluate()` in the training scripts. To export trajectories for offline learning:

```powershell
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll export --games 1000 --players 4 --policies balanced,development,expansionist,random --out traj.bin
```

and read them with `catan_env.read_trajectories("traj.bin")`.

## 6. The Unity viewer

1. Build the engine into the viewer (only needed after engine changes; the committed DLL is current):
   `powershell -File unity/sync_engine.ps1` (or `sh unity/sync_engine.sh`).
2. Open `unity/CatanViewer` with Unity 6000.3.28f1 (Unity Hub → Add project from disk).
3. Press **Play**. No scene setup is needed: `ViewerBootstrap` creates the viewer in whatever scene is open,
   and a four-player game starts.

Controls (right-hand panel): **New Game** (new seed, or the seed typed in the Seed box), **Restart** (same seed
and players), **Pause/Resume**, **Step** (one action, pauses), **Slower/Faster** (1 to 20,000 actions per
second; at high speed many actions are applied per frame), player count **−/+** and one button per seat that
cycles its AI, **Load Replay** / **Save Replay** with the file path box.

The left panel shows each player: colour, name and AI, victory points (hidden VP shown to the spectator),
the five resources, development cards held, knights, pieces left, road length, Longest Road / Largest Army,
and the AI's latest explanation. The deciding player has a yellow frame; in 5–6 player games the turn's
paired players are tagged **[P1]** and **[P2]**. The right panel shows seed, turn, phase, last roll, bank,
development cards left, the leader, the winner, the last decision and recent events.

The viewer only calls `PlaybackSession.Step()` and reads state; the engine DLL holds every rule.

### Playing against the AIs

In the right-hand panel set the player count (3–6, so 2–5 AIs), then press the seat button for one colour
until it says **human** (only one seat can be human), choose the AI for the other seats (`nn` is the trained
network, offered when `Assets/StreamingAssets/catan_nn.bin` exists), and press **New Game**.

A panel under the board shows your hand and cards and, when it is your decision, exactly the choices the
engine allows:

* **Placing**: yellow **+** spots on the board for settlements, roads and cities (press *Build road / Build
  settlement / Build city* first during your turn); yellow **R** spots for the robber.
* **Your turn**: *Roll dice* (or play a Knight first), *End turn*, *Buy card*, *Play* Knight / Road Building /
  Year of Plenty / Monopoly (per resource).
* **Trade with the supply**: pick what to give (the button shows your rate, 4, 3 or 2) and what to get, then *Trade*.
* **Offer a trade to the other players**: click resources on the left to add them to what you give (click again
  to add more; *clear* resets) and on the right for what you want, then *Offer*. Each AI accepts or rejects; you
  then choose who to trade with or withdraw the offer.
* **Answering an AI's offer**: *Accept* (greyed out if you lack the cards) or *Reject*.
* **Discarding** after a 7: one card at a time. **Stealing**: choose the player.

While you play, the panels show only what your seat may know: other players' development cards appear as a
count and their hidden victory points are not shown. Every action you take is checked by the engine exactly
like an AI's action; the controls only offer what the engine lists as legal.

### The advised game (Windows exe)

`out/player/CatanVsAI.exe` opens straight into a 4-player game: you (Red) against three copies of the strongest
heuristic AI (`development`), with the trained network advising you. At each of your decisions a strip above the
board lists the network's **top three moves**, most likely first, with how likely it is to pick each one and its
estimate of your win chance. Press **1**, **2** or **3** (or click the line) to play that move; places on the board
carry matching numbered markers. The network only suggests: every move is still yours and is checked by the engine,
and the normal controls under the board remain for any move not in the list. The advice uses only what your seat
can see. *New Game* starts another game; the right-hand panel can change the seats, and the "Neural network
advises the human seat" box turns the advice off.

Build it (the Unity Editor must be closed, or use the menu *Catan > Build Windows Player*):

```
unity build unity/CatanViewer --target StandaloneWindows64 --execute-method CatanBuild.BuildWindows
```

The exe needs the files next to it (`CatanVsAI_Data`, `UnityPlayer.dll` and so on); copy the whole
`out/player` folder to move it. `CatanVsAI.exe -selftest <folder> [-seed N]` plays the human seat by always
taking suggestion 1, saves screenshots and `result.txt` to the folder and quits (a check that the build works).

### Outbreak in the viewer

The start screen's **Switch to Outbreak** button (or `CatanVsAI.exe -game outbreak`) opens the Outbreak viewer:
the world map with its 97 links (links across the Pacific leave one edge and enter the other), region colours,
cubes by strain, hospitals (white +), quarantines (orange ring) and numbered player pawns; every hand and role on the
left; on the right the turn, actions left, spread track, outbreaks, surges, supplies, cures and eradications,
player-deck and infection-deck counts (with the publicly known top), controls and recent events.

* **Setup**: 2-6 players (5-6 is an adaptation), 4/5/6 surges, each seat `human`, `containment`, `balanced`,
  `research`, `random` or `nn` (when a network is installed), each seat's role chosen or random, and a seed.
  Several `human` seats give hot-seat play. *Watch AI team* replaces humans with AIs.
* **Playing**: at a human decision the bottom panel lists the engine's legal actions grouped by type (moves,
  flights, hospital hop, build, treat, give, take, cure with each choice of cards, coordinator moves and swaps,
  events with every target, discards, pass). Click a city on the map to show only actions aimed at it.
  *Suggest* shows the network's top three choices with their probabilities (press 1-3 or click to play one) and
  its estimate of the team's win chance; without a network it shows the containment AI's choice. ★ and a map
  highlight mark the first choice.
* **Controls**: New Game, Restart (same seed), Pause/Resume, Step, Back (rewinds to your previous decision, or one
  action in a replay), speed 1/s to max, Save replay, and Load Replay on the start screen (files from
  `catan outbreak-play --replay` or the viewer).
* Install a trained network: `powershell -File unity/sync_engine.ps1 -OutbreakNetwork nets/outbreak_ppo_best.bin`
  (or `sh unity/sync_engine.sh "" nets/outbreak.bin`).
* Self-test: `CatanVsAI.exe -game outbreak -selftest <folder> [-seed N]` plays seat 1 as "human" through the same
  path a person uses (always taking the containment AI's suggestion, and once trying an illegal action), saves and
  reloads the replay, checks the final state matches and that Back/Step restore it, and writes screenshots and
  `result.txt`.

## 6b. CATAN + Outbreak (combined game)

Rules: `docs/combined/RULES.md`. Seats are combined policies: `random`, `<catan>+<outbreak>` (a CATAN heuristic and an
Outbreak heuristic side by side, e.g. `development+containment`) or a combined AI tendency (`docs/combined/AI.md`).

```
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
$C combined-validate --games 10000                      # integrity campaign (invariants, probes, replays)
$C combined-play --players 4 --seed 7 --policies pragmatic,altruistic --replay g.txt
$C combined-replay --file g.txt
$C combined-batch --games 2000 --players 3-6 --pool pragmatic,altruistic,self-interested,opportunistic --csv c.csv
$C combined-batch --games 2000 --players 4 --policies pragmatic --set "MedicalKnight=false,Timing=OwnCatanOrOutbreakTurn"
$C combined-batch --games 2000 --players 4 --policies pragmatic --set "OutbreakSet=CureCards=5;DrawsPerTurn=1"
```

### CATAN + Outbreak in the viewer

Start screen → **CATAN + Outbreak** (or `CatanVsAI.exe -game combined`). Choose 3-6 players, surges (by player count
as the rules say, or easier/harder), each seat human or an AI (pragmatic, altruistic, self-interested,
opportunistic, the two heuristics side by side, random) and a seed.

* The island is the CATAN board. **Overlay** buttons switch between *CATAN* (board, pieces, numbers, harbours),
  *Outbreak* (board dimmed; every district as a dot in its region's colour with its city name, network links –
  solid between neighbouring districts, dashed for transport links –, cubes, hospitals (gold cross = a CATAN city),
  quarantines and numbered pawns in the player's colour) and *Combined* (both, plus red rings on buildings whose
  district is infected and so produces nothing).
* Left: each player's CATAN points, cards (your own in full; others as counts), knights (medical ones counted),
  resources lost to infection, and Outbreak role, city and hand. Right: whose turn and stage, cures needed, outbreaks,
  spread rate, supplies, hospitals, controls (New Game, Restart, Pause, Step, Back, Save replay, speed), the last AI
  decision with its reasons, the selected district, and one feed of CATAN and Outbreak events.
* On your decision the bottom panel lists every legal action of the current game, grouped by type (CATAN actions,
  the medical Knight, Outbreak actions, events, discards); click a district to show only the actions that concern it.
  *Suggest* asks the pragmatic AI and marks its choice with ★ and a ring on the island. Proposing a trade to another
  player is not offered to people in this viewer (trades with the supply are).
* With the trained combined network installed (`sh unity/sync_engine.sh "" "" combined_nn.bin`; the repository ships
  one), seats can also be `nn@<tendency>`: the network playing that tendency (docs/combined/NETWORK.md).
* Self-test: `CatanVsAI.exe -game combined -selftest <folder> -seed N` (human seat played through the real input path,
  illegal actions refused in both games, the three overlays photographed, replay reload, Back/Step and rewind checked).

### CATAN + Outbreak as a 3D world (W1 geography, W2 pieces, W3 animations, W4 goods)

Start screen → **3D world** (or the **3D world** button in the CATAN + Outbreak viewer, or
`CatanVsAI.exe -game world [-players 3-6] [-seed N]`). Design: `docs/world/WORLD_DESIGN.md`.

* The 48 Outbreak cities stand on one generated island, laid out so every connection between cities is about the
  same length (real geography is not kept); each city's CATAN camp sites sit where the
  resource patches they gather from meet (a hex shows as a patch beside each of its corner cities, with its number
  stone). Every route can be walked: brown footpaths are CATAN edges, pale paths with small cairns beside them are
  Outbreak links (dashed: transport links); where they would cross the sea they cross broad desert instead. The world wraps
  east-west (across open sea).
* WASD / arrows walk, Shift runs, right mouse looks, E / Q rise and return to the ground, M toggles the overview
  (click a city there to go to it), Tab / Shift+Tab step through the cities. The top bar changes player count (3-4
  and 5-6 use different boards) and seed. The left panel lists the nearest city's camps, patches and links.
* A game between AI seats plays in the world: Play / Pause (Space), Step (full stop) and Speed in the top bar;
  New game starts one with the seed and player count shown. Camps and villages in each tribe's colour, trails marked
  with coloured stones, the cave bear, shamans, evil spirits over infected cities, stone circles (hospitals), shrines
  (villages counted as hospitals), warding totems (quarantine) and the cure stones at the sacred site beside New York
  follow the game. The bottom panel shows the turn, cures, outbreaks and the latest events.
* Each action is animated (W3): shamans walk the spirit routes, camps, villages and other pieces rise out of the
  ground or sink into it, spirits come down from the sky, arc over from a neighbour's outbreak or dissolve when
  banished. Animations never change the game; they speed up with the play speed and are skipped at 25/s and max.
  Anim on / off (N) switches them off; Back (B) rewinds one action and shows it without animation (stepping on
  afterwards lets the AI decide again, so the game may take another course).
* Goods (W4): every tribe's resources lie in stashes at the camps that gathered them (a mat in the tribe's colour just
  south of the camp: logs, clay blocks, hides, grain sheaves, flint). Porters carry them to build sites, the elders'
  fire (development cards), the canoe landings (harbour trades) and other tribes (trades, theft, Monopoly); discards
  rot. The left panel lists each camp's stores. The stashes always add up to each tribe's hand.
* Screenshots for checking: `CatanVsAI.exe -game world -worldshots <folder>` (geography of both boards at the start
  of a game; writes result.txt, quits).
* Self-test: `CatanVsAI.exe -game world -selftest <folder>` plays a 4- and a 5-player game, checks every piece in the
  scene against the engine after every action (caught half way through its animation), compares the picture after
  playing out or skipping the animations with the same state drawn without animation, checks Back five times
  against the recorded states, checks the goods ledger against every hand and the drawn stashes against the ledger,
  photographs a busy city, a walking shaman, a porter, the biggest stash and the overview, writes result.txt, quits.

## 6c. Cradle (original drafting game)

Rules: `docs/cradle/RULES.md` (catalogue: `docs/cradle/CATALOGUE.md`); design, AIs, balance and network:
`docs/cradle/DESIGN.md`, `AI.md`, `BALANCE.md`, `NETWORK.md`. Players: `random`, `balanced`, `industrial`,
`scientific`, `militaristic`, `civilian`, `monument`, `heuristic:<weights file>`, `nn:<network file>`.

```
C="dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll"
$C cradle-catalogue --json cat.json --md cat.md           # validate the card data, write readable copies
$C cradle-play --players 4 --seed 7 --policies balanced,scientific,militaristic,civilian --replay g.txt
$C cradle-replay --file g.txt --print                     # re-simulate and check the final state
$C cradle-batch --games 2000 --players 3-7 --policies industrial,balanced --rotate --csv seats.csv --json summary.json
$C cradle-tournament --games 5000 --players 3-7 --pool balanced,industrial,scientific,militaristic,civilian,monument
$C cradle-validate --games 10000                          # random-play integrity campaign
$C cradle-validate --games 10000 --policies random,balanced,industrial,scientific,militaristic,civilian,monument
$C cradle-bench --players 3,5,7 --policies random,balanced
$C cradle-weights --preset scientific > w.txt             # edit, then use heuristic:w.txt
$C cradle-hashes --games 25 --out cli.txt                 # determinism list (compare with the viewer self-test)
$C cradle-train-bc --rounds 30 --games 1000 --out cradle_bc.bin
$C cradle-train-ppo --init cradle_bc.bin --iters 200 --games 256 --out cradle_ppo.bin --log ppo.txt
$C cradle-nn-eval --games 10000 --policies nn:cradle_ppo_best.bin,industrial,balanced
```

Options for games: `--sides A|B|random` (monument sides), `--set Name=value,...` (engine settings, RULES.md §13).

### Cradle in the viewer

Start screen → **Cradle** (or `CatanVsAI.exe -game cradle`). Choose 2-7 players, monument sides and each seat
(human or an AI; `nn` when `StreamingAssets/cradle_nn.bin` is installed: `sh unity/sync_engine.sh "" "" "" cradle_nn.bin`,
the repository ships one). **Watch AIs** turns every seat into an AI and shows all hands (spectator).

* One tableau per seat: monument and side with built stages, the next stage's cost and effect, coins, shields,
  science symbols and sets, conflict tokens, production, neighbours and prices, the running score by category,
  built cards grouped by colour, cards tucked under the monument (face down) and the hand – face up in spectator
  mode or for your own seat, otherwise only its size. A ✓ marks seats that have chosen this round; their choice
  stays hidden until everyone has chosen.
* Right: era, round, pass direction, discard pile size, controls (New Game, Restart, Pause, Step, Back, Save replay,
  speed), the last AI decision and its reasons (spectator only), the hand you passed on, and recent events.
* Your turn: click a card in your hand to see every legal way to play it (build with each payment split, build free
  by chain or monument ability, monument stage, sell). *Suggest* shows the network's top three choices with
  probabilities (keys 1-3) and its win-chance estimate, or the balanced AI's choice without a network.
* Replays: Save replay / Load Replay (file path) on the start screen; Step and Back move through a replay.
* Self-test: `CatanVsAI.exe -game cradle -selftest <folder> [-seed N]` (a human seat played through the button path,
  illegal action refused, other hands hidden while the person plays, replay reload in spectator mode, Back/Step,
  and the determinism list `determinism_cradle_unity.txt` to compare with `cradle-hashes --games 25`).

## 6d. CATAN + Outbreak + Cradle (three-game match, headless)

Rules: `docs/trio/RULES.md` (checklist `RULES_CHECKLIST.md`, AI `AI.md`, results `RESULTS.md`). Players: the trio
heuristic `altruistic`, `self-interested`, `pragmatic`, `opportunistic` (optionally `<tendency>|<cradle style>` and
`#Industry=1.5;Science=0.5`), the unaware baseline `plain:<combined policy>|<cradle policy>`, and `random`.
Settings: `--set "Name=value Name=value"` (TrioConfig fields, space separated; CATAN + Outbreak settings in
`CombinedSet=a=1;b=2`, Cradle settings in `CradleSet=...`). Add `--match 3` to `trio-batch` / `trio-validate` for the
match rules (up to three CATAN games, `docs/match/RULES.md`).

**Playing it in the Unity viewer**:
- Launch: `CatanVsAI.exe -game trio`, or click **All three** on the CATAN start screen.
- Start screen: choose the rules (Match, up to 3 CATAN games, the default; or Original, one CATAN game), 3-6 players and the seats. One seat may be `human`.
- Screen layout: players on the left, the island in the middle, match status and recent events on the right.
- Your decisions open in a yellow panel at the bottom:
  - CATAN and Outbreak actions are grouped by kind. Click a district to filter them by place.
  - Cradle shows your hand as cards. Click one, then build it, tuck it under your monument, or sell it. The Cradle overlay opens by itself.
  - Industry allocation and science cures are plain buttons.
  - **Suggest** asks the pragmatic AI.
- Overlays: CATAN, Outbreak, Both, Cradle (every city's tableau).
- Hidden from you: other players' CATAN cards, other Cradle hands, and this round's Cradle choices.
- Replays: Back steps to your previous decision. Save and Load Replay work as in the other viewers.
- Self-test: `CatanVsAI.exe -game trio -selftest <folder> [-seed N]` (`docs/results/trio_viewer/`).

```
$C trio-play --players 4 --seed 7 --policies pragmatic,altruistic,self-interested,opportunistic --replay t.txt [--feed]
$C trio-replay --file t.txt                                  # re-simulate and check the final state
$C trio-batch --games 2000 --players 3-6 --csv trio.csv       # default pool: the four tendencies
$C trio-batch --games 2000 --players 3-6 --policies "pragmatic,plain:pragmatic|balanced"
$C trio-balance --games 1000 --players 3-6 [--variants default,no-industry,draft-every-2]
$C trio-validate --games 10000                               # integrity campaign (invariants, probes, replays)
$C trio-bench --games 20 --players 4
$C trio-hashes --games 5 --out trio.txt                      # determinism list
```

## 7. Determinism between Unity and headless runs

Unity runs C# on Mono; the CLI runs on .NET. To show they produce identical games:

* **Without a Unity licence**: `sh unity/determinism/check.sh "<Unity Editor>/Data" 250` compiles a tiny
  program against `Catan.Engine.dll`, runs 1,000 live AI games (250 for each player count) on Unity's bundled
  Mono runtime and the same games through the CLI, and diffs seed, winner, action count, turns and final state
  hash for every game.
* **Inside the Unity Editor**: menu **Catan → Determinism Report** (or batch mode:
  `-executeMethod CatanDeterminismMenu.RunBatch`) writes `Determinism/unity_hashes.txt`; compare it with
  `catan hashes --games 25 --out cli.txt`.
