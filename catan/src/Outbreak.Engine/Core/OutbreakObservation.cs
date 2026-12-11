using System;
using System.Collections.Generic;
using Catan.Core;

namespace Outbreak.Core
{
    /// <summary>
    /// What a player may know when deciding (RULES section 11): everything on the table, every hand (hands are open
    /// in this cooperative game), both discard piles, the publicly known top set of the infection deck after a surge,
    /// and deck sizes. Deck orders are hidden: <see cref="Game"/> is a copy whose player deck and unknown infection
    /// cards are re-shuffled, so reading its deck lists teaches nothing about the real order. Policies use
    /// <see cref="Game"/> for queries and <see cref="Planning"/> for copies to try actions on.
    /// </summary>
    public sealed class OutbreakObservation
    {
        /// <summary>A copy with hidden orders re-randomised. Do not use deck order; use the counts and sets below.</summary>
        public readonly OutbreakGame Game;
        public readonly int Me;
        private readonly ulong _seed;
        private int _copies;

        public OutbreakObservation(OutbreakGame real, int me)
        {
            _seed = Rng.Mix(Rng.Mix(real.Config.Seed, 0x0B5EUL), (ulong)real.ActionCount * 131UL + (ulong)me);
            Game = real.Sandbox(_seed);
            Game.HaltAfterActions = false;
            Me = me;
        }

        public int N => Game.N;
        public int PlayerDeckCount => Game.PlayerDeck.Count;
        public int InfectionDeckCount => Game.InfectionDeck.Count;

        /// <summary>The cities publicly known to be the next infection cards (in no particular order).</summary>
        public IEnumerable<int> KnownTop()
        {
            var d = Game.InfectionDeck;
            for (int i = d.Count - Game.InfectionKnownTop; i < d.Count; i++) yield return d[i];
        }

        /// <summary>A fresh planning copy (hidden orders randomised again, generator reseeded).</summary>
        public OutbreakGame Planning(bool haltAfterActions = true)
        {
            var c = Game.Sandbox(Rng.Mix(_seed, (ulong)(++_copies)));
            c.HaltAfterActions = haltAfterActions;
            return c;
        }

        /// <summary>
        /// Chance that the next player card drawn is a surge, from public information only: the deck was split into
        /// known pile sizes, each with one surge, and piles are drawn in order.
        /// </summary>
        public double SurgeChanceNextDraw()
        {
            var g = Game; var cfg = g.Config;
            int surges = cfg.Surges;
            int initial = Cards.Count - cfg.StartingHand[g.N] * g.N;       // city + event cards left after dealing
            int drawn = initial + surges - g.PlayerDeck.Count;             // cards (surges included) drawn so far
            int pos = 0;
            for (int i = 0; i < surges; i++)
            {
                int size = initial / surges + (i < initial % surges ? 1 : 0) + 1;
                if (drawn < pos + size)
                {
                    if (g.SurgesDrawn > i) return 0;                          // this pile's surge already came
                    return 1.0 / (pos + size - drawn);
                }
                pos += size;
            }
            return 0;
        }
    }
}
