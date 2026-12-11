using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Trio;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio.Tests
{
    /// <summary>Small helpers that drive a match with simple, predictable choices.</summary>
    public static class TestUtil
    {
        static readonly List<TAction> L = new();

        /// <summary>CATAN + Outbreak settings under which disease cannot end a match early (tests of long play).</summary>
        public const string Endurance = "OutbreakSet=OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=1";

        public static List<TAction> Legal(TrioGame g) { g.GetLegalActions(L); return L.ToList(); }

        /// <summary>A match with CATAN setup finished (first legal placement each time); first primary player to act.</summary>
        public static TrioGame AfterSetup(int players = 4, ulong seed = 1, TrioConfig cfg = null)
        {
            cfg ??= new TrioConfig();
            cfg.Players = players; cfg.Seed = seed;
            var g = new TrioGame(cfg);
            while (g.Catan.Turn == 0) Assert.That(g.Apply(Legal(g)[0]), Is.True);
            return g;
        }

        public static TAction CatanAct(CAT.ActionType t) => TAction.Combined(CAction.Catan(GameAction.Simple(t)));

        /// <summary>One simple decision: in CATAN roll (no 7s) then end the turn; in Outbreak pass or discard; in Cradle the
        /// given chooser (default: the first legal action); a science cure on the lowest uncured strain; the first allocation.</summary>
        public static void StepSimple(TrioGame g, System.Func<TrioGame, List<TAction>, TAction> cradle = null)
        {
            var legal = Legal(g);
            Assert.That(legal.Count, Is.GreaterThan(0), $"no legal action in stage {g.Stage}");
            TAction a = legal[0];
            switch (g.Stage)
            {
                case TStage.Combined:
                    if (g.Combined.Stage == CStage.Catan)
                    {
                        var roll = CatanAct(CAT.ActionType.RollDice);
                        var end = CatanAct(CAT.ActionType.EndTurn);
                        if (legal.Contains(roll)) { g.Catan.DebugForceNextRoll(2, 3); a = roll; }
                        else if (legal.Contains(end)) a = end;
                        else if (legal.Any(x => x.C.Kind == CKind.Catan && x.C.C.Type == CAT.ActionType.RejectTrade))
                            a = legal.First(x => x.C.Kind == CKind.Catan && x.C.C.Type == CAT.ActionType.RejectTrade);
                    }
                    else
                    {
                        var pass = legal.FirstOrDefault(x => x.C.Kind == CKind.Outbreak && x.C.O.Type == OB.ActionType.Pass);
                        var disc = legal.FirstOrDefault(x => x.C.Kind == CKind.Outbreak && x.C.O.Type == OB.ActionType.Discard);
                        if (legal.Contains(pass) && pass.Kind == TKind.Combined && pass.C.Kind == CKind.Outbreak) a = pass;
                        else if (legal.Contains(disc) && disc.Kind == TKind.Combined && disc.C.Kind == CKind.Outbreak) a = disc;
                    }
                    break;
                case TStage.Cradle:
                    if (cradle != null) a = cradle(g, legal);
                    break;
            }
            Assert.That(g.Apply(a), Is.True, $"{a} refused in stage {g.Stage}");
        }

        /// <summary>Steps until the stage changes from <paramref name="from"/> (or the match ends).</summary>
        public static void RunWhile(TrioGame g, TStage from, int guard = 5000)
        {
            while (!g.IsOver && g.Stage == from && guard-- > 0) StepSimple(g);
        }

        /// <summary>Steps until the next primary turn has started (back in CATAN, before its first action).</summary>
        public static void FinishPrimaryTurn(TrioGame g, System.Func<TrioGame, List<TAction>, TAction> cradle = null)
        {
            int turn = g.Catan.Turn, guard = 20000;
            while (!g.IsOver && guard-- > 0)
            {
                if (g.Catan.Turn != turn && (g.Stage == TStage.Combined || g.Stage == TStage.Industry)) return;
                StepSimple(g, cradle);
            }
        }

        /// <summary>Prefers building a card (the first Build action), else the first legal action.</summary>
        public static TAction BuildFirst(TrioGame g, List<TAction> legal) =>
            legal.FirstOrDefault(x => x.D.Type == CR.ActionType.Build) is var b && legal.Contains(b) && b.Kind == TKind.Cradle ? b : legal[0];

        /// <summary>Gives a player four cities and two VP cards (10 points), as the combined tests do.</summary>
        public static void GiveTenPoints(TrioGame g, int p)
        {
            g.Catan.DebugClearBoard();
            var taken = new HashSet<int>();
            int placed = 0;
            for (int v = 0; v < g.Catan.Topo.VertexCount && placed < 4; v++)
            {
                if (taken.Contains(v) || g.Catan.Topo.VertexNeighbors[v].Any(taken.Contains)) continue;
                g.Catan.DebugPlaceSettlement(p, v, city: true); taken.Add(v); placed++;
                g.Outbreak.AddCityHospital(g.Combined.Map.District(v));   // debug placement skips the combined sync
            }
            g.Catan.DebugGiveDevCard(p, DevCard.VictoryPoint, 0);
            g.Catan.DebugGiveDevCard(p, DevCard.VictoryPoint, 0);
        }

        /// <summary>The invariants without Cradle's card-conservation check (tests that put cards straight into a city).</summary>
        public static string ChecksExceptCradleCards(TrioGame g) => System.Text.RegularExpressions.Regex.Replace(TrioInvariants.Check(g), "Cradle: card [^;]*; ", "");

        /// <summary>Always sells the first card (so drafting adds nothing to any city).</summary>
        public static TAction SellFirst(TrioGame g, List<TAction> legal) =>
            legal.Where(x => x.Kind == TKind.Cradle && (x.D.Type == CR.ActionType.Sell || x.D.Type == CR.ActionType.Skip)).DefaultIfEmpty(legal[0]).First();

        public static CR.CardDef Card(TrioGame g, string name) => g.Cradle.Cat.Cards.First(c => c.Name == name);

        /// <summary>Plays one whole match with the runner; checks the invariants after every action.</summary>
        public static TrioRunner PlayChecked(TrioConfig cfg, string[] seats)
        {
            var r = TrioRunner.Create(cfg, seats);
            while (!r.Game.IsOver)
            {
                r.Step();
                string fail = TrioInvariants.Check(r.Game);
                Assert.That(fail, Is.Empty, $"after action {r.Actions.Count} ({r.LastAction})");
            }
            return r;
        }
    }
}
