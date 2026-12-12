# Existing AI: capability audit and gap analysis (12 Dec 2026)

Source of truth: the code at `back-to-basics` 05437da (clean tree, 10 commits ahead of origin). Skill IDs refer to
[SKILL_CATALOGUE.md](SKILL_CATALOGUE.md). Everything here was read from code, docs and logs, or measured in this
session; estimates are marked as estimates.

## 1. What exists

| Game | Heuristic players | Network | Inputs / action ids / action features | Result on fresh seeds |
|---|---|---|---|---|
| CATAN | `HeuristicPolicy`: balanced, development, expansionist (one-step, goal based) | `catan_nn.bin` (BC, then PPO vs heuristics, no self-play) | 2,804 / 583 / 24, of which 3 advisor votes | 1.93x fair share vs heuristic tables (best heuristic 1.22x) |
| Outbreak | `OutbreakHeuristic`: balanced, containment, research (beam search over the rest of the turn) | `outbreak_nn.bin` (BC, then PPO) | 1,534 / 311 / 26, of which 3 votes + the heuristic evaluation change | 48.7-51.4% vs containment 47.2-48.0%: equal within noise; 4% at 5-6 players |
| Cradle | `CradleHeuristic`: six styles (one-step, 13 measurements) | `cradle_nn.bin` (BC, PPO vs heuristics with 25% self-play) | 1,165 / 461 / 40, of which 6 votes + 13 heuristic measurements | 3.24x fair share; 1.02x against itself |
| CATAN + Outbreak | `CombinedHeuristic`: four tendencies | `combined_nn.bin` (BC, PPO self-play) | 4,338+ / 1,086 / 62, of which 4 tendency votes (+3 CATAN, +3 Outbreak) | 0.555 vs tendency AIs 0.578: equal within noise; 0.201 without votes |
| Three-game match | `TrioHeuristic`: four tendencies + trio incentives | none | – | mixed heuristic table loses 46-52%; shipped networks played plain lose 94-95% |

All four networks are the same class (`Catan.Training.PolicyNetwork`): sparse inputs, two hidden layers of 256, one
logit per legal action = bias + action-id weights + state-dependent weights on the action's features, and a value
head. All were trained on the CPU by the C# trainers (`Trainer.cs`, `OutbreakTrainer.cs`, `CradleTrainer.cs`,
`CombinedTrainer.cs`). They play greedily.

### Immutable baselines

These four files are committed and must never be overwritten. New networks get new names.

| File (`unity/CatanViewer/Assets/StreamingAssets/`) | sha256 |
|---|---|
| `catan_nn.bin` | a601ab5466bad2dedf728d38c045fc8709bf7b922aca6cdde216770ce0b64e26 |
| `outbreak_nn.bin` | a65397ab3d60d26817c4aa9a65e88ab8f1174ba12ba459bf3bbe895ea45a33ae |
| `cradle_nn.bin` | 251ed23c61fe0db66fae4ae8e9e2f8edc8fbffd1dc5ece1e02ba68c5f6cd32d9 |
| `combined_nn.bin` | f09bd6d71ea356207bcf376456b36b65f38cdf3f99628e7946c06130fb833a66 |

Earlier checkpoints (`catan/nets/`, `catan/out/nn/`) are git-ignored working files; treat them as read-only too.

## 2. Findings that shape the plan

1. **Three of the four networks are advisor followers.** The Outbreak network reaches 100% held-out agreement with
   the containment vote; the combined network's teacher equals its own tendency vote in 96.4% of decisions and the
   network falls to about a third of the win rate without votes; the first CATAN network without votes reached 0.6x.
   Only Cradle is clearly above its teachers (3.24x vs 1.23x), and its inputs still carry six votes and 13 heuristic
   measurements. No vote-ablation has been run on the CATAN or Cradle networks, so their dependence is unknown.
