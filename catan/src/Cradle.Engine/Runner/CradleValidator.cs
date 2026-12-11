using System;
using System.Collections.Generic;
using System.Linq;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.Runner
{
    /// <summary>Counts of what validation games exercised, so a clean run also shows the rules were reached.</summary>
    public sealed class CradleCoverage
    {
        public long Games, Actions, InvariantChecks, IllegalProbes, Builds, PaidTrades, ChainBuilds, FreeBuilds, DiscardBuilds, Stages,
                    CompletedMonuments, Sells, LastCardPlays, LastCardsDiscarded, CopiedGuilds, Wildcards, ScienceSets, Wins, Losses, Ties,
                    SharedWins, NeutralGames, CoinEffects;
        public readonly long[] ActionsByType = new long[CAction.TypeCount];
        public readonly long[] ByPlayers = new long[8];

        public void Add(CradleCoverage o)
        {
            foreach (var f in typeof(CradleCoverage).GetFields().Where(f => f.FieldType == typeof(long)))
                f.SetValue(this, (long)f.GetValue(this) + (long)f.GetValue(o));
            for (int i = 0; i < ActionsByType.Length; i++) ActionsByType[i] += o.ActionsByType[i];
            for (int i = 0; i < ByPlayers.Length; i++) ByPlayers[i] += o.ByPlayers[i];
        }

        public void Count(CradleGame g)
        {
            Games++;
            ByPlayers[g.Players]++;
            if (g.Neutral >= 0) NeutralGames++;
            if (g.Winners.Length > 1) SharedWins++;
            for (int s = 0; s < g.N; s++)
            {
                var c = g.Cities[s];
                ChainBuilds += c.ChainBuilds; FreeBuilds += c.FreeBuilds; DiscardBuilds += c.DiscardBuilds;
                Stages += c.Stages; if (c.Stages == c.StageCount) CompletedMonuments++;
                Sells += c.Sold; Wildcards += c.Science[Sci.Any];
                if (g.Final[s].CopiedGuild >= 0) CopiedGuilds++;
            }
            foreach (var e in g.Log)
                switch (e.Type)
                {
                    case CEventType.Built: Builds++; if (e.B + e.C > 0) PaidTrades++; if (e.Round == CradleGame.Rounds + 1) LastCardPlays++; break;
                    case CEventType.StageBuilt: if (e.Round == CradleGame.Rounds + 1) LastCardPlays++; break;
                    case CEventType.Sold: if (e.Round == CradleGame.Rounds + 1) LastCardPlays++; break;
                    case CEventType.LastCardDiscarded: LastCardsDiscarded++; break;
                    case CEventType.ScienceSet: ScienceSets++; break;
                    case CEventType.CoinsGained: CoinEffects++; break;
                    case CEventType.Conflict: if (e.B > 0) Wins++; else if (e.B < 0) Losses++; else Ties++; break;
                }
        }

        public override string ToString()
        {
            var by = string.Join(", ", Enumerable.Range(0, ActionsByType.Length).Select(i => $"{(ActionType)i} {ActionsByType[i]}"));
            var pl = string.Join(", ", Enumerable.Range(2, 6).Select(p => $"{p}p {ByPlayers[p]}"));
            return $"games {Games} ({pl}; neutral-seat games {NeutralGames}), actions {Actions}, invariant checks {InvariantChecks}, illegal probe rounds {IllegalProbes}\n" +
                   $"builds {Builds} (with purchases from neighbours {PaidTrades}, chain {ChainBuilds}, free ability {FreeBuilds}, discard pile {DiscardBuilds}), " +
                   $"stages {Stages}, monuments completed {CompletedMonuments}, sells {Sells}, coin effects {CoinEffects}\n" +
                   $"last-card plays {LastCardPlays}, last cards discarded {LastCardsDiscarded}, guilds copied {CopiedGuilds}, science wildcards {Wildcards}, science sets {ScienceSets}\n" +
                   $"conflicts: won {Wins}, lost {Losses}, tied {Ties}; shared wins {SharedWins}\n" +
                   "actions by type: " + by;
        }
    }

    /// <summary>
    /// Plays games with random legal actions and checks the engine after every action. "eager" prefers building
    /// (cards, then stages) over selling so that late-game rules (chains, guilds, complete monuments) are reached.
    /// Neither is a strategy; both exist only to exercise the rules.
    /// </summary>
    public static class CradleValidator
    {
        public static string PlayOne(CradleConfig cfg, bool eager, CradleCoverage cov, int probeEvery = 3)
        {
            var g = new CradleGame(cfg);
            var rng = new Rng(Rng.Mix(cfg.Seed, 0xA11CEUL));
            var legal = new List<CAction>(128);
            var taken = new List<CAction>(256);
            string fail = CradleInvariants.Check(g);
            int step = 0;
            while (fail == null && !g.IsOver)
            {
                g.GetLegalActions(legal);
                if (legal.Count == 0) return "no legal action for the deciding seat";
                if (legal.Count != legal.Distinct().Count()) return "duplicate legal actions";
                var a = eager ? Eager(legal, rng) : legal[rng.Next(legal.Count)];
                ulong before = g.StateHash();
                if (!g.Apply(a)) return $"a listed legal action was refused: {a}";
                if (g.StateHash() == before) return "an action changed nothing";
                taken.Add(a);
                cov.Actions++; cov.ActionsByType[(int)a.Type]++;
                fail = CradleInvariants.Check(g);
                cov.InvariantChecks++;
                if (fail == null && ++step % probeEvery == 0 && !g.IsOver) { fail = ProbeIllegal(g, rng); cov.IllegalProbes++; }
            }
            if (fail != null) return $"after {taken.Count} actions (era {g.Era}, round {g.Round}): {fail}";
            var again = new CradleGame(cfg);
            foreach (var a in taken) if (!again.Apply(a)) return $"replay refused {a}";
            if (again.StateHash() != g.StateHash()) return "replay reached a different state";
            cov.Count(g);
            return null;
        }

        private static CAction Eager(List<CAction> legal, Rng rng)
        {
            if (rng.Next(5) == 0) return legal[rng.Next(legal.Count)];
            foreach (var t in new[] { ActionType.DiscardBuild, ActionType.BuildFree, ActionType.Build, ActionType.Stage })
            {
                var xs = legal.Where(x => x.Type == t).ToList();
                if (xs.Count > 0 && (t != ActionType.Build || rng.Next(4) > 0)) return xs[rng.Next(xs.Count)];
            }
            return legal[rng.Next(legal.Count)];
        }

        /// <summary>Near-misses of legal actions and random ones: each the engine does not list must be refused without changing the state.</summary>
        public static string ProbeIllegal(CradleGame g, Rng rng)
        {
            var legal = new List<CAction>(128);
            g.GetLegalActions(legal);
            var set = new HashSet<CAction>(legal);
            ulong h = g.StateHash();
            int cards = g.Cat.Cards.Count;
            for (int i = 0; i < 10; i++)
            {
                CAction a;
                if (legal.Count > 0 && rng.Next(3) > 0)
                {
                    var b = legal[rng.Next(legal.Count)];
                    switch (rng.Next(4))
                    {
                        case 0: a = new CAction(b.Type, rng.Next(cards + 2) - 1, b.PayLeft, b.PayRight); break;
                        case 1: a = new CAction(b.Type, b.Card, Math.Max(0, b.PayLeft + rng.Next(5) - 2), b.PayRight); break;
                        case 2: a = new CAction(b.Type, b.Card, b.PayLeft, b.PayRight - 1 - rng.Next(2)); break;
                        default: a = new CAction((ActionType)rng.Next(CAction.TypeCount), b.Card, b.PayLeft, b.PayRight); break;
                    }
                }
                else a = new CAction((ActionType)rng.Next(CAction.TypeCount), rng.Next(cards + 2) - 1, rng.Next(6), rng.Next(6));
                if (set.Contains(a)) continue;
                if (g.Apply(a)) return $"an unlisted action was accepted: {a}";
                if (g.StateHash() != h) return $"a refused action changed the state: {a}";
            }
            return null;
        }
    }
}
