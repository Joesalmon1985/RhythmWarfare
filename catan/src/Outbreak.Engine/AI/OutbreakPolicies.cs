using System;
using System.Collections.Generic;
using Catan.Core;
using Outbreak.Core;

namespace Outbreak.AI
{
    /// <summary>
    /// A player. Sees only the <see cref="OutbreakObservation"/> (open hands, the board, public counts; never the
    /// real deck orders) and the legal actions, and must return one of them.
    /// </summary>
    public interface IOutbreakPolicy
    {
        string Name { get; }
        void Reset(int seat, int players, ulong seed);
        OAction Choose(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation);
    }

    /// <summary>Uniformly random legal actions. A baseline for testing, not a strategy.</summary>
    public sealed class RandomOutbreakPolicy : IOutbreakPolicy
    {
        private Rng _rng;
        public string Name => "random";
        public void Reset(int seat, int players, ulong seed) { _rng = new Rng(Rng.Mix(seed, 0xD1CEUL)); }
        public OAction Choose(OutbreakObservation obs, IReadOnlyList<OAction> legal, out string explanation)
        {
            explanation = null;
            return legal[_rng.Next(legal.Count)];
        }
    }

    public static class OutbreakPolicyFactory
    {
        /// <summary>Built-in policy names (neural networks are named "nn:path/to/net.bin").</summary>
        public static readonly string[] Known = { "random", "balanced", "containment", "research" };

        /// <summary>Optional hook for network policies ("nn:..."), set by code that can load networks.</summary>
        public static Func<string, IOutbreakPolicy> NetworkFactory;

        public static IOutbreakPolicy Create(string name)
        {
            switch (name)
            {
                case "random": return new RandomOutbreakPolicy();
                case "balanced":
                case "containment":
                case "research": return new OutbreakHeuristic(OWeights.Preset(name));
            }
            if ((name.StartsWith("nn:") || name.StartsWith("nnnv:")) && NetworkFactory != null) return NetworkFactory(name);
            if (name.StartsWith("balanced:") || name.StartsWith("containment:") || name.StartsWith("research:"))
                return new OutbreakHeuristic(OWeights.Parse(name));
            throw new ArgumentException($"Unknown Outbreak policy '{name}'. Known: {string.Join(", ", Known)}, nn:<file>");
        }
    }
}
