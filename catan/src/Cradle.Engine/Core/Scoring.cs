using System;

namespace Cradle.Core
{
    /// <summary>A seat's score by category (RULES.md section 10).</summary>
    public sealed class ScoreSheet
    {
        public int Military, Treasury, Monument, Civic, Commerce, Guilds, Science;
        /// <summary>Leaders module: points of recruited leaders (flat and end effects).</summary>
        public int Leaders;
        /// <summary>The neighbour's guild copied by the copy-guild monument ability (-1 none).</summary>
        public int CopiedGuild = -1;
        public int Total => Military + Treasury + Monument + Civic + Commerce + Guilds + Science + Leaders;
        public static readonly string[] Categories = { "Military", "Treasury", "Monument", "Civic", "Commerce", "Guilds", "Science", "Leaders" };
        public int this[int i] => i switch { 0 => Military, 1 => Treasury, 2 => Monument, 3 => Civic, 4 => Commerce, 5 => Guilds, 6 => Science, _ => Leaders };
        public override string ToString() =>
            $"military {Military}, treasury {Treasury}, monument {Monument}, civic {Civic}, commerce {Commerce}, guilds {Guilds}, science {Science}" +
            (Leaders != 0 ? $", leaders {Leaders}" : "") + $" = {Total}";
    }

    /// <summary>
    /// Final scoring from the public table only (so AIs can score hypothetical positions from an observation).
    /// Science: for each of the three symbols, 1+2+...+n points for n symbols (n(n+1)/2), plus <see cref="SetBonus"/>
    /// per complete set of all three; wildcards are placed to maximise the total.
    /// </summary>
    public static class Scoring
    {
        public const int SetBonus = 8;

        public static int Tri(int n) => n * (n + 1) / 2;
        public static int ScienceScore(int a, int b, int c) => Tri(a) + Tri(b) + Tri(c) + SetBonus * Math.Min(a, Math.Min(b, c));

        /// <summary>Best science score for counts {stars, healing, mechanics, wildcards}; sets = complete sets in that placement.</summary>
        public static int BestScience(int[] s, out int sets)
        {
            int w = s[Sci.Any], best = -1; sets = 0;
            for (int i = 0; i <= w; i++)
                for (int j = 0; i + j <= w; j++)
                {
                    int a = s[0] + i, b = s[1] + j, c = s[2] + (w - i - j);
                    int v = ScienceScore(a, b, c);
                    if (v > best) { best = v; sets = Math.Min(a, Math.Min(b, c)); }
                }
            return best;
        }

        public static int Left(int seat, int n) => (seat + n - 1) % n;
        public static int Right(int seat, int n) => (seat + 1) % n;

        /// <summary>The number a counted effect sees for <paramref name="seat"/> (before Per and Divisor).</summary>
        public static int CountThings(Count k, City[] cities, int seat)
        {
            int n = cities.Length, total = 0;
            if ((k.Scope & Count.Self) != 0) total += One(k, cities[seat]);
            if ((k.Scope & Count.Left) != 0) total += One(k, cities[Left(seat, n)]);
            if ((k.Scope & Count.Right) != 0) total += One(k, cities[Right(seat, n)]);
            return total;
        }

        private static int One(Count k, City c)
        {
            switch (k.What)
            {
                case Thing.Colour: return c.ColourCount[(int)k.Colour];
                case Thing.Stages: return c.Stages;
                case Thing.Victories: return c.Victories;
                case Thing.Defeats: return c.Defeats;
                case Thing.Colours: return c.DistinctColours;
                case Thing.Leaders: return c.Leaders.Count;
            }
            return 0;
        }

        public static int Value(Count k, City[] cities, int seat) => k.Per * (CountThings(k, cities, seat) / Math.Max(1, k.Divisor));

        /// <summary>Coins a card pays when built (flat plus per-thing), counted after this round's cards are on the table.</summary>
        public static int ImmediateCoins(Effects e, City[] cities, int seat)
        {
            int v = e.Coins;
            foreach (var k in e.CoinsPer) v += Value(k, cities, seat);
            return v;
        }

        /// <summary>The full score sheet of a seat, as if the game ended now (conflicts already resolved count; coins as held).</summary>
        public static ScoreSheet Score(City[] cities, int seat, int coinsPerPoint)
        {
            var c = cities[seat];
            var s = new ScoreSheet { Military = c.ConflictPoints, Treasury = c.Coins / coinsPerPoint };
            var stages = c.StageDefs;
            for (int i = 0; i < c.Stages; i++)
            {
                s.Monument += stages[i].E.Points;
                foreach (var k in stages[i].E.EndPer) s.Monument += Value(k, cities, seat);
            }
            foreach (int id in c.Built)
            {
                var d = c.Cat[id];
                int v = d.E.Points;
                foreach (var k in d.E.EndPer) v += Value(k, cities, seat);
                AddTo(s, d.Colour, v);
            }
            foreach (int id in c.Leaders)
            {
                var l = c.Cat.Leaders[id];
                s.Leaders += l.E.Points;
                foreach (var k in l.E.EndPer) s.Leaders += Value(k, cities, seat);
            }
            s.Science = BestScience(c.Science, out _);
            if (c.HasCopyGuild) CopyGuild(cities, seat, s);
            return s;
        }

        private static void AddTo(ScoreSheet s, Colour col, int v)
        {
            switch (col)
            {
                case Colour.Civic: s.Civic += v; break;
                case Colour.Commerce: s.Commerce += v; break;
                case Colour.Guild: s.Guilds += v; break;
                case Colour.Military: s.Military += v; break;
                default: s.Civic += v; break;
            }
        }

        /// <summary>Copies the neighbour guild (by name not already owned) that adds the most points; the copy scores
        /// points, end effects and a science wildcard, nothing else.</summary>
        private static void CopyGuild(City[] cities, int seat, ScoreSheet s)
        {
            var c = cities[seat]; int n = cities.Length;
            int bestGain = 0, best = -1, bestSci = s.Science;
            foreach (int nb in new[] { Left(seat, n), Right(seat, n) })
                foreach (int id in cities[nb].Built)
                {
                    var d = c.Cat[id];
                    if (!d.IsGuild || c.HasName[d.NameId]) continue;
                    int gain = d.E.Points, sci = s.Science;
                    foreach (var k in d.E.EndPer) gain += Value(k, cities, seat);
                    if (d.E.Science >= 0)
                    {
                        var sc = (int[])c.Science.Clone(); sc[d.E.Science]++;
                        sci = BestScience(sc, out _);
                        gain += sci - s.Science;
                    }
                    if (gain > bestGain || (gain == bestGain && best >= 0 && id < best)) { bestGain = gain; best = id; bestSci = sci; }
                }
            if (best < 0) return;
            var bd = c.Cat[best];
            s.CopiedGuild = best;
            int pts = bd.E.Points;
            foreach (var k in bd.E.EndPer) pts += Value(k, cities, seat);
            s.Guilds += pts;
            s.Science = bestSci;
        }
    }
}
