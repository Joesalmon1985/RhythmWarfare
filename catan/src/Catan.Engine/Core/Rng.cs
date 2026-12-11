using System;
using System.Collections.Generic;

namespace Catan.Core
{
    /// <summary>
    /// Small deterministic PRNG (SplitMix64). System.Random is not used anywhere because its algorithm
    /// differs between .NET and Unity's Mono, which would break "same seed, same game" across the two.
    /// </summary>
    public sealed class Rng
    {
        private ulong _state;

        public Rng(ulong seed) { _state = seed; }
        /// <summary>Restarts the stream from a new seed (three-game match: a new CATAN game on the same board).</summary>
        public void Reseed(ulong seed) { _state = seed; }
        public Rng(long seed) { _state = unchecked((ulong)seed); }

        public static ulong Mix(ulong a, ulong b)
        {
            ulong z = a ^ (b * 0x9E3779B97F4A7C15UL) ^ 0xD1B54A32D192ED03UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public ulong NextULong()
        {
            ulong z = (_state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Uniform integer in [0, n). Uses rejection sampling so there is no modulo bias.</summary>
        public int Next(int n)
        {
            if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n));
            ulong un = (ulong)n;
            ulong limit = ulong.MaxValue - (ulong.MaxValue % un);
            ulong r;
            do { r = NextULong(); } while (r >= limit);
            return (int)(r % un);
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double NextDouble() => (NextULong() >> 11) * (1.0 / 9007199254740992.0);

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Next(i + 1);
                T t = list[i]; list[i] = list[j]; list[j] = t;
            }
        }

        public ulong State { get => _state; set => _state = value; }
    }
}
