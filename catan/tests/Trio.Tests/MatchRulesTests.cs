using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using Trio;
using CAT = Catan.Core;

namespace Trio.Tests
{
    /// <summary>The match rules (docs/match/DECISIONS.md): up to three CATAN games per match, each new one starting from
    /// the two spots that gathered most, the last running on; most CATAN wins takes the match; a defeat loses it for all.</summary>
    public class MatchRulesTests
    {
        static readonly string[] Seats = { "pragmatic", "altruistic", "self-interested", "opportunistic", "pragmatic", "altruistic" };

        /// <summary>Long matches: disease cannot end them early and Cradle drafts every third primary turn, so several
        /// CATAN games fit in.</summary>
        static TrioConfig LongMatch(int players, ulong seed) =>
            new TrioConfig { Players = players, Seed = seed, DraftEvery = 3, CombinedSet = TestUtil.Endurance }.WithMatchRules();

        sealed class Restart
        {
            public Game Before, After;
            public int[][] Expected;
            public int Primary;
        }

        /// <summary>Plays a match, checking every CATAN restart as it happens.</summary>
        static (TrioRunner r, List<Restart> restarts) Play(TrioConfig cfg)
        {
            var r = TrioRunner.Create(cfg, Seats.Take(cfg.Players).ToArray());
            var g = r.Game;
            var restarts = new List<Restart>();
            int[][] expected = null;
            while (!g.IsOver)
            {
                var before = g.Catan;
                int started = g.CatanGamesStarted, primary = before.Player1;
                if (Enumerable.Range(0, g.N).Any(p => before.TotalVictoryPoints(p) >= 8))
                    expected = Enumerable.Range(0, g.N).Select(g.BestSpots).ToArray();
                int outbreakTurn = g.Outbreak.Turn, era = g.Cradle.Era, cured = g.Outbreak.CuredCount;
                var outbreak = g.Outbreak;
                r.Step();
                string fail = TrioInvariants.Check(g);
                Assert.That(fail, Is.Empty, $"after action {r.Actions.Count} ({r.LastAction})");
                if (g.CatanGamesStarted == started) continue;
                Assert.That(g.CatanGamesStarted, Is.EqualTo(started + 1));
                Assert.That(before.Winner, Is.GreaterThanOrEqualTo(0), "a new CATAN game follows a CATAN win");
                Assert.That(g.Outbreak, Is.SameAs(outbreak), "the Outbreak game goes on");
                Assert.That(g.Outbreak.Turn, Is.EqualTo(outbreakTurn));
                Assert.That(g.Outbreak.CuredCount, Is.EqualTo(cured));
                Assert.That(g.Cradle.Era, Is.EqualTo(era), "Cradle goes on");
                var restart = new Restart { Before = before, After = g.Catan, Expected = expected, Primary = primary };
                CheckFreshStart(restart, g);     // at once, before the new game moves on
                restarts.Add(restart);
            }
            return (r, restarts);
        }

        static void CheckFreshStart(Restart s, TrioGame g)
        {
            var c = s.After; var old = s.Before;
            int n = c.N;
            Assert.That(c.Board.HexTerrain, Is.EqualTo(old.Board.HexTerrain), "same board");
            Assert.That(c.Board.HexNumber, Is.EqualTo(old.Board.HexNumber), "same numbers");
            Assert.That(c.RobberHex, Is.EqualTo(c.Board.InitialRobberHex), "robber back on the desert");
            Assert.That(c.Turn, Is.EqualTo(1));
            Assert.That(c.FirstPlayer, Is.EqualTo((s.Primary + 1) % n), "the next player opens the new game");
            Assert.That(c.LongestRoadHolder, Is.EqualTo(-1)); Assert.That(c.LargestArmyHolder, Is.EqualTo(-1));
            Assert.That(c.DevDeckRemaining, Is.EqualTo(c.DevCardTotals.Sum()), "full development deck");
            for (int e = 0; e < c.Topo.EdgeCount; e++) Assert.That(c.EdgeOwner[e], Is.EqualTo(-1), "all roads removed");
            Assert.That(g.Outbreak.CityHospital.Any(x => x), Is.False, "city hospitals left with the cities");
            Assert.That(g.Outbreak.Hospital.Any(x => x), Is.True, "a hospital remains");
            for (int p = 0; p < n; p++)
            {
                var own = Enumerable.Range(0, c.Topo.VertexCount).Where(v => c.VertexOwner[v] == p).ToArray();
                Assert.That(own.Length, Is.EqualTo(2), $"P{p + 1} has two settlements");
                Assert.That(own.Any(v => c.VertexCity[v]), Is.False, "no cities");
                foreach (int v in own) Assert.That(old.VertexOwner[v], Is.EqualTo(p), "on the player's own spots from the last game");
                Assert.That(own, Is.EquivalentTo(s.Expected[p]), "the two spots that gathered most");
                Assert.That(c.DevHand[p], Is.Empty); Assert.That(c.DevPlayed[p].Sum(), Is.Zero);
                Assert.That(c.RoadsLeft[p], Is.EqualTo(Game.RoadPieces)); Assert.That(c.SettlementsLeft[p], Is.EqualTo(Game.SettlementPieces - 2));
                // Starting goods: one per producing hex at the second spot, as in setup.
                var hand = new int[Res.Count];
                foreach (int h in c.Topo.VertexHexes[s.Expected[p][1]]) { int r = Res.Produces(c.Board.HexTerrain[h]); if (r >= 0) hand[r]++; }
                var got = new int[Res.Count];
                foreach (var e in c.Log) if (e.Type == EventType.StartingResources && e.Player == p) got[e.A] += e.B;
                Assert.That(got, Is.EqualTo(hand), $"P{p + 1} starting goods");
                // Industry (with the Outbreak cadence the first player's industry may already have run) only adds cards.
                for (int r = 0; r < Res.Count; r++) Assert.That(c.Hand[p][r], Is.GreaterThanOrEqualTo(p == c.Player1 ? 0 : hand[r]));
            }
        }

