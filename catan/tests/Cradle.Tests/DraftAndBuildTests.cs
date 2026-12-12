using Cradle.Core;

namespace Cradle.Tests;

/// <summary>Setup, simultaneous drafting, passing, payments and building rules (RULES.md sections 4-6).</summary>
public class DraftAndBuildTests
{
    static CAction B(string name, int l = 0, int r = 0) => new(ActionType.Build, U.Id(name), l, r);

    [Test]
    public void Setup_deals_seven_cards_distinct_monuments_starting_coins_and_players_plus_one_guilds()
    {
        for (int players = 2; players <= 7; players++)
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var g = new CradleGame(new CradleConfig { Players = players, Seed = seed, Leaders = false });
                int n = players == 2 ? 3 : players;
                Assert.That(g.N, Is.EqualTo(n));
                Assert.That(g.Neutral, Is.EqualTo(players == 2 ? 2 : -1));
                Assert.That(g.Hands.All(h => h.Count == 7));
                Assert.That(g.Hands.SelectMany(h => h).All(id => U.Cat[id].Era == 1 && U.Cat[id].MinPlayers <= n));
                Assert.That(g.Cities.All(c => c.Coins == 4));
                Assert.That(g.Cities.Select(c => c.Monument).Distinct().Count(), Is.EqualTo(n));
                Assert.That(g.GuildsInPlay.Count, Is.EqualTo(n + 1));
                Assert.That(g.Decks[2].Count, Is.EqualTo(7 * n));
                Assert.That(g.Decks[3].Count, Is.EqualTo(7 * n));
                Assert.That(g.Decks[3].Count(id => U.Cat[id].IsGuild), Is.EqualTo(n + 1));
                Assert.That(g.CurrentPlayer, Is.EqualTo(0));
                Assert.That(g.Cities.All(c => c.OwnFixed[U.Cat.Monuments[c.Monument].StartGood] == 1), "starting good");
            }
    }

    [Test]
    public void Same_seed_same_deal_and_fixed_monuments_and_sides_are_respected()
    {
        var a = new CradleGame(new CradleConfig { Players = 5, Seed = 42 });
        var b = new CradleGame(new CradleConfig { Players = 5, Seed = 42 });
        var c = new CradleGame(new CradleConfig { Players = 5, Seed = 43 });
        Assert.That(a.StateHash(), Is.EqualTo(b.StateHash()));
        Assert.That(a.StateHash(), Is.Not.EqualTo(c.StateHash()));
        var f = new CradleGame(new CradleConfig { Players = 3, Seed = 1, Sides = 1, Monuments = new[] { 6, 5, 4 } });
        Assert.That(f.Cities.Select(x => x.Monument), Is.EqualTo(new[] { 6, 5, 4 }));
        Assert.That(f.Cities.All(x => x.Side == 1));
        Assert.Throws<ArgumentException>(() => new CradleGame(new CradleConfig { Players = 3, Monuments = new[] { 1, 1, 2 } }));
        Assert.Throws<ArgumentException>(() => new CradleGame(new CradleConfig { Players = 8 }));
    }

    [Test]
    public void Choices_stay_hidden_and_unapplied_until_every_seat_has_chosen()
    {
        var g1 = U.New(); var g2 = U.New();
        U.Hand(g1, 0, "Moot Stone"); U.Hand(g2, 0, "Moot Stone");
        Assert.That(g1.Apply(B("Moot Stone")));
        Assert.That(g2.Apply(new CAction(ActionType.Sell, U.Id("Moot Stone"))));
        Assert.That(g1.Cities[0].Built, Is.Empty, "not revealed yet");
        Assert.That(g1.Hands[0].Count, Is.EqualTo(7));
        Assert.That(g1.CurrentPlayer, Is.EqualTo(1));
        // Seat 1 sees exactly the same thing whichever choice seat 0 made.
        var o1 = new CradleObservation(g1, 1); var o2 = new CradleObservation(g2, 1);
        Assert.That(o1.Cities.Select(c => (c.Coins, c.Built.Count)), Is.EqualTo(o2.Cities.Select(c => (c.Coins, c.Built.Count))));
        Assert.That(o1.Hand, Is.EqualTo(o2.Hand));
        Assert.That(o1.Chosen, Is.EqualTo(o2.Chosen));
        Assert.That(o1.DiscardCount, Is.EqualTo(o2.DiscardCount));
        Assert.That(o1.HandCounts, Is.EqualTo(o2.HandCounts));
        U.Round(g1);
        Assert.That(g1.Cities[0].Built, Is.EqualTo(new[] { U.Id("Moot Stone") }));
        Assert.That(g1.Round, Is.EqualTo(2));
        Assert.That(g1.Hands.All(h => h.Count == 6));
    }

    [Test]
    public void Hands_pass_left_in_eras_one_and_three_and_right_in_era_two()
    {
        var g = U.New(4, seed: 5);
        for (int era = 1; era <= 3; era++)
        {
            var before = g.Hands.Select(h => h.ToList()).ToArray();
            var sold = Enumerable.Range(0, 4).Select(s => g.Hands[s].Last()).ToArray();
            U.Round(g);
            for (int s = 0; s < 4; s++)
            {
                int to = era == 2 ? g.Right(s) : g.Left(s);
                Assert.That(g.Hands[to], Is.EqualTo(before[s].Where(x => x != sold[s])), $"era {era} seat {s}");
                Assert.That(g.Passed[s], Is.EqualTo(g.Hands[to]));
            }
            U.FinishEra(g);
        }
        Assert.That(g.IsOver);
    }

    [Test]
    public void Own_production_pays_and_either_or_units_choose_per_use()
    {
        var g = U.New();   // seat 0 Clay, seat 1 Timber, seat 2 Ore; seat 0's left is 2, right is 1
        U.Hand(g, 0, "Hearth Shrine", "Council Hall");
        U.Built(g, 0, "Wattle Hollow");
        var legal = U.Legal(g);
        Assert.That(legal, Does.Contain(B("Hearth Shrine")));
        // Council Hall Cl Cl Ti: starting Clay + Wattle as Clay + Timber bought from the right (the only way).
        Assert.That(legal.Where(a => a.Type == ActionType.Build && a.Card == U.Id("Council Hall")), Is.EqualTo(new[] { B("Council Hall", 0, 2) }));
        Assert.That(g.Cities[0].ProductionSymbols(Res.Clay), Is.EqualTo(2));
        Assert.That(g.Cities[0].ProductionSymbols(Res.Timber), Is.EqualTo(1));
    }

    [Test]
    public void Buying_pays_the_seller_who_keeps_its_production_for_other_buyers()
    {
        var g = U.New();
        U.Hand(g, 0, "Palisade");
        U.Hand(g, 2, "Lookout Cairn", "Palisade");
        g.Hands[2][1] = U.Id("Palisade", 1);
        Assert.That(U.Legal(g), Does.Contain(B("Palisade", 0, 2)));
        U.Round(g, new() { [0] = B("Palisade", 0, 2), [2] = new CAction(ActionType.Build, U.Id("Palisade", 1), 2, 0) });
        Assert.That(g.Cities[1].Coins, Is.EqualTo(4 + 3 + 2 + 2), "seller: sale + two purchases");
        Assert.That(g.Cities[1].TradeIncome, Is.EqualTo(4));
        Assert.That(g.Cities[0].Coins, Is.EqualTo(2));
        Assert.That(g.Cities[2].Coins, Is.EqualTo(2));
        Assert.That(g.Cities[0].Shields, Is.EqualTo(1));
        Assert.That(g.Cities[1].OwnFixed[Res.Timber], Is.EqualTo(1), "the seller still produces its timber");
    }

    [Test]
    public void Commerce_discounts_lower_prices_per_side_and_family()
    {
        var g = U.New();
        U.Hand(g, 0, "Palisade", "Tinker's Bench");
        U.Built(g, 1, "Smelting Hut");
        var legal = U.Legal(g);
        Assert.That(legal, Does.Contain(B("Palisade", 0, 2)));
        Assert.That(legal, Does.Contain(B("Tinker's Bench", 0, 3)), "manufactured goods cost 3");
        U.Built(g, 0, "Downriver Wharf", "Night Market");
        legal = U.Legal(g);
        Assert.That(legal, Does.Contain(B("Palisade", 0, 1)), "raw from the right at 1");
        Assert.That(legal, Does.Not.Contain(B("Palisade", 0, 2)));
        Assert.That(legal, Does.Contain(B("Tinker's Bench", 0, 2)), "manufactured from both at 2");
        var c = g.Cities[0];
        Assert.That(c.Price[Res.Timber], Is.EqualTo(2), "left side unchanged by Downriver Wharf");
        U.Built(g, 0, "Upriver Wharf");
        Assert.That(c.Price[Res.Timber], Is.EqualTo(1));
    }

    [Test]
    public void Coins_received_this_round_cannot_pay_and_a_card_built_this_round_cannot_be_bought_this_round()
    {
        var g = U.New(monuments: new[] { 1, 2, 3 });   // Timber, Ore, Grain: nobody makes clay
        U.Hand(g, 0, "Riverbank Diggings");
        U.Hand(g, 1, "Hearth Shrine");
        g.Cities[1].Coins = 0;
        Assert.That(g.Apply(B("Riverbank Diggings")));
        Assert.That(U.Legal(g).Any(a => a.Type == ActionType.Build && a.Card == U.Id("Hearth Shrine")), Is.False, "seat 0's clay is not on the table yet");
        U.Round(g);
        // Next round the clay is on the table; coins decide.
        U.Hand(g, 1, "Hearth Shrine");
        g.Cities[1].Coins = 1;
        Assert.That(g.Apply(U.Sell(g, 0)));
        Assert.That(U.Legal(g).Any(a => a.Card == U.Id("Hearth Shrine") && a.Type == ActionType.Build), Is.False, "1 coin is not enough for 2");
        g.Cities[1].Coins = 2;
        Assert.That(U.Legal(g), Does.Contain(B("Hearth Shrine", 2, 0)));
    }

    [Test]
    public void Commerce_production_is_private_and_cannot_be_bought()
    {
        var g = U.New(monuments: new[] { 1, 2, 3 });
        U.Built(g, 1, "Caravan Rest");
        U.Hand(g, 0, "Hearth Shrine");
        Assert.That(U.Legal(g).Any(a => a.Type == ActionType.Build && a.Card == U.Id("Hearth Shrine")), Is.False);
        U.Hand(g, 1, "Hearth Shrine");
        Assert.That(g.Apply(U.Sell(g, 0)));
        Assert.That(U.Legal(g), Does.Contain(B("Hearth Shrine")), "but its owner uses it");
    }

    [Test]
    public void No_two_buildings_of_one_name_chains_are_free_and_coin_costs_are_paid()
    {
        var g = U.New();
        U.Built(g, 0, "Moot Stone");
        U.Hand(g, 0, "Council Hall", "Wattle Hollow");
        g.Hands[0][2] = U.Id("Moot Stone", 1);
        var legal = U.Legal(g);
        Assert.That(legal.Any(a => a.Card == U.Id("Moot Stone", 1) && a.Type == ActionType.Build), Is.False, "same name");
        Assert.That(legal, Does.Contain(B("Council Hall")), "chain from Moot Stone: free");
        Assert.That(legal, Does.Contain(B("Wattle Hollow")));
        U.Round(g, new() { [0] = B("Council Hall") });
        Assert.That(g.Cities[0].Coins, Is.EqualTo(4));
        Assert.That(g.Cities[0].ChainBuilds, Is.EqualTo(1));
        U.Hand(g, 0, "Wattle Hollow");
        U.Round(g, new() { [0] = B("Wattle Hollow") });
        Assert.That(g.Cities[0].Coins, Is.EqualTo(3), "Wattle Hollow costs 1 coin");
        g.Cities[0].Coins = 0;
        U.Hand(g, 0, "Hillfoot Mine");
        Assert.That(U.Legal(g).Any(a => a.Type == ActionType.Build && a.Card == U.Id("Hillfoot Mine")), Is.False, "cannot pay its coin");
    }

    [Test]
    public void Selling_gives_two_plus_the_era_in_coins_and_discards_the_card()
    {
        var g = U.New();
        int card = g.Hands[0].Last();
        U.Round(g);
        Assert.That(g.Cities[0].Coins, Is.EqualTo(4 + 3));
        Assert.That(g.Discard, Does.Contain(card));
        U.FinishEra(g);
        int before = g.Cities[0].Coins;
        U.Round(g);
        Assert.That(g.Cities[0].Coins - before, Is.EqualTo(4), "era II");
    }

    [Test]
    public void A_monument_stage_uses_a_hidden_card_that_gives_nothing_else()
    {
        var g = U.New();
        U.Built(g, 0, "Riverbank Diggings");
        U.Hand(g, 0, "Palisade");
        var st = new CAction(ActionType.Stage, U.Id("Palisade"));
        Assert.That(U.Legal(g), Does.Contain(st), "Kiln Terraces A stage 1 costs Clay Clay");
        U.Round(g, new() { [0] = st });
        var c = g.Cities[0];
        Assert.That(c.Stages, Is.EqualTo(1));
        Assert.That(g.StageCards[0], Is.EqualTo(new[] { U.Id("Palisade") }));
        Assert.That(c.Built, Does.Not.Contain(U.Id("Palisade")));
        Assert.That(c.Shields, Is.EqualTo(0), "the tucked card gives nothing");
        Assert.That(g.Score(0).Monument, Is.EqualTo(3));
        Assert.That(g.Discard, Does.Not.Contain(U.Id("Palisade")));
        Assert.That(g.Log.Any(e => e.Type == CEventType.StageBuilt && e.Player == 0));
        Assert.That(g.Log.Any(e => e.Type == CEventType.Built && e.A == U.Id("Palisade")), Is.False, "the tucked card is never named in the log");
    }

    [Test]
    public void Stages_are_built_in_order_and_a_finished_monument_offers_no_more()
    {
        var g = U.New();
        var c = g.Cities[0];
        foreach (var s in c.StageDefs) c.AddStage(s);
        Assert.That(U.Legal(g).Any(a => a.Type == ActionType.Stage), Is.False);
    }

    [Test]
    public void Illegal_actions_are_refused_without_changing_the_state()
    {
        var g = U.New();
        U.Hand(g, 0, "Palisade");
        ulong h = g.StateHash();
        int notInHand = U.Cat.Cards.First(c => !g.Hands[0].Contains(c.Id)).Id;
        Assert.That(g.Apply(new CAction(ActionType.Sell, notInHand)), Is.False);
        Assert.That(g.Apply(new CAction(ActionType.Skip, -1)), Is.False);
        Assert.That(g.Apply(new CAction(ActionType.DiscardBuild, g.Hands[0][0])), Is.False);
        Assert.That(g.Apply(new CAction(ActionType.BuildFree, g.Hands[0][0])), Is.False, "no free-build ability");
        var legal = U.Legal(g).First(a => a.Type == ActionType.Build);
        Assert.That(g.Apply(new CAction(ActionType.Build, legal.Card, legal.PayLeft + 1, legal.PayRight)), Is.False, "overpaying is not an option");
        Assert.That(g.StateHash(), Is.EqualTo(h));
    }
}
