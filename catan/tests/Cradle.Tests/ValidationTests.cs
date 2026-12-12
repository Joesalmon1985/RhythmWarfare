using Cradle.Core;
using Cradle.Runner;

namespace Cradle.Tests;

/// <summary>Random-play validation, determinism, replays and hidden information.</summary>
public class ValidationTests
{
    [Test]
    public void Random_games_for_2_to_7_players_keep_every_invariant_and_replay_exactly()
    {
        var cov = new CradleCoverage();
        for (int i = 0; i < 120; i++)
        {
            var cfg = new CradleConfig { Players = 2 + i % 6, Sides = i % 3 - 1, Seed = (ulong)(1000 + i) };
            Assert.That(CradleValidator.PlayOne(cfg, eager: i % 2 == 1, cov), Is.Null, $"game {i}");
        }
        Assert.That(cov.Games, Is.EqualTo(120));
        Assert.That(cov.ChainBuilds, Is.GreaterThan(0));
        Assert.That(cov.Stages, Is.GreaterThan(0));
        Assert.That(cov.IllegalProbes, Is.GreaterThan(1000));
    }

    [Test]
    public void Replay_text_round_trips_and_rebuilds_the_same_final_state()
    {
        var cfg = new CradleConfig { Players = 4, Seed = 77 };
        var r = CradleRunner.Create(cfg, new[] { "random", "random", "random", "random" });
        r.RunToEnd();
        var rep = CradleReplay.Parse(CradleReplay.From(r).ToText());
        Assert.That(rep.Actions.Count, Is.EqualTo(r.Actions.Count));
        Assert.That(rep.Config.Seed, Is.EqualTo(77UL));
        Assert.That(rep.Rebuild().StateHash(), Is.EqualTo(r.Game.StateHash()));
        Assert.That(rep.FinalHash, Is.EqualTo(r.Game.StateHash()));
        var r2 = CradleRunner.Create(cfg, new[] { "random", "random", "random", "random" });
        r2.RunToEnd();
        Assert.That(r2.Game.StateHash(), Is.EqualTo(r.Game.StateHash()), "same seed, same policies, same game");
    }

    [Test]
    public void Config_text_round_trips()
    {
        var c = new CradleConfig { Players = 6, Seed = 9, Sides = 1, Monuments = new[] { 6, 5, 4, 3, 2, 1 }, StartCoins = 5 };
        var d = CradleConfigText.Read(CradleConfigText.Write(c));
        Assert.That(CradleConfigText.Write(d), Is.EqualTo(CradleConfigText.Write(c)));
        Assert.Throws<ArgumentException>(() => CradleConfigText.Set(c, "Nope", "1"));
    }

    [Test]
    public void Observations_hold_only_copies_and_no_other_hands_or_hidden_cards()
    {
        var fields = typeof(CradleObservation).GetFields();
        Assert.That(fields.Any(f => f.FieldType == typeof(CradleGame)), Is.False, "no reference to the real game");
        Assert.That(fields.Any(f => f.FieldType == typeof(List<int>[])), Is.False, "no per-seat hand lists");
        Assert.That(typeof(City).GetFields().Any(f => f.Name.Contains("Stage") && f.FieldType == typeof(List<int>)), Is.False, "tucked stage cards are not in the public city");
        var g = new CradleGame(new CradleConfig { Players = 4, Seed = 3 });
        var o = new CradleObservation(g, 2);
        Assert.That(o.Hand, Is.EqualTo(g.Hands[2]));
        o.Cities[0].Coins = 99; o.Hand.Clear();
        Assert.That(g.Cities[0].Coins, Is.EqualTo(4 + 3), "copies (4 coins + 3 with leaders)");
        Assert.That(g.Hands[2].Count, Is.EqualTo(7));
        Assert.That(o.DiscardVisible, Is.Empty);
    }

    [Test]
    public void State_hash_is_the_same_in_every_process()
    {
        // A game played by the engine-only random chooser; the constant was recorded once. A process-seeded hash
        // (such as HashCode.Combine) would make this differ from run to run and break saved replays.
        var g = new CradleGame(new CradleConfig { Players = 4, Seed = 2026, Leaders = false });   // base rules: constant from before the leaders module
        var rng = new Catan.Core.Rng(11);
        var legal = new List<CAction>();
        for (int i = 0; i < 30; i++) { g.GetLegalActions(legal); g.Apply(legal[rng.Next(legal.Count)]); }
        Assert.That(g.StateHash().ToString("x16"), Is.EqualTo("6cbbdbc29f5dda7b"));
    }
}
