# Run plan for the training day (written 12 Dec 2026, planned for 13 Dec 2026)

One working day, one lead agent, the RTX 3060 and 16 CPU threads. The method is in
[TRAINING_APPROACH.md](TRAINING_APPROACH.md); the skills are in [SKILL_BACKLOG.md](SKILL_BACKLOG.md); the agent's
instructions are in [RUN_PROMPT.md](RUN_PROMPT.md). All times are estimates from the measurements in
[AI_CAPABILITY_AUDIT.md](AI_CAPABILITY_AUDIT.md), section 5.

**What the day should produce:** a reusable skill benchmark for CATAN, Outbreak and Cradle; baseline numbers for
the shipped networks on it; one honest test of whether rollout search can teach those networks anything (gate G1);
and, where the gate passes, one new network per game that is measurably better on unseen positions without losing
whole-game strength. If the gate fails, the benchmark and the diagnosis are the result.

**Scope decision.** The three-game match has rules and heuristic players but no network, encoder or trainer, so the
day uses the brief's fallback: standalone games and reusable skill benchmarks. The match is measured (stage 8) and
the trio survival network is first in the next session's backlog.

## Stages

| # | Stage | Budget | Depends on | Machine use |
|---|---|---|---|---|
| 0 | Repository and infrastructure checks | 0:30 | – | light |
| 1 | Baseline evaluation with existing tools | 1:15 | 0 | all CPU threads, in bursts |
| 2 | Scenario tools (the main build) | 3:00 | 0 | light, tests |
| 3 | Gate G1: does the search teacher beat its own policy? | 1:00 | 2 | all CPU threads |
| 4 | Skill benchmark and choice of skills | 0:45 | 2 | all CPU threads |
| 5 | Mining and labelling | 0:45 | 3, 4 | all CPU threads |
| 6 | Skill training (RBC) | 1:15 | 5 | CPU, or GPU if side task A passed |
| 7 | Consolidation by whole-game PPO | 1:15 | 6 | all CPU threads (GPU optional) |
| 8 | Final evaluation, once, on final seeds | 1:00 | 6 or 7 | all CPU threads |
| 9 | Results, checkpoints, commits | 0:30 | 8 | light |

Total about 11 hours. **Cut order when behind:** Cradle benchmark (in 4), consolidation (7), the second game's
training (keep whichever game passed G1 more clearly), the optional side tasks. Never cut stage 8 or 9.

### 0. Repository and infrastructure checks

* Branch `back-to-basics`, commit recorded; create working branch `skill-training`. Never push.
* Release build; all test projects pass; `validate` commands pass.
* The four shipped networks match the sha256 values in the audit.
* Save the output of `hashes`, `outbreak-hashes`, `combined-hashes`, `cradle-hashes`, `trio-hashes` to compare at the
  end.
* `catan/.venv`: torch sees the GPU.

**Accept:** all green. **Stop** if tests fail on a clean checkout: report, do not work around.

### 1. Baseline evaluation with existing tools

* T7 per-player-count tables for the three standalone networks on the selection seed (2026121322).
* T6 opponents never trained against: the CATAN network at a table of copies of itself (no such result exists), and
  one network seat against each heuristic style separately.
* T1 vote ablation: add a no-votes switch for the CATAN, Outbreak and Cradle networks (the combined one has
  `UseAdvisors`); rerun the tables.
* T2 deviation analysis: how often the network's choice differs from every advisor.
* Trainer timing: print rollout seconds and update seconds per iteration in the PPO loops; run 3 iterations each.

Volumes: 4,000 games per player count for CATAN and Cradle, 2,000 for Outbreak.

**Accept:** a results file with every table, with and without votes, and the rollout/update split.
**Decision recorded:** which networks are advisor followers by measurement, and whether the gradient update really is
the larger share of a PPO iteration (this decides how much the GPU pipeline matters).

### 2. Scenario tools

Smallest set that serves all later stages, for CATAN, Outbreak and Cradle:

1. **Scenario record** and **restore by replay** with a state-hash check.
2. **Future re-randomisation** after restore: reseed the game generator and every seat's stream; reshuffle the
   undrawn CATAN development deck; Outbreak through `Sandbox`; Cradle's future deals through the reseed.
