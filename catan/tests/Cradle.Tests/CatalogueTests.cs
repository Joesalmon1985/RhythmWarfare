using Cradle.Core;

namespace Cradle.Tests;

/// <summary>The card catalogue and monuments (RULES.md sections 2-3, 9): structure, breadth of effect kinds, export.</summary>
public class CatalogueTests
{
    static Catalogue Cat => Catalogue.Standard;

    [Test]
    public void Catalogue_parses_and_passes_its_structural_checks()
    {
        var errs = Cat.Validate();
        Assert.That(errs, Is.Empty, string.Join("\n", errs));
        Assert.That(Cat.Cards.Count, Is.InRange(140, 150));
        Assert.That(Cat.Monuments.Count, Is.EqualTo(7));
    }

    [Test]
    public void Every_table_size_gets_seven_cards_per_seat_per_era()
    {
        for (int seats = 3; seats <= 7; seats++)
            for (int era = 1; era <= 3; era++)
                Assert.That(Cat.EraCards(era, seats).Count() + (era == 3 ? seats + 1 : 0), Is.EqualTo(7 * seats), $"era {era} seats {seats}");
    }

    [Test]
    public void Seven_goods_in_two_families_with_single_double_and_either_or_producers()
    {
        Assert.That(Res.RawCount, Is.EqualTo(4));
        Assert.That(Res.Count - Res.RawCount, Is.EqualTo(3));
        var raw = Cat.Cards.Where(c => c.Colour == Colour.Raw).ToList();
        Assert.That(raw.All(c => c.E.Produces.All(p => (p.Mask & ~Res.RawMask) == 0)), "brown cards produce raw goods only");
        Assert.That(raw.Any(c => c.E.Produces.Any(p => !p.IsChoice && p.Amount == 1)), "single producers");
        Assert.That(raw.Any(c => c.E.Produces.Any(p => !p.IsChoice && p.Amount == 2)), "double producers");
        Assert.That(raw.Any(c => c.E.Produces.Any(p => p.IsChoice)), "either/or producers");
        for (int r = 0; r < Res.RawCount; r++)
        {
            Assert.That(raw.Any(c => c.E.Produces.Any(p => p.Mask == 1 << r && p.Amount == 1)), $"single {Res.Names[r]}");
            Assert.That(raw.Any(c => c.E.Produces.Any(p => p.Mask == 1 << r && p.Amount == 2)), $"double {Res.Names[r]}");
        }
        var grey = Cat.Cards.Where(c => c.Colour == Colour.Crafted).ToList();
        for (int r = Res.RawCount; r < Res.Count; r++)
            Assert.That(grey.Any(c => c.E.Produces.Count == 1 && c.E.Produces[0].Mask == 1 << r), $"grey producer of {Res.Names[r]}");
        Assert.That(grey.All(c => c.E.Produces.All(p => (p.Mask & ~Res.CraftedMask) == 0 && !p.IsChoice)));
    }

