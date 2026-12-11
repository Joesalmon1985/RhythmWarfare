# Cradle M5 – neural network (2026-12-11)

| Step | Command (CLI `catan`) | Log / result |
|---|---|---|
| Behaviour cloning, 30 × 1,000 games | `cradle-train-bc --rounds 30 --games 1000 --epochs 2 --seed 1 --out cradle_bc.bin` | [train_bc.txt](train_bc.txt): held-out agreement 71.2%, value mse 0.131 |
| Quick check of the cloned network | `cradle-nn-eval --games 3000 --seed 777 --policies nn:cradle_bc.bin,industrial,balanced` | [eval_bc_quick.txt](eval_bc_quick.txt): 1.27 vs industrial 1.26 |
| PPO stage 1, 200 × 256 games, 3-7 players | `cradle-train-ppo --init cradle_bc.bin --iters 200 --games 256 --eval-every 10 --eval-games 1500 --seed 2` | [train_ppo.txt](train_ppo.txt): selection 1.54 → 3.07 |
| PPO stage 2, 600 × 256 games, 2-7 players | `cradle-train-ppo --init cradle_ppo_best.bin --iters 600 --games 256 --players 2-7 --eval-every 20 --eval-games 1500 --seed 3` | [train_ppo2.txt](train_ppo2.txt): best selection 3.12 (iteration 460) |
| Final evaluation, 10,000 fresh games, 3-7 players | `cradle-nn-eval --games 10000 --players 3-7 --seed 20261219 --policies nn:final,nn:stage1,nn:bc,industrial,...,random` | [eval_mixed_3to7.txt](eval_mixed_3to7.txt): network 3.24 ± 0.03, best heuristic 1.23 ± 0.02 |
| Two players, 4,000 games | `... --players 2 --seed 20261220` | [eval_2p.txt](eval_2p.txt): network 1.93, best heuristic 1.27 |
| Against industrial only, 5,000 games | `... --pool industrial --seed 20261221` | [eval_vs_industrial.txt](eval_vs_industrial.txt): network 3.25 |
| Against the network itself, 3,000 games | `... --pool nn:final --seed 20261222` | [eval_vs_network.txt](eval_vs_network.txt): network 1.02 (fair share) |
| Tests | `dotnet test tests/Cradle.Tests -c Release` | inputs unchanged by hidden information; greedy play deterministic; save/load round trip; unique action ids |

The shipped network is `unity/CatanViewer/Assets/StreamingAssets/cradle_nn.bin` (stage 2 best). Write-up:
[docs/cradle/NETWORK.md](../../cradle/NETWORK.md).
