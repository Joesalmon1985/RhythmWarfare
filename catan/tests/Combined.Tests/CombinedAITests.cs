using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Outbreak.Core;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace Combined.Tests
{
    /// <summary>The combined AI's tendencies (docs/combined/AI.md): each behaviour checked in a constructed position.</summary>
    public class CombinedAITests
    {
        static readonly List<CAction> L = new();
        static List<CAction> Legal(CombinedGame g) { g.GetLegalActions(L); return L.ToList(); }

        static CombinedGame AfterSetup(int players = 4, ulong seed = 1)
        {
            var g = new CombinedGame(new CombinedConfig { Players = players, Seed = seed });
            while (g.Catan.Turn == 0) Assert.That(g.Apply(Legal(g)[0]), Is.True);
            return g;
        }

        static void ClearCubes(CombinedGame g)
        {
            for (int c = 0; c < OB.Cards.Cities; c++)
                for (int s = 0; s < OB.Strain.Count; s++) g.Outbreak.DebugSetCubes(c, s, 0);
        }

        static CAction Decide(string tendency, CombinedGame g, out string why)
        {
            var ai = CombinedPolicyFactory.Create(tendency);
            ai.Reset(g.CurrentPlayer, g.N, 5);
            return ai.Choose(new CombinedObservation(g, g.CurrentPlayer), Legal(g), out why);
        }

        [Test]
        public void The_four_tendencies_and_their_variants_are_named_policies()
        {
            foreach (var n in Tendency.Names) Assert.That(CombinedPolicyFactory.Create(n), Is.InstanceOf<CombinedHeuristic>());
            var t = ((CombinedHeuristic)CombinedPolicyFactory.Create("pragmatic/development/research:OwnDistricts=9;WithholdLastCure=true")).T;
            Assert.That(t.CatanStyle, Is.EqualTo("development"));
            Assert.That(t.OutbreakStyle, Is.EqualTo("research"));
            Assert.That(t.OwnDistricts, Is.EqualTo(9));
            Assert.That(t.WithholdLastCure, Is.True);
            Assert.Throws<System.ArgumentException>(() => CombinedPolicyFactory.Create("pragmatic/nonsense"));
            Assert.That(Tendency.Preset("altruistic").OtherDistricts, Is.GreaterThan(Tendency.Preset("self-interested").OtherDistricts));
        }

        [Test]
        public void Every_tendency_clears_an_outbreak_threat_on_its_own_district_with_a_medical_knight()
        {
            foreach (var name in Tendency.Names)
            {
                var g = AfterSetup(4, 21);
                int p = g.Catan.Player1;
                int v = Enumerable.Range(0, g.Catan.Topo.VertexCount).First(x => g.Catan.VertexOwner[x] == p);
                int d = g.Map.DistrictOfVertex[v];
                ClearCubes(g);
                g.Outbreak.DebugSetCubes(d, 1, 3);
                g.Catan.DebugGiveDevCard(p, DevCard.Knight, 0);
                var a = Decide(name, g, out string why);
                Assert.That(a, Is.EqualTo(CAction.Knight(d, 1)), name);
                Assert.That(why, Does.Contain("medical Knight"));
                Assert.That(g.Apply(a), Is.True);
            }
        }

        [Test]
        public void Altruists_spend_a_knight_on_another_players_district_and_the_self_interested_do_not()
        {
            var g0 = AfterSetup(4, 22);
            int p = g0.Catan.Player1;
            int d = -1;
            for (int v = 0; v < g0.Catan.Topo.VertexCount && d < 0; v++)
            {
                int o = g0.Catan.VertexOwner[v];
                if (o < 0 || o == p) continue;
                int dist = g0.Map.DistrictOfVertex[v];
                if (g0.Map.Vertices[dist].All(x => g0.Catan.VertexOwner[x] != p)) d = dist;
            }
            Assert.That(d, Is.GreaterThanOrEqualTo(0));
            CAction Pick(string name)
            {
                var g = AfterSetup(4, 22);
                ClearCubes(g);
                g.Outbreak.DebugSetCubes(d, 0, 1);
                g.Catan.DebugGiveDevCard(p, DevCard.Knight, 0);
                return Decide(name, g, out _);
            }
            Assert.That(Pick("altruistic"), Is.EqualTo(CAction.Knight(d, 0)));
            Assert.That(Pick("self-interested").Kind, Is.Not.EqualTo(CKind.MedicalKnight));
        }

        /// <summary>Three cures found, the turn player can find the fourth, a rival shows 8 VP.</summary>
        static CombinedGame LastCurePosition(out int p)
        {
            var g = AfterSetup(4, 23);
            p = g.Catan.Player1;
            g.Catan.DebugForceNextRoll(2, 3);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.RollDice))), Is.True);
            Assert.That(g.Apply(CAction.Catan(GameAction.Simple(CAT.ActionType.EndTurn))), Is.True);
            Assert.That(g.Stage, Is.EqualTo(CStage.Outbreak));
            ClearCubes(g);
            for (int s = 0; s < 3; s++) g.Outbreak.DebugSetCured(s);
            var net = OB.Network.World;
            var teal = Enumerable.Range(0, OB.Cards.Cities).Where(c => net.Region[c] == 3).Take(g.Outbreak.Config.CureCards).ToArray();
            g.Outbreak.DebugSetHand(p, teal);
            int hospital = Enumerable.Range(0, OB.Cards.Cities).First(c => g.Outbreak.Hospital[c]);
            g.Outbreak.DebugSetLocation(p, hospital);
            // A rival with four cities (8 public VP).
            int rival = (p + 1) % 4, placed = 0;
            for (int v = 0; v < g.Catan.Topo.VertexCount && placed < 4; v++)
            {
                if (g.Catan.VertexOwner[v] != -1 || g.Catan.Topo.VertexNeighbors[v].Any(n => g.Catan.VertexOwner[n] != -1)) continue;
                g.Catan.DebugPlaceSettlement(rival, v, city: true);
                placed++;
            }
            Assert.That(g.Catan.PublicVictoryPoints(rival), Is.GreaterThanOrEqualTo(8));
            return g;
        }

        static bool CuresDuringActions(string name)
        {
            var g = LastCurePosition(out int p);
            var ai = CombinedPolicyFactory.Create(name);
            ai.Reset(p, g.N, 5);
            int guard = 0;
            while (g.Stage == CStage.Outbreak && g.Outbreak.Phase == OB.Phase.Actions && guard++ < 20)
            {
                var a = ai.Choose(new CombinedObservation(g, g.CurrentPlayer), Legal(g), out _);
                Assert.That(g.Apply(a), Is.True);
            }
            return g.Outbreak.Cured[3];
        }

        [Test]
        public void An_opportunist_holds_back_the_last_cure_while_a_rival_is_about_to_win_and_others_cure()
        {
            Assert.That(CuresDuringActions("pragmatic"), Is.True);
            Assert.That(CuresDuringActions("altruistic"), Is.True);
            Assert.That(CuresDuringActions("opportunistic"), Is.False);
        }

        [Test]
        public void Placement_avoids_infected_districts_only_with_a_tendency()
        {
            // Same position, the best free intersection infected: the plain CATAN heuristic is unaffected, the tendency AI
            // values it lower (checked through its vertex factor via the decision it makes in setup).
            var g = new CombinedGame(new CombinedConfig { Players = 4, Seed = 24 });
            var plain = CombinedPolicyFactory.Create("balanced+containment");
            plain.Reset(g.CurrentPlayer, 4, 5);
            var first = plain.Choose(new CombinedObservation(g, g.CurrentPlayer), Legal(g), out _);
            int d = g.Map.DistrictOfVertex[first.C.Arg];
            ClearCubes(g);
            g.Outbreak.DebugSetCubes(d, 0, 3);
            plain.Reset(g.CurrentPlayer, 4, 5);
            Assert.That(plain.Choose(new CombinedObservation(g, g.CurrentPlayer), Legal(g), out _), Is.EqualTo(first), "baseline ignores disease");
            var careful = CombinedPolicyFactory.Create("self-interested");
            careful.Reset(g.CurrentPlayer, 4, 5);
            var a = careful.Choose(new CombinedObservation(g, g.CurrentPlayer), Legal(g), out _);
            Assert.That(g.Map.DistrictOfVertex[a.C.Arg], Is.Not.EqualTo(d));
        }

        [Test]
        public void Decisions_do_not_depend_on_hidden_information()
        {
            foreach (var name in Tendency.Names)
            {
                var g1 = AfterSetup(4, 25);
                var g2 = AfterSetup(4, 25);
                int p = g1.Catan.Player1, q = (p + 1) % 4;
                // Hidden: an opponent's development cards and the order of both Outbreak decks.
                g2.Catan.DebugGiveDevCard(q, DevCard.Monopoly, 0);
                g1.Catan.DebugGiveDevCard(q, DevCard.YearOfPlenty, 0);
                g2.Outbreak.PlayerDeck.Reverse();
                g2.Outbreak.InfectionDeck.Reverse();
                for (int step = 0; step < 60 && !g1.IsOver; step++)
                {
                    var a1 = Decide(name, g1, out _);
                    var a2 = Decide(name, g2, out _);
                    Assert.That(a2, Is.EqualTo(a1), $"{name} step {step}");
                    Assert.That(g1.Apply(a1), Is.True);
                    Assert.That(g2.Apply(a2), Is.True);
                    if (g1.Stage == CStage.Outbreak && g1.Outbreak.Phase != OB.Phase.Actions) break; // the draws differ from here
                }
            }
        }

        [Test]
        public void Tendency_games_run_cleanly_and_replay()
        {
            foreach (int n in new[] { 3, 5 })
            {
                var r = CombinedRunner.Create(new CombinedConfig { Players = n, Seed = 26, MaxTurns = 120 }, Tendency.Names.Take(n).Concat(new[] { "pragmatic", "random" }).Take(n));
                while (r.Step())
                    if (r.Actions.Count % 7 == 0) Assert.That(CombinedInvariants.Check(r.Game), Is.Empty);
                Assert.That(r.InvalidAttempts.Sum(), Is.EqualTo(0));
                var rep = CombinedReplay.From(r);
                Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()));
            }
        }
    }
}
