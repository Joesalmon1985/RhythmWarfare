using Cradle.AI;
using Cradle.Core;
using Cradle.Runner;
using Cradle.Training;

namespace Cradle.Tests;

/// <summary>The leaders module (docs/cradle/LEADERS.md): draft, leader rounds, leader effects, hidden information.</summary>
public class LeaderTests
{
    static Catalogue Cat => Catalogue.Standard;
    static int L(string name) => Cat.Leaders.First(l => l.Name == name).Id;

    static CradleGame New(int players = 3, ulong seed = 1) =>
        new(new CradleConfig { Players = players, Seed = seed, Sides = 0, Monuments = Enumerable.Range(0, players == 2 ? 3 : players).ToArray() });

    static List<CAction> Legal(CradleGame g) { var l = new List<CAction>(); g.GetLegalActions(l); return l; }

    /// <summary>Plays the draft with the first legal pick of every seat.</summary>
    static void Draft(CradleGame g) { while (g.Phase == Phase.LeaderDraft) g.Apply(Legal(g)[0]); }

    /// <summary>After the draft: sets a seat's reserve to these leaders (taken from the unused deck or swapped with
    /// another seat for an unused leader), padded with unused leaders to its former size.</summary>
    static void Reserve(CradleGame g, int seat, params string[] names)
    {
        int size = g.LeaderReserve[seat].Count;
        var want = names.Select(L).ToList();
        g.LeaderDeck.AddRange(g.LeaderReserve[seat]); g.LeaderReserve[seat].Clear();
        foreach (int id in want)
        {
            for (int s = 0; s < g.N; s++)
                if (g.LeaderReserve[s].Remove(id))
                {
                    int sub = g.LeaderDeck.First(x => !want.Contains(x));
                    g.LeaderDeck.Remove(sub); g.LeaderReserve[s].Add(sub);
                }
            g.LeaderDeck.Remove(id);
            g.LeaderReserve[seat].Add(id);
        }
        while (g.LeaderReserve[seat].Count < size)
        {
            int sub = g.LeaderDeck.First(x => !want.Contains(x));
            g.LeaderDeck.Remove(sub); g.LeaderReserve[seat].Add(sub);
        }
    }

    /// <summary>Recruits a leader for a seat directly (taken from the unused deck, or from another seat's reserve in
    /// exchange for an unused leader), without paying; its lasting effects apply.</summary>
    static void Give(CradleGame g, int seat, string name)
    {
        int id = L(name);
        for (int s = 0; s < g.N; s++)
            if (g.LeaderReserve[s].Remove(id)) { int sub = g.LeaderDeck[0]; g.LeaderDeck.RemoveAt(0); g.LeaderReserve[s].Add(sub); }
        g.LeaderDeck.Remove(id);
        g.Cities[seat].AddLeader(Cat.Leaders[id]);
    }

    /// <summary>In a leader round, every seat other than <paramref name="seat"/> sells its first leader.</summary>
    static void OthersSell(CradleGame g, int seat)
    {
        while (g.Phase == Phase.LeaderPlay && g.CurrentPlayer != seat && g.CurrentPlayer >= 0)
            g.Apply(new CAction(ActionType.LeaderSell, g.LeaderReserve[g.CurrentPlayer][0]));
    }

    [Test]
    public void Catalogue_has_enough_original_leaders_with_valid_effects()
    {
        Assert.That(Cat.Validate(), Is.Empty);
        Assert.That(Cat.Leaders.Count, Is.GreaterThanOrEqualTo(28));
        Assert.That(Cat.Leaders.Select(l => l.Name).Distinct().Count(), Is.EqualTo(Cat.Leaders.Count));
        Assert.That(Cat.Leaders.Any(l => l.E.CheapMask != 0) && Cat.Leaders.Any(l => l.E.Toll > 0) && Cat.Leaders.Any(l => l.E.Science >= 0)
                    && Cat.Leaders.Any(l => l.E.EndPer.Any(k => k.What == Thing.Leaders)));
        // Leaders do not change the card names, so network input sizes stay as they were.
        Assert.That(Cat.NameCount, Is.EqualTo(Cat.Cards.Select(c => c.Name).Distinct().Count()));
    }

