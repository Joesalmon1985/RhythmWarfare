# Claude Code run prompt: skill benchmark and rollout-taught networks

How to use: open a new Claude Code session with the working directory
`C:\Users\joesa\Documents\Cursor\RhytmDrama\RhythmWarfare\catan` and paste everything below the line. Written
12 Dec 2026 against commit `05437da` on branch `back-to-basics`.

---

You are continuing the Rhythm Warfare "Back to Basics" project: C# rules engines and AI players for CATAN, Outbreak
(a cooperative disease game), Cradle (a drafting game), CATAN + Outbreak, and a three-game match. Today's job is to
build a reusable **skill benchmark**, measure the shipped neural networks on it, test whether **rollout search** can
teach them, and, only where that test passes, train and evaluate one improved network per game. Work through the
stages below in order, on your own, without stopping for confirmation between stages. Report honestly: a failed
experiment with numbers is an acceptable result; a claimed gain without them is not.

## 1. Read first (about 20 minutes)

In `docs/training/`:

1. `RUN_PLAN.md`: the stages, budgets, acceptance and stop/go rules. This prompt summarises it; where they differ,
   the plan's numbers win.
2. `TRAINING_APPROACH.md`: scenarios, rollout values, regret, labels, the gate G1, information rules, seeds.
3. `AI_CAPABILITY_AUDIT.md`: what exists, baseline hashes, measured speeds, tests T1-T7.
4. `SKILL_BACKLOG.md` (Priority 1) and the matching entries of `SKILL_CATALOGUE.md`.

Then skim `docs/ARCHITECTURE.md`, `docs/USAGE.md`, and the code you will extend:
`src/Catan.Cli/Trainer.cs`, `OutbreakTrainer.cs`, `CradleTrainer.cs` (BC and PPO loops, `Evaluate`),
`src/Catan.Engine/Training/PolicyNetwork.cs` (network, `DecisionSample`, file layout),
the three decision builders (`DecisionFeatures.cs`, `OutbreakNetwork.cs`, `CradleNetwork.cs`), the replay classes,
`Rng.cs` (`Reseed`, `State`) and `OutbreakGame.Sandbox`.

## 2. Hard rules

1. **Baselines are immutable.** Never write to these files; verify the hashes before and after the run:
   * `unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin` a601ab5466bad2dedf728d38c045fc8709bf7b922aca6cdde216770ce0b64e26
   * `.../outbreak_nn.bin` a65397ab3d60d26817c4aa9a65e88ab8f1174ba12ba459bf3bbe895ea45a33ae
   * `.../cradle_nn.bin` 251ed23c61fe0db66fae4ae8e9e2f8edc8fbffd1dc5ece1e02ba68c5f6cd32d9
   * `.../combined_nn.bin` f09bd6d71ea356207bcf376456b36b65f38cdf3f99628e7946c06130fb833a66

   Treat everything already in `nets/` and `out/nn/` as read-only. New networks go in `nets/skill/` under new names.
