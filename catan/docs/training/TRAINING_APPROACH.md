# Scenario-based evaluation and training: the proposed approach (12 Dec 2026)

One idea carries the whole plan: **use search on real positions as the teacher, and whole-game results as the
judge.** A position is restored from a replay, each candidate action is tried, the game is played on many times with
fresh randomness, and the action that wins most is the label. The same measurement, applied to what a policy
actually chose, is its skill score. No heuristic decides what is "right".

This fits the code as it stands: every game already has exact replays, legal-action lists, invariant checkers and a
common training sample (`DecisionSample`).

## 1. Scenarios

**A scenario is a replay prefix.** Record: game kind, configuration text, seed, seat policies, the number of actions
to replay, the deciding seat, and tags (skill IDs, detector values). Restoring it re-simulates the prefix through the
real engine and checks the state hash, so a scenario can never be an illegal state.

| Source | How | Use |
|---|---|---|
| Mined from natural games (default) | Play games with a mix of heuristics and networks; at each decision run **detectors** and keep the positions that fire | training and evaluation |
| Whole phases | Every decision of a phase, such as setup placement, trade answers, discards, the first action of an Outbreak turn | training and evaluation |
| Constructed | Built with the engines' `Debug*` setters, then passed through the invariant checker | behaviour tests only, as the tendency tests do today; never the bulk of training |

