# Training interface (Python)

The C# engine is the only source of rules. Python talks to it through `catan train-server`, a JSON-lines
process (one request per line on stdin, one response per line on stdout). `catan_env.py` wraps it.

```powershell
dotnet build ..\src\Catan.Cli -c Release          # once
python train_reinforce_numpy.py --episodes 40 --players 3 --opponents random
python train_reinforce_numpy.py --selfplay --players 4
```

Requirements: Python 3.9+, `numpy`. `train_reinforce_torch.py` needs `torch` and was **not run** on the
build machine (PyTorch was not installed); the numpy script is the verified smoke test.

## Spaces

* **Observation**: `float32[2804]`, the same size for 3–6 players. Built only from the player's `Observation`
  (never from hidden state). Players are in *relative* order (slot 0 = me, slot 1 = next clockwise), so one
  network can play any seat. Contents: phase, turn, player count, last roll, bank, deck size, flags, pending
  trade; per player: hand, card counts, public VP, pieces left, road length, knights, Longest Road / Largest
  Army, player 1/2 markers, pending discards, trade answers, played cards; own development cards and total VP;
  per hex (30): terrain, number, pips, robber; per vertex (80): building owner/type, harbour; per edge (109): road owner.
  Missing hexes/vertices/edges on the 19-hex board have a zero "present" flag.
* **Actions**: 583 stable ids (`spec.action_names`). Roll, end turn, buy card, play each card type, Monopoly ×5,
  Year-of-Plenty pick ×5, discard ×5 (one card at a time), maritime trade ×20 (give→get, best rate applied),
  accept / reject / cancel trade, confirm partner ×5 and steal ×5 (relative seats), robber ×30 hexes,
  settlement ×80, city ×80, road ×109 vertices/edges, and 230 domestic proposals (1–2 cards each side).
* **Legal mask**: each step returns `legal` (the ids allowed now). An illegal id is rejected with
  `invalid: true` and the state is unchanged.
* **Reward**: terminal `+1` win, `-1` loss, `0` truncated. Optional `vp_shaping` (reward per VP gained) is off by
  default. `final_rewards` gives every seat's terminal reward when `done`.

Sequential decisions (discards, Year of Plenty, Road Building, trade negotiation) are separate steps, so no
combinatorial action space is needed.

## Protocol

```
-> {"cmd":"spec"}
<- {"obs_size":2804,"action_count":583,"action_names":[...],"topology_base":{...},"topology_extended":{...}}
-> {"cmd":"reset","seed":1,"players":4,"agents":1,"opponents":["balanced","development"],
    "randomize_seats":true,"vp_shaping":0.0,"max_turns":500,"max_proposals":3}
<- {"seat":2,"obs":[...],"legal":[...],"reward":0,"done":false,"winner":-1,"truncated":false,"invalid":false,
    "agent_seats":[2],"seat_policies":["balanced","development","agent","balanced"],"players":4}
-> {"cmd":"step","action":135}
<- {... same fields ...}   when done: {"seat":-1,"done":true,"winner":1,"final_rewards":[-1,1,-1,-1],...}
-> {"cmd":"close"}
```

* `agents`: how many seats Python controls. `1` = one learner vs heuristics; `players` = full self-play;
  anything between = several learners (e.g. different networks: the response's `seat` says who acts, so route
  it to that seat's network). Opponent specs: `random`, `balanced`, `expansionist`, `development`,
  `heuristic:<weights file>`.
* `randomize_seats` shuffles which seats the agents take every episode (seeded).
* `max_proposals` limits *the agent's* domestic proposals per turn (proposal ids are removed from its legal set);
  `-1` removes the limit. The engine itself has no such limit.
* Topology (`hex_vertices`, `edge_vertices`) is constant per board size, for graph networks.

Evaluation against fixed baselines is just episodes with the chosen `opponents` and a greedy or sampled policy
(see `evaluate` in the numpy example). For throughput, run several server processes in parallel.

## Offline trajectories

```powershell
dotnet ..\src\Catan.Cli\bin\Release\net10.0\catan.dll export --games 1000 --players 4 --policies balanced,development --out traj.bin
```

`catan_env.read_trajectories("traj.bin")` returns `obs [N,2804]`, `mask [N,583]`, `action`, `seat`, `game`,
`reward` (the seat's final ±1) — ready for behaviour cloning or offline RL.
