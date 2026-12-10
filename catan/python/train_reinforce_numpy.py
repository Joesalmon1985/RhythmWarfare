"""Smallest possible end-to-end training example: REINFORCE with a two-layer numpy network.

It shows the whole loop (reset -> observation -> masked action distribution -> step -> terminal win/loss
reward -> policy-gradient update -> evaluation against fixed baselines). It is a smoke test of the
infrastructure, not a strong player.

    python train_reinforce_numpy.py --episodes 40 --players 3 --opponents random
    python train_reinforce_numpy.py --selfplay --players 4          # one network controls every seat
"""
from __future__ import annotations

import argparse
import time

import numpy as np

from catan_env import CatanEnv


class MaskedMLP:
    def __init__(self, n_in: int, n_out: int, hidden: int, rng: np.random.Generator):
        self.w1 = rng.normal(0, 1 / np.sqrt(n_in), (n_in, hidden)).astype(np.float32)
        self.b1 = np.zeros(hidden, np.float32)
        self.w2 = rng.normal(0, 0.01, (hidden, n_out)).astype(np.float32)
        self.b2 = np.zeros(n_out, np.float32)

    def forward(self, x, legal):
        h = np.maximum(0, x @ self.w1 + self.b1)
        logits = h @ self.w2 + self.b2
        z = logits[legal]
        z = z - z.max()
        p = np.exp(z)
        p /= p.sum()
        return h, p

    def act(self, x, legal, rng, greedy=False):
        h, p = self.forward(x, legal)
        k = int(np.argmax(p)) if greedy else int(rng.choice(len(legal), p=p))
        return int(legal[k]), (x, h, legal, p, k)

    def update(self, trace, advantage: float, lr: float):
        """Gradient ascent on advantage * log pi(a|s), with the softmax restricted to legal actions."""
        x, h, legal, p, k = trace
        dz = -p * advantage
        dz[k] += advantage                       # d log softmax / d logits (legal subset)
        dlogits = np.zeros(self.w2.shape[1], np.float32)
        dlogits[legal] = dz
        dh = (self.w2 @ dlogits) * (h > 0)
        self.w2 += lr * np.outer(h, dlogits)
        self.b2 += lr * dlogits
        self.w1 += lr * np.outer(x, dh)
        self.b1 += lr * dh


def run_episode(env, net, seed, args, rng, greedy=False, learn_seats=None):
    st = env.reset(seed=seed, players=args.players, agents=args.players if args.selfplay else 1,
                   opponents=args.opponents.split(","), vp_shaping=args.vp_shaping)
    traces = {s: [] for s in env.agent_seats}
    decisions = 0
    while not st.done:
        a, tr = net.act(st.obs, st.legal, rng, greedy)
        traces[st.seat].append(tr)
        st = env.step(a)
        decisions += 1
    return st, traces, decisions


def evaluate(env, net, args, rng, episodes, seed0):
    wins = trunc = 0
    for i in range(episodes):
        st, _, _ = run_episode(env, net, seed0 + i, args, rng, greedy=False)
        if st.truncated:
            trunc += 1
        elif st.winner in env.agent_seats:
            wins += 1
    return wins / episodes, trunc


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--episodes", type=int, default=40)
    ap.add_argument("--eval", type=int, default=10)
    ap.add_argument("--players", type=int, default=3)
    ap.add_argument("--opponents", default="random")
    ap.add_argument("--selfplay", action="store_true")
    ap.add_argument("--vp_shaping", type=float, default=0.0)
    ap.add_argument("--hidden", type=int, default=64)
    ap.add_argument("--lr", type=float, default=0.002)
    ap.add_argument("--seed", type=int, default=1)
    args = ap.parse_args()
    rng = np.random.default_rng(args.seed)

    with CatanEnv() as env:
        net = MaskedMLP(env.obs_size, env.action_count, args.hidden, rng)
        print(f"obs size {env.obs_size}, actions {env.action_count}, players {args.players}, "
              f"{'self-play' if args.selfplay else 'opponents ' + args.opponents}")
        if not args.selfplay:
            wr, tr = evaluate(env, net, args, rng, args.eval, 10_000)
            print(f"before training: win rate {wr:.2f} over {args.eval} games ({tr} truncated)")
        baseline = 0.0
        t0 = time.time()
        total_decisions = 0
        for ep in range(args.episodes):
            st, traces, n = run_episode(env, net, args.seed * 100_000 + ep, args, rng)
            total_decisions += n
            for seat, steps in traces.items():
                ret = st.final_rewards[seat]       # +1 win / -1 loss / 0 truncated (+ optional shaping)
                adv = ret - baseline
                for tr in steps:
                    net.update(tr, adv / max(1, len(steps)) * 10, args.lr)
                baseline = 0.95 * baseline + 0.05 * ret
            if (ep + 1) % 10 == 0 or ep == 0:
                print(f"episode {ep + 1:4d}: winner seat {st.winner}, agent seats {env.agent_seats}, "
                      f"{n} agent decisions, baseline {baseline:+.3f}, {total_decisions / (time.time() - t0):.0f} decisions/s")
        if not args.selfplay:
            wr, tr = evaluate(env, net, args, rng, args.eval, 10_000)
            print(f"after training:  win rate {wr:.2f} over {args.eval} games ({tr} truncated)")
        np.savez("policy_numpy.npz", w1=net.w1, b1=net.b1, w2=net.w2, b2=net.b2)
        print("saved policy_numpy.npz")


if __name__ == "__main__":
    main()
