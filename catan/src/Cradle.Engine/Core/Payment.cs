using System.Collections.Generic;

namespace Cradle.Core
{
    /// <summary>
    /// Ways to pay a goods cost (RULES.md section 5): the city's own production first (fixed units, then either/or
    /// units, each used for one good), the rest bought from the left and right neighbours' raw and manufactured cards
    /// and starting goods at the buyer's prices. A seller's production is not used up by selling, and several buyers
    /// may buy the same unit in one round. Returns every cheapest split (coins to the left, coins to the right): no
    /// returned option is beaten on both sides by another, and each fits within <c>budget</c>.
    /// </summary>
    public static class Payment
    {
        public readonly struct Option
        {
            public readonly int Left, Right;
            public Option(int l, int r) { Left = l; Right = r; }
            public int Total => Left + Right;
            public override string ToString() => $"L{Left} R{Right}";
        }

        [System.ThreadStatic] private static int[] _units;
        [System.ThreadStatic] private static int[] _src;
        [System.ThreadStatic] private static bool[] _used;

        /// <summary>Fills <paramref name="into"/> with the cheapest payment splits. Empty: the cost cannot be paid.</summary>
        public static void Options(City me, City left, City right, int[] cost, int budget, List<Option> into)
        {
            into.Clear();
            if (_units == null) { _units = new int[32]; _src = new int[32]; _used = new bool[32]; }
            int n = 0;
            for (int r = 0; r < Res.Count; r++)
                for (int k = cost[r] - me.OwnFixed[r]; k > 0; k--) { if (n == 32) return; _units[n++] = r; }
            if (n == 0) { into.Add(new Option(0, 0)); return; }
            if (budget < 0) return;
            var ctx = new Ctx { Me = me, L = left, R = right, N = n, Budget = budget, Into = into };
            for (int i = 0; i < me.OwnChoice.Count; i++) _used[i] = false;
            Dfs(ref ctx, 0, 0);
        }

        /// <summary>True when the city alone (no purchases) produces the cost.</summary>
        public static bool OwnProduces(City me, int[] cost)
        {
            var list = new List<Option>(4);
            Options(me, null, null, cost, 0, list);
            return list.Count > 0 && list[0].Total == 0;
        }

        private struct Ctx
        {
            public City Me, L, R; public int N, Budget; public List<Option> Into;
        }

        // Source codes: 0..m-1 = own either/or unit, m = buy left, m+1 = buy right.
        private static void Dfs(ref Ctx c, int i, int partial)
        {
            if (partial > c.Budget) return;
            int m = c.Me.OwnChoice.Count;
            if (i == c.N) { Leaf(ref c); return; }
            int r = _units[i];
            int minSrc = i > 0 && _units[i - 1] == r ? _src[i - 1] : 0;   // same good: non-decreasing sources (no repeats)
            for (int s = minSrc; s < m; s++)
            {
                if (_used[s] || (c.Me.OwnChoice[s] & (1 << r)) == 0) continue;
                _used[s] = true; _src[i] = s;
                Dfs(ref c, i + 1, partial);
                _used[s] = false;
            }
            if (c.L != null && minSrc <= m) { _src[i] = m; Dfs(ref c, i + 1, partial + c.Me.Price[r]); }
            if (c.R != null && minSrc <= m + 1) { _src[i] = m + 1; Dfs(ref c, i + 1, partial + c.Me.Price[Res.Count + r]); }
        }

        private static void Leaf(ref Ctx c)
        {
            int m = c.Me.OwnChoice.Count, payL = 0, payR = 0;
            for (int i = 0; i < c.N; i++)
            {
                if (_src[i] == m) payL += c.Me.Price[_units[i]];
                else if (_src[i] == m + 1) payR += c.Me.Price[Res.Count + _units[i]];
            }
            if (payL + payR > c.Budget) return;
            if (!CanSell(c.L, m, c.N) || !CanSell(c.R, m + 1, c.N)) return;
            // Keep only options not dominated by another.
            var into = c.Into;
            for (int k = 0; k < into.Count; k++)
                if (into[k].Left <= payL && into[k].Right <= payR) return;
            for (int k = into.Count - 1; k >= 0; k--)
                if (payL <= into[k].Left && payR <= into[k].Right) into.RemoveAt(k);
            into.Add(new Option(payL, payR));
        }

        private static bool CanSell(City seller, int code, int n)
        {
            if (seller == null) { for (int i = 0; i < n; i++) if (_src[i] == code) return false; return true; }
            // Units beyond the seller's fixed production must be matched to distinct either/or units.
            var need = new int[Res.Count];
            for (int i = 0; i < n; i++) if (_src[i] == code) need[_units[i]]++;
            var extra = new List<int>(4);
            for (int r = 0; r < Res.Count; r++) for (int k = need[r] - seller.SellFixed[r]; k > 0; k--) extra.Add(r);
            if (extra.Count == 0) return true;
            if (extra.Count > seller.SellChoice.Count) return false;
            return Match(seller.SellChoice, extra, 0, new bool[seller.SellChoice.Count]);
        }

        private static bool Match(List<byte> choice, List<int> units, int i, bool[] used)
        {
            if (i == units.Count) return true;
            for (int s = 0; s < choice.Count; s++)
            {
                if (used[s] || (choice[s] & (1 << units[i])) == 0) continue;
                used[s] = true;
                if (Match(choice, units, i + 1, used)) return true;
                used[s] = false;
            }
            return false;
        }
    }
}
