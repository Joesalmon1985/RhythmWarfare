using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Trio;
using static Trio.Tests.TestUtil;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio.Tests
{
    /// <summary>M8: the three-game turn sequence, hidden drafting, eras, scoring, victory/defeat, replays, and the
    /// existing modes unchanged.</summary>
    public class TrioEngineTests
    {
        static readonly string[] Plain4 = { "plain:pragmatic|balanced", "plain:altruistic|scientific", "plain:self-interested|industrial", "plain:opportunistic|civilian" };

        [Test]
        public void A_primary_turn_is_catan_then_outbreak_then_one_drafting_round_for_every_seat()
        {
            var g = AfterSetup(4, 3, new TrioConfig { CradleLeaders = false });   // base Cradle rules (leaders: next test)
            for (int t = 0; t < 4; t++)
            {
                int p = g.Catan.Player1, turn = g.Catan.Turn;
                Assert.That(g.Stage, Is.EqualTo(TStage.Combined));
                Assert.That(g.Combined.Stage, Is.EqualTo(CStage.Catan));
                Assert.That(g.Catan.Phase, Is.EqualTo(CAT.Phase.PreRoll), "industry happens before the roll, so CATAN has not started");
                RunWhile(g, TStage.Combined);
                // Back from the Outbreak turn of the same player: the CATAN turn already passed on, Cradle drafts now.
                Assert.That(g.Stage, Is.EqualTo(TStage.Cradle));
                Assert.That(g.DraftPrimary, Is.EqualTo(p));
                Assert.That(g.PrimaryTurns, Is.EqualTo(t + 1));
                Assert.That(g.Outbreak.Turn, Is.EqualTo(t + 2), "exactly one Outbreak turn per primary turn");
                int era = g.Cradle.Era, round = g.Cradle.Round;
                var chooser = new List<int>();
                while (g.Stage == TStage.Cradle) { chooser.Add(g.CurrentPlayer); StepSimple(g); }
                Assert.That(chooser.OrderBy(x => x), Is.EqualTo(Enumerable.Range(0, 4)), "each seat chooses once per round");
                Assert.That((g.Cradle.Era - 1) * 7 + g.Cradle.Round, Is.EqualTo((era - 1) * 7 + round + 1), "one round");
                RunWhile(g, TStage.Cure);
                Assert.That(g.Stage, Is.EqualTo(TStage.Combined));
                Assert.That(g.Catan.Turn, Is.EqualTo(turn + 1));
                Assert.That(g.Catan.Player1, Is.EqualTo((p + 1) % 4));
                Assert.That(TrioInvariants.Check(g), Is.Empty);
            }
        }

        [Test]
        public void With_leaders_the_first_drafting_phase_holds_the_leader_draft_the_leader_round_and_round_one()
        {
            var g = AfterSetup(4, 3);
            Assert.That(g.Cradle.Config.Leaders, Is.True, "Cradle's leaders module is on by default in the match");
            RunWhile(g, TStage.Combined);
            Assert.That(g.Stage, Is.EqualTo(TStage.Cradle));
            Assert.That(g.Cradle.Phase, Is.EqualTo(CR.Phase.LeaderDraft));
            var phases = new List<CR.Phase>();
            while (g.Stage == TStage.Cradle) { phases.Add(g.Cradle.Phase); StepSimple(g); }
            Assert.That(phases.Count(x => x == CR.Phase.LeaderDraft), Is.EqualTo(3 * 4), "three draft picks per seat (the fourth is automatic)");
            Assert.That(phases.Count(x => x == CR.Phase.LeaderPlay), Is.EqualTo(4), "one leader play per seat");
            Assert.That(phases.Count(x => x == CR.Phase.Choose), Is.EqualTo(4), "and round 1");
            Assert.That(g.Cradle.Era, Is.EqualTo(1)); Assert.That(g.Cradle.Round, Is.EqualTo(2));
            Assert.That(g.DraftRoundsPlayed, Is.EqualTo(1), "all of it is one drafting phase of the match");
            Assert.That(TrioInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void With_five_players_the_paired_phase_stays_inside_the_catan_turn_and_drafting_follows_the_outbreak_turn()
        {
            var g = AfterSetup(5, 4);
            int p = g.Catan.Player1;
            bool sawPaired = false;
            while (g.Stage == TStage.Combined)
            {
                if (g.Catan.InPairedPhase && g.Combined.Stage == CStage.Catan) { sawPaired = true; Assert.That(g.Catan.CurrentPlayer, Is.EqualTo(g.Catan.Player2)); }
                StepSimple(g);
            }
            Assert.That(sawPaired, Is.True);
            Assert.That(g.Stage, Is.EqualTo(TStage.Cradle));
            Assert.That(g.DraftPrimary, Is.EqualTo(p));
        }

        [Test]
        public void Draft_frequency_and_rounds_per_phase_are_settings()
        {
            var g = AfterSetup(3, 5, new TrioConfig { DraftEvery = 2 });
            FinishPrimaryTurn(g);
            Assert.That(g.DraftRoundsPlayed, Is.EqualTo(0), "no drafting after the first primary turn");
            FinishPrimaryTurn(g);
            Assert.That(g.DraftRoundsPlayed, Is.EqualTo(1));
            var h = AfterSetup(3, 5, new TrioConfig { DraftRounds = 2 });
            FinishPrimaryTurn(h);
            Assert.That(h.DraftRoundsPlayed, Is.EqualTo(2));
            Assert.That(h.Cradle.Round, Is.EqualTo(3));
        }

        [Test]
        public void Drafting_choices_stay_hidden_until_every_seat_has_chosen()
        {
            var a = AfterSetup(4, 7, new TrioConfig { CradleLeaders = false });
            RunWhile(a, TStage.Combined);
            var b = AfterSetup(4, 7, new TrioConfig { CradleLeaders = false });
            RunWhile(b, TStage.Combined);
            Assert.That(a.StateHash(), Is.EqualTo(b.StateHash()));
            int first = a.CurrentPlayer;
            var la = Legal(a);
            var sells = la.Where(x => x.D.Type == CR.ActionType.Sell).ToList();
            Assert.That(sells.Count, Is.GreaterThanOrEqualTo(2));
            // The first chooser commits two different cards in the two copies.
            Assert.That(a.Apply(sells[0]), Is.True);
            Assert.That(b.Apply(sells[1]), Is.True);
            Assert.That(a.StateHash(), Is.Not.EqualTo(b.StateHash()), "the committed choice is part of the state");
            int next = a.CurrentPlayer;
            Assert.That(next, Is.Not.EqualTo(first));
            var oa = new TrioObservation(a, next); var ob = new TrioObservation(b, next);
            Assert.That(Describe(oa), Is.EqualTo(Describe(ob)), "the next chooser sees nothing of the committed choice");
            Assert.That(oa.Cradle.Chosen[first], Is.True, "only that the seat has chosen");
            Assert.That(oa.Cradle.Hand, Is.EqualTo(ob.Cradle.Hand));
            Assert.That(Legal(a), Is.EqualTo(Legal(b)), "the same choices are open");
        }

        static string Describe(TrioObservation o)
        {
            var c = o.Cradle;
            return string.Join(";", c.Cities.Select(x => string.Join(",", x.Built) + "/" + x.Coins + "/" + x.Shields))
                   + "|" + string.Join(",", c.Hand) + "|" + string.Join(",", c.HandCounts) + "|" + string.Join(",", c.Chosen) + "|" + c.DiscardCount
                   + "|" + string.Join(",", o.Combined.Catan.Hand.SelectMany(h => h)) + "|" + o.Stage;
        }

        [Test]
        public void Eras_change_after_six_rounds_conflicts_are_resolved_and_cradle_is_scored_after_era_three()
        {
            var g = AfterSetup(3, 11, new TrioConfig { CombinedSet = "OutbreakSet=OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=0" });
            var erasSeen = new List<int>();
            int guard = 0;
            while (!g.Cradle.IsOver && !g.IsOver && guard++ < 200)
            {
                if (!erasSeen.Contains(g.Cradle.Era)) erasSeen.Add(g.Cradle.Era);
                FinishPrimaryTurn(g, BuildFirst);
            }
            Assert.That(g.Cradle.IsOver, Is.True, g.ResultText);
            Assert.That(erasSeen, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(g.DraftRoundsPlayed, Is.InRange(18, 21), "18 rounds plus any last-card rounds");
            Assert.That(g.Cradle.Log.Count(e => e.Type == CR.CEventType.EraEnded), Is.EqualTo(3));
            Assert.That(g.Cradle.Log.Count(e => e.Type == CR.CEventType.Conflict), Is.EqualTo(3 * 3 * 2), "each seat against both neighbours, every era");
            Assert.That(g.CradleWinners.Length, Is.GreaterThan(0));
            var sheet = g.CradleScore(g.CradleWinners[0]);
            Assert.That(sheet.Total, Is.EqualTo(g.Cradle.Final[g.CradleWinners[0]].Total));
            Assert.That(g.Log.Count(e => e.Type == TEventType.CradleFinished), Is.EqualTo(1));
            Assert.That(g.CradleFinishedTurn, Is.GreaterThan(0));
            // Drafting stops; play goes on in CATAN + Outbreak.
            int rounds = g.DraftRoundsPlayed;
            for (int i = 0; i < 3 && !g.IsOver; i++) FinishPrimaryTurn(g);
            Assert.That(g.DraftRoundsPlayed, Is.EqualTo(rounds));
            Assert.That(g.Stage, Is.Not.EqualTo(TStage.Cradle));
            Assert.That(TrioInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void Ten_points_and_every_cure_do_not_win_until_all_three_cradle_eras_are_complete()
        {
            foreach (bool require in new[] { true, false })
            {
                var g = AfterSetup(4, 13, new TrioConfig { RequireEras = require });
                int p = g.Catan.Player1;
                for (int s = 0; s < OB.Strain.Count; s++) g.Outbreak.DebugSetCured(s);
                GiveTenPoints(g, p);
                g.Catan.DebugForceNextRoll(2, 3);
                Assert.That(g.Apply(CatanAct(CAT.ActionType.RollDice)), Is.True);
                Assert.That(g.Catan.TotalVictoryPoints(p), Is.GreaterThanOrEqualTo(10));
                if (require)
                {
                    Assert.That(g.IsOver, Is.False, "Cradle eras are not complete");
                    Assert.That(g.Apply(CatanAct(CAT.ActionType.EndTurn)), Is.True);
                    Assert.That(g.IsOver, Is.False);
                }
                else
                {
                    Assert.That(g.IsOver, Is.True);
                    Assert.That(g.Winner, Is.EqualTo(p));
                }
            }
        }

        [Test]
        public void An_outbreak_defeat_is_a_defeat_for_everyone()
        {
            var r = PlayChecked(new TrioConfig { Players = 4, Seed = 17, CombinedSet = "OutbreakSet=OutbreakLimit=1" }, Plain4);
            Assert.That(r.Game.CollectiveDefeat, Is.True);
            Assert.That(r.Game.Winner, Is.EqualTo(-1));
            Assert.That(r.Game.ResultText, Does.StartWith("everyone loses"));
        }

        [Test]
        public void Whole_matches_keep_every_invariant_and_winners_meet_all_three_conditions()
        {
            int winners = 0;
            for (int n = 3; n <= 6; n++)
            {
                var seats = Enumerable.Range(0, n).Select(p => p % 2 == 0 ? "random" : Plain4[p % 4]).ToArray();
                // Endurance Outbreak settings so matches can run on to the three-game victory.
                var cfg = new TrioConfig { Players = n, Seed = (ulong)(40 + n), CombinedSet = "OutbreakSet=OutbreakLimit=200,CubesPerStrain=150,DrawsPerTurn=1" };
                var r = PlayChecked(cfg, Plain4.Take(n).Concat(Plain4).Take(n).ToArray());
                var g = r.Game;
                if (g.Winner >= 0)
                {
                    winners++;
                    Assert.That(g.Cradle.IsOver, Is.True);
                    Assert.That(g.Outbreak.AllCured, Is.True);
                    Assert.That(g.Catan.TotalVictoryPoints(g.Winner), Is.GreaterThanOrEqualTo(10));
                }
                var rr = PlayChecked(new TrioConfig { Players = n, Seed = (ulong)(50 + n) }, seats);
                Assert.That(rr.Game.IsOver, Is.True);
            }
            Assert.That(winners, Is.GreaterThan(0), "some endurance match reaches the three-game victory");
        }

        [Test]
        public void Replays_rebuild_the_exact_state_and_sessions_match_the_runner()
        {
            var cfg = new TrioConfig { Players = 4, Seed = 23 };
            var r = TrioRunner.Create(cfg, Plain4);
            r.RunToEnd();
            var text = TrioReplay.From(r).ToText();
            var rep = TrioReplay.Parse(text);
            Assert.That(rep.Config.ToString(), Is.EqualTo(r.Game.Config.ToString()));
            Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()));
            var s = new TrioSession(cfg, Plain4);
            while (s.Step()) { }
            Assert.That(s.Game.StateHash(), Is.EqualTo(r.Game.StateHash()));
            Assert.That(s.Actions.Count, Is.EqualTo(r.Actions.Count));
            Assert.That(s.Feed.Any(f => f.StartsWith("CATAN: ")) && s.Feed.Any(f => f.StartsWith("Outbreak: ")) && s.Feed.Any(f => f.StartsWith("Cradle: ")), Is.True);
            // Rewind and replay stepping.
            int n = s.Actions.Count;
            s.Rewind(n / 2);
            Assert.That(s.Actions.Count, Is.EqualTo(n / 2));
            Assert.That(s.Game.StateHash(), Is.EqualTo(rep.Rebuild(n / 2).StateHash()));
            var play = TrioSession.FromReplay(rep);
            while (play.Step()) { }
            Assert.That(play.Game.StateHash(), Is.EqualTo(r.Game.StateHash()));
        }

        [Test]
        public void Rejected_actions_change_nothing()
        {
            var g = AfterSetup(4, 29);
            var rng = new Rng(5);
            for (int i = 0; i < 400 && !g.IsOver; i++)
            {
                Assert.That(TrioInvariants.ProbeIllegal(g, rng, 4), Is.Null);
                StepSimple(g);
            }
        }

        [Test]
        public void The_same_seed_gives_the_same_match()
        {
            string a = TrioSession.DeterminismReport(1, 99), b = TrioSession.DeterminismReport(1, 99);
            Assert.That(a, Is.EqualTo(b));
            Assert.That(a.Split('\n').Length, Is.EqualTo(6));
        }

        [Test]
        public void Existing_modes_keep_their_hash_lists()
        {
            // First game per player count of the reports made before Trio existed (combined-hashes / cradle-hashes, seed 20261210).
            var combined = CombinedSession.DeterminismReport(1, 20261210).Split('\n').Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',').Last()).ToArray();
            Assert.That(combined, Is.EqualTo(new[] { "b1e861f019c3337b", "04faea2a63a7f70a", "26860d36165023d2", "7581b5f6331d1a2e" }));
            var cradle = Cradle.Runner.CradleLab.DeterminismReport(1, 20261210, null, "Leaders=false").Split('\n').Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',').Last()).ToArray();
            Assert.That(cradle, Is.EqualTo(new[] { "4bdb368f51fc1d7f", "8e2978efc42bab37", "5a14d8a99800fd44", "11d30110d216dc0c", "5abb5494dff599a7", "d424edbf1caf5b82" }));
        }

        [Test]
        public void Command_line_settings_keep_leaders_on_and_only_old_saved_replays_turn_them_off()
        {
            Assert.That(TrioConfig.Parse("").CradleLeaders, Is.True);
            Assert.That(TrioConfig.Parse("DraftEvery=2").CradleLeaders, Is.True);
            Assert.That(TrioConfig.Parse("CradleLeaders=False").CradleLeaders, Is.False);
            Assert.That(TrioConfig.ParseSaved("Players=4 Seed=1").CradleLeaders, Is.False);
            Assert.That(TrioConfig.ParseSaved(new TrioConfig { Players = 4 }.ToString()).CradleLeaders, Is.True);
        }

        [Test]
        public void Match_rules_version_4_is_the_default_and_older_saved_matches_keep_version_1()
        {
            Assert.That(TrioConfig.Parse("").MatchRules, Is.EqualTo(4));
            Assert.That(TrioConfig.ParseSaved("Players=4 Seed=1 CradleLeaders=True CatanGames=3").MatchRules, Is.EqualTo(1));
            Assert.That(TrioConfig.ParseSaved(new TrioConfig { Players = 4 }.WithMatchRules(3).ToString()).MatchRules, Is.EqualTo(4));
            Assert.That(TrioConfig.ParseSaved(new TrioConfig { Players = 4, MatchRules = 2 }.WithMatchRules(3).ToString()).MatchRules, Is.EqualTo(2));
            // version 1 is the first calibration, unchanged
            Assert.That(TrioConfig.MatchCombinedDefaults(4, 1), Is.EqualTo("OutbreakEvery=6;CureCards=5;SpreadAfterCures=false;Surges=6;OutbreakSet=HandLimit=6"));
            Assert.That(TrioConfig.MatchCombinedDefaults(6, 1), Is.EqualTo("OutbreakEvery=6;CureCards=5;SpreadAfterCures=false;Surges=8;OutbreakSet=ActionsPerTurn=5"));
            // the version reaches the CATAN + Outbreak settings
            var v1 = new TrioConfig { Players = 4, MatchRules = 1 }.WithMatchRules(3).ToCombined();
            var v2 = new TrioConfig { Players = 4, MatchRules = 2 }.WithMatchRules(3).ToCombined();
            var v3 = new TrioConfig { Players = 4, MatchRules = 3 }.WithMatchRules(3).ToCombined();
            Assert.That(v1.Surges, Is.EqualTo(6));
            Assert.That(v2.Surges, Is.EqualTo(7));
            Assert.That(v2.OutbreakSet, Is.EqualTo("HandLimit=5"));
            Assert.That(v2.OutbreakBlocksHexes, Is.False);
            Assert.That(new TrioConfig { Players = 6, MatchRules = 2 }.WithMatchRules(3).ToCombined().OutbreakSet, Is.EqualTo("OutbreakLimit=9"));
            Assert.That(v3.Surges, Is.EqualTo(7));
            Assert.That(v3.OutbreakBlocksHexes, Is.True);
            Assert.That(v3.OutbreakSet, Is.EqualTo("SpreadTrack=3/3/3/4/4/5/5,HandLimit=6"));
            Assert.That(new TrioConfig { Players = 6, MatchRules = 3 }.WithMatchRules(3).ToCombined().OutbreakSet, Is.EqualTo("SpreadTrack=3/3/3/4/4/5/5"));
        }

        [Test]
        public void Settings_round_trip_through_text()
        {
            var c = new TrioConfig { Players = 5, Seed = 77, IndustryBase = 0.6, DraftEvery = 2, RequireEras = false, IndustryCommerce = true,
                                     CombinedSet = "CuresToWin=3;Surges=5", CradleSet = "StartCoins=3" };
            var d = TrioConfig.Parse(c.ToString());
            Assert.That(d.ToString(), Is.EqualTo(c.ToString()));
            var g = new TrioGame(d);
            Assert.That(g.Combined.Config.CuresToWin, Is.EqualTo(3));
            Assert.That(g.Combined.Config.EffectiveSurges, Is.EqualTo(5));
            Assert.That(g.Cradle.Config.StartCoins, Is.EqualTo(3));
            Assert.That(g.Cradle.N, Is.EqualTo(5));
            Assert.That(() => new TrioGame(new TrioConfig { Players = 2 }), Throws.ArgumentException);
            Assert.That(() => new TrioGame(new TrioConfig { Players = 7 }), Throws.ArgumentException);
        }
    }
}
