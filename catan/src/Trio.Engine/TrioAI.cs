using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Cradle.AI;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio
{
    /// <summary>
    /// The trio incentives of the combined heuristic (docs/trio/AI.md). Values are in Cradle-heuristic points, so they
    /// add to the Cradle heuristic's own action values. Every number is a plain setting; each cooperation tendency has
    /// a preset.
    /// </summary>
    public sealed class TrioWeights
    {
        /// <summary>Weight of my expected extra CATAN cards from a new production symbol (over my remaining turns).</summary>
        public double Industry = 1.0;
        /// <summary>Cradle points one expected CATAN card is worth.</summary>
        public double CardPoints = 0.35;
        /// <summary>How much more a resource is worth when my CATAN dice income of it is low.</summary>
        public double Need = 1.0;
        /// <summary>Weight of science-cure progress (a new set, or a symbol towards the next one).</summary>
        public double Science = 1.0;
        /// <summary>Science is worth up to this much more as defeat comes near (0 calm .. 1 about to lose).</summary>
        public double ScienceDanger = 1.5;
        /// <summary>Denying the next seat industry it would get from this card (counts double if that seat leads in CATAN).</summary>
        public double RivalIndustry = 0.3;
        /// <summary>Denying the next seat a science set (positive: selfish; negative: let a cure through).</summary>
        public double RivalScience = 0.0;
        /// <summary>Science cure choice: weight of my own blocked production versus the team's danger.</summary>
        public double OwnCure = 1.0;
        /// <summary>Match rules v3: Cradle points one extra Outbreak action (from shields) is worth, per own Outbreak turn
        /// left; scaled up as defeat comes near.</summary>
        public double ShieldAction = 1.0;

        public static TrioWeights Preset(string tendency)
        {
            switch (tendency)
            {
                case "altruistic": return new TrioWeights { Industry = 0.8, Science = 1.5, ScienceDanger = 2.0, RivalIndustry = 0.0, RivalScience = -0.5, OwnCure = 0.5, ShieldAction = 1.5 };
                case "self-interested": return new TrioWeights { Industry = 1.4, Science = 0.6, ScienceDanger = 1.0, RivalIndustry = 0.6, RivalScience = 0.3, OwnCure = 2.0, ShieldAction = 0.5 };
                case "opportunistic": return new TrioWeights { Industry = 1.2, Science = 0.8, ScienceDanger = 1.5, RivalIndustry = 0.5, RivalScience = 0.2, OwnCure = 1.5, ShieldAction = 1.0 };
                default: return new TrioWeights();
            }
        }

        public void Set(string name, string value)
        {
            var f = typeof(TrioWeights).GetField(name) ?? throw new ArgumentException("Unknown trio weight " + name);
            f.SetValue(this, double.Parse(value, CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// The combined CATAN + Outbreak + Cradle heuristic. CATAN and Outbreak decisions go to the CATAN + Outbreak tendency
    /// AI (<see cref="CombinedHeuristic"/>, unchanged). Drafting uses the Cradle heuristic's features and weights
    /// (<see cref="CradleHeuristic.Features"/>, unchanged) plus the trio incentives:
    /// * industry: a production symbol is worth the extra CATAN cards it is expected to bring over my remaining turns,
    ///   more where my dice income of that resource is low; the P curve (1 − 0.5ⁿ) gives diminishing returns per extra
    ///   symbol of one resource, so diversification wins;
    /// * science: a symbol that completes a set (an immediate cure) or brings the next set closer is worth more with
    ///   more diseases uncured and as defeat comes near;
    /// * rivals: the hand goes to the next seat, so taking a card denies that seat its industry (more if it leads) and
    ///   its science (selfish tendencies) or lets a cure through (cooperative ones).
    /// Science cures choose the strain with the most danger and blocked production; allocations maximise expected
    /// value. Uses only <see cref="TrioObservation"/>. Name: "&lt;tendency&gt;[/catan/outbreak][:settings][|cradle style][#Weight=v;...]".
    /// </summary>
    public sealed class TrioHeuristic : ITrioPolicy
    {
        public readonly Tendency T;
        public readonly TrioWeights W;
        public readonly CWeights CradleW;
        private readonly CombinedHeuristic _combined;
        private readonly CradleHeuristic _cradle;
        private readonly string _name;
        private readonly List<CAction> _c = new List<CAction>(256);
        private Rng _rng;
        private int _me;
        private static readonly OB.Network Net = OB.Network.World;

        public TrioHeuristic(Tendency t, string cradleStyle, TrioWeights w, string name)
        {
            T = t; W = w; _name = name;
            CradleW = CWeights.Preset(cradleStyle);
            _combined = new CombinedHeuristic(t);
            _cradle = new CradleHeuristic(CradleW);
        }

        public static TrioHeuristic TryCreate(string spec)
        {
            string s = spec, weights = null, style = "balanced";
            int hash = s.IndexOf('#');
            if (hash >= 0) { weights = s.Substring(hash + 1); s = s.Substring(0, hash); }
            int bar = s.LastIndexOf('|');
            if (bar >= 0) { style = s.Substring(bar + 1); s = s.Substring(0, bar); }
            var t = Tendency.Parse(s);
            if (t == null) return null;
            string head = s.Split(':')[0].Split('/')[0];
            var w = TrioWeights.Preset(head);
            if (weights != null)
                foreach (var kv in weights.Split(';'))
                {
                    int eq = kv.IndexOf('=');
                    if (eq > 0) w.Set(kv.Substring(0, eq).Trim(), kv.Substring(eq + 1).Trim());
                }
            return new TrioHeuristic(t, style, w, spec);
        }

        public string Name => _name;

        public void Reset(int seat, int players, ulong seed)
        {
            _me = seat;
            _combined.Reset(seat, players, Rng.Mix(seed, 1));
            _cradle.Reset(seat, players, Rng.Mix(seed, 2));
            _rng = new Rng(Rng.Mix(seed, 3));
        }

        public TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            _me = obs.Me;
            switch (obs.Stage)
            {
                case TStage.Combined:
                    _c.Clear(); foreach (var a in legal) _c.Add(a.C);
                    return TAction.Combined(_combined.Choose(obs.Combined, _c, out explanation));
                case TStage.Cradle: return Draft(obs, legal, out explanation);
                case TStage.Cure: return Cure(obs, legal, out explanation);
                case TStage.Industry: return Allocate(obs, legal, out explanation);
            }
            explanation = null;
            return legal[0];
        }

        // ------------------------------------------------------------------ shared estimates

        /// <summary>My remaining primary turns (a rough estimate from the CATAN turn number).</summary>
        public static double TurnsLeft(TrioObservation obs, int seat)
        {
            double expected = 45 + 3 * obs.N;     // typical match length in CATAN turns
            return Math.Max(2.0, (expected - obs.Turn) / obs.N);
        }

        /// <summary>How much I need each CATAN resource: more when my (uninfected, unrobbed) dice income of it is low.</summary>
        public double[] Need(TrioObservation obs, int seat)
        {
            var c = obs.Combined.Catan;
            var pips = new double[Industry.Resources];
            for (int v = 0; v < c.Topo.VertexCount; v++)
            {
                if (c.VertexOwner[v] != seat || obs.Combined.Infected(v)) continue;
                foreach (int h in c.Topo.VertexHexes[v])
                {
                    int r = CAT.Res.Produces(c.Board.HexTerrain[h]);
                    if (r >= 0 && h != c.RobberHex) pips[r] += Board.Pips(c.Board.HexNumber[h]) * (c.VertexCity[v] ? 2 : 1);
                }
            }
            var need = new double[Industry.Resources];
            for (int r = 0; r < need.Length; r++) need[r] = 1 + W.Need / (1 + pips[r] / 3.0);
            return need;
        }

        /// <summary>Best need-weighted expected cards per turn over the allocations of the either/or units.</summary>
        public static double WeightedExpected(Industry.Symbols s, double[] need, TrioConfig cfg, out int bestCode)
        {
            double best = double.NegativeInfinity; bestCode = 0;
            foreach (int code in Industry.Allocations(s.Choice))
            {
                double v = 0;
                for (int r = 0; r < Industry.Resources; r++) v += need[r] * cfg.SuccessChance(s.Fixed[r] + Industry.Alloc(code, r));
                if (v > best) { best = v; bestCode = code; }
            }
            return best;
        }

        /// <summary>What one complete set is worth now: nothing with no disease left uncured (or science cures off),
        /// more with more diseases uncured and as defeat comes near (danger 0..1).</summary>
        public static double ScienceWeight(TrioWeights w, bool enabled, int uncured, double danger) =>
            uncured == 0 || !enabled ? 0 : w.Science * (0.5 + 0.5 * uncured / 4.0) * (1 + w.ScienceDanger * danger) * 4.0;

        private static double Danger(TrioObservation obs) => CombinedHeuristic.Danger(obs.Combined.Outbreak.Game);

        private static int Uncured(TrioObservation obs) { int k = 0; for (int s = 0; s < OB.Strain.Count; s++) if (!obs.Cured(s)) k++; return k; }

        /// <summary>Science progress of adding symbol <paramref name="sym"/> to counts: 1 per new set, else a part for a
        /// symbol that the next set still needs (more when the set is close).</summary>
        public static double ScienceProgress(int[] science, int sym, out bool completes)
        {
            completes = false;
            if (sym < 0 || sym > 2) return 0;
            int a = science[0], b = science[1], c = science[2];
            int min = Math.Min(a, Math.Min(b, c));
            int[] after = { a, b, c }; after[sym]++;
            int minAfter = Math.Min(after[0], Math.Min(after[1], after[2]));
            if (minAfter > min) { completes = true; return 1; }
            if (science[sym] > min) return 0.05;                     // a surplus symbol: helps only a later set
            int deficit = 0; for (int i = 0; i < 3; i++) deficit += Math.Max(0, min + 1 - after[i]);
            return 0.45 / deficit;                                   // 1 symbol still missing: 0.45, 2 missing: 0.225
        }

        // ------------------------------------------------------------------ drafting

        private TAction Draft(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            var co = obs.Cradle;
            var ctx = new CradleHeuristic.Context(co);
            var f = new double[CradleHeuristic.Count];
            var cfg = obs.Config;
            var mine = co.MyCity;
            var need = Need(obs, _me);
            double turns = TurnsLeft(obs, _me);
            var symBefore = Industry.Count(mine, cfg, obs.Map);
            double eBefore = WeightedExpected(symBefore, need, cfg, out _);
            int uncured = Uncured(obs);
            double danger = uncured > 0 ? Danger(obs) : 0;
            double sciScale = ScienceWeight(W, cfg.ScienceCures, uncured, danger);
            int next = co.Era == 2 ? co.Right(_me) : co.Left(_me);
            bool passes = co.Round < CR.CradleGame.Rounds && co.Phase == CR.Phase.Choose;
            bool nextLeads = LeadsCatan(obs, next);
            double nextTurns = TurnsLeft(obs, next);
            var nextNeed = Need(obs, next);
            var nextSym = Industry.Count(co.Cities[next], cfg, obs.Map);
            double nextE = WeightedExpected(nextSym, nextNeed, cfg, out _);

            double shieldScale = ShieldScale(obs, danger);

            double bestV = double.NegativeInfinity; int pick = 0;
            string bestWhy = null;
            for (int i = 0; i < legal.Count; i++)
            {
                var a = legal[i].D;
                CradleHeuristic.Features(ctx, a, f);
                double v = _cradle.Value(f) + (CradleW.Noise > 0 ? CradleW.Noise * _rng.NextDouble() : 0);
                double ind = 0, sci = 0, deny = 0, mil = 0;
                var card = !a.IsLeader && a.Card >= 0 && a.Card < co.Cat.Cards.Count ? co.Cat[a.Card] : null;
                bool builds = a.Type == CR.ActionType.Build || a.Type == CR.ActionType.BuildFree || a.Type == CR.ActionType.DiscardBuild;
                if (builds && card != null)
                {
                    var after = mine.Clone(); after.AddCard(card);
                    double eAfter = WeightedExpected(Industry.Count(after, cfg, obs.Map), need, cfg, out _);
                    if (cfg.Industry) ind = W.Industry * W.CardPoints * (eAfter - eBefore) * turns;
                    sci = sciScale * ScienceProgress(mine.Science, card.E.Science, out _);
                    mil = shieldScale * ExtraActions(cfg, mine.Shields, card.E.Shields);
                }
                else if ((a.Type == CR.ActionType.Recruit || a.Type == CR.ActionType.LeaderPick) && a.Card >= 0 && a.Card < co.Cat.Leaders.Count)
                {
                    sci = sciScale * ScienceProgress(mine.Science, co.Cat.Leaders[a.Card].E.Science, out _);
                    if (a.Type == CR.ActionType.Recruit) mil = shieldScale * ExtraActions(cfg, mine.Shields, co.Cat.Leaders[a.Card].E.Shields);
                }
                else if ((a.Type == CR.ActionType.Stage || a.Type == CR.ActionType.LeaderStage) && mine.NextStage != null)
                {
                    var st = mine.NextStage;
                    if (cfg.IndustryMonument && cfg.Industry)
                    {
                        var after = mine.Clone(); after.AddStage(st);
                        ind = W.Industry * W.CardPoints * (WeightedExpected(Industry.Count(after, cfg, obs.Map), need, cfg, out _) - eBefore) * turns;
                    }
                    sci = sciScale * ScienceProgress(mine.Science, st.E.Science, out _);
                    mil = shieldScale * ExtraActions(cfg, mine.Shields, st.E.Shields);
                }
                // The card leaves the hand the next seat would receive.
                if (passes && card != null && a.Type != CR.ActionType.DiscardBuild && !co.Cities[next].HasName[card.NameId])
                {
                    if (cfg.Industry && W.RivalIndustry != 0 && (card.Colour == CR.Colour.Raw || card.Colour == CR.Colour.Crafted))
                    {
                        var rc = co.Cities[next].Clone(); rc.AddCard(card);
                        double gain = WeightedExpected(Industry.Count(rc, cfg, obs.Map), nextNeed, cfg, out _) - nextE;
                        deny += W.RivalIndustry * W.CardPoints * gain * nextTurns * (nextLeads ? 2 : 1);
                    }
                    if (W.RivalScience != 0 && sciScale > 0)
                    {
                        ScienceProgress(co.Cities[next].Science, card.E.Science, out bool completes);
                        if (completes) deny += W.RivalScience * 3.0 * (nextLeads ? 1.5 : 1);
                    }
                }
                v += ind + sci + deny + mil;
                if (v > bestV)
                {
                    bestV = v; pick = i;
                    var parts = new List<string>();
                    if (Math.Abs(ind) >= 0.2) parts.Add($"industry {ind:+0.0;-0.0}");
                    if (Math.Abs(sci) >= 0.2) parts.Add($"science cure {sci:+0.0;-0.0}");
                    if (Math.Abs(deny) >= 0.2) parts.Add($"rival P{next + 1} {deny:+0.0;-0.0}");
                    if (Math.Abs(mil) >= 0.2) parts.Add($"Outbreak actions {mil:+0.0;-0.0}");
                    bestWhy = parts.Count > 0 ? string.Join(", ", parts) : null;
                }
            }
            explanation = $"[{_name}] {Cradle.Runner.CradleText.Action(legal[pick].D, co.Cat)}" + (bestWhy != null ? $" ({bestWhy})" : "");
            return legal[pick];
        }

        /// <summary>Match rules v3: extra Outbreak actions per turn that adding shields to a city brings.</summary>
        public static int ExtraActions(TrioConfig cfg, int shields, int add)
        {
            if (add <= 0 || cfg.CatanGames <= 1 || cfg.MatchRules < 3 || cfg.ShieldsPerAction <= 0) return 0;
            int Bonus(int s) => Math.Min(cfg.MaxShieldActions, s / cfg.ShieldsPerAction);
            return Bonus(shields + add) - Bonus(shields);
        }

        /// <summary>Value of one extra action on each of my remaining Outbreak turns.</summary>
        private double ShieldScale(TrioObservation obs, double danger)
        {
            var cfg = obs.Config;
            if (cfg.CatanGames <= 1 || cfg.MatchRules < 3 || cfg.ShieldsPerAction <= 0 || Uncured(obs) == 0) return 0;
            int every = Math.Max(1, obs.Combined.Config.OutbreakEvery);
            double myOutbreakTurns = Math.Max(0.5, (110.0 - obs.MatchTurn) / (every * obs.N));
            return W.ShieldAction * (0.5 + danger) * myOutbreakTurns;
        }

        private static bool LeadsCatan(TrioObservation obs, int seat)
        {
            int vp = obs.Combined.PublicVictoryPoints(seat);
            for (int p = 0; p < obs.N; p++) if (p != seat && obs.Combined.PublicVictoryPoints(p) >= vp) return false;
            return true;
        }

        // ------------------------------------------------------------------ science cure and allocation

        private TAction Cure(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            var c = obs.Combined;
            var cat = c.Catan;
            var mineIn = new double[OB.Cards.Cities];
            for (int v = 0; v < cat.Topo.VertexCount; v++)
                if (cat.VertexOwner[v] == _me) mineIn[c.Map.DistrictOfVertex[v]] += cat.VertexCity[v] ? 2 : 1;
            double best = double.NegativeInfinity; int pick = 0; string why = "";
            var o = c.Outbreak.Game;
            foreach (var (a, i) in legal.Select((a, i) => (a, i)))
            {
                int s = a.Arg;
                double onBoard = 0, threes = 0, mine = 0, cardsHeld = 0;
                for (int city = 0; city < OB.Cards.Cities; city++)
                {
                    int k = c.Cubes(city, s);
                    onBoard += k;
                    if (k == 3) threes++;
                    if (k > 0) mine += mineIn[city];
                }
                for (int p = 0; p < obs.N; p++)
                {
                    int held = 0;
                    foreach (int card in o.Hand[p]) if (card < OB.Cards.Cities && Net.Region[card] == s) held++;
                    cardsHeld = Math.Max(cardsHeld, held);
                }
                // Danger removed and production freed (cured strains are treated whole), minus cures the team is close to anyway.
                double val = 0.3 * onBoard + 1.5 * threes + W.OwnCure * mine + (onBoard == 0 ? 2.0 : 0) - 0.6 * cardsHeld;
                if (val > best)
                {
                    best = val; pick = i;
                    why = $"{OB.Strain.Names[s]}: {onBoard} cubes on the board, {threes} districts at 3" + (mine > 0 ? $", blocks {mine} of my buildings" : "")
                          + (onBoard == 0 ? ", eradicated at once" : "") + (cardsHeld > 0 ? $", the team holds up to {cardsHeld} of its cards" : "");
                }
            }
            explanation = $"[{_name}] science cure for {why}";
            return legal[pick];
        }

        private TAction Allocate(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            var need = Need(obs, _me);
            var hand = obs.Combined.Catan.Hand[_me];
            for (int r = 0; r < need.Length; r++) if (hand[r] == 0) need[r] += 0.5;
            var sym = obs.IndustrySymbols(_me);
            double best = double.NegativeInfinity; int pick = 0;
            for (int i = 0; i < legal.Count; i++)
            {
                double v = 0;
                for (int r = 0; r < Industry.Resources; r++) v += need[r] * obs.Config.SuccessChance(sym.Fixed[r] + Industry.Alloc(legal[i].Arg, r));
                if (v > best) { best = v; pick = i; }
            }
            explanation = $"[{_name}] either/or production as {Industry.AllocationText(legal[pick].Arg)} (needed most, expected value {best:0.00})";
            return legal[pick];
        }
    }
}