3. **Rollout value** Q(a) with common random numbers, on 16 threads.
4. **Detectors** for the Priority 1 skills, reading the observation only.
5. Three commands: mine positions; measure a policy's regret on a position set; write labels.
6. A **rollout player** usable in the existing batch and eval commands.

Restore is by replay for every rollout (a prefix replays in about a millisecond; no `Clone` exists for CATAN or
Cradle). Add `Clone` only if restore exceeds 20% of rollout time.

Tests that must exist and pass:

* restoring a scenario gives the recorded state hash, for 200 random scenarios per game;
* **future independence:** rollout results from a restored position are identical whatever the original game's
  remaining random stream was (change the original seed's continuation, same rollout seeds, same Q);
* inputs of the deciding seat are unchanged by the hidden-state re-randomisation;
* the existing game hashes are unchanged (stage 0 file).

**Accept:** tests pass; rollout throughput measured and written down. **Stop/go at 14:30:** if the tools are not
passing tests for at least one game, cut to that game's simplest case (CATAN setup placement and trade answers, or
Outbreak first action of a turn) and drop the other games from stages 3-7.

### 3. Gate G1

For CATAN and Outbreak, play whole games with the rollout player and with its base policy on the same seeds and
seats (seed 2026121322).

| Game | Rollout player | Base | Games | Candidates x rollouts |
|---|---|---|---|---|
| CATAN, 4 players | one seat: shipped network + rollouts at tagged decisions and setup | the same seat played by the shipped network | 600 pairs, 1,500 if unclear | up to 6 x 16 |
| Outbreak, 4 players | all seats: rollouts over the advisors' plans (plus the network's choice) at the first action of each turn | containment, and the shipped network | 600 pairs | up to 5 x 16 |

Continuation policy: start with heuristics (balanced for CATAN, containment for Outbreak); try the shipped network
as continuation on 200 pairs if time allows.

**Go** for a game when the paired win-rate difference is above zero with a 90% interval that excludes zero.
**Unclear** (difference positive, interval includes zero): extend once. **No-go:** record it, skip stages 5-7 for
that game, spend the time on the other game and on the benchmark. If both fail, go to the fallback below.

### 4. Skill benchmark and choice of skills

* Mine benchmark positions on seed 2026121302 (selection) and 2026121303 (final): 1,000 per skill and set where the
  detector fires often enough, else all that are found in 4,000 games.
* Measure regret of the shipped network, its best heuristic, and the network without votes, per skill; plus the
  exact probes (CAT-20 wins missed, OUT-04 cures missed, OUT-07 cure cards burnt, CRA-10 last pick).
* Cradle: benchmark only (CRA-07, CRA-10, CRA-13) unless time is plentiful.

Rollouts for the benchmark: 32 per candidate, stream 2026121312.

**Accept:** a baseline table: skill, positions, regret with standard error, for each policy.
**Choose** up to four skills per game for training: highest total regret (regret x how often the position occurs),
from the Priority 1 list. A skill with regret within two standard errors of zero is "already competent": record it
and do not train it.

### 5. Mining and labelling

* Mine training positions on seed 2026121301 from games played by a mix: shipped network, each heuristic style, and
  10% random-move games for variety. Target 3,000 positions per chosen skill, plus 10,000 ordinary decisions per game
  for the retention half.
* Label with 32 rollouts per candidate, stream 2026121311; keep a label when the best candidate beats the second by
  a paired test at 90%.
* Label-quality check on 500 positions with a second rollout stream.

**Accept:** kept-label agreement of 80% or more; at least 1,000 kept labels per chosen skill. Below that: raise
rollouts to 64 for that skill once, or drop the skill.

### 6. Skill training (RBC)

