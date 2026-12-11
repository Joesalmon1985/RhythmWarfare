using Cradle.Core;

namespace Cradle.Tests;

/// <summary>Conflicts, science, commerce, guilds, monument abilities, scoring (RULES.md sections 7-10, 12).</summary>
public class EffectsTests
{
    static CAction B(string name, int l = 0, int r = 0) => new(ActionType.Build, U.Id(name), l, r);

    [Test]
    public void Conflicts_at_each_era_end_win_more_in_later_eras_and_a_loss_costs_points()
    {
        var g = U.New();
        U.Built(g, 0, "Palisade");       // 1 shield
        U.Built(g, 2, "Slinger Camp");   // 2 shields; seat 1 has none
        U.FinishEra(g);
        Assert.That(g.Cities[0].ConflictPoints, Is.EqualTo(2 - 1), "beats seat 1, loses to seat 2");
        Assert.That((g.Cities[0].Victories, g.Cities[0].Defeats), Is.EqualTo((1, 1)));
        Assert.That(g.Cities[0].CoinsFromConflicts, Is.EqualTo(1));
        Assert.That(g.Cities[2].ConflictPoints, Is.EqualTo(4));
        Assert.That(g.Cities[2].DominantEras, Is.EqualTo(1 << 1));
        Assert.That(g.Cities[1].ConflictPoints, Is.EqualTo(-2));
        U.FinishEra(g); U.FinishEra(g);
        Assert.That(g.IsOver);
        Assert.That(g.Cities[2].ConflictPoints, Is.EqualTo(2 * (2 + 3 + 5)));
        Assert.That(g.Cities[1].ConflictPoints, Is.EqualTo(2 * (-1 - 1 - 2)));
        Assert.That(g.Cities[0].ConflictPoints, Is.EqualTo((2 + 3 + 5) + (-1 - 1 - 2)));
        Assert.That(g.Final[2].Military, Is.EqualTo(20));
        Assert.That(g.Log.Count(e => e.Type == CEventType.Conflict), Is.EqualTo(3 * 3 * 2));
    }

    [Test]
    public void Science_scores_triangular_counts_plus_eight_per_set_and_reports_new_sets()
    {
        Assert.That(Scoring.ScienceScore(1, 1, 1), Is.EqualTo(1 + 1 + 1 + 8));
        Assert.That(Scoring.ScienceScore(2, 1, 0), Is.EqualTo(3 + 1));
        Assert.That(Scoring.ScienceScore(3, 3, 3), Is.EqualTo(18 + 24));
        Assert.That(Scoring.ScienceScore(4, 0, 0), Is.EqualTo(10));
        Assert.That(Scoring.BestScience(new[] { 1, 1, 0, 1 }, out int sets), Is.EqualTo(11));
        Assert.That(sets, Is.EqualTo(1));
        Assert.That(Scoring.BestScience(new[] { 4, 0, 0, 2 }, out _), Is.EqualTo(Math.Max(Scoring.ScienceScore(6, 0, 0), Scoring.ScienceScore(4, 1, 1))));

        var g = U.New(monuments: new[] { 4, 1, 2 });   // seat 0 starts with Bronze
        U.Built(g, 0, "Star Mound", "Herb Plot");
        U.Hand(g, 0, "Tinker's Bench");
        U.Round(g, new() { [0] = B("Tinker's Bench") });
        Assert.That(g.Log.Any(e => e.Type == CEventType.ScienceSet && e.Player == 0 && e.A == 1));
        Assert.That(g.Cities[0].ScienceSets, Is.EqualTo(1));
        Assert.That(g.Score(0).Science, Is.EqualTo(11));
    }

    [Test]
    public void Wildcard_science_is_placed_for_the_best_score()
    {
        var g = U.New();
        U.Built(g, 0, "Star Mound", "Herb Plot", "Sages' Circle");
        Assert.That(g.Score(0).Science, Is.EqualTo(11));
        Assert.That(g.Cities[0].ScienceSets, Is.EqualTo(1));
    }

    [Test]
    public void Coin_income_cards_pay_flat_or_per_card_counting_this_rounds_cards()
    {
        var g = U.New();
        U.Built(g, 0, "Riverbank Diggings");
        U.Built(g, 2, "Copper Seam", "Barley Field");
        U.Hand(g, 0, "Weighhouse");
        U.Hand(g, 1, "Felling Camp");
        U.Round(g, new() { [0] = B("Weighhouse"), [1] = B("Felling Camp") });
        Assert.That(g.Cities[0].Coins, Is.EqualTo(4 + 1 + 2 + 1), "own 1, left 2, right 1 built this round");
        U.Hand(g, 0, "Tollhouse");
        U.Round(g, new() { [0] = B("Tollhouse") });
        Assert.That(g.Cities[0].Coins, Is.EqualTo(8 + 4));
        Assert.That(g.Cities[0].CoinsFromEffects, Is.EqualTo(8));

        var c = U.New();
        U.Built(c, 0, "Tollhouse", "Merchant Quay");
        Assert.That(Scoring.ImmediateCoins(U.Cat[U.Id("Merchant Quay")].E, c.Cities, 0), Is.EqualTo(2), "counts itself");
        Assert.That(c.Score(0).Commerce, Is.EqualTo(2), "1 point per own commerce card at the end");
        U.Built(c, 0, "Pilgrim Road");
        Assert.That(c.Score(0).Commerce, Is.EqualTo(3 + 1), "Merchant Quay 3 + Pilgrim Road 1 colour");
    }

