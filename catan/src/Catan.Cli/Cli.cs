using System.Globalization;

namespace Catan.Cli;

public sealed class Options
{
    private readonly Dictionary<string, string> _v = new(StringComparer.OrdinalIgnoreCase);
    public readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase);

    public void Set(string k, string v) => _v[k] = v;
    public bool Has(string k) => _v.ContainsKey(k) || Flags.Contains(k);
    public string Get(string k, string def) => _v.TryGetValue(k, out var v) ? v : def;
    public int Int(string k, int def) => _v.TryGetValue(k, out var v) ? int.Parse(v, CultureInfo.InvariantCulture) : def;
    public ulong ULong(string k, ulong def) => _v.TryGetValue(k, out var v) ? ulong.Parse(v, CultureInfo.InvariantCulture) : def;
}

public static class Cli
{
    public const string Help = @"Catan headless simulation.

Usage: catan <command> [--option value ...]

Commands:
  play        Run one game and print its events and AI explanations.
              --players 3..6 (4)  --policies a,b,c,d  --seed N (1)  --replay file  --quiet  --layout random|beginner
  batch       Run many games.  --games N (1000)  --players 4 | 3-6 (cycles counts)  --policies list (cycled per seat,
              default balanced)  --seed N  --csv file  --replays dir  --threads N  --max-turns N
  tournament  Like batch, but every game draws each seat at random from --pool (default: all four policies),
              so seating and line-ups are randomised reproducibly from --seed.
  replay      Verify a saved replay reproduces the same final state.  --file f  [--print]
  bench       Release-mode throughput: --games N (2000) --players 4 --policies ... --threads 1
  validate    The correctness campaign: --games N (10000) across 3-6 players and all policies, invariant checks
              after every action, illegal-action probes, replay verification of every game.  --threads N
  weights     Print a heuristic preset as an editable weights file: --preset balanced|expansionist|development
  train-server  JSON-lines environment server for Python training (see python/README.md).
  export      Write policy-game trajectories (obs, legal mask, action id, final reward) to a binary file.
              --games N --players 4 --policies list --seed N --out trajectories.bin
  train-bc    Train a network to imitate the heuristic AIs: --rounds N (30) --games N per round (1000) --epochs 1
              --lr 0.001 --hidden 256 --out bc.bin [--init net.bin]
  train-ppo   Improve a network by PPO against heuristic opponents (3-6 players, random seats):
              --init bc.bin --iters N (200) --games N per iteration (256) --lr 0.0002 --out ppo.bin
              --eval-every 10 --eval-games 2000 --log file   (best evaluated network saved as <out>_best.bin)
  nn-eval     Same seats, games and opponents for each policy: --policies nn:ppo.bin,balanced,... --games 4000
  hashes      Determinism report: --games N (25) live AI games per player count 3-6, one line per final state.
              --seed N --out file. Compare with the Unity viewer's Catan > Determinism Report output.
  outbreak-validate  Outbreak (docs/outbreak/RULES.md) random-play validation: --games N (10000) across 2-6 players and
              4-6 surges, invariant checks after every action, illegal-action probes, replay of every game.  --threads N
              --policies list: the same checks on games played by those AIs.
  outbreak-play / outbreak-batch / outbreak-replay / outbreak-bench   Outbreak laboratory (see docs/outbreak/AI.md).
  outbreak-train-bc / outbreak-train-ppo / outbreak-nn-eval   Outbreak network (docs/outbreak/NETWORK.md):
              --teacher containment --teammates nn|<heuristic> --policies nn:a.bin,containment --mixed <heuristic>
  outbreak-hashes   Outbreak determinism report (2-6 players), for unity/determinism/check.sh ... outbreak.
  combined-bench    CATAN + Outbreak single-thread speed [--policies random,pragmatic --games 50 --players 4]
  combined-hashes   CATAN + Outbreak determinism report (3-6 players), for unity/determinism/check.sh ... combined.
  combined-train-bc  Combined network: imitate the four tendency AIs [--rounds 10 --games 200 --record 0.25 --players 3-6 --out f]
  combined-train-ppo Combined network: self-play PPO from a BC network [--init f --iters 50 --games 64 --out f]
  combined-nn-eval   Combined network: one seat vs tendency AIs, paired with the AI of the same tendency [--net f --games N --whole M]
  combined-validate  CATAN + Outbreak (docs/combined/RULES.md) integrity campaign: --games N (10000) --pool list --threads N
  combined-play / combined-replay / combined-batch   Combined laboratory: --players 3-6 --policies|--pool
              altruistic,self-interested,pragmatic,opportunistic,<catan>+<outbreak>,random  --set Name=value,...  --csv f

  cradle-catalogue   Cradle (docs/cradle/): validate the card catalogue; --json f --md f write its copies.
  cradle-play        One Cradle game with events and AI explanations: --players 2-7 (4) --policies a,b,.. --seed N
              --sides A|B|random --set Name=value,... --replay file --quiet
  cradle-batch       Many games: --games N --players 4 | 3-7 | 2,4 --policies list [--rotate] (or --pool list) --seed N
              --threads N --csv f (one row per seat) --json f (summary) --replays dir
  cradle-tournament  Like cradle-batch with every seat drawn from --pool (default: all seven policies), players 3-7.
  cradle-replay / cradle-bench / cradle-weights --preset name / cradle-hashes   Replay check, speed, weights file, determinism.
  cradle-validate    Random-play integrity campaign (--games 10000), or --policies list for AI-played games.
  cradle-train-bc / cradle-train-ppo / cradle-nn-eval   Cradle network (docs/cradle/NETWORK.md).
              Cradle policies: random, balanced, industrial, scientific, militaristic, civilian, monument, heuristic:<file>, nn:<file>

  trio-play          CATAN + Outbreak + Cradle (docs/trio/RULES.md): one match --players 3-6 --policies a,b,.. --seed N
              --set ""Name=value Name=value"" (TrioConfig fields; CombinedSet=a=1;b=2 and CradleSet=... pass settings on)
              --replay file --feed --quiet
  trio-batch         Many matches: --games N --players 3-6 --policies list (rotated) | --pool list --set ... --csv f
  trio-balance       Balance experiments (one row per setting variant): --games N --players 3-6 --pool list [--variants a,b]
  trio-validate      Integrity campaign: --games N (10000) --pool list --threads N (invariants, probes, replays)
  trio-replay / trio-bench / trio-hashes   Replay check, speed, determinism report.
              Trio policies: random, plain:<combined>|<cradle> (standalone AIs, unaware of the links),
              <tendency>[|cradle style][#Industry=1.2;Science=1.5;...] (trio heuristic: altruistic, self-interested, pragmatic, opportunistic)

Policies: random, balanced, expansionist, development, heuristic:<weights file>, nn:<network file>";

    public static Options ParseOptions(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) throw new ArgumentException("Unexpected argument " + args[i]);
            string k = args[i].Substring(2);
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) { o.Set(k, args[i + 1]); i++; }
            else o.Flags.Add(k);
        }
        return o;
    }
}
