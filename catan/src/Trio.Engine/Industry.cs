using System.Collections.Generic;
using System.Linq;
using CR = Cradle.Core;
using CAT = Catan.Core;

namespace Trio
{
    /// <summary>
    /// Industrial production (docs/trio/RULES.md section 4): counting a Cradle city's production symbols per CATAN
    /// resource. Only built raw and crafted cards count by default; a double producer counts 2; an either/or unit
    /// counts 1 of a type chosen by its owner (an "allocation"). Starting goods, commerce production and monument
    /// stages count only when switched on. Purchases, discarded cards and cards tucked under monuments are never in
    /// <see cref="CR.City.Built"/>, so they never count.
    /// </summary>
    public static class Industry
    {
        public const int Resources = CAT.Res.Count;   // brick, wood, wool, wheat, ore
        private const int Bits = 4, Max = 15;

        public sealed class Symbols
        {
            /// <summary>Fixed symbols per CATAN resource (either/or units whose goods all map to one resource count here too).</summary>
            public readonly int[] Fixed = new int[Resources];
            /// <summary>Either/or units that can give two or more CATAN resources: a mask over CATAN resources each.</summary>
            public readonly List<int> Choice = new List<int>(8);
            public int Total { get { int t = Choice.Count; foreach (int k in Fixed) t += k; return t; } }
        }

        /// <summary>The industry symbols of one Cradle city under the given settings.</summary>
        public static Symbols Count(CR.City c, TrioConfig cfg, int[] map)
        {
            var s = new Symbols();
            foreach (int id in c.Built)
            {
                var d = c.Cat[id];
                if (d.Colour == CR.Colour.Raw || d.Colour == CR.Colour.Crafted || (d.Colour == CR.Colour.Commerce && cfg.IndustryCommerce))
                    Add(s, d.E, map);
            }
            if (cfg.IndustryMonument)
                for (int i = 0; i < c.Stages; i++) Add(s, c.StageDefs[i].E, map);
            if (cfg.IndustryStartGood && c.Monument >= 0)
            {
                int r = map[c.MonumentDef.StartGood];
                if (r >= 0) s.Fixed[r]++;
            }
            return s;
        }

        private static void Add(Symbols s, CR.Effects e, int[] map)
        {
            foreach (var p in e.Produces)
            {
                if (!p.IsChoice)
                {
                    int r = map[p.Single];
                    if (r >= 0) s.Fixed[r] += p.Amount;
                    continue;
                }
                int mask = 0;
                for (int g = 0; g < CR.Res.Count; g++)
                    if ((p.Mask & (1 << g)) != 0 && map[g] >= 0) mask |= 1 << map[g];
                if (mask == 0) continue;
                for (int k = 0; k < p.Amount; k++)
                {
                    if ((mask & (mask - 1)) == 0) s.Fixed[Single(mask)]++;
                    else s.Choice.Add(mask);
                }
            }
        }

        private static int Single(int mask) { for (int r = 0; r < Resources; r++) if (mask == 1 << r) return r; return -1; }

        /// <summary>Either/or symbols given to CATAN resource r by an allocation code.</summary>
        public static int Alloc(int code, int r) => (code >> (Bits * r)) & Max;

        /// <summary>Every distinct allocation of the either/or units (codes, ascending). One code (0) when there are none.</summary>
        public static List<int> Allocations(List<int> choice)
        {
            var set = new HashSet<int>();
            Walk(choice, 0, new int[Resources], set);
            var list = set.ToList();
            list.Sort();
            return list;
        }

        private static void Walk(List<int> choice, int i, int[] counts, HashSet<int> into)
        {
            if (i == choice.Count) { into.Add(Encode(counts)); return; }
            for (int r = 0; r < Resources; r++)
            {
                if ((choice[i] & (1 << r)) == 0 || counts[r] >= Max) continue;
                counts[r]++;
                Walk(choice, i + 1, counts, into);
                counts[r]--;
            }
        }

        public static int Encode(int[] counts)
        {
            int code = 0;
            for (int r = 0; r < Resources; r++) code |= System.Math.Min(Max, counts[r]) << (Bits * r);
            return code;
        }

        /// <summary>Symbols per CATAN resource for a given allocation.</summary>
        public static int[] Totals(Symbols s, int code)
        {
            var n = new int[Resources];
            for (int r = 0; r < Resources; r++) n[r] = s.Fixed[r] + Alloc(code, r);
            return n;
        }

        /// <summary>Expected extra CATAN cards per primary turn (ignoring the bank).</summary>
        public static double Expected(int[] totals, TrioConfig cfg)
        {
            double e = 0;
            for (int r = 0; r < Resources; r++) e += cfg.SuccessChance(totals[r]);
            return e;
        }

        public static string AllocationText(int code)
        {
            var parts = new List<string>();
            for (int r = 0; r < Resources; r++) { int k = Alloc(code, r); if (k > 0) parts.Add(CAT.Res.Names[r] + "+" + k); }
            return parts.Count == 0 ? "none" : string.Join(" ", parts);
        }
    }
}