    [Test]
    public void Setup_deals_four_leaders_each_and_three_extra_coins_then_the_draft_starts()
    {
        for (int players = 2; players <= 7; players++)
        {
            var g = new CradleGame(new CradleConfig { Players = players, Seed = 5 });
            Assert.That(g.Phase, Is.EqualTo(Phase.LeaderDraft));
            Assert.That(g.LeaderPick, Is.EqualTo(1));
            Assert.That(g.LeaderHands.All(h => h.Count == 4));
            Assert.That(g.LeaderHands.SelectMany(h => h).Distinct().Count(), Is.EqualTo(4 * g.N));
            Assert.That(g.LeaderDeck.Count, Is.EqualTo(Cat.Leaders.Count - 4 * g.N));
            Assert.That(g.Cities.All(c => c.Coins == 7));
            Assert.That(g.Hands.All(h => h.Count == 7), "era I hands are dealt before the draft");
            Assert.That(CradleInvariants.Check(g), Is.Null);
        }
    }

    [Test]
    public void The_draft_keeps_one_leader_per_pick_passes_the_rest_right_and_keeps_the_last_one_automatically()
    {
        var g = New(4);
        var before = g.LeaderHands.Select(h => h.ToList()).ToArray();
        var picks = new int[4];
        for (int k = 0; k < 4; k++) { picks[g.CurrentPlayer] = Legal(g)[1].Card; g.Apply(Legal(g)[1]); }
        Assert.That(g.LeaderPick, Is.EqualTo(2));
        for (int s = 0; s < 4; s++)
        {
            Assert.That(g.LeaderReserve[s], Is.EqualTo(new[] { picks[s] }));
            Assert.That(g.LeaderHands[g.Right(s)], Is.EqualTo(before[s].Where(x => x != picks[s])), "passed to the right");
        }
        Draft(g);
        Assert.That(g.Phase, Is.EqualTo(Phase.LeaderPlay));
        Assert.That(g.LeaderReserve.All(r => r.Count == 4) && g.LeaderHands.All(h => h.Count == 0));
        Assert.That(g.Era, Is.EqualTo(1)); Assert.That(g.Round, Is.EqualTo(1));
        Assert.That(CradleInvariants.Check(g), Is.Null);
    }

    [Test]
    public void Draft_and_leader_choices_stay_hidden_until_every_seat_has_chosen()
    {
        var g = New(3);
        var first = Legal(g)[0];
        g.Apply(first);
        Assert.That(g.LeaderReserve[0], Is.Empty, "not applied before every seat has chosen");
        var o = new CradleObservation(g, 1);
        Assert.That(o.LeaderReserve, Is.Empty);
        Assert.That(o.LeaderHand, Is.EqualTo(g.LeaderHands[1]));
        Assert.That(o.Chosen[0], Is.True);
        // Observation fields never hold another seat's leaders.
        Draft(g);
        var o2 = new CradleObservation(g, 1);
        Assert.That(o2.LeaderReserve, Is.EqualTo(g.LeaderReserve[1]));
        Assert.That(o2.LeaderReserveCounts, Is.EqualTo(new[] { 4, 4, 4 }));
    }

    [Test]
    public void Inputs_of_a_seat_do_not_depend_on_other_seats_hidden_leaders()
    {
        var a = New(4, 9); var b = New(4, 9);
        Draft(a); Draft(b);
        // Swap two hidden leaders between seats 2 and 3 in game b; seat 0 must not see the difference.
        (b.LeaderReserve[2][0], b.LeaderReserve[3][0]) = (b.LeaderReserve[3][0], b.LeaderReserve[2][0]);
        var da = new CDecision(); var db = new CDecision();
        da.Build(new CradleObservation(a, 0), Legal(a)); db.Build(new CradleObservation(b, 0), Legal(b));
        Assert.That(db.Idx.Take(db.Nnz), Is.EqualTo(da.Idx.Take(da.Nnz)));
        Assert.That(db.Val.Take(db.Nnz), Is.EqualTo(da.Val.Take(da.Nnz)));
        Assert.That(db.Phi.Take(db.LegalCount * CDecision.K), Is.EqualTo(da.Phi.Take(da.LegalCount * CDecision.K)));
        Assert.That(new CradleObservation(b, 0).LeaderReserveCounts, Is.EqualTo(new CradleObservation(a, 0).LeaderReserveCounts));
    }

