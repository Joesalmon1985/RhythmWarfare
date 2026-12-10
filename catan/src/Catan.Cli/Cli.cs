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
  hashes      Determinism report: --games N (25) live AI games per player count 3-6, one line per final state.
              --seed N --out file. Compare with the Unity viewer's Catan > Determinism Report output.

Policies: random, balanced, expansionist, development, heuristic:<weights file>";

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