    [Test]
    public void Guilds_score_from_neighbours_conflicts_and_monuments()
    {
        var g = U.New();
        U.Built(g, 0, "Riverbank Diggings"); U.Built(g, 1, "Felling Camp"); U.Built(g, 2, "Copper Seam", "Brickfield");
        U.Built(g, 0, "Masons' Circle");
        Assert.That(g.Score(0).Guilds, Is.EqualTo(4));
        var p = U.New();
        U.Built(p, 0, "Hearth Shrine"); U.Built(p, 1, "Moot Stone"); U.Built(p, 2, "Public Well", "Council Hall");
        U.Built(p, 0, "Patrons' Circle");
        Assert.That(p.Score(0).Guilds, Is.EqualTo(2), "4 civic cards / 2");
        var w = U.New();
        w.Cities[1].Defeats = 2; w.Cities[2].Defeats = 1; w.Cities[0].Victories = 3;
        U.Built(w, 0, "Wardens' Circle");
        Assert.That(w.Score(0).Guilds, Is.EqualTo(6));
        var a = U.New();
        a.Cities[0].AddStage(a.Cities[0].StageDefs[0]); a.Cities[2].AddStage(a.Cities[2].StageDefs[0]);
        U.Built(a, 0, "Architects' Circle");
        Assert.That(a.Score(0).Guilds, Is.EqualTo(2));
        var k = U.New();
        U.Built(k, 1, "Palisade"); U.Built(k, 2, "Rampart", "Lookout Cairn");
        U.Built(k, 0, "Captains' Circle");
        Assert.That(k.Score(0).Guilds, Is.EqualTo(3));
        Assert.That(k.Cities[0].Shields, Is.EqualTo(1));
    }

    [Test]
    public void Copy_guild_takes_the_neighbour_guild_worth_most_at_final_scoring()
    {
        var g = U.New(side: 1, monuments: new[] { 6, 1, 2 });   // Saffron Pavilion B: stage 2 copies a guild
        var c = g.Cities[0];
        c.AddStage(c.StageDefs[0]); c.AddStage(c.StageDefs[1]);
        Assert.That(c.HasCopyGuild);
        U.Built(g, 0, "Riverbank Diggings"); U.Built(g, 1, "Felling Camp", "Masons' Circle"); U.Built(g, 2, "Copper Seam", "Scholars' Circle");
        var s = g.Score(0);
        Assert.That(s.CopiedGuild, Is.EqualTo(U.Id("Masons' Circle")));
        Assert.That(s.Guilds, Is.EqualTo(3));
        Assert.That(s.Monument, Is.EqualTo(2));
        U.Built(g, 2, "Sages' Circle");
        U.Built(g, 0, "Star Mound", "Herb Plot");
        s = g.Score(0);
        Assert.That(s.CopiedGuild, Is.EqualTo(U.Id("Sages' Circle")), "the wildcard is worth 9 here");
        Assert.That(s.Science, Is.EqualTo(11));
        Assert.That(s.Guilds, Is.EqualTo(0));
        U.Built(g, 0, "Masons' Circle");
        Assert.That(g.Score(0).CopiedGuild, Is.EqualTo(U.Id("Sages' Circle")), "never a guild name already owned");
    }

    [Test]
    public void Free_build_is_once_per_era()
    {
        var g = U.New(monuments: new[] { 1, 0, 2 });   // seat 0 Cedar Ark A: stage 2 = free build once per era
        var c = g.Cities[0];
        c.AddStage(c.StageDefs[0]); c.AddStage(c.StageDefs[1]);
        U.Hand(g, 0, "Golden Dome");
        var free = new CAction(ActionType.BuildFree, U.Id("Golden Dome"));
        Assert.That(U.Legal(g), Does.Contain(free));
        U.Round(g, new() { [0] = free });
        Assert.That(c.Built, Does.Contain(U.Id("Golden Dome")));
        Assert.That(c.Coins, Is.EqualTo(4));
        U.Hand(g, 0, "Sun Court");
        Assert.That(U.Legal(g).Any(a => a.Type == ActionType.BuildFree), Is.False, "used this era");
        U.FinishEra(g);
        U.Hand(g, 0, "Sun Court");
        Assert.That(U.Legal(g), Does.Contain(new CAction(ActionType.BuildFree, U.Id("Sun Court"))), "available again next era");
    }

