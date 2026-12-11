using Cradle.Core;

namespace Catan.Cli;

/// <summary>Command-line entry points for Cradle, the drafting civilisation game (rules: docs/cradle/RULES.md).</summary>
public static partial class CradleCommands
{
    /// <summary>cradle-catalogue [--json f] [--md f]: validates the catalogue and writes its JSON / Markdown copies.</summary>
    public static int CatalogueCmd(Options o)
    {
        var cat = Catalogue.Standard;
        var errs = cat.Validate();
        Console.WriteLine($"Cradle catalogue: {cat.Cards.Count} cards ({cat.NameCount} names, {cat.Guilds.Count()} guilds), {cat.Monuments.Count} monuments; {errs.Count} problems");
        foreach (var e in errs) Console.WriteLine("  " + e);
        var json = o.Get("json", "");
        if (json.Length > 0) { File.WriteAllText(json, cat.ToJson()); Console.WriteLine("json -> " + json); }
        var md = o.Get("md", "");
        if (md.Length > 0) { File.WriteAllText(md, cat.ToMarkdown()); Console.WriteLine("markdown -> " + md); }
        return errs.Count == 0 ? 0 : 1;
    }
}
