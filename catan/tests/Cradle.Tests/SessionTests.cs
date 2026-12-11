using Cradle.Core;
using Cradle.Runner;

namespace Cradle.Tests;

/// <summary>The viewer's session: human seats, refusal of illegal actions, rewind and replays.</summary>
public class SessionTests
{
    static CradleSession HumanGame(ulong seed) =>
        new CradleSession(new CradleConfig { Players = 4, Seed = seed }, new[] { CradleSession.Human, "balanced", "scientific", "monument" });

    static void PlayHuman(CradleSession s, int[] humanMoves)
    {
        while (!s.IsOver)
        {
            if (s.WaitingForHuman)
            {
                var a = s.Suggest("industrial", out _)!.Value;
                Assert.That(s.ApplyHuman(a), Is.True);
                humanMoves[0]++;
            }
            else Assert.That(s.Step(), Is.True);
        }
    }

    [Test]
    public void Human_seat_waits_and_accepts_only_legal_actions()
    {
        var s = HumanGame(5);
        while (!s.WaitingForHuman) s.Step();
        Assert.That(s.Step(), Is.False, "AI step does not act for the person");
        var bogus = new CAction(ActionType.Build, s.Game.Hands[1][0], 0, 0);   // a card in another seat's hand
        int before = s.Actions.Count; ulong h = s.Game.StateHash();
        Assert.That(s.ApplyHuman(bogus), Is.False);
        Assert.That(s.Actions.Count, Is.EqualTo(before));
        Assert.That(s.Game.StateHash(), Is.EqualTo(h));
        var moves = new int[1];
        PlayHuman(s, moves);
        Assert.That(moves[0], Is.GreaterThanOrEqualTo(18), "about one decision per round");
        Assert.That(s.Game.IsOver);
    }

    [Test]
    public void Replay_and_rewind_reproduce_the_game()
    {
        var s = HumanGame(8);
        PlayHuman(s, new int[1]);
        ulong final = s.Game.StateHash();
        var text = s.ToReplay().ToText();
        var r = CradleSession.FromReplay(CradleReplay.Parse(text));
        while (r.Step()) { }
        Assert.That(r.Game.StateHash(), Is.EqualTo(final));
        int n = s.Actions.Count;
        s.Rewind(n / 2);
        Assert.That(s.Actions.Count, Is.EqualTo(n / 2));
        s.Rewind(0);
        Assert.That(s.Game.Era, Is.EqualTo(1));
        var r2 = CradleSession.FromReplay(CradleReplay.Parse(text));
        for (int i = 0; i < n / 3; i++) r2.Step();
        ulong mid = r2.Game.StateHash();
        while (r2.Step()) { }
        r2.Rewind(n / 3);
        Assert.That(r2.Game.StateHash(), Is.EqualTo(mid));
    }

    [Test]
    public void Ai_session_matches_the_runner()
    {
        var pols = new[] { "balanced", "industrial", "militaristic" };
        var s = new CradleSession(new CradleConfig { Players = 3, Seed = 44 }, pols);
        while (s.Step()) { }
        var r = CradleRunner.Create(new CradleConfig { Players = 3, Seed = 44 }, pols);
        r.RunToEnd();
        Assert.That(s.Game.StateHash(), Is.EqualTo(r.Game.StateHash()));
    }

    [Test]
    public void Every_effect_in_the_catalogue_has_plain_words()
    {
        var cat = Catalogue.Standard;
        var texts = cat.Cards.Select(c => c.E.Text).Concat(cat.Monuments.SelectMany(m => m.Sides.SelectMany(sd => sd.Select(st => st.E.Text))));
        foreach (var t in texts)
        {
            var d = CradleText.Describe(t);
            Assert.That(d, Does.Not.Contain(":").And.Not.Contain("@"), t);
        }
        Assert.That(CradleText.Describe("prod:Cl/Ti vp:2"), Is.EqualTo("makes Clay or Timber, 2 points"));
        Assert.That(CradleText.Describe("end:1*colours@S"), Is.EqualTo("at the end 1 per colours (yours) points"));
    }
}