    [Test]
    public void Recruiting_pays_the_bank_applies_the_leader_and_scores_in_the_leaders_category()
    {
        var g = New(3); Draft(g);
        Reserve(g, 0, "Old Shield-Bearer", "Venerable Founder", "Sky Watcher", "Talent Seeker");
        var c = g.Cities[0];
        Assert.That(Legal(g), Does.Contain(new CAction(ActionType.Recruit, L("Old Shield-Bearer"))));
        Assert.That(Legal(g), Does.Not.Contain(new CAction(ActionType.Recruit, L("Wandering Sage"))), "only leaders in the reserve");
        g.Apply(new CAction(ActionType.Recruit, L("Old Shield-Bearer")));
        OthersSell(g, 0);
        Assert.That(c.Coins, Is.EqualTo(7 - 4));
        Assert.That(c.Shields, Is.EqualTo(2));
        Assert.That(c.Leaders, Is.EqualTo(new[] { L("Old Shield-Bearer") }));
        Assert.That(g.Phase, Is.EqualTo(Phase.Choose), "round 1 follows the leader round");
        Assert.That(g.Round, Is.EqualTo(1));
        Assert.That(g.Cities[1].Coins, Is.EqualTo(7 + 3), "selling a leader gives 3 coins");
        // Points: flat and end effects score in the Leaders category.
        Give(g, 0, "Venerable Founder");
        Assert.That(g.Score(0).Leaders, Is.EqualTo(6));
        Give(g, 0, "Exalted Builder");
        c.AddStage(c.NextStage!);
        Assert.That(g.Score(0).Leaders, Is.EqualTo(6 + 2));
    }

    [Test]
    public void A_leader_discount_lowers_later_leader_costs_and_unaffordable_leaders_cannot_be_recruited()
    {
        var g = New(3); Draft(g);
        Reserve(g, 0, "Wandering Sage", "Talent Seeker");
        g.Cities[0].Coins = 6;
        Assert.That(Legal(g), Does.Not.Contain(new CAction(ActionType.Recruit, L("Wandering Sage"))), "costs 7");
        Give(g, 0, "Talent Seeker");
        Assert.That(g.Cities[0].LeaderCost(Cat.Leaders[L("Wandering Sage")]), Is.EqualTo(5));
        Assert.That(Legal(g), Does.Contain(new CAction(ActionType.Recruit, L("Wandering Sage"))));
    }

    [Test]
    public void A_leader_can_build_a_monument_stage_face_down_and_stage_coins_pay()
    {
        var g = New(3); Draft(g);
        Reserve(g, 0, "Storyteller", "Truce Keeper");
        var c = g.Cities[0];
        Give(g, 0, "Altar Priest");   // 2 coins per stage
        g.Cities[0].OwnFixed[Res.Clay] += 1;           // Kiln Terraces A stage 1 costs Cl Cl (starting good + this)
        var st = new CAction(ActionType.LeaderStage, L("Storyteller"));
        Assert.That(Legal(g), Does.Contain(st));
        g.Apply(st);
        OthersSell(g, 0);
        Assert.That(c.Stages, Is.EqualTo(1));
        Assert.That(g.LeaderStageCards[0], Is.EqualTo(new[] { L("Storyteller") }));
        Assert.That(c.Leaders, Has.No.Member(L("Storyteller")), "a staged leader gives nothing else");
        Assert.That(c.Coins, Is.EqualTo(7 + 2));
    }

    [Test]
    public void Cheap_leaders_take_one_good_off_a_colour_and_off_monument_stages()
    {
        var g = New(3); Draft(g);
        var c = g.Cities[0];
        // Kiln Terraces A stage 1 costs Cl Cl; the city makes one Clay; neighbours (Timber, Ore) sell no Clay.
        Assert.That(Legal(g).Any(a => a.Type == ActionType.LeaderStage), Is.False);
        Give(g, 0, "Stone Diviner");
        Assert.That(Legal(g), Does.Contain(new CAction(ActionType.LeaderStage, g.LeaderReserve[0][0], 0, 0)));
        Assert.That(c.CheapFor(Colour.Civic), Is.EqualTo(0));
        Give(g, 0, "Kiln Mother");
        Assert.That(c.CheapFor(Colour.Civic), Is.EqualTo(1));
        Assert.That(c.OwnChoice.Count, Is.EqualTo(0), "the extra good exists only while paying");
    }

