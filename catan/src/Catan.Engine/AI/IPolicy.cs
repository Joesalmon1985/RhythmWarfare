using System.Collections.Generic;
using Catan.Core;

namespace Catan.AI
{
    /// <summary>
    /// A decision maker for one seat. Policies only receive an <see cref="Observation"/> and the legal actions.
    /// Domestic trade proposals are never in <paramref name="legal"/> (bundles are unbounded); a policy may return
    /// one whenever <c>obs.CanProposeTrade</c> is true. An illegal choice is rejected by the engine and counted.
    /// </summary>
    public interface IPolicy
    {
        string Name { get; }

        /// <summary>Called once per game before the first decision.</summary>
        void Reset(int seat, int players, ulong seed);

        /// <param name="explanation">A short reason from the actual decision logic, or null.</param>
        GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation);
    }

    public static class PolicyFactory
    {
        public static readonly string[] Known = { "random", "balanced", "expansionist", "development" };

        /// <summary>
        /// "random", a heuristic preset name, "heuristic:path/to/weights.txt", or "nn:path/to/network.bin"
        /// (a trained network, greedy).
        /// </summary>
        public static IPolicy Create(string spec)
        {
            string s = spec.Trim();
            string lower = s.ToLowerInvariant();
            if (lower == "random") return new RandomPolicy();
            if (lower == "human") return new HumanPolicy();
            if (lower.StartsWith("heuristic:")) return new HeuristicPolicy(HeuristicWeights.Load(s.Substring(10)));
            if (lower.StartsWith("nn:")) return new NeuralPolicy(NeuralPolicy.LoadShared(s.Substring(3)), sample: false, name: "nn");
            if (lower.StartsWith("nnnv:")) return new NeuralPolicy(NeuralPolicy.LoadShared(s.Substring(5)), sample: false, name: "nnnv") { UseAdvisors = false };
            // Same as nn:, for places where "nn:" already names another game's network (the CATAN half of a combined
            // "<catan>+<outbreak>" policy, whose nn: prefix means the combined network).
            if (lower.StartsWith("catnn:")) return new NeuralPolicy(NeuralPolicy.LoadShared(s.Substring(6)), sample: false, name: "nn");
            var w = HeuristicWeights.Preset(lower);
            if (w != null) return new HeuristicPolicy(w);
            throw new System.ArgumentException($"Unknown policy '{spec}'. Known: {string.Join(", ", Known)}, heuristic:<file>, nn:<file>");
        }
    }
}