    [Test]
    public void Discard_build_lets_the_seat_build_a_discarded_card_free_after_the_round()
    {
        var g = U.New(monuments: new[] { 4, 1, 2 });   // seat 0 Bronze Gate A: stage 2 = build from the discard pile
        var c = g.Cities[0];
        c.AddStage(c.StageDefs[0]);
        U.Built(g, 0, "Deep Adit", "Barley Field");
        U.Hand(g, 0, "Palisade");
        var st = new CAction(ActionType.Stage, U.Id("Palisade"));
        Assert.That(U.Legal(g), Does.Contain(st));
        U.Round(g, new() { [0] = st });
        Assert.That(g.Phase, Is.EqualTo(Phase.DiscardBuild));
        Assert.That(g.CurrentPlayer, Is.EqualTo(0));
        Assert.That(new CradleObservation(g, 0).DiscardVisible.Count, Is.EqualTo(2), "the seat sees the pile");
        Assert.That(new CradleObservation(g, 1).DiscardVisible, Is.Empty);
        var legal = U.Legal(g);
        Assert.That(legal, Does.Contain(new CAction(ActionType.Skip, -1)));
        var pick = legal.First(a => a.Type == ActionType.DiscardBuild);
        Assert.That(g.Apply(pick));
        Assert.That(c.Built, Does.Contain(pick.Card));
        Assert.That(g.Discard, Does.Not.Contain(pick.Card));
        Assert.That((g.Phase, g.Round), Is.EqualTo((Phase.Choose, 2)));
        Assert.That(c.Coins, Is.EqualTo(4 + c.CoinsFromEffects), "free: only the card's own coin effect, if any");
    }

    [Test]
    public void Last_card_ability_plays_the_seventh_card_while_others_discard_it()
    {
        var g = U.New(side: 1, monuments: new[] { 3, 1, 2 });   // Great Granary B: stage 2 = play the last card
        var c = g.Cities[0];
        c.AddStage(c.StageDefs[0]); c.AddStage(c.StageDefs[1]);
        for (int r = 1; r <= 6; r++) U.Round(g);
        Assert.That((g.Era, g.Round, g.CurrentPlayer), Is.EqualTo((1, 7, 0)));
        Assert.That(g.Hands[0].Count, Is.EqualTo(1));
        Assert.That(g.Hands[1].Count + g.Hands[2].Count, Is.EqualTo(0));
        Assert.That(g.Log.Count(e => e.Type == CEventType.LastCardDiscarded), Is.EqualTo(2));
        Assert.That(g.Apply(U.Sell(g, 0)));
        Assert.That(g.Era, Is.EqualTo(2));
        Assert.That(c.Sold, Is.EqualTo(7));
    }

    [Test]
    public void Treasury_scores_one_point_per_three_coins_and_the_breakdown_adds_up()
    {
        var g = U.New();
        g.Cities[0].Coins = 11;
        U.Built(g, 0, "Hearth Shrine", "Star Mound", "Tollhouse");
        var s = g.Score(0);
        Assert.That(s.Treasury, Is.EqualTo(3));
        Assert.That(s.Civic, Is.EqualTo(2));
        Assert.That(s.Science, Is.EqualTo(1));
        Assert.That(s.Total, Is.EqualTo(Enumerable.Range(0, 7).Sum(i => s[i])));
    }

    [Test]
    public void Two_players_share_the_table_with_a_neutral_seat_that_never_decides_or_wins()
    {
        int neutralBuilt = 0;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var g = new CradleGame(new CradleConfig { Players = 2, Seed = seed });
            var rng = new Catan.Core.Rng(seed);
            var legal = new List<CAction>();
            while (!g.IsOver)
            {
                Assert.That(g.IsNeutral(g.CurrentPlayer), Is.False);
                g.GetLegalActions(legal);
                Assert.That(g.Apply(legal[rng.Next(legal.Count)]));
            }
            Assert.That(g.Winners.All(w => w < 2));
            neutralBuilt += g.Cities[2].Built.Count + g.Cities[2].Stages;
            Assert.That(g.Cities[2].Built.Count + g.Cities[2].Sold + g.Cities[2].Stages, Is.EqualTo(18 + g.Cities[2].DiscardBuilds + (g.Log.Count(e => e.Player == 2 && e.Round == 7 && (e.Type == CEventType.Built || e.Type == CEventType.Sold || e.Type == CEventType.StageBuilt)))));
        }
        Assert.That(neutralBuilt, Is.GreaterThan(30), "the neutral seat builds");
    }
}