    [Test]
    public void Toll_chain_and_sale_abilities_pay_extra_coins()
    {
        var g = New(3); Draft(g);
        var c = g.Cities[0];
        Give(g, 0, "Market Crier");   // +2 per card sold
        Give(g, 0, "Ford Toll-Keeper");   // +1 in a round in which a neighbour buys
        // Everyone sells a leader in the leader round; then seat 0 sells a card and seat 1 buys from seat 0 if it can.
        while (g.Phase == Phase.LeaderPlay) g.Apply(new CAction(ActionType.LeaderSell, g.LeaderReserve[g.CurrentPlayer][0]));
        Assert.That(g.Phase, Is.EqualTo(Phase.Choose));
        int coins = c.Coins;
        U.Hand(g, 1, "Hearth Shrine");                     // costs Clay; seat 1 makes Timber, its left neighbour (seat 0) Clay
        var buy = new CAction(ActionType.Build, U.Id("Hearth Shrine"), 2, 0);
        g.Apply(new CAction(ActionType.Sell, g.Hands[0][0]));
        Assert.That(g.Apply(buy), Is.True);
        g.Apply(new CAction(ActionType.Sell, g.Hands[2][0]));
        Assert.That(c.Coins, Is.EqualTo(coins + 3 + 2 + 2 + 1), "sale 3 + sell bonus 2 + purchase 2 + toll 1");
        // Chain coins: a chain build pays the ability's coins.
        Give(g, 0, "Line Keeper");
        Assert.That(c.ChainCoins, Is.EqualTo(2));
    }

    [Test]
    public void Every_era_starts_with_a_leader_round_and_unplayed_leaders_are_lost_at_the_end()
    {
        foreach (int players in new[] { 2, 3, 5, 7 })
        {
            var r = CradleRunner.Create(new CradleConfig { Players = players, Seed = (ulong)(100 + players) }, Enumerable.Repeat("balanced", players));
            r.RunToEnd();
            var g = r.Game;
            Assert.That(g.IsOver);
            Assert.That(CradleInvariants.Check(g), Is.Null);
            int plays = g.Log.Count(e => e.Type is CEventType.LeaderRecruited or CEventType.LeaderStaged or CEventType.LeaderSold);
            Assert.That(plays, Is.EqualTo(3 * g.N), "one leader play per seat per era");
            Assert.That(g.Log.Count(e => e.Type == CEventType.LeaderLost), Is.EqualTo(g.N), "the fourth leader is lost");
            Assert.That(g.LeaderReserve.All(x => x.Count == 0));
        }
    }

    [Test]
    public void Leader_games_replay_exactly_and_the_hash_is_the_same_in_every_process()
    {
        var g = new CradleGame(new CradleConfig { Players = 4, Seed = 2026 });
        var rng = new Catan.Core.Rng(11);
        var legal = new List<CAction>(); var taken = new List<CAction>();
        for (int i = 0; i < 60; i++) { g.GetLegalActions(legal); var a = legal[rng.Next(legal.Count)]; taken.Add(a); g.Apply(a); }
        var again = new CradleGame(new CradleConfig { Players = 4, Seed = 2026 });
        foreach (var a in taken) Assert.That(again.Apply(a), Is.True);
        Assert.That(again.StateHash(), Is.EqualTo(g.StateHash()));
        Assert.That(g.StateHash().ToString("x16"), Is.EqualTo(LeaderHashConstant));
    }

    /// <summary>Recorded once from the run above (12 Dec 2026).</summary>
    const string LeaderHashConstant = "16d405428b106a46";

    [Test]
    public void Without_the_module_nothing_changes()
    {
        var g = new CradleGame(new CradleConfig { Players = 4, Seed = 3, Leaders = false });
        Assert.That(g.Phase, Is.EqualTo(Phase.Choose));
        Assert.That(g.Cities.All(c => c.Coins == 4));
        Assert.That(g.LeaderHands.All(h => h.Count == 0) && g.LeaderDeck.Count == 0);
        Assert.That(Legal(g).Any(a => a.IsLeader), Is.False);
    }

    [Test]
    public void Every_policy_handles_leader_decisions()
    {
        foreach (var name in CradlePolicyFactory.Known)
        {
            var r = CradleRunner.Create(new CradleConfig { Players = 4, Seed = 77 }, Enumerable.Repeat(name, 4));
            r.RunToEnd();
            Assert.That(r.Game.IsOver, name);
            Assert.That(CradleInvariants.Check(r.Game), Is.Null, name);
        }
    }
}