2. **No hidden information in policy inputs.** Inputs come only from the seat's observation. Never add opponents'
   unplayed development cards, deck orders, future dice, other Cradle hands or this round's picks, or anything
   derived from a rollout, a scenario tag or a label. Rollouts must re-randomise the future (dice, undrawn decks,
   every seat's random stream); they must never replay the original game's future. Detectors that select training
   positions read the observation only. Labels and auxiliary targets may use outcomes; they are outputs, never
   inputs. Keep the existing hidden-information tests passing and extend them to anything you add.
   Resource hands in CATAN are open to every AI by a recorded project rule; leave that as it is.
3. **Winning stays the objective.** Reinforcement learning keeps the win-only reward. Secondary scores (points
   margin, cures) may break ties between rollouts and appear in reports; they are not rewards.
4. **No new scripted strategy.** Do not add rules to the heuristic players and do not add new advisor votes. Facts
   about the position may become inputs only if a probe shows the need, and that is not today's work.
5. **Engines stay deterministic and unchanged in behaviour.** Engine projects are netstandard2.1 and must build for
   Unity. Put tooling in `Catan.Cli` where possible; engine additions are limited to small hooks (for example
   reshuffling the undrawn development deck from a given seed). The outputs of `hashes`, `outbreak-hashes`,
   `combined-hashes`, `cradle-hashes` and `trio-hashes` must be identical before and after your changes.
6. **Git.** Create branch `skill-training` from `back-to-basics`; first commit the planning documents in
   `docs/training/` if they are still untracked. Small local commits with clear messages. **Never push, never open a
   pull request, never rewrite history.** Ask the owner first if you think either is needed.
7. **No package installs.** `catan/.venv` has Python 3.13 and torch 2.11 with CUDA; numpy is **not** installed and
   is not needed (use torch only). Ask the owner before installing anything.
8. **Seeds.** Use the seed plan in `TRAINING_APPROACH.md` section 6. Final seeds (positions 2026121303, games
   2026121323) are used once, in stage 8, after the candidate network is fixed. Never tune on them.
9. **Machine.** 16 CPU threads, RTX 3060 12 GB. One heavy CPU job at a time; one GPU job at a time; do not take
   timing measurements while another heavy job runs. Run anything longer than about two minutes in the background
   and keep working on something that does not need the CPU.
10. **Evidence rules.** Every comparison uses the same seeds and seats for both sides and reports a standard error or
    interval. A lower training loss is not a result. A gain on targeted positions with a loss in whole games is a
    failure and is reported as one.

## 3. Facts you can rely on (measured 12 Dec 2026)

* Build: `dotnet build Catan.slnx -c Release`; CLI: `dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll <command>`.
  Tests: `tests/Catan.Tests`, `Outbreak.Tests`, `Cradle.Tests`, `Combined.Tests`, `Trio.Tests`, `World.Tests`.
* Eval commands: `nn-eval`, `outbreak-nn-eval`, `cradle-nn-eval`, `combined-nn-eval`; batch commands: `batch`,
  `outbreak-batch`, `cradle-batch`, `combined-batch`, `trio-batch` (`--match 3` for match rules). Networks are named
  `nn:<path>` in policy lists.
* All four networks are one class: sparse inputs, two hidden layers of 256, per-action logits with action
  features, a value head, file magic `CATAN-NN 2`. The combined decision builder has a `UseAdvisors` switch; the
  other three have none yet.
* Speeds, one thread: CATAN 252 games/s with heuristics, 11.8 with the network in every seat; Outbreak 42.9 with the
  containment heuristic, 14.2 with the network; Cradle 215 and 104. So heuristic continuations make rollouts cheap,
  and in Outbreak the advisors, not the network, are the cost.
* CATAN PPO: about 9.7 s per iteration of 512 games. GPU training of this network shape: about 200,000 samples/s at
  batch 1,024, against roughly 20,000-40,000 for the C# update (estimate; you will measure it in stage 1).
* `Rng.Reseed` exists. `OutbreakGame.Sandbox(seed)` and `Clone()` exist. CATAN `Game`, `CradleGame`, `CombinedGame`
  and `TrioGame` have no `Clone`: restore positions by replaying the action prefix (about a millisecond).
* Known results to reproduce roughly in stage 1: CATAN network 1.93x fair share against heuristics; Outbreak
  network 49-51% against containment's 47-48% at 2-4 players and about 4% at 5-6; Cradle network 3.24x.

## 4. Stages

Keep a running log in `docs/results/skill_m1/LOG.md` (time, command, seed, result). Check the clock against the
budgets; when behind, cut in this order: the Cradle benchmark, stage 7, the weaker game's training, side tasks.
Never cut stages 8 and 9.

### Stage 0. Checks (30 min)

Record the commit; create the branch; Release build; run all tests and the `validate` commands; verify the four
hashes; save the five `*hashes` outputs to `docs/results/skill_m1/hashes_before.txt`; confirm torch sees the GPU.
**If tests fail on the clean checkout, stop and report.**

### Stage 1. Baselines with existing tools (75 min)

1. Per-player-count tables for the three standalone networks on game seed 2026121322 (4,000 games per player count
   for CATAN and Cradle, 2,000 for Outbreak).
2. The CATAN network at a table of copies of itself, and one network seat against each heuristic style separately.
3. Add a no-votes switch to the CATAN, Outbreak and Cradle decision builders (vote features zeroed, nothing else
   changed, default behaviour identical) and a policy name for it; rerun the tables without votes.
4. Count how often each network's choice differs from every advisor's choice.
5. Print rollout seconds and update seconds per iteration in the PPO loops; run 3 iterations of each to read them.
   Write the networks to a scratch path.

Write `docs/results/skill_m1/baselines.md`. State in one line each: which networks depend on votes, and how an
iteration's time splits between rollouts and updates.

### Stage 2. Scenario tools (3 h; hard check at 14:30 local time or 5 h into the run)

Build, for CATAN, Outbreak and Cradle, in this order of games (finish one before starting the next):

1. **Scenario record**: game kind, configuration text, seed, seat policies, prefix length, deciding seat, tags.
   **Restore** by replaying the prefix; check the state hash.
2. **Re-randomise the future** after restore from a rollout seed: reseed the game generator and seat streams;
   reshuffle the undrawn CATAN development deck; use `Sandbox` for Outbreak.
3. **Rollout value**: for each candidate action, R continuations with the same R seeds for every candidate, played
   by a named continuation policy, scored by win (team win in Outbreak) with points margin or cures as the secondary
   score. Parallel over rollouts.
4. **Candidates**: each advisor's choice, the network's top three, one or two random legal actions, without
   duplicates; all legal actions when six or fewer.
5. **Detectors** (observation only) for: CATAN setup decisions, trade answers, robber moves with 2+ candidate hexes,
   deciding seat at 7+ points at the start of its main phase, end of turn above 7 cards with a build legal, Knight
   playable before the roll; Outbreak first action of a turn, flight or hospital build legal with a card of an
   uncured colour, giver and receiver within 3 links, surge chance 0.33+ with a 3-cube city in the discard; Cradle
   card completing a science set, era III decisions, a card worth much more to the next seat than to me.
6. **Commands**: `scenario-mine` (games in, positions out), `scenario-regret` (positions and a policy in; per-skill
   regret with standard error out), `scenario-label` (positions in; labelled samples out, with Q values), and a
   policy name `rollout:<base>` usable in the batch and eval commands.
7. **Exact probes**: CATAN win available this turn and not taken (bounded search inside the turn by replay, no
   player trades, capped nodes); Outbreak cure reachable this turn and not made; cure-colour cards spent on flights
   or hospitals; Cradle last pick of era III against the best immediate score.

Required tests: restore reproduces the hash (200 random scenarios per game); **future independence** (same rollout
seeds give the same Q whatever the original game's later random stream was); the deciding seat's inputs do not
change under re-randomisation; all existing tests; game hashes equal to `hashes_before.txt`.

Measure and log rollout throughput. **At the hard check**, if no game has passing tools, cut to one game and its
simplest positions (CATAN setup and trade answers) and tell the owner in the log.

### Stage 3. Gate G1 (60 min)

Play whole games, same seeds and seats, rollout player against its base policy (game seed 2026121322):

* CATAN, 4 players: one seat = shipped network with rollouts (up to 6 candidates x 16 rollouts, balanced heuristic as
  continuation) at setup and at detector positions; the comparison is the same seat played by the shipped network;
  other seats heuristics. 600 pairs.
* Outbreak, 4 players: all seats choose the first action of each turn by rollouts over the advisors' plans and the
  network's choice (up to 5 x 16, containment as continuation); comparison: containment in all seats, and the
  shipped network in all seats. 600 pairs.

**Go** for a game if the paired win-rate difference is positive with a 90% interval excluding zero. **Unclear:**
extend once to 1,500 pairs. **No-go:** log it, skip stages 5-7 for that game. If time allows, try the shipped
network as continuation on 200 pairs. If both games fail, skip to the fallback in section 6.

### Stage 4. Benchmark and choice of skills (45 min)

Mine benchmark positions on seeds 2026121302 (selection) and 2026121303 (final; mine and store, do not look at
results beyond counts). On the selection set, measure per-skill regret (32 rollouts per candidate, stream
2026121312) and the exact probes for: the shipped network, the same without votes, and the best heuristic. Cradle
is benchmark only. Write `docs/results/skill_m1/benchmark_baseline.md`.

Choose up to four skills per game for training: largest regret x frequency, from Priority 1 of the backlog, only in
games that passed G1. Skills with regret within two standard errors of zero are "already competent": say so and
leave them.

### Stage 5. Mining and labelling (45 min)

Mine training positions on seed 2026121301 from games by the shipped network, each heuristic style and 10%
random-move games: target 3,000 positions per chosen skill plus 10,000 ordinary decisions per game for retention.
Label with 32 rollouts per candidate (stream 2026121311); keep a label when the best candidate beats the second by
a paired test at 90%. Relabel 500 positions with a different stream: kept labels must agree in 80% or more, and
each skill needs 1,000 or more kept labels; otherwise raise to 64 rollouts once, or drop the skill.

### Stage 6. Skill training (75 min)

Fine-tune a **copy** of the shipped network: labelled decisions (target = labelled action) mixed 1:1 with retention
decisions (target = the frozen shipped network's own choice), vote features zeroed on 25% of samples, low learning
rate, early stopping on selection-set regret. At most two variants per game (second: 50% vote zeroing). Use the C#
trainer; use the PyTorch trainer only if side task A has passed its parity test.

**Continue** with a network only if selection regret falls on the trained skills and a 2,000-game selection-seed
table is not below the baseline by more than one standard error. Do not tune on the selection set more than twice.

### Stage 7. Consolidation (75 min; first to be cut)

From the stage 6 network: existing PPO, win-only reward, opponents = heuristics + frozen shipped network + the
learner, 25% of episodes started from mined positions with re-randomised futures. CATAN about 60 iterations of 512
games; Outbreak 20 iterations only if stage 6 passed; Cradle none. Keep it only if selection win rate and selection
regret are both no worse than the stage 6 network.

### Stage 8. Final evaluation (60 min; never cut)

Fix the candidate per game, then run once on final seeds, candidate and shipped network side by side:

* per-skill regret on final positions, trained and untrained skills;
* standalone tables per player count (10,000 games each for CATAN and Cradle, 4,000 for Outbreak);
* head to head against the shipped network; per heuristic style; without votes;
* CATAN + Outbreak and `trio-batch --match 3` (2,000 matches, 3-6 players) with the new files in place of the old
  where policy names allow; report collective defeat and wins;
* decisions per second.

Success and failure are defined in `RUN_PLAN.md` stage 8. Apply them literally.

### Stage 9. Results and commits (30 min; never cut)

`docs/results/skill_m1/SUMMARY.md`: what was built, the gate results, the baseline and final tables, what passed and
what failed, sha256 of each new network, seeds, commit, exact commands, compute time per stage, and the three most
useful next steps. Update the "Today" lines in `SKILL_CATALOGUE.md` for the skills you measured. Verify the four
baseline hashes and the game hashes again. Commit locally.

## 5. Side tasks you may delegate

At most one implementation agent beside you, in its own worktree, on files you do not touch; read-only agents
freely. They must not run heavy CPU jobs while you are measuring.

* **A. PyTorch trainer** in `python/`: load and save the `CATAN-NN 2` layout; read a binary sample batch whose
  format you define first (sparse inputs, legal ids, sparse action features, chosen action, log-probability, value,
  advantage, return, label, Q values); masked RBC and PPO losses on the GPU; a parity test (logits within 1e-4 of C#
  on 10,000 recorded decisions, same chosen action in 99.9%+). Torch only.
* **B. Trio survival network design** (read-only, two pages in `docs/training/`): inputs, action ids, reuse of the
  combined and Cradle encoders, behaviour cloning from the tendency AIs, rollout score = team survival.
* **C. Emergent-behaviour statistics** (read-only): which per-seat counters `trio-batch --csv` already has for
  cooperation and free-riding, and which are missing.

Check any delegated result yourself before relying on it.

## 6. Fallbacks

* GPU trainer missing or failing parity: C# trainers; nothing else changes.
* Rollouts slower than half the estimate: 16 rollouts, 4 candidates, 1,000 positions per skill, heuristic
  continuations; Outbreak rollouts cut to 4 player turns scored by survival and cures.
* G1 fails for one game: no training there; its benchmark still ships.
* G1 fails for both: deliver stages 0-4, run stage 8 for the shipped networks only (so the final-seed baseline
  exists), and write a diagnosis: which decision types the rollout player loses on, the effect of more rollouts,
  wider candidates and the network as continuation.
* Anything that needs an owner decision (pushing, installing, changing rules or the shipped networks, changing what
  AIs may see): do not do it; write the question at the top of `SUMMARY.md` and carry on with the rest.

## 7. End-of-run message to the owner

Short and factual: what now exists, the gate outcome per game, the before and after numbers that matter (regret on
unseen positions, whole-game win rates, with intervals), what failed, what was not done, where the files are, and
any decision waiting for them.