        [Test]
        public void A_CATAN_win_starts_a_fresh_game_from_the_two_best_spots_and_the_third_runs_on()
        {
            int threeGames = 0, restarts = 0;
            for (ulong seed = 1; seed <= 40 && threeGames < 3; seed++)
            {
                var cfg = LongMatch(3 + (int)(seed % 4), seed);
                var (r, list) = Play(cfg);
                var g = r.Game;
                restarts += list.Count;
                Assert.That(g.CatanGamesStarted, Is.LessThanOrEqualTo(3));
                if (g.CatanGamesStarted == 3) threeGames++;
                if (g.CollectiveDefeat || g.Truncated) continue;
                // The match ended with every disease cured and Cradle over; the CATAN game in progress was scored by points.
                Assert.That(g.Outbreak.CuredCount, Is.GreaterThanOrEqualTo(g.Combined.Config.CuresToWin));
                Assert.That(g.Cradle.IsOver, Is.True);
                Assert.That(g.CatanGameWinners.Count, Is.EqualTo(g.CatanGamesStarted));
                int most = g.CatanWins.Max();
                Assert.That(g.CatanWins[g.Winner], Is.EqualTo(most), "most CATAN wins takes the match");
                int topCradle = Enumerable.Range(0, g.N).Where(p => g.CatanWins[p] == most).Max(p => g.CradleScore(p).Total);
                Assert.That(g.CradleScore(g.Winner).Total, Is.EqualTo(topCradle), "a tie on CATAN wins goes to the Cradle score");
                var rebuilt = TrioReplay.Parse(TrioReplay.From(r).ToText()).Rebuild();
                Assert.That(rebuilt.StateHash(), Is.EqualTo(g.StateHash()), "replay");
                Assert.That(rebuilt.CatanGamesStarted, Is.EqualTo(g.CatanGamesStarted));
            }
            Assert.That(threeGames, Is.GreaterThanOrEqualTo(1), "some match reached its third CATAN game");
            Assert.That(restarts, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void The_last_CATAN_game_cannot_be_won_by_points_and_a_two_game_cap_works()
        {
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var cfg = LongMatch(4, seed).WithMatchRules(2);
                var r = TrioRunner.Create(cfg, Seats.Take(4).ToArray());
                var g = r.Game;
                while (!g.IsOver)
                {
                    r.Step();
                    if (g.CatanGamesStarted == 2 && !g.IsOver) Assert.That(g.Combined.Winner, Is.EqualTo(-1), "the last game runs on");
                }
                Assert.That(g.CatanGamesStarted, Is.LessThanOrEqualTo(2));
                Assert.That(TrioInvariants.Check(g), Is.Empty);
            }
        }

        [Test]
        public void A_collective_defeat_loses_the_match_for_everyone_even_after_CATAN_wins()
        {
            int defeats = 0;
            for (ulong seed = 100; seed < 220 && defeats < 5; seed++)
            {
                var cfg = new TrioConfig { Players = 3 + (int)(seed % 4), Seed = seed, DraftEvery = 2 }.WithMatchRules();
                var r = TrioRunner.Create(cfg, Seats.Take(cfg.Players).ToArray());
                r.RunToEnd();
                var g = r.Game;
                if (!g.CollectiveDefeat) continue;
                defeats++;
                Assert.That(g.Winner, Is.EqualTo(-1), "nobody wins a lost match");
                Assert.That(g.Outbreak.Defeat, Is.Not.EqualTo(Outbreak.Core.Defeat.None));
            }
            Assert.That(defeats, Is.GreaterThan(0));
        }

        [Test]
        public void The_match_settings_apply_by_player_count_and_given_settings_override_them()
        {
            for (int n = 3; n <= 6; n++)
            {
                var g = new TrioGame(new TrioConfig { Players = n, Seed = 9, MatchRules = 2 }.WithMatchRules());
                var cc = g.Combined.Config; var oc = g.Outbreak.Config;
                Assert.That(g.Config.DraftEvery, Is.EqualTo(TrioConfig.MatchDraftEvery));
                Assert.That(cc.OutbreakEvery, Is.EqualTo(6)); Assert.That(cc.CureCards, Is.EqualTo(5)); Assert.That(cc.SpreadAfterCures, Is.False);
                // match rules version 2 (calibrated with leaders on)
                Assert.That(cc.EffectiveSurges, Is.EqualTo(n <= 5 ? 7 : 8));
                Assert.That(oc.ActionsPerTurn, Is.EqualTo(4));
                Assert.That(oc.HandLimit, Is.EqualTo(n == 3 ? 6 : n == 4 ? 5 : 7));
                Assert.That(oc.OutbreakLimit, Is.EqualTo(n == 6 ? 9 : 8));
                // version 1 (the first calibration, leaders off; older saved matches)
                var g1 = new TrioGame(new TrioConfig { Players = n, Seed = 9, MatchRules = 1 }.WithMatchRules());
                Assert.That(g1.Combined.Config.EffectiveSurges, Is.EqualTo(n <= 4 ? 6 : 8));
                Assert.That(g1.Outbreak.Config.ActionsPerTurn, Is.EqualTo(n <= 4 ? 4 : 5));
                Assert.That(g1.Outbreak.Config.HandLimit, Is.EqualTo(n <= 4 ? 6 : 7));
                // version 3: faster infection track, 7 surges, hand limit 6 at 3-4 players, outbreak hexes
                var g3 = new TrioGame(new TrioConfig { Players = n, Seed = 9, MatchRules = 3 }.WithMatchRules());
                Assert.That(g3.Combined.Config.EffectiveSurges, Is.EqualTo(7));
                Assert.That(g3.Outbreak.Config.SpreadTrack, Is.EqualTo(new[] { 3, 3, 3, 4, 4, 5, 5 }));
                Assert.That(g3.Outbreak.Config.HandLimit, Is.EqualTo(n <= 4 ? 6 : 7));
                Assert.That(g3.Combined.Config.OutbreakBlocksHexes, Is.True);
                Assert.That(g3.ShieldActions, Is.True);
                Assert.That(g.ShieldActions, Is.False);
            }
            var o = new TrioGame(new TrioConfig { Players = 4, Seed = 9, MatchRules = 2, DraftEvery = 2, CombinedSet = "CureCards=4;OutbreakSet=OutbreakLimit=200" }.WithMatchRules());
            Assert.That(o.Config.DraftEvery, Is.EqualTo(2));
            Assert.That(o.Combined.Config.CureCards, Is.EqualTo(4));
            Assert.That(o.Outbreak.Config.OutbreakLimit, Is.EqualTo(200)); Assert.That(o.Outbreak.Config.HandLimit, Is.EqualTo(5), "Outbreak settings add up");
            var plain = new TrioGame(new TrioConfig { Players = 4, Seed = 9 });
            Assert.That(plain.Combined.Config.OutbreakEvery, Is.EqualTo(1)); Assert.That(plain.Combined.Config.CureCards, Is.EqualTo(3));
        }

        [Test]
        public void Match_rules_version_4_settings_by_player_count()
        {
            for (int n = 3; n <= 6; n++)
            {
                var g = new TrioGame(new TrioConfig { Players = n, Seed = 9, MatchRules = 4 }.WithMatchRules());
                var oc = g.Outbreak.Config;
                Assert.That(g.Combined.Config.EffectiveSurges, Is.EqualTo(8));
                Assert.That(g.Combined.Config.CureCards, Is.EqualTo(6));
                Assert.That(g.Combined.Config.OutbreakBlocksHexes, Is.True);
                Assert.That(oc.OutbreakLimit, Is.EqualTo(6));
                Assert.That(oc.CubesPerStrain, Is.EqualTo(n == 3 || n == 5 ? 16 : 15));
                Assert.That(oc.SpreadTrack, Is.EqualTo(n <= 4 ? new[] { 5, 5, 5, 6, 6, 7, 7 } : new[] { 6, 6, 6, 7, 7, 8, 8 }));
                Assert.That(oc.HandLimit, Is.EqualTo(n <= 4 ? 6 : 7));
                Assert.That(g.ShieldActions, Is.True);
            }
        }

        [Test]
        public void Shields_give_one_Outbreak_action_per_two_capped_at_two_from_version_3()
        {
            var g = new TrioGame(new TrioConfig { Players = 4, Seed = 9 }.WithMatchRules());
            var city = g.Cradle.Cities[1];
            foreach (var (shields, extra) in new[] { (0, 0), (1, 0), (2, 1), (3, 1), (4, 2), (9, 2) })
            {
                city.Shields = shields;
                Assert.That(g.ShieldBonus(1), Is.EqualTo(extra), $"{shields} shields");
            }
            var v2 = new TrioGame(new TrioConfig { Players = 4, Seed = 9, MatchRules = 2 }.WithMatchRules());
            v2.Cradle.Cities[1].Shields = 6;
            Assert.That(v2.ShieldBonus(1), Is.EqualTo(0), "version 2 has no shield actions");
            var plain = new TrioGame(new TrioConfig { Players = 4, Seed = 9 });
            plain.Cradle.Cities[1].Shields = 6;
            Assert.That(plain.ShieldBonus(1), Is.EqualTo(0), "only under the match rules");
        }

        [Test]
        public void A_shielded_player_starts_the_Outbreak_turn_with_the_extra_actions()
        {
            var r = TrioRunner.Create(new TrioConfig { Players = 4, Seed = 21 }.WithMatchRules(), Seats.Take(4).ToArray());
            var g = r.Game;
            for (int p = 0; p < 4; p++) g.Cradle.Cities[p].Shields = 4;    // +2 each (Cradle military may add more; capped)
            int seen = 0;
            while (!g.IsOver && seen < 3)
            {
                bool wasOutbreak = g.Combined.Stage == CStage.Outbreak;
                r.Step();
                if (!wasOutbreak && g.Combined.Stage == CStage.Outbreak && g.Outbreak.Phase == Outbreak.Core.Phase.Actions)
                {
                    Assert.That(g.Outbreak.ActionsLeft, Is.EqualTo(g.Outbreak.Config.ActionsPerTurn + 2));
                    seen++;
                }
            }
            Assert.That(seen, Is.EqualTo(3));
        }

        [Test]
        public void With_the_cadence_every_sixth_primary_turn_has_an_Outbreak_turn_in_Outbreak_order()
        {
            var r = TrioRunner.Create(new TrioConfig { Players = 5, Seed = 21 }.WithMatchRules(), Seats.Take(5).ToArray());
            var g = r.Game;
            int lastPrimary = 0, outbreakTurns = g.Combined.OutbreakTurns;
            var actives = new List<int>();
            while (!g.IsOver && g.Combined.PrimaryTurnsCompleted < 60)
            {
                bool wasOutbreak = g.Combined.Stage == CStage.Outbreak;
                int active = g.Outbreak.Active;
                r.Step();
                if (!wasOutbreak && g.Combined.Stage == CStage.Outbreak) actives.Add(g.Outbreak.Active);
                if (g.Combined.PrimaryTurnsCompleted != lastPrimary) lastPrimary = g.Combined.PrimaryTurnsCompleted;
            }
            Assert.That(g.Combined.OutbreakTurns - outbreakTurns, Is.EqualTo(lastPrimary / 6).Or.EqualTo(lastPrimary / 6 + 1));
            for (int i = 1; i < actives.Count; i++) Assert.That(actives[i], Is.EqualTo((actives[i - 1] + 1) % 5), "Outbreak keeps its own turn order");
            Assert.That(TrioInvariants.Check(g), Is.Empty);
        }

        [Test]
        public void A_person_can_play_a_whole_match_in_a_session_and_the_feed_follows_the_CATAN_games()
        {
            TrioSession s = null;
            var stages = new HashSet<string>();
            int midCount = -1; ulong midHash = 0;
            for (ulong seed = 31; seed < 60 && (s == null || s.Game.CatanGamesStarted < 2); seed++)
            {
            var cfg = new TrioConfig { Players = 4, Seed = seed }.WithMatchRules();
            s = new TrioSession(cfg, new[] { TrioSession.Human, "pragmatic", "altruistic", "opportunistic" });
            Assert.That(s.ViewSeat, Is.EqualTo(0));
            midCount = -1;
            while (!s.IsOver)
            {
                if (!s.WaitingForHuman) { Assert.That(s.Step(), Is.True); continue; }
                var g = s.Game;
                stages.Add(g.Stage == TStage.Combined ? "Combined." + g.Combined.Stage : g.Stage.ToString());
                foreach (var a in s.Legal()) Assert.That(s.ActionText(a), Is.Not.Empty);
                // The person follows the pragmatic AI, but (as in the viewer) only among the offered actions: an AI trade
                // proposal is not offered, so the person ends the turn instead.
                var legal = s.Legal().ToList();
                var sug = s.Suggest("pragmatic", out _);
                var pick = sug.HasValue && legal.Contains(sug.Value) ? sug.Value : legal.FirstOrDefault(a => a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.EndTurn);
                if (!legal.Contains(pick)) pick = legal[0];
                Assert.That(s.ApplyHuman(pick), Is.True);
                if (midCount < 0 && g.CatanGamesStarted == 2) { midCount = s.Actions.Count; midHash = g.StateHash(); }
            }
            }
            Assert.That(stages, Does.Contain("Combined.Catan").And.Contain("Combined.Outbreak").And.Contain("Cradle"));
            Assert.That(s.Game.CatanGamesStarted, Is.GreaterThanOrEqualTo(2), "this seed reaches a second CATAN game");
            Assert.That(s.Feed.Any(l => l.Contains("CATAN game 2 begins")), Is.True);
            Assert.That(s.Feed.Any(l => l.Contains("CATAN game 1 is over")), Is.True);
            ulong end = s.Game.StateHash();
            s.Rewind(midCount);
            Assert.That(s.Game.StateHash(), Is.EqualTo(midHash), "rewind into the second CATAN game");
            var r = TrioSession.FromReplay(s.ToReplay());
            Assert.That(r.Game.CatanGamesStarted, Is.EqualTo(1));
        }

        [Test]
        public void The_original_rules_keep_one_CATAN_game()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var r = TrioRunner.Create(new TrioConfig { Players = 3 + (int)(seed % 4), Seed = seed }, Seats.Take(3 + (int)(seed % 4)).ToArray());
                r.RunToEnd();
                Assert.That(r.Game.CatanGamesStarted, Is.EqualTo(1));
                Assert.That(r.Game.MatchRules, Is.False);
                Assert.That(r.Game.MatchTurn, Is.EqualTo(r.Game.Catan.Turn));
            }
        }