2. **PPO with a win-only reward improved CATAN and Cradle but not Outbreak or the combined game.** Outbreak's team
   reward is shared by every decision of every seat (weak credit assignment), and the combined value head predicts
   no better than a constant. More of the same PPO is unlikely to help those two.
3. **No network has been tested for any individual skill.** Every existing result is a whole-game win rate. Nothing
   shows, for example, whether the CATAN network finds a win that is available this turn.
4. **The flat CATAN encoding hides spatial structure.** The network sees 80 vertex slots and 109 edge slots as
   unrelated inputs. Production per player and resource, distances, contested spots and road threats are all
   derivable but must be learned slot by slot; the 0.6x result without votes suggests they are not.
5. **Card memory in Cradle is one hand deep.** The observation holds the current hand and the hand just passed. Hands
   seen in earlier rounds, which return at small tables, are not remembered.
6. **Outbreak heuristics plan one turn of one player.** The beam search stops at the end of the action step. Meeting
   a teammate next turn, or acting because of who moves before the next spread, is only approximated by the
   evaluation's distance terms.
7. **No trio network exists.** Survival training, the owner's next step, has no encoder or trainer yet.

## 3. Capability classes

Classes asked for in the brief. A skill appears where the evidence puts it; "unknown" means it is available but no
test exists. Per-skill detail is in the catalogue's "Today" lines.

| Class | Skills |
|---|---|
| Implemented and shown effective | CRA-02 marginal points, CRA-03 chains, CRA-05 era I economy, CRA-06 military posture, CRA-08 monument timing, CRA-10 guilds (network measurably does more of each than the heuristics and wins); CAT-01 production valuation, CAT-07 goal selection (heuristic, and network by imitation); OUT-01 treat priority, OUT-02 movement, OUT-04 cure execution, OUT-05 deck memory, OUT-12 event timing (heuristic rules, behaviour tests, 48% wins); X-03 medical Knight, X-04 district protection, X-10 allocation (tendency AIs, behaviour tests) |
| Partially implemented | CAT-03 robber (hits leader, ignores what the victim holds and my own needs), CAT-13 development cards (Knight only to take Largest Army or free my hex), CAT-14/15 army and road races (bias terms, no defence), CAT-17 trade answers (value margin + refuse at 8 points), CAT-06 supply trades, CAT-08 setup pair (each settlement valued alone), OUT-07 card conservation (evaluation penalty only), OUT-08 colour assignment (convex "best holder" term), OUT-09 shares (distance terms), OUT-13 cure vs contain (weights, fixed per style), CRA-07 science (potential term; the scientific style is the weakest at 0.75x), CRA-13 denial (weight 0.2, next seat only), X-01 industry vs science, X-02 science cure choice, X-07 danger-aware effort, X-08 last-cure withholding |
| Available to the network, not shown learned | CAT-04 seven risk, CAT-10 archetype switching, CAT-16 Monopoly timing, CAT-19 leader reading, CAT-20 win this turn, CAT-21 stop a win, CAT-22 tempo, CAT-26 and OUT-20 and CRA-17 player-count adaptation, OUT-06 surge timing, OUT-14 eradication, OUT-15 cube supply, OUT-17 deck clock, OUT-18 calculated risk, CRA-09 coins, CRA-12 reading neighbours, CRA-16 cross-era planning |
| Poorly represented in the inputs | CAT-09 scarcity and CAT-11 expansion races and CAT-23 blocking (need per-player production, distances, contested spots), CAT-15 road defence (no road-threat feature), CRA-14 hand tracking (one hand of memory), CRA-15 anticipating picks (no record of what neighbours took from which hand), OUT-16 multi-turn team plans (no turn-order-to-next-spread feature beyond whose turn it is), X-09 match planning and X-11 tempo (no match inputs exist yet) |
| Impossible in the current action space | CAT-18 general offers (network: 230 catalogue offers of 1-2 cards a side, 3 a turn; no counter-offers; paired player cannot trade with players), CAT-25 negotiation, promises, concealment (no free communication; resource hands are open), Pandemic-style free card passing and talk (Outbreak shares are rule-bound; there is nothing to negotiate) |
| Absent | CAT-24 inference of opponents' development cards, OUT-19 role combinations as plans, CRA-18 portfolio choice as an explicit decision, X-05 spots that persist across CATAN resets, X-08 reciprocity, X-12 cross-game denial beyond the next seat |