* Fine-tune a copy of the shipped network: labelled decisions mixed 1:1 with retention decisions (target = the frozen
  baseline's choice); vote dropout 25%; small learning rate; early stopping on **selection-set regret**, not loss.
* Two variants per game at most: (a) all chosen skills together, (b) the same with vote dropout 50%.
* Checkpoints in `nets/skill/` with new names.

**Accept (to continue to 7):** regret on selection positions falls for the trained skills, and a 2,000-game
selection-seed table is not below the baseline by more than one standard error. Otherwise stop for that game and
report; do not tune further on the selection set more than twice.

### 7. Consolidation by whole-game PPO

* From the stage 6 network: the existing PPO loop, win-only reward, opponents = heuristics + the frozen baseline
  network + the learner; 25% of episodes start from mined positions with re-randomised futures.
* CATAN: about 60 iterations of 512 games (about 10 minutes at the logged speed). Outbreak: only if stage 6 passed,
  20 iterations with all-network teams. Cradle: none.
* Keep the best checkpoint by selection-seed win rate with paired seeds.

**Accept:** selection-seed win rate not below the stage 6 network, selection regret not above it. Otherwise the
stage 6 network is the candidate.

### 8. Final evaluation

Once, after the candidate is fixed, on seeds never used before (2026121303 positions, 2026121323 games). Candidate
and baseline side by side, every level of the table in TRAINING_APPROACH.md section 6:

* regret on final positions, trained skills and untrained skills;
* standalone tables per player count: 10,000 games per player count for CATAN and Cradle, 4,000 for Outbreak;
* head to head with the frozen baseline network;
* per heuristic style; without votes;
* CATAN + Outbreak and the three-game match (`--match 3`, 2,000 matches, 3-6 players) with the new network files
  in place of the old ones, played plain and inside the tendency AIs where the policy names allow it;
* decisions per second.

**Success for a game:** regret falls on unseen positions of the trained skills (interval excludes zero), untrained
skills do not rise by more than one standard error, and whole-game results are not worse by more than one standard
error. **Clear success:** whole-game win rate also rises with a paired interval above zero.
**Anything else is reported as a failure of that experiment**, with the numbers.

### 9. Results, checkpoints, commits

* `docs/results/skill_m1/`: one summary, raw outputs, seeds, commit, commands.
* Update the "Today" lines of the catalogue for the skills measured.
* New networks stay in `nets/skill/` (git-ignored) with sha256 values in the summary. Shipped networks untouched;
  whether a new network replaces one in the viewer is the owner's decision.
* Small local commits on `skill-training`. No push, no pull request.

## Side tasks for parallel agents

At most one implementation agent beside the lead, in its own worktree, on files the lead does not touch. Heavy CPU
jobs and timing measurements must not overlap: the lead owns the 16 threads during stages 1, 3, 4, 5, 7, 8; only one
job at a time uses the GPU.

| Task | Kind | When | Output |
|---|---|---|---|
| **A. PyTorch trainer** (`python/`): load and save the `CATAN-NN 2` layout, read the binary sample batch, masked RBC and PPO losses, parity test against C# logits on 10,000 decisions. No numpy (not installed); torch only | implementation, worktree | from the start; needs the sample file format agreed with the lead first | used in stage 6 only if the parity test passes before stage 6 starts; otherwise it is the next session's starting point |
| **B. Trio survival network design**: inputs, action ids, reuse of the combined and Cradle encoders, BC plan, rollout score = team survival; a design note of two pages, no code | read-only | any time | first item of the next session |
| **C. Emergent-behaviour statistics**: which per-seat counters the trio CSV already has for X-08 (medical Knights for others, treats away from own districts, cures contributed, wins) and what is missing | read-only | any time | list for the next session |

## Fallbacks

| If | Then |
|---|---|
| The trio match has no network (true today) | Standalone games and the benchmark, as planned; match measured in stage 8; design note B |
| The GPU pipeline is incomplete or fails parity | C# trainers on the CPU for stages 6-7; nothing else changes |
| Rollout throughput is below half the estimate | 16 rollouts, 4 candidates, 1,000 positions per skill, heuristic continuations; Outbreak rollouts cut to 4 player turns scored by cures and survival |
| G1 fails for one game | No training for that game; its benchmark still ships |
| G1 fails for both | The day delivers stages 0-4 and 8 for baselines, plus a diagnosis: widen candidates, raise rollouts, try the network as continuation, look at which decision types the rollout player loses on |
| Scenario tools are late (14:30 check) | One game, simplest positions (CATAN setup and trade answers) |
| Tests fail on a clean checkout | Stop and report |

## Owner decisions the plan assumes

| Question | Assumed |
|---|---|
| Resource hands open to every AI, as the code has it | Yes; the combined and trio rule texts are not edited |
| Local commits on a new branch | Yes; nothing is pushed |
| New packages | None (numpy is not needed) |
| Replacing shipped networks in the viewer | No; owner decides after reading the results |
