# Prioritised skill backlog (12 Dec 2026)

Skill IDs are from [SKILL_CATALOGUE.md](SKILL_CATALOGUE.md). Ranking rule: importance for winning, times the
evidence of a gap in today's players, divided by cost, with skills that need **no input change** first (they can be
tested on the shipped networks as they are).

## Priority 1: the run day

Probe first; train only where the probe shows regret and the search teacher passes its gate (G1).

| Rank | Skill | Why now | Positions | Est. cost |
|---|---|---|---|---|
| 1 | **OUT-13** cure-versus-contain arbitration | The network equals its teacher; the three advisors already disagree, so "which one is right here" is a ready candidate set | first action of every turn | S |
| 2 | **CAT-08** opening pair and road | Largest single CATAN decision; heuristic scores each settlement alone; a rollout is a whole game and heuristic continuations are cheap | all setup decisions | S |
| 3 | **CAT-17** trade answers | Two candidates, frequent, clean labels; the leader check matters | all trade responses | S |
| 4 | **OUT-07** card conservation | The delayed-payoff error that stopped published search agents; exact counter exists | flights and builds with a needed colour | S |
| 5 | **CAT-20** win this turn | Objective and exact; a miss is a lost game | deciding seat at 7+ points, start of main phase | S-M (bounded in-turn search) |
| 6 | **CAT-03** robber and steal target | Frequent; heuristic ignores hand contents | robber moves with 2+ candidate hexes | S |
| 7 | **OUT-09** share logistics | Sharing was the bottleneck in every published agent; rollouts see two turns, the beam search one | giver and receiver within 3 links | S |
| 8 | **OUT-06** surge insurance | Countable risk; partly in the heuristic | surge chance 0.33+, 3-cube city in discard | S |
| 9 | **CAT-04** seven risk, **CAT-13** Knight timing | Cheap detectors on the same tools | end of turn above 7; Knight playable before the roll | S |
| 10 | **CRA-07, CRA-10, CRA-13** (benchmark only) | Cradle is already strong; measure science sets, era III counting and denial before deciding to train | set-completing card; era III; high-value card for the next seat | S |

Tests on the shipped networks that need no scenarios run before all of these: T1 vote ablation, T2 deviation
analysis, T6 unseen opponents, T7 per-player-count tables (audit, section 6).

## Priority 2: next sessions

| Item | Skills served | Needs |
|---|---|---|
| New inputs, then retrain on the GPU | CAT-09, CAT-11, CAT-15, CAT-23 (production per player, road distances, road threats); OUT-16 (turns until each seat acts); CRA-14 (hands seen this era) | new network layout; the GPU pipeline |
| Auxiliary heads | CAT-19, CAT-24, X-07, CRA-12, CRA-15 | PyTorch trainer |
| Outbreak at 5-6 players | OUT-20 | 5-6 players in mining and training |
| **Trio survival network** (the owner's stage 2) | X-01, X-02, X-07, X-03, X-04 | a trio decision encoder (reuse the combined and Cradle encoders plus match inputs), BC from tendency AIs, then the same rollout-label loop with team survival as the score |
| Trio "survive and win" (stage 3) | X-08, X-09, X-11 | stage 2 passing; statistics for emergent behaviour, no prescribed targets |
| Second expert-iteration round | all trained skills | the first round passing |
| Wider or deeper networks, vote dropout to zero | all | GPU pipeline |

## Priority 3: needs an owner decision or a larger change

| Item | Decision |
|---|---|
| Resource hands: open everywhere (today's code) or counts plus a public-event tracker | Owner. The plan assumes open hands and corrects nothing; see the audit, section 4 |
| Richer trade offers (CAT-18) | Action-space change; every strong published CATAN agent restricts trading, so low value for now |
| Self-play league | After historical-checkpoint opponents stop giving gains |
| Negotiation and concealment (CAT-25) | Not expressible; closed |

## Not pursued, with reasons

* More win-only PPO for Outbreak or the combined game without better labels: two runs showed no gain.
* More scripted rules in the heuristics to cover gaps: the owner does not want networks that wrap heuristics, and
  rollout labels give the same information without hand-written rules.