## 4. Information restrictions

Checked in code. "OK" means the policy input cannot contain the item.

| Item | Status | Evidence |
|---|---|---|
| Opponents' unplayed development cards, hidden points | OK | `Observation` holds counts only; `PublicEventLog.Mask`; `HiddenInfoTests`, `NeuralTests` (inputs identical when only hidden cards differ) |
| Development deck order, future dice, generator state | OK | not in `Observation`; `Observation_type_exposes_no_deck_rng_or_game_reference` |
| **CATAN resource hands** | **Open to every AI, by a recorded project rule, but the combined and trio rule texts say otherwise** | `Observation.Hand` is every player's exact hand (`Observation.cs`), encoded for all seats (`ObservationEncoder.cs` line 59) and used by the heuristic (Monopoly counts others' cards). `RULES_CHECKLIST.md` deviation 8 calls this a project requirement; `VIEWER_DESIGN.md` accepts it "for now". `combined/RULES.md` section 8 and `trio/RULES.md` section 7 say hands are private with counts public, yet `CombinedObservation.Catan` is the same open `Observation`. See the decision below. |
| Outbreak deck orders | OK | `OutbreakObservation` is a sandbox copy with hidden orders re-randomised; `Observations_do_not_depend_on_hidden_deck_order` |
| Outbreak hands, known top set after a surge, discard pile, surge chance | Legitimate public information | `RULES.md` section 11; surge chance comes from the public pile sizes |
| Cradle hands of others, this round's choices, tucked stage cards, undealt decks, discard contents | OK | `CradleObservation`; `Inputs_do_not_change_when_hidden_information_changes` |
| Cradle hand it passed on | Legitimate memory | `CradleObservation.Passed` |
| Advisor votes and heuristic measurements | OK | computed from the same observation object; Outbreak advisors plan on sandbox copies; combined test covers votes |
| Value targets | OK | the seat's real final result; a training target, never an input |
| Held-out split | Fixed | Outbreak M4 first split by decision (optimistic value error); the code now holds out whole games |

**Decision needed on resource hands.** Two consistent options:

* **A. Open hands everywhere (what the code does).** Correct the combined and trio rule texts. No retraining. In real
  CATAN almost every card is traceable from public events (production, trades, builds, discards); only robber
  steals are hidden from third parties, so this is close to a perfect card counter who also sees steals.
* **B. Counts only, plus a tracker.** Give AIs the count and a per-resource known minimum and maximum built from
  public events. Legitimate inference, but it changes the encoder, so every CATAN-based network is retrained.

The plan assumes A and lists B in the backlog. Monopoly and steal-target skills are easier under A; they should be
re-measured if B is ever chosen.

New risks that the scenario work introduces, and the rule for each, are in
[TRAINING_APPROACH.md](TRAINING_APPROACH.md) section 5.

## 5. Training infrastructure and where the time goes

* **C# trainers (in use).** Rollouts in `Parallel.For` on 16 threads with in-process inference; hand-written
  forward, backward and Adam. Samples are `DecisionSample` (sparse inputs, legal ids, sparse action features, chosen
  index, log-probability, value, advantage, return): the same record for all four games.
* **Python (smoke test only).** `train-server` is a JSON-lines process for CATAN alone, one step per line with 2,804
  numbers as text; it exposes the flat observation without action features or votes, so it cannot train the shipped
  network shape. `train_reinforce_torch.py` has never been run.
* **`catan/.venv`:** Python 3.13.11, torch 2.11.0+cu128, CUDA works, RTX 3060 12 GB. numpy is not installed
  (`catan_env.py` needs it; a new trainer can use `torch.frombuffer` instead).

