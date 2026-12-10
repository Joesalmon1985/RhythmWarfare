"""PyTorch version of train_reinforce_numpy.py (same environment, same REINFORCE loop).

NOTE: not executed during development - PyTorch was not installed on the build machine. The numpy example is
the verified smoke test. Install with `pip install torch numpy` and run:

    python train_reinforce_torch.py --episodes 200 --players 4 --opponents balanced
"""
from __future__ import annotations

import argparse

import numpy as np
import torch
import torch.nn as nn

from catan_env import CatanEnv


class Policy(nn.Module):
    def __init__(self, n_in: int, n_out: int, hidden: int = 256):
        super().__init__()
        self.net = nn.Sequential(nn.Linear(n_in, hidden), nn.ReLU(), nn.Linear(hidden, hidden), nn.ReLU(), nn.Linear(hidden, n_out))

    def dist(self, obs: np.ndarray, legal: np.ndarray, n_actions: int):
        logits = self.net(torch.from_numpy(obs))
        mask = torch.full((n_actions,), float("-inf"))
        mask[torch.from_numpy(legal)] = 0.0
        return torch.distributions.Categorical(logits=logits + mask)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--episodes", type=int, default=200)
    ap.add_argument("--players", type=int, default=4)
    ap.add_argument("--opponents", default="balanced")
    ap.add_argument("--selfplay", action="store_true")
    ap.add_argument("--lr", type=float, default=1e-4)
    ap.add_argument("--seed", type=int, default=1)
    args = ap.parse_args()
    torch.manual_seed(args.seed)

    with CatanEnv() as env:
        pi = Policy(env.obs_size, env.action_count)
        opt = torch.optim.Adam(pi.parameters(), lr=args.lr)
        baseline, wins = 0.0, []
        for ep in range(args.episodes):
            st = env.reset(seed=args.seed * 100_000 + ep, players=args.players,
                           agents=args.players if args.selfplay else 1, opponents=args.opponents.split(","))
            logps = {s: [] for s in env.agent_seats}
            while not st.done:
                d = pi.dist(st.obs, st.legal, env.action_count)
                a = d.sample()
                logps[st.seat].append(d.log_prob(a))
                st = env.step(int(a))
            loss = 0.0
            for seat, lp in logps.items():
                ret = st.final_rewards[seat]
                loss = loss - (ret - baseline) * torch.stack(lp).mean()
                baseline = 0.95 * baseline + 0.05 * ret
            opt.zero_grad()
            loss.backward()
            opt.step()
            wins.append(1.0 if st.winner in env.agent_seats else 0.0)
            if (ep + 1) % 20 == 0:
                print(f"episode {ep + 1}: recent agent win rate {np.mean(wins[-20:]):.2f}")
        torch.save(pi.state_dict(), "policy_torch.pt")


if __name__ == "__main__":
    main()
