"""Python client for the C# CATAN training server (`catan train-server`).

The rules run in C#; this module only sends action ids and receives observations, legal ids and rewards.
Requires: Python 3.9+, numpy. Build the CLI first:  dotnet build ../src/Catan.Cli -c Release
"""
from __future__ import annotations

import json
import os
import subprocess
from dataclasses import dataclass, field

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_DLL = os.path.join(HERE, "..", "src", "Catan.Cli", "bin", "Release", "net10.0", "catan.dll")


@dataclass
class Step:
    seat: int                      # seat that must act next (-1 when done)
    obs: np.ndarray | None         # float32 [obs_size]
    legal: np.ndarray | None       # int64 legal action ids
    reward: float                  # optional shaping reward since this seat's last decision
    done: bool
    winner: int = -1
    truncated: bool = False
    invalid: bool = False
    final_rewards: list = field(default_factory=list)


class CatanEnv:
    """One environment = one C# server process. Use several instances for parallel rollouts."""

    def __init__(self, dll: str = DEFAULT_DLL):
        if not os.path.exists(dll):
            raise FileNotFoundError(f"{dll} not found - run: dotnet build src/Catan.Cli -c Release")
        self.proc = subprocess.Popen(["dotnet", dll, "train-server"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                     text=True, bufsize=1)
        spec = self._call({"cmd": "spec"})
        self.obs_size: int = spec["obs_size"]
        self.action_count: int = spec["action_count"]
        self.action_names: list[str] = spec["action_names"]
        self.topology = {"base": spec["topology_base"], "extended": spec["topology_extended"]}
        self.agent_seats: list[int] = []
        self.seat_policies: list[str] = []

    def _call(self, req: dict) -> dict:
        self.proc.stdin.write(json.dumps(req) + "\n")
        self.proc.stdin.flush()
        line = self.proc.stdout.readline()
        if not line:
            raise RuntimeError("training server exited")
        resp = json.loads(line)
        if "error" in resp:
            raise RuntimeError(resp["error"])
        return resp

    @staticmethod
    def _step(d: dict) -> Step:
        return Step(seat=d["seat"],
                    obs=np.asarray(d["obs"], dtype=np.float32) if "obs" in d else None,
                    legal=np.asarray(d["legal"], dtype=np.int64) if "legal" in d else None,
                    reward=float(d["reward"]), done=d["done"], winner=d["winner"], truncated=d["truncated"],
                    invalid=d["invalid"], final_rewards=d.get("final_rewards", []))

    def reset(self, seed: int, players: int = 4, agents: int = 1, opponents=("balanced",),
              randomize_seats: bool = True, vp_shaping: float = 0.0, max_turns: int = 500, max_proposals: int = 3) -> Step:
        d = self._call({"cmd": "reset", "seed": seed, "players": players, "agents": agents, "opponents": list(opponents),
                        "randomize_seats": randomize_seats, "vp_shaping": vp_shaping, "max_turns": max_turns,
                        "max_proposals": max_proposals})
        self.agent_seats = d["agent_seats"]
        self.seat_policies = d["seat_policies"]
        return self._step(d)

    def step(self, action: int) -> Step:
        return self._step(self._call({"cmd": "step", "action": int(action)}))

    def mask(self, legal: np.ndarray) -> np.ndarray:
        m = np.zeros(self.action_count, dtype=bool)
        m[legal] = True
        return m

    def close(self):
        try:
            self._call_close()
        finally:
            self.proc.wait(timeout=10)

    def _call_close(self):
        self.proc.stdin.write(json.dumps({"cmd": "close"}) + "\n")
        self.proc.stdin.flush()

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()


def read_trajectories(path: str):
    """Read a file written by `catan export`. Returns dict of numpy arrays."""
    with open(path, "rb") as f:
        assert f.read(4) == b"CTRJ"
        version, obs_size, action_count, mask_bytes = np.frombuffer(f.read(16), dtype="<i4")
        (n,) = np.frombuffer(f.read(8), dtype="<i8")
        rec = np.dtype([("game", "<i4"), ("seat", "<i4"), ("action", "<i4"), ("reward", "<f4"),
                        ("mask", "u1", (int(mask_bytes),)), ("obs", "<f4", (int(obs_size),))])
        data = np.frombuffer(f.read(int(n) * rec.itemsize), dtype=rec)
    mask = np.unpackbits(data["mask"], axis=1, bitorder="little")[:, :action_count].astype(bool)
    return {"game": data["game"], "seat": data["seat"], "action": data["action"], "reward": data["reward"],
            "mask": mask, "obs": data["obs"]}