        [Test]
        public void A_preset_start_refuses_taken_or_crowded_spots()
        {
            var a = new Game(new GameConfig { Players = 3, Seed = 5 });
            int v0 = 0, v1 = a.Topo.VertexNeighbors[0][0];
            int far = Enumerable.Range(0, a.Topo.VertexCount).First(v => v != v0 && v != v1 && !a.Topo.VertexNeighbors[v0].Contains(v) && !a.Topo.VertexNeighbors[v1].Contains(v));
            Assert.Throws<ArgumentException>(() => a.StartFromPreset(new[] { new[] { v0, v1 }, new[] { far, far }, new[] { far, far } }, 0, 1));
            var b = new Game(new GameConfig { Players = 3, Seed = 5 });
            b.GetLegalActions(new List<GameAction>());
            var spots = new List<int>();
            for (int v = 0; v < b.Topo.VertexCount && spots.Count < 6; v++)
                if (spots.All(w => w != v && !b.Topo.VertexNeighbors[w].Contains(v))) spots.Add(v);
            b.StartFromPreset(new[] { new[] { spots[0], spots[1] }, new[] { spots[2], spots[3] }, new[] { spots[4], spots[5] } }, 2, 1);
            Assert.That(b.Turn, Is.EqualTo(1)); Assert.That(b.Player1, Is.EqualTo(2)); Assert.That(b.Phase, Is.EqualTo(CAT.Phase.PreRoll));
            Assert.That(b.Log.Count(e => e.Type == EventType.SettlementBuilt), Is.EqualTo(6));
            Assert.Throws<InvalidOperationException>(() => b.StartFromPreset(new[] { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 4, 5 } }, 0, 1));
        }
    }
}
