using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.AI
{
    /// <summary>
    /// Weights of the heuristic players. Each action's value is the weighted sum of its features (see
    /// <see cref="CradleHeuristic.Features"/>); the styles only change these numbers. Save with ToText, edit, and use
    /// "heuristic:file" as a policy name.
    /// </summary>
    public sealed class CWeights
    {
        public string Name = "balanced";
        public double Civic = 1, Commerce = 1, Guild = 1, Science = 1, SciencePotential = 0.35, Monument = 1, Abilities = 1;
        public double Military = 1, Production = 1, Coins = 1, TradePenalty = 0.25, Chain = 1, Deny = 0.2;
        /// <summary>Random tie-breaking noise (points); keeps self-play varied. 0 = fully deterministic given the seed.</summary>
        public double Noise = 0.05;

        public static readonly string[] Presets = CradlePolicyFactory.Heuristics;

        public static CWeights Preset(string name)
        {
            var w = new CWeights { Name = name };
            switch (name)
            {
                case "balanced": break;
                case "industrial": w.Production = 1.8; w.Commerce = 1.6; w.Coins = 1.4; w.TradePenalty = 0.5; w.Science = 0.7; w.SciencePotential = 0.15; break;
                case "scientific": w.Science = 1.6; w.SciencePotential = 0.9; w.Civic = 0.8; w.Military = 0.7; break;
                case "militaristic": w.Military = 2.2; w.Science = 0.7; w.SciencePotential = 0.15; w.Civic = 0.9; break;
                case "civilian": w.Civic = 1.8; w.Guild = 1.3; w.Science = 0.7; w.SciencePotential = 0.15; w.Military = 0.8; break;
                case "monument": w.Monument = 2.0; w.Abilities = 2.0; w.Production = 1.3; w.Science = 0.8; break;
                default: throw new ArgumentException("Unknown Cradle heuristic preset: " + name);
            }
            return w;
        }

        private static IEnumerable<FieldInfo> Numbers => typeof(CWeights).GetFields().Where(f => f.FieldType == typeof(double));

        public string ToText()
        {
            var sb = new StringBuilder($"# Cradle heuristic weights (style {Name}). Edit and use --policies heuristic:<this file>\nName={Name}\n");
            foreach (var f in Numbers) sb.Append(f.Name).Append('=').Append(((double)f.GetValue(this)).ToString(CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }

        public static CWeights Parse(string text)
        {
            var w = new CWeights();
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                int eq = l.IndexOf('=');
                if (eq < 0) throw new FormatException("Expected name=value: " + l);
                string k = l.Substring(0, eq).Trim(), v = l.Substring(eq + 1).Trim();
                if (k == "Name") { w.Name = v; continue; }
                var f = Numbers.FirstOrDefault(x => x.Name.Equals(k, StringComparison.OrdinalIgnoreCase)) ?? throw new FormatException("Unknown weight " + k);
                f.SetValue(w, double.Parse(v, CultureInfo.InvariantCulture));
            }
            return w;
        }

        public static CWeights Load(string path) => Parse(System.IO.File.ReadAllText(path));
    }

    /// <summary>
    /// One-step look-ahead player: for each legal action it builds the city as it would be after the action (from the
    /// observation only), measures the change in each score category, production, shields against the neighbours,
    /// coins and future chains, and picks the highest weighted sum. The explanation names the largest reasons.
    /// </summary>
    public sealed class CradleHeuristic : ICradlePolicy
    {
        public readonly CWeights W;
        private Rng _rng;
        public CradleHeuristic(CWeights w) { W = w; }
        public string Name => W.Name;
        public void Reset(int seat, int players, ulong seed) { _rng = new Rng(Rng.Mix(seed, 0x4E0157UL)); }

        // Feature indices (also used as network action features).
        public const int FCivic = 0, FCommerce = 1, FGuild = 2, FScience = 3, FSciPot = 4, FMonument = 5, FAbility = 6, FMilitary = 7,
                         FProduction = 8, FCoins = 9, FTrade = 10, FChain = 11, FDeny = 12, Count = 13;
        public static readonly string[] FeatureNames = { "civic", "commerce", "guild", "science", "science potential", "monument", "ability", "military", "production", "coins", "trade", "chain", "deny" };

        private double Weight(int i)
        {
            switch (i)
            {
                case FCivic: return W.Civic; case FCommerce: return W.Commerce; case FGuild: return W.Guild; case FScience: return W.Science;
                case FSciPot: return W.SciencePotential; case FMonument: return W.Monument; case FAbility: return W.Abilities;
                case FMilitary: return W.Military; case FProduction: return W.Production; case FCoins: return W.Coins;
                case FTrade: return W.TradePenalty; case FChain: return W.Chain; default: return W.Deny;
            }
        }

        public double Value(double[] f) { double v = 0; for (int i = 0; i < Count; i++) v += Weight(i) * f[i]; return v; }

        public CAction Choose(CradleObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            var ctx = new Context(obs);
            var f = new double[Count];
            var best = new double[Count];
            double bestV = double.NegativeInfinity; int pick = 0;
            for (int i = 0; i < legal.Count; i++)
            {
                Features(ctx, legal[i], f);
                double v = Value(f) + (W.Noise > 0 ? W.Noise * _rng.NextDouble() : 0);
                if (v > bestV) { bestV = v; pick = i; Array.Copy(f, best, Count); }
            }
            explanation = Explain(legal[pick], best, obs.Cat);
            return legal[pick];
        }

        private string Explain(CAction a, double[] f, Catalogue cat)
        {
            var parts = Enumerable.Range(0, Count).Select(i => (i, v: Weight(i) * f[i])).Where(x => Math.Abs(x.v) >= 0.25)
                .OrderByDescending(x => Math.Abs(x.v)).Take(3).Select(x => $"{FeatureNames[x.i]} {(x.v >= 0 ? "+" : "")}{x.v:0.0}");
            string why = string.Join(", ", parts);
            return $"{W.Name}: {Runner.CradleText.Action(a, cat)}" + (why.Length > 0 ? $" ({why})" : "");
        }

        // ---------------------------------------------------------------- features

        /// <summary>Per-decision values shared by every action's features.</summary>
        public sealed class Context
        {
            public readonly CradleObservation Obs;
            public readonly ScoreSheet Before;
            public readonly double Future;          // remaining play, in eras (3 at the start, ~0 at the end)
            public readonly int[] NeighbourHas = new int[Res.Count];
            public Context(CradleObservation obs)
            {
                Obs = obs;
                Before = obs.Score(obs.Me);
                Future = obs.ErasLeft + obs.RoundsLeftThisEra / 6.0;
                foreach (int nb in new[] { obs.Left(obs.Me), obs.Right(obs.Me) })
                {
                    var c = obs.Cities[nb];
                    for (int r = 0; r < Res.Count; r++) NeighbourHas[r] += c.SellFixed[r];
                    foreach (var m in c.SellChoice) for (int r = 0; r < Res.Count; r++) if ((m & (1 << r)) != 0) NeighbourHas[r]++;
                }
            }
        }

        public static void Features(CradleObservation obs, CAction a, double[] f) => Features(new Context(obs), a, f);

        public static void Features(Context ctx, CAction a, double[] f)
        {
            Array.Clear(f, 0, Count);
            var obs = ctx.Obs; var cat = obs.Cat; int me = obs.Me;
            var mine = obs.Cities[me];
            var after = mine.Clone();
            var cities = (City[])obs.Cities.Clone();
            cities[me] = after;
            CardDef card = !a.IsLeader && a.Card >= 0 && a.Card < cat.Cards.Count ? cat[a.Card] : null;
            LeaderDef leader = a.IsLeader && a.Card >= 0 && a.Card < cat.Leaders.Count ? cat.Leaders[a.Card] : null;
            int coinsSpent = 0, coinsGained = 0;
            switch (a.Type)
            {
                case ActionType.Build:
                case ActionType.BuildFree:
                case ActionType.DiscardBuild:
                {
                    bool chain = CradleGame.ChainFree(mine, card);
                    if (a.Type == ActionType.Build && !chain) coinsSpent += card.CoinCost;
                    coinsSpent += a.PayLeft + a.PayRight;
                    after.AddCard(card);
                    coinsGained += Scoring.ImmediateCoins(card.E, cities, me);
                    Production(ctx, card.E, f);
                    f[FChain] = ChainValue(obs, card);
                    if (a.Type != ActionType.DiscardBuild) f[FDeny] = DenyValue(obs, card);
                    // Spending the once-per-era free build: a cost that shrinks as the era runs out.
                    if (a.Type == ActionType.BuildFree) f[FAbility] -= 2.0 * obs.RoundsLeftThisEra / 6.0;
                    break;
                }
                case ActionType.LeaderPick:
                case ActionType.Recruit:
                {
                    // A draft pick is valued as if recruited now at its price (the leaders module's one-step view).
                    coinsSpent += mine.LeaderCost(leader);
                    after.AddLeader(leader);
                    coinsGained += Scoring.ImmediateCoins(leader.E, cities, me);
                    f[FAbility] += LeaderAbility(ctx, leader);
                    break;
                }
                case ActionType.LeaderSell:
                    coinsGained += obs.Config.LeaderSellCoins;
                    break;
                case ActionType.Stage:
                case ActionType.LeaderStage:
                {
                    var st = mine.NextStage;
                    coinsSpent += a.PayLeft + a.PayRight;
                    after.AddStage(st);
                    coinsGained += Scoring.ImmediateCoins(st.E, cities, me);
                    Production(ctx, st.E, f);
                    double fut = ctx.Future;
                    if (st.E.FreeBuild) f[FAbility] += 2.5 * Math.Max(0, fut);
                    if (st.E.DiscardBuild) f[FAbility] += obs.DiscardCount >= 3 ? 4 : 2;
                    if (st.E.LastCard) f[FAbility] += 1.5 * Math.Ceiling(Math.Max(0, fut));
                    if (st.E.CopyGuild) f[FAbility] += 4;
                    f[FMonument] += 0.5;   // progress toward later stages
                    f[FDeny] = DenyValue(obs, card);
                    break;
                }
                case ActionType.Sell:
                    coinsGained += obs.Config.SellBase + obs.Era;
                    f[FDeny] = DenyValue(obs, card);
                    break;
                case ActionType.Skip:
                    break;
            }
            after.Coins += coinsGained - coinsSpent;
            var s = Scoring.Score(cities, me, obs.Config.CoinsPerPoint);
            var b = ctx.Before;
            f[FCivic] = s.Civic - b.Civic;
            f[FCommerce] = s.Commerce - b.Commerce;
            f[FGuild] = s.Guilds - b.Guilds;
            f[FScience] = s.Science - b.Science;
            f[FMonument] += s.Monument - b.Monument;
            f[FSciPot] = SciencePotential(mine, after, ctx.Future);
            f[FMilitary] = MilitaryValue(obs, mine.Shields, after.Shields);
            // A coin is worth a third of a point at the end, and more while there is still building to pay for.
            // Liquidity matters while coins are short and there is still building to pay for.
            double liquidity = 0.3 * Math.Max(0, (8 - mine.Coins) / 8.0) * Math.Min(1, ctx.Future);
            f[FCoins] = (coinsGained - coinsSpent) * (1.0 / obs.Config.CoinsPerPoint + liquidity);
            f[FTrade] = -(a.PayLeft + a.PayRight);
        }

        /// <summary>Rough future value (points) of a leader's lasting abilities and end-scoring growth, which the
        /// one-step score change cannot see.</summary>
        private static double LeaderAbility(Context ctx, LeaderDef l)
        {
            var obs = ctx.Obs; var mine = obs.MyCity; var e = l.E;
            double fut = Math.Max(0, ctx.Future), v = 0;
            for (int col = 0; col < Colours.Count; col++)
                if ((e.CheapMask & (1 << col)) != 0)
                    v += col == (int)Colour.Guild ? (obs.Era <= 3 ? 1.5 : 0) : col == (int)Colour.Commerce ? 0.8 * fut : 1.2 * fut;
            if ((e.CheapMask & (1 << Effects.CheapStageBit)) != 0) v += 1.0 * (mine.StageCount - mine.Stages);
            int sellable = 0; for (int r = 0; r < Res.Count; r++) sellable += mine.SellFixed[r]; sellable += mine.SellChoice.Count;
            v += e.Toll * 0.5 * fut * Math.Min(1.0, (1 + sellable) / 3.0);
            v += e.ChainCoins * 0.5 * fut;
            v += e.StageCoins * 0.45 * (mine.StageCount - mine.Stages);
            v += e.SellPlus * 0.5 * fut;
            v += e.LeaderDiscount * 0.4 * Math.Max(0, obs.LeaderReserve.Count - 1);
            foreach (var k in e.EndPer) v += 0.6 * k.Per * fut / Math.Max(1, k.Divisor);
            return v;
        }

        private static void Production(Context ctx, Effects e, double[] f)
        {
            var mine = ctx.Obs.MyCity;
            double fut = ctx.Future;
            if (fut <= 0.2) return;
            foreach (var p in e.Produces)
            {
                double best = 0, sum = 0;
                for (int r = 0; r < Res.Count; r++)
                {
                    if ((p.Mask & (1 << r)) == 0) continue;
                    int have = mine.ProductionSymbols(r);
                    double v = (Res.IsRaw(r) ? 1.0 : 1.2) / (1 + have) * (ctx.NeighbourHas[r] > 0 ? 0.75 : 1.0);
                    best = Math.Max(best, v); sum += v;
                }
                double unit = p.IsChoice ? best + 0.25 * (sum - best) : best;
                f[FProduction] += unit * p.Amount * Math.Min(4.0, 1.4 * fut);
            }
        }

        /// <summary>How much more the new symbol(s) will be worth if a few more symbols arrive later.</summary>
        private static double SciencePotential(City before, City after, double future)
        {
            double extra = Math.Max(0, future) * 0.9;
            if (extra <= 0) return 0;
            double Proj(City c)
            {
                double a = c.Science[0] + c.Science[3] / 3.0 + extra, h = c.Science[1] + c.Science[3] / 3.0 + extra, m = c.Science[2] + c.Science[3] / 3.0 + extra;
                return a * (a + 1) / 2 + h * (h + 1) / 2 + m * (m + 1) / 2 + Scoring.SetBonus * Math.Min(a, Math.Min(h, m));
            }
            return Proj(after) - Proj(before) - (Scoring.BestScience(after.Science, out _) - Scoring.BestScience(before.Science, out _));
        }

        /// <summary>Change in expected conflict points against both neighbours, this era and (discounted) later ones.</summary>
        private static double MilitaryValue(CradleObservation obs, int before, int after)
        {
            if (after == before) return 0;
            double v = 0;
            var cfg = obs.Config;
            foreach (int nb in new[] { obs.Left(obs.Me), obs.Right(obs.Me) })
            {
                int o = obs.Cities[nb].Shields;
                for (int era = obs.Era; era <= 3; era++)
                {
                    double weight = era == obs.Era ? 0.85 : 0.35;
                    double Outcome(int mine) => mine > o ? cfg.WinPoints[era] : mine < o ? cfg.LossPoints[era] : 0;
                    v += weight * (Outcome(after) - Outcome(before));
                }
            }
            return v;
        }

        /// <summary>Points the cards this one chains into could save later (only in eras still to come).</summary>
        private static double ChainValue(CradleObservation obs, CardDef card)
        {
            double v = 0;
            foreach (var c in obs.Cat.Cards)
                if (c.Era > obs.Era && c.MinPlayers <= obs.N && c.ChainFromIds.Contains(card.NameId))
                    v += 0.35 * (c.CostUnits + c.CoinCost) / Math.Max(1, obs.Cat.Cards.Count(x => x.Name == c.Name && x.MinPlayers <= obs.N));
            return v;
        }

        /// <summary>A rough value of the card to the seat that receives this hand next (points, shields against me, science).</summary>
        private static double DenyValue(CradleObservation obs, CardDef card)
        {
            if (card == null) return 0;
            int next = obs.Era == 2 ? obs.Right(obs.Me) : obs.Left(obs.Me);
            if (obs.Round >= CradleGame.Rounds) return 0;
            var c = obs.Cities[next];
            if (c.HasName[card.NameId]) return 0;
            double v = card.E.Points + 0.7 * card.E.Shields + (card.E.Science >= 0 ? 1.0 + c.Science.Take(3).Sum() * 0.5 : 0);
            if (card.IsGuild) v += 2;
            return v;
        }
    }
}