Detectors read **public information only** (what the deciding seat's observation contains). Examples: "an opponent
shows 8+ points", "my hand is above 7 at the end of the turn and a build is legal", "two linked cities at 3 cubes",
"surge chance 0.33 or more and a 3-cube city in the discard", "a card in hand completes a science set".

Sets and seeds are separate by construction (section 6): positions for training, for model selection and for the
final report come from different game seeds.

## 2. Measuring a decision: rollout values

For a restored position and a candidate action *a*:

1. Apply *a*.
2. **Re-randomise the future** with rollout seed *r*: dice, the undrawn development deck, Outbreak deck orders
   (`Sandbox` does this already), future Cradle deals, and every seat's own random stream.
3. Play on with a fixed **continuation policy** for every seat, to the end of the game or for a set number of turns.
4. Score the result for the deciding seat: win (or team win), plus a low-noise secondary score used only to break
   ties and to report (final points margin in CATAN and Cradle, cures found in Outbreak).

Q(a) is the mean over R rollout seeds. **Every candidate uses the same R seeds** (common random numbers), so
differences between candidates are paired and far less noisy than the values themselves.

* **Candidates:** every advisor's choice, the network's top three, and one or two random legal actions, without
  duplicates; all legal actions when there are six or fewer. The random ones let search find moves no heuristic
  proposes.
* **Continuation policy:** the current best network for the deciding seat's side, the usual opponents elsewhere.
  Heuristic continuations are the cheap first version (setup placement, where a rollout is a whole game).
* **Horizon:** to the end by default. In Outbreak, 3-5 player turns scored by the network's value were the best
  horizons in published work; use them only after the value head passes the calibration test (T5 in the audit).

Three outputs come from the same machinery:

| Output | Definition | Purpose |
|---|---|---|
| **Regret** of a policy on a scenario set | mean of Q(best candidate) - Q(the policy's choice) | the skill benchmark; lower is better; needs no labels from heuristics |
| **Labels** | the best candidate, kept only when it beats the second best by a paired test, plus the Q values | training targets |
| **A search player** (`rollout:<policy>`) | plays whole games choosing by rollouts at tagged decisions | the gate below |

**The gate before any training (G1).** A search teacher is worth distilling only if it beats its own continuation
policy over whole games, on paired seeds, with a confidence interval that excludes zero. If it does not, the labels
are noise and the experiment stops there. Published results give reason to expect it will: rollout search on a
trained CATAN policy won 47 of 100 games against three copies of that policy, and planning raised a Pandemic
heuristic from 2% to 34%.

**Label quality check.** Label the same 500 positions twice with different rollout seeds. If the kept labels agree in
fewer than 80% of positions, raise R or tighten the paired test.

## 3. Training with the labels

In order of use. Each step keeps winning the game as the only real objective.

1. **Rollout-labelled behaviour cloning (RBC).** Fine-tune the existing network: cross-entropy to the labelled best
   action on scenario decisions (or to a softmax of the Q values), mixed 1:1 with ordinary decisions from natural
   games where the target is the **frozen baseline's own choice**. The second half stops the network forgetting what
   it already does well. The C# trainers can do this today; it is the BC loop with a different target.
2. **Consolidation by whole-game PPO.** From the fine-tuned network, the existing PPO loop with win-only reward,
   against a mixed pool: heuristics, the frozen baseline network, and the learner itself. A share of episodes (start
   with 25%) begins from mined positions with the future re-randomised, so rare, decisive situations are seen more
   often without changing the reward.
3. **Repeat** with the new network as continuation policy (expert iteration). One round on the run day.

What is deliberately not built:

| Considered | Decision | Reason |
|---|---|---|
| Specialist policy heads or one network per skill | No | One network on a mixture of scenarios is simpler, and the skills interact (CAT-19 feeds CAT-03, 17, 21) |
| Skill rewards inside PPO | No | Win-only reward stays. Secondary scores rank rollouts and are reported, nothing more |
| Auxiliary prediction heads | Later, in PyTorch only | Extra heads train the shared layers and are dropped at export, so C# inference is unchanged. First targets: each seat's final points and the winner (CAT-19), collective defeat (X-07), the next seat's pick (CRA-15). Targets may use hidden or future facts; they are never inputs |
| Opponent-modelling module | No | Covered by auxiliary targets if they prove useful |
| Deeper search at play time (MCTS in the shipped player) | No | The aim is a network that plays well alone. Search is a training-time teacher |
| New observation inputs | Only where the catalogue says OBS, after a probe shows the skill is weak | Any input change means a new network layout and retraining; the baselines keep the old layout |
| Self-play league | Later | Historical checkpoints as opponents are enough for now; published 7 Wonders self-play gained slowly |

## 4. Moving off the advisor votes

The owner does not want networks that are wrappers around scripted heuristics. The route, measured at each step:

1. **Measure** how much each network leans on votes (T1 vote ablation, T2 deviation analysis).
2. **Widen the candidates** beyond the advisors (section 2), so labels can contradict every vote.
3. **Vote dropout** during RBC and PPO: zero the vote features for a share of samples (start 25%, raise while
   no-vote play holds up). The network must act without them some of the time.
4. **Report every network twice**: with votes and with votes zeroed. The second number is the network's own skill.
5. **Replace decisions with facts.** Where a skill needs information the flat encoding hides (per-player production,
   road distances, turns until a seat acts), add the fact as an input. Facts about the position are legitimate
   inputs; another player's recommended move is what should fade out.

Heuristic *measurements* (Cradle's 13 score changes, Outbreak's evaluation change) are facts about an action, not
decisions. They stay unless ablation shows they are doing the deciding.

## 5. Information rules for the new machinery

| Risk | Rule |
|---|---|
| A restored position replays the same future dice and deck order | Rollouts always re-randomise the future. A test proves that rollout results do not change when the original game's remaining seed stream changes |
| Rollouts run on the true hidden state (opponents' development cards, Cradle hands) | First version: allowed for **labels**, because the network still sees only its observation and learns the average over what it cannot see. Stated in every results file. Better version: re-deal hidden cards consistently with the observation (Outbreak already does) |
| Detectors or tags built from hidden state would bias training toward hidden facts | Training detectors read the observation only. Tags are never network inputs |
| Auxiliary targets | Outputs only. A test checks that the inputs of two positions differing only in hidden state are identical (the existing hidden-information tests, extended to any new input) |
| Advisor votes inside rollouts | Unchanged: advisors see the observation |
| Selecting labels on the final seeds | Final-report positions are mined from their own game seeds and are never labelled for training |
| Constructed positions | Must pass the invariant checker; used for behaviour tests, not as the training bulk |

## 6. Evaluation protocol

Seeds for the run day (none used before): mining 2026121301 (training), 2026121302 (selection), 2026121303 (final);
rollout streams 2026121311 (labels), 2026121312 (benchmark); whole games 2026121321 (training), 2026121322
(selection), 2026121323 (final, run once after the choice is made).

Every candidate network is reported on all of these, baseline beside it, same seeds and seats:

| Level | Measure | Passes when |
|---|---|---|
| Targeted scenarios, training distribution | regret on held-out positions of the trained skills (selection seeds) | regret falls |
| Unseen scenarios | regret on final-seed positions, and on skills that were **not** trained | trained skills fall; untrained skills do not rise by more than one standard error |
| Whole standalone games | the existing `*-nn-eval` tables on final seeds | not worse than the baseline by more than one standard error; "better" needs a paired interval above zero |
| Against existing networks | head to head with the frozen baseline in the same games (one new seat at a table of baselines, and the reverse) | above the fair share with the interval excluding it |
| Against heuristics | per style and per player count | no style or player count falls materially |
| Without votes | all of the above with vote features zeroed | reported; no pass mark yet |
| Combined and match play | combined and trio tables with the new network in place of the old | collective defeat not higher |
| Cost | games per second and microseconds per decision | reported |

A skill counts as acquired only when its regret falls on unseen positions **and** whole-game results do not get
worse. A falling training loss counts for nothing. A targeted gain with a whole-game loss is a failure and is
reported as one.

## 7. GPU training pipeline

The audit shows where the GPU helps (the gradient update, 5-10x) and where it does not (advisor cost, simulation).
The design keeps every game in C# and avoids per-step calls between processes:

```
C# (16 threads)                               PyTorch (RTX 3060)
play games / rollouts with the current   -->  read sample batch (sparse inputs, legal ids,
network (existing in-process inference)       action features, chosen, log-prob, value,
write DecisionSample batch, binary             advantage, return, label, aux targets)
                                              train: RBC or PPO loss, masked legal actions
load new weights (CATAN-NN 2 layout)     <--  write weights in the same layout + optimiser state
```

* **One sample format for all four games** (`DecisionSample` already is).
* **Variable legal actions:** pad to the batch maximum with a mask; action-id weights by embedding lookup; sparse
  inputs by `EmbeddingBag` with per-sample weights. The micro-benchmark in the audit used exactly this.
* **Import and export:** the existing `.bin` files are a header and nine float arrays in a fixed order, so existing
  networks load into PyTorch and trained ones load into C# unchanged. Auxiliary heads are not exported.
* **Parity test:** for 10,000 recorded decisions, the PyTorch logits and the C# logits agree to 1e-4 and the chosen
  action is the same in at least 99.9%. Games are always played by the C# network, so Unity = .NET determinism is
  unaffected.
* **Recovery:** each iteration writes the network, the optimiser state and a line in a run log; a run restarts from
  the last line. Every run records its seeds and the commit.
* **Fallback:** the C# trainers. RBC on tens of thousands of labelled decisions takes minutes on the CPU, so the GPU
  is not on the critical path of the first experiments.
* **Later:** a wider or deeper network, and inputs that respect the board's shape, cost nothing extra on the GPU.
  That is the real reason to build the pipeline.
