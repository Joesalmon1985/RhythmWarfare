using Cradle.AI;
using Cradle.Core;
using Cradle.Runner;

namespace Cradle.Tests;

/// <summary>Heuristic players, weights files and the laboratory records.</summary>
public class AITests
{
    static CradleRunner Run(int players, ulong seed, params string[] pols)
    {
        var r = CradleRunner.Create(new CradleConfig { Players = players, Seed = seed }, Enumerable.Range(0, players).Select(i => pols[i % pols.Length]));
        r.RunToEnd();
        return r;
    }

    [Test]
    public void Every_policy_finishes_games_for_2_to_7_players_with_legal_moves_and_explanations()
    {
        foreach (var pol in CradlePolicyFactory.Known)
            for (int n = 2; n <= 7; n++)
            {
                var r = CradleRunner.Create(new CradleConfig { Players = n, Seed = (ulong)(n * 13) }, Enumerable.Repeat(pol, n));
                int explained = 0;
                while (r.Step()) if (r.LastExplanation != null) explained++;
                Assert.That(r.Game.IsOver, $"{pol} {n}p");
                Assert.That(CradleInvariants.Check(r.Game), Is.Null);
                if (pol != "random") Assert.That(explained, Is.GreaterThan(0), pol);
            }
    }

    [Test]
    public void Same_seed_and_policies_give_the_same_game()
    {
        var a = Run(5, 99, "balanced", "scientific", "militaristic", "civilian", "monument");
        var b = Run(5, 99, "balanced", "scientific", "militaristic", "civilian", "monument");
        Assert.That(a.Game.StateHash(), Is.EqualTo(b.Game.StateHash()));
        Assert.That(a.Actions, Is.EqualTo(b.Actions));
    }

    [Test]
    public void Heuristics_beat_random_players_clearly()
    {
        double wins = 0; int games = 60;
        for (int i = 0; i < games; i++)
        {
            var r = Run(4, (ulong)(500 + i), "balanced", "random", "random", "random");
            if (r.Game.Winners.Contains(0)) wins += 1.0 / r.Game.Winners.Length;
        }
        Assert.That(wins / games, Is.GreaterThan(0.8));
    }

    [Test]
    public void Styles_lean_toward_their_categories()
    {
        int sciS = 0, sciC = 0, civS = 0, civC = 0, milM = 0, milC = 0, stM = 0, stC = 0;
        for (int i = 0; i < 40; i++)
        {
            var r = Run(5, (ulong)(900 + i), "scientific", "civilian", "militaristic", "monument", "balanced");
            var c = r.Game.Cities;
            sciS += c[0].ColourCount[(int)Colour.Science]; sciC += c[1].ColourCount[(int)Colour.Science];
            civS += c[0].ColourCount[(int)Colour.Civic]; civC += c[1].ColourCount[(int)Colour.Civic];
            milM += c[2].Shields; milC += c[1].Shields;
            stM += c[3].Stages; stC += c[1].Stages;
        }
        Assert.That(sciS, Is.GreaterThan(2 * sciC), "scientific builds science");
        Assert.That(civC, Is.GreaterThan(civS), "civilian builds civic");
        Assert.That(milM, Is.GreaterThan(milC), "militaristic builds shields");
        Assert.That(stM, Is.GreaterThan(stC), "monument builds stages");
    }

    [Test]
    public void Weights_files_round_trip_and_load_as_policies()
    {
        var w = CWeights.Preset("scientific");
        var back = CWeights.Parse(w.ToText());
        Assert.That(back.ToText(), Is.EqualTo(w.ToText()));
        string path = Path.Combine(Path.GetTempPath(), $"cradle_w_{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, w.ToText().Replace("Military=0.7", "Military=3"));
        var pol = CradlePolicyFactory.Create("heuristic:" + path);
        Assert.That(((CradleHeuristic)pol).W.Military, Is.EqualTo(3));
        File.Delete(path);
        Assert.Throws<ArgumentException>(() => CradlePolicyFactory.Create("nobody"));
        Assert.Throws<FormatException>(() => CWeights.Parse("Bogus=1"));
    }

    [Test]
    public void Seat_records_and_summaries_cover_the_lab_statistics()
    {
        var r = Run(4, 7, "balanced", "industrial", "scientific", "random");
        var recs = CradleSeatRecord.From(0, r, 1.0);
        Assert.That(recs.Count, Is.EqualTo(4));
        Assert.That(recs.Sum(x => x.WinShare), Is.EqualTo(1).Within(1e-9));
        Assert.That(recs.All(x => x.Total == x.Category.Sum()));
        Assert.That(recs.All(x => x.ByColour.Sum() == x.ByEra.Sum()));
        Assert.That(recs.Sum(x => x.TradeSpent), Is.EqualTo(recs.Sum(x => x.TradeIncome)), "coins paid to neighbours are received");
        var csv = recs.Select(x => x.ToCsv(Catalogue.Standard)).ToList();
        Assert.That(csv.All(l => l.Split(',').Length == CradleSeatRecord.CsvHeader.Split(',').Length));
        var text = CradleStats.Summary(recs, Catalogue.Standard);
        Assert.That(text, Does.Contain("balanced").And.Contain("Win rate by player count"));
        Assert.That(CradleStats.Json(recs), Does.Contain("\"cardsByColour\""));
    }

    [Test]
    public void Determinism_report_is_stable()
    {
        Assert.That(CradleLab.DeterminismReport(1, 5), Is.EqualTo(CradleLab.DeterminismReport(1, 5)));
        Assert.That(CradleLab.DeterminismReport(1, 5).Split('\n').Length, Is.EqualTo(1 + 6 + 1));
    }
}