Measured this session (Release build, one thread, small samples, includes start-up):

| Game, 4 players (Cradle 5) | random | heuristic | network in every seat | network cost per decision |
|---|---|---|---|---|
| CATAN | 559 games/s | 252 games/s | 11.8 games/s | about 112 µs (heuristic: 9 µs) |
| Cradle | 703 | 215 | 104 | about 104 µs |
| Outbreak | 1,623 | 42.9 (containment) | 14.2 | about 415 µs (heuristic: 135 µs) |
| CATAN + Outbreak (M14 figures) | 958 | 25.6 (pragmatic) | 2.5 | – |

From the training logs: CATAN PPO 9.7 s per iteration (512 games, 63,000 decisions, 3 epochs); Cradle PPO 0.88 s
(256 games, 9,000 decisions); combined PPO 24.6 s (96 games, 57,000 decisions).

GPU micro-benchmark, a network of the CATAN shape with masked legal actions in PyTorch:

| Device, batch | Training | Inference | Peak VRAM |
|---|---|---|---|
| CPU (torch), 1,024 | 13,000 samples/s | 48,000 samples/s | – |
| GPU, 64 | 16,000 | 77,000 | 39 MiB |
| GPU, 1,024 | 198,000 | 716,000 | 187 MiB |
| GPU, 8,192 | 239,000 | 748,000 | 1.3 GiB |

Reading:

1. **Simulation is not the bottleneck.** The engines play hundreds to thousands of games per second per thread.
2. **In Outbreak and the combined game the cost of a network decision is the advisors.** Three beam-search
   heuristics (plus four tendency AIs in the combined game) run for every decision. A GPU does not touch this.
   Fewer advisors, cached plans, or no votes at all are the levers.
3. **In CATAN and Cradle the cost of a network decision is the scalar forward pass and the encoding** (about 100 µs).
   On 16 threads that is still roughly 100,000 decisions per second, enough for rollouts.
4. **The gradient update is the largest share of a PPO iteration in CATAN and Cradle** (estimate from the logs:
   rollouts about 1 s of the 9.7 s CATAN iteration, so the C# update runs at roughly 20,000-40,000 samples/s). The
   GPU trains this shape at about 200,000 samples/s: a 5-10x gain on the update, and room for a network ten times
   wider at no cost. This is an estimate until the trainers are instrumented (first task of the run day).
5. **Per-step inference across a process boundary would be slower than what exists.** The JSON server writes
   thousands of numbers per decision. The efficient split is: C# plays and records in-process, writes binary sample
   batches; PyTorch trains on the GPU and writes the weights back in the existing `CATAN-NN 2` layout.

## 6. Tests to run on the existing networks before any training

| Test | What it shows | Needs |
|---|---|---|
| T1 vote ablation: zero the advisor votes at inference | how much strength is the network's own | a flag in the three `*Decision` builders (the combined one has `UseAdvisors`) |
| T2 deviation analysis: how often the choice differs from every advisor, and the win rate of games by deviation rate | whether deviations help or hurt | counting in the eval loops |
| T3 rollout regret per skill on mined positions | competence per skill, with no heuristic labels | the scenario tools (TRAINING_APPROACH.md) |
| T4 exact probes: a win available this turn and not taken (CATAN); a cure available this turn and not taken, cure-colour cards burnt on flights (Outbreak); last pick of era III against the best immediate score (Cradle) | hard errors | small in-turn search for CATAN; counters for the others |
| T5 value calibration: predicted win chance by decile against outcomes | whether the value head can score truncated rollouts | eval loop |
| T6 opponents never trained against: the network against copies of itself (CATAN has no such result), against heuristic weight variants | over-fitting to three heuristic styles | existing `batch` commands |
| T7 per-player-count tables | where each network is weak (Outbreak 5-6 players is already known) | existing `*-nn-eval` |