    [Test]
    public void Military_cards_give_one_two_or_three_shields()
    {
        var shields = Cat.Cards.Where(c => c.Colour == Colour.Military).Select(c => c.E.Shields).Distinct().OrderBy(x => x).ToArray();
        Assert.That(shields, Is.EqualTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void Commerce_covers_discounts_income_private_production_and_end_scoring()
    {
        var y = Cat.Cards.Where(c => c.Colour == Colour.Commerce).ToList();
        Assert.That(y.Any(c => c.E.Trades.Any(t => t.Mask == Res.RawMask && t.Sides == 1)), "raw from the left");
        Assert.That(y.Any(c => c.E.Trades.Any(t => t.Mask == Res.RawMask && t.Sides == 2)), "raw from the right");
        Assert.That(y.Any(c => c.E.Trades.Any(t => t.Mask == Res.RawMask && t.Sides == 3)), "raw from both");
        Assert.That(y.Any(c => c.E.Trades.Any(t => t.Mask == Res.CraftedMask && t.Sides == 3)), "manufactured from both");
        Assert.That(y.Any(c => c.E.Coins > 0 && c.E.CoinsPer.Count == 0), "flat coin income");
        Assert.That(y.Any(c => c.E.CoinsPer.Any(k => k.What == Thing.Colour && (k.Scope & (Count.Left | Count.Right)) != 0)), "coins per card of a colour, neighbours included");
        Assert.That(y.Any(c => c.E.CoinsPer.Any(k => k.Scope == Count.Self)), "coins per own thing");
        Assert.That(y.Any(c => c.E.Produces.Any(p => p.Mask == Res.RawMask)), "any one raw good (private)");
        Assert.That(y.Any(c => c.E.Produces.Any(p => p.Mask == Res.CraftedMask)), "any one manufactured good (private)");
        Assert.That(y.All(c => !c.Tradeable));
        Assert.That(y.Any(c => c.E.EndPer.Count > 0), "end-game points per thing");
    }

    [Test]
    public void Civic_science_and_military_have_chains_and_science_has_three_symbols()
    {
        foreach (var col in new[] { Colour.Civic, Colour.Science, Colour.Military })
            Assert.That(Cat.Cards.Any(c => c.Colour == col && c.ChainFrom.Length > 0), $"{col} chains");
        Assert.That(Cat.Cards.Where(c => c.Colour == Colour.Civic).All(c => c.E.Points > 0));
        var syms = Cat.Cards.Where(c => c.Colour == Colour.Science).Select(c => c.E.Science).Distinct().OrderBy(x => x).ToArray();
        Assert.That(syms, Is.EqualTo(new[] { Sci.Stars, Sci.Healing, Sci.Mechanics }));
        Assert.That(Cat.Cards.Any(c => c.CostUnits == 0 && c.CoinCost == 0), "free cards");
        Assert.That(Cat.Cards.Any(c => c.CostUnits == 0 && c.CoinCost > 0), "coin-only cards");
    }

    [Test]
    public void Guilds_score_from_neighbours_conflicts_monuments_and_one_is_a_science_wildcard()
    {
        var g = Cat.Guilds.ToList();
        Assert.That(g.Count, Is.EqualTo(9));
        Assert.That(g.Any(c => c.E.EndPer.Any(k => k.What == Thing.Colour && (k.Scope & Count.Left) != 0 && (k.Scope & Count.Right) != 0)), "neighbours' cards");
        Assert.That(g.Any(c => c.E.EndPer.Any(k => k.What == Thing.Defeats || k.What == Thing.Victories)), "conflicts");
        Assert.That(g.Any(c => c.E.EndPer.Any(k => k.What == Thing.Stages)), "monuments");
        Assert.That(g.Count(c => c.E.Science == Sci.Any), Is.EqualTo(1), "one wildcard science guild");
    }

    [Test]
    public void Monuments_have_two_sides_and_every_required_ability()
    {
        var stages = Cat.Monuments.SelectMany(m => m.Sides.SelectMany(s => s)).ToList();
        Assert.That(Cat.Monuments.All(m => m.Sides[0].Length >= 2 && m.Sides[1].Length >= 2));
        Assert.That(stages.Any(s => s.E.Points > 0), "points");
        Assert.That(stages.Any(s => s.E.Coins > 0), "coins");
        Assert.That(stages.Any(s => s.E.Shields > 0), "shields");
        Assert.That(stages.Any(s => s.E.Produces.Count > 0), "production");
        Assert.That(stages.Any(s => s.E.Science == Sci.Any), "science symbol");
        Assert.That(stages.Any(s => s.E.FreeBuild), "free build once per era");
        Assert.That(stages.Any(s => s.E.DiscardBuild), "build from the discard pile");
        Assert.That(stages.Any(s => s.E.LastCard), "play the last card of an era");
        Assert.That(stages.Any(s => s.E.CopyGuild), "copy a neighbour's guild");
        Assert.That(Cat.Monuments.Select(m => m.Name).Distinct().Count(), Is.EqualTo(7));
    }

    [Test]
    public void Json_export_lists_every_card_and_monument()
    {
        string json = Cat.ToJson();
        Assert.That(json.Split("\"id\":").Length - 1, Is.EqualTo(Cat.Cards.Count + Cat.Monuments.Count + Cat.Leaders.Count));
        foreach (var c in Cat.Cards.Take(5)) Assert.That(json, Does.Contain(c.Name.Replace("'", "'")));
        Assert.That(Cat.ToMarkdown(), Does.Contain("Saffron Pavilion"));
    }

    [Test]
    public void Bad_catalogue_lines_are_reported()
    {
        Assert.Throws<FormatException>(() => Catalogue.Parse("X | 1 | purple | 3 | - | - | vp:1"));
        Assert.Throws<FormatException>(() => Catalogue.Parse("X | 1 | civic | 3 | Zz | - | vp:1"));
        Assert.Throws<FormatException>(() => Catalogue.Parse("X | 2 | civic | 3 | - | Nothing | vp:1"));
        var small = Catalogue.Parse("A | 1 | civic | 3 | - | - | vp:1\nB | 1 | civic | 3 | - | - | vp:2");
        Assert.That(small.Validate(), Is.Not.Empty);
    }
}
