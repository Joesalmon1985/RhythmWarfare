using System;
using System.Collections.Generic;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.AI
{
    /// <summary>
    /// A player. Sees only its <see cref="CradleObservation"/> (the table, its own hand, nothing chosen this round by
    /// others) and the legal actions, and must return one of them.
    /// </summary>
    public interface ICradlePolicy
    {
        string Name { get; }
        void Reset(int seat, int players, ulong seed);
        CAction Choose(CradleObservation obs, IReadOnlyList<CAction> legal, out string explanation);
    }

    /// <summary>Uniformly random legal actions. A baseline for testing, not a strategy.</summary>
    public sealed class RandomCradlePolicy : ICradlePolicy
    {
        private Rng _rng;
        public string Name => "random";
        public void Reset(int seat, int players, ulong seed) { _rng = new Rng(Rng.Mix(seed, 0xD1CEUL)); }
        public CAction Choose(CradleObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            explanation = null;
            return legal[_rng.Next(legal.Count)];
        }
    }

    public static class CradlePolicyFactory
    {
        /// <summary>Built-in policy names (networks are "nn:path/to/net.bin"; weights files "heuristic:path").</summary>
        public static readonly string[] Known = { "random", "balanced", "industrial", "scientific", "militaristic", "civilian", "monument" };
        public static readonly string[] Heuristics = { "balanced", "industrial", "scientific", "militaristic", "civilian", "monument" };

        /// <summary>Optional hook for network policies ("nn:..."), set by code that can load networks.</summary>
        public static Func<string, ICradlePolicy> NetworkFactory;

        public static ICradlePolicy Create(string name)
        {
            if (name == "random") return new RandomCradlePolicy();
            if (Array.IndexOf(Heuristics, name) >= 0) return new CradleHeuristic(CWeights.Preset(name));
            if (name.StartsWith("heuristic:")) return new CradleHeuristic(CWeights.Load(name.Substring(10)));
            if ((name.StartsWith("nn:") || name.StartsWith("nnnv:")) && NetworkFactory != null) return NetworkFactory(name);
            throw new ArgumentException($"Unknown Cradle policy '{name}'. Known: {string.Join(", ", Known)}, heuristic:<weights file>, nn:<file>");
        }
    }
}
