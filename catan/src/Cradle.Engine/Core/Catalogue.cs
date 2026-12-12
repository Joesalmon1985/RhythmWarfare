using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Cradle.Core
{
    /// <summary>One production entry: Amount units of one good chosen each use from Mask (one bit = a fixed good).</summary>
    public readonly struct Prod
    {
        public readonly byte Mask; public readonly int Amount;
        public Prod(int mask, int amount) { Mask = (byte)mask; Amount = amount; }
        public bool IsChoice => (Mask & (Mask - 1)) != 0;
        public int Single { get { for (int r = 0; r < Res.Count; r++) if (Mask == 1 << r) return r; return -1; } }
        public override string ToString()
        {
            int m = Mask;
            return (Amount > 1 ? Amount.ToString() : "") + string.Join("/", Enumerable.Range(0, Res.Count).Where(r => (m & (1 << r)) != 0).Select(r => Res.Codes[r]));
        }
    }

    /// <summary>What a counted effect counts.</summary>
    public enum Thing { Colour, Stages, Victories, Defeats, Colours, Leaders }

    /// <summary>"Per points (or coins) for every Divisor things in the scoped cities."</summary>
    public readonly struct Count
    {
        public readonly int Per, Divisor, Scope; public readonly Thing What; public readonly Colour Colour;
        public const int Self = 1, Left = 2, Right = 4;
        public Count(int per, Thing what, Colour colour, int scope, int divisor) { Per = per; What = what; Colour = colour; Scope = scope; Divisor = divisor; }
        public override string ToString()
        {
            string thing = What == Thing.Colour ? Colours.Codes[(int)Colour] : What.ToString().ToLowerInvariant();
            string sc = ((Scope & Self) != 0 ? "S" : "") + ((Scope & Left) != 0 ? "L" : "") + ((Scope & Right) != 0 ? "R" : "");
            return $"{Per}*{thing}@{sc}" + (Divisor > 1 ? "/" + Divisor : "");
        }
    }

    /// <summary>Buying goods in Mask from the neighbours in Sides (bit 1 left, bit 2 right) costs Price each.</summary>
    public readonly struct TradeRule
    {
        public readonly byte Mask, Sides; public readonly int Price;
        public TradeRule(int mask, int sides, int price) { Mask = (byte)mask; Sides = (byte)sides; Price = price; }
    }

    /// <summary>Everything a card or monument stage does once built.</summary>
    public sealed class Effects
    {
        public readonly List<Prod> Produces = new List<Prod>();
        public int Points, Shields, Coins;
        public int Science = Sci.None;
        public readonly List<Count> CoinsPer = new List<Count>();
        public readonly List<Count> EndPer = new List<Count>();
        public readonly List<TradeRule> Trades = new List<TradeRule>();
        public bool FreeBuild, DiscardBuild, LastCard, CopyGuild;
        // ---- leaders module only (docs/cradle/LEADERS.md)
        /// <summary>Bit i = cards of colour i cost one good less (one good of the owner's choice); bit 7 = monument stages.</summary>
        public int CheapMask;
        /// <summary>Extra coins from the bank in each round in which neighbours bought goods from the owner.</summary>
        public int Toll;
        /// <summary>Coins whenever the owner builds a card by chain / a monument stage; extra coins per card sold; leader discount.</summary>
        public int ChainCoins, StageCoins, SellPlus, LeaderDiscount;
        public const int CheapStageBit = 7;
        public bool HasLeaderOnly => CheapMask != 0 || Toll != 0 || ChainCoins != 0 || StageCoins != 0 || SellPlus != 0 || LeaderDiscount != 0;
        public string Text = "";
    }

    /// <summary>A leader card (leaders module): recruited for coins at the start of an era; its effects last.</summary>
    public sealed class LeaderDef
    {
        public int Id, Cost;
        public string Name;
        public Effects E = new Effects();
    }

    public sealed class CardDef
    {
        public int Id, NameId, Era, MinPlayers, CoinCost;
        public string Name;
        public Colour Colour;
        public readonly int[] Cost = new int[Res.Count];
        public int CostUnits;
        public string[] ChainFrom = Array.Empty<string>();
        public int[] ChainFromIds = Array.Empty<int>();
        public Effects E = new Effects();
        public bool IsGuild => Colour == Colour.Guild;
        /// <summary>Raw and manufactured cards' production can be bought by neighbours; other production is private.</summary>
        public bool Tradeable => Colour == Colour.Raw || Colour == Colour.Crafted;
        public string CostText => CostUnits == 0 && CoinCost == 0 ? "free"
            : string.Join(" ", Enumerable.Range(0, Res.Count).SelectMany(r => Enumerable.Repeat(Res.Codes[r], Cost[r])).Concat(CoinCost > 0 ? new[] { "$" + CoinCost } : new string[0]));
    }

    public sealed class StageDef
    {
        public readonly int[] Cost = new int[Res.Count];
        public int CostUnits;
        public Effects E = new Effects();
        public string CostText => string.Join(" ", Enumerable.Range(0, Res.Count).SelectMany(r => Enumerable.Repeat(Res.Codes[r], Cost[r])));
    }

    public sealed class MonumentDef
    {
        public int Id; public string Name; public int StartGood;
        public readonly StageDef[][] Sides = new StageDef[2][];
    }

    /// <summary>The parsed catalogue (from <see cref="CatalogueData.Text"/>). Shared, immutable after loading.</summary>
    public sealed class Catalogue
    {
        public readonly List<CardDef> Cards = new List<CardDef>();
        public readonly List<string> Names = new List<string>();
        public readonly List<MonumentDef> Monuments = new List<MonumentDef>();
        /// <summary>Leaders module: the leader cards (ids are indexes here, separate from card ids and names, so the
        /// card name list and every network input size stay as they were).</summary>
        public readonly List<LeaderDef> Leaders = new List<LeaderDef>();
        private readonly Dictionary<string, int> _nameIds = new Dictionary<string, int>();

        public int NameCount => Names.Count;
        public int NameId(string name) => _nameIds.TryGetValue(name, out var i) ? i : -1;
        public CardDef this[int id] => Cards[id];

        private static Catalogue _std;
        /// <summary>The standard catalogue (parsed once).</summary>
        public static Catalogue Standard { get { if (_std == null) _std = Parse(CatalogueData.Text); return _std; } }

        public static Catalogue Parse(string text)
        {
            var cat = new Catalogue();
            int lineNo = 0;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                lineNo++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var f = line.Split('|').Select(x => x.Trim()).ToArray();
                try
                {
                    if (f[0] == "M") cat.AddMonumentSide(f);
                    else if (f[0] == "L") cat.AddLeader(f);
                    else cat.AddCard(f);
                }
                catch (Exception e) when (!(e is InvalidOperationException))
                {
                    throw new FormatException($"Catalogue line {lineNo} ({line}): {e.Message}");
                }
            }
            foreach (var c in cat.Cards)
                c.ChainFromIds = c.ChainFrom.Select(n => cat.NameId(n) >= 0 ? cat.NameId(n) : throw new FormatException($"{c.Name}: unknown chain source {n}")).ToArray();
            return cat;
        }

        private void AddCard(string[] f)
        {
            if (f.Length != 7) throw new FormatException("expected 7 fields");
            var c = new CardDef { Id = Cards.Count, Name = f[0], Era = int.Parse(f[1], CultureInfo.InvariantCulture), MinPlayers = int.Parse(f[3], CultureInfo.InvariantCulture) };
            int col = Array.IndexOf(Colours.Codes, f[2]);
            if (col < 0) throw new FormatException("unknown colour " + f[2]);
            c.Colour = (Colour)col;
            c.CoinCost = ParseCost(f[4], c.Cost);
            c.CostUnits = c.Cost.Sum();
            c.ChainFrom = f[5] == "-" ? Array.Empty<string>() : f[5].Split(';').Select(x => x.Trim()).ToArray();
            c.E = ParseEffects(f[6]);
            if (!_nameIds.TryGetValue(c.Name, out int nid)) { nid = Names.Count; Names.Add(c.Name); _nameIds[c.Name] = nid; }
            c.NameId = nid;
            Cards.Add(c);
        }

        private void AddLeader(string[] f)
        {
            if (f.Length != 4) throw new FormatException("expected 4 fields");
            if (Leaders.Any(x => x.Name == f[1])) throw new FormatException("two leaders named " + f[1]);
            Leaders.Add(new LeaderDef { Id = Leaders.Count, Name = f[1], Cost = int.Parse(f[2], CultureInfo.InvariantCulture), E = ParseEffects(f[3]) });
        }

        private void AddMonumentSide(string[] f)
        {
            if (f.Length != 5) throw new FormatException("expected 5 fields");
            var m = Monuments.FirstOrDefault(x => x.Name == f[1]);
            if (m == null) { m = new MonumentDef { Id = Monuments.Count, Name = f[1], StartGood = Res.Parse(f[2]) }; Monuments.Add(m); }
            int side = f[3] == "A" ? 0 : f[3] == "B" ? 1 : throw new FormatException("side must be A or B");
            m.Sides[side] = f[4].Split(';').Select(s =>
            {
                var parts = s.Split(':');
                var st = new StageDef();
                if (ParseCost(parts[0].Trim(), st.Cost) != 0) throw new FormatException("monument stages cost goods only");
                st.CostUnits = st.Cost.Sum();
                st.E = ParseEffects(string.Join(":", parts.Skip(1)).Trim());
                return st;
            }).ToArray();
        }

        private static int ParseCost(string s, int[] cost)
        {
            int coins = 0;
            if (s == "-") return 0;
            foreach (var t in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (t.StartsWith("$")) coins += int.Parse(t.Substring(1), CultureInfo.InvariantCulture);
                else cost[Res.Parse(t)]++;
            }
            return coins;
        }

        private static int ParseScope(string s)
        {
            int scope = 0;
            foreach (char ch in s)
                scope |= ch == 'S' ? Count.Self : ch == 'L' ? Count.Left : ch == 'R' ? Count.Right : throw new FormatException("scope " + s);
            return scope;
        }

        private static Count ParseCount(string s)
        {
            // n*THING@SCOPE[/d]
            int star = s.IndexOf('*'), at = s.IndexOf('@'), slash = s.IndexOf('/');
            int per = int.Parse(s.Substring(0, star), CultureInfo.InvariantCulture);
            string thing = s.Substring(star + 1, at - star - 1);
            string scope = slash > 0 ? s.Substring(at + 1, slash - at - 1) : s.Substring(at + 1);
            int div = slash > 0 ? int.Parse(s.Substring(slash + 1), CultureInfo.InvariantCulture) : 1;
            int col = Array.IndexOf(Colours.Codes, thing);
            Thing what = col >= 0 ? Thing.Colour
                : thing == "stages" ? Thing.Stages : thing == "victories" ? Thing.Victories : thing == "defeats" ? Thing.Defeats
                : thing == "colours" ? Thing.Colours : thing == "leaders" ? Thing.Leaders : throw new FormatException("unknown thing " + thing);
            return new Count(per, what, col >= 0 ? (Colour)col : Colour.Raw, ParseScope(scope), div);
        }

        public static Effects ParseEffects(string s)
        {
            var e = new Effects { Text = s };
            foreach (var t in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = t.IndexOf(':');
                string key = colon < 0 ? t : t.Substring(0, colon), val = colon < 0 ? "" : t.Substring(colon + 1);
                switch (key)
                {
                    case "prod":
                    {
                        int amount = 1;
                        if (char.IsDigit(val[0])) { amount = val[0] - '0'; val = val.Substring(1); }
                        int mask = 0;
                        foreach (var g in val.Split('/')) mask |= 1 << Res.Parse(g);
                        e.Produces.Add(new Prod(mask, amount));
                        break;
                    }
                    case "vp": e.Points += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "shield": e.Shields += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "sci":
                        e.Science = Array.IndexOf(Sci.Codes, val);
                        if (e.Science < 0) throw new FormatException("science " + val);
                        break;
                    case "coins":
                        if (val.Contains("*")) e.CoinsPer.Add(ParseCount(val)); else e.Coins += int.Parse(val, CultureInfo.InvariantCulture);
                        break;
                    case "end": e.EndPer.Add(ParseCount(val)); break;
                    case "trade":
                    {
                        int at = val.IndexOf('@'), eq = val.IndexOf('=');
                        string kind = val.Substring(0, at), sides = val.Substring(at + 1, eq - at - 1);
                        int mask = kind == "raw" ? Res.RawMask : kind == "crafted" ? Res.CraftedMask : throw new FormatException("trade kind " + kind);
                        int sd = (sides.Contains("L") ? 1 : 0) | (sides.Contains("R") ? 2 : 0);
                        e.Trades.Add(new TradeRule(mask, sd, int.Parse(val.Substring(eq + 1), CultureInfo.InvariantCulture)));
                        break;
                    }
                    case "freebuild": e.FreeBuild = true; break;
                    case "discardbuild": e.DiscardBuild = true; break;
                    case "lastcard": e.LastCard = true; break;
                    case "copyguild": e.CopyGuild = true; break;
                    case "cheap":
                    {
                        int col = val == "stage" ? Effects.CheapStageBit : Array.IndexOf(Colours.Codes, val);
                        if (col < 0) throw new FormatException("cheap " + val);
                        e.CheapMask |= 1 << col;
                        break;
                    }
                    case "toll": e.Toll += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "chaincoins": e.ChainCoins += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "stagecoins": e.StageCoins += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "sellplus": e.SellPlus += int.Parse(val, CultureInfo.InvariantCulture); break;
                    case "leaderdisc": e.LeaderDiscount += int.Parse(val, CultureInfo.InvariantCulture); break;
                    default: throw new FormatException("unknown effect " + t);
                }
            }
            return e;
        }

        /// <summary>The copies of an era's deck used by a table of <paramref name="seats"/> seats, guilds excluded.</summary>
        public IEnumerable<CardDef> EraCards(int era, int seats) => Cards.Where(c => c.Era == era && !c.IsGuild && c.MinPlayers <= seats);
        public IEnumerable<CardDef> Guilds => Cards.Where(c => c.IsGuild);

        /// <summary>
        /// Structural checks (also run by the tests): exactly 7 cards per seat per era for every table size, guild
        /// counts, unique names within a city's reach, chains pointing to earlier eras, monuments complete.
        /// Returns a list of problems (empty = valid).
        /// </summary>
        public List<string> Validate()
        {
            var errs = new List<string>();
            for (int seats = 3; seats <= 7; seats++)
                for (int era = 1; era <= 3; era++)
                {
                    int n = EraCards(era, seats).Count() + (era == 3 ? seats + 1 : 0);
                    if (n != 7 * seats) errs.Add($"era {era}, {seats} seats: {n} cards, expected {7 * seats}");
                }
            if (Guilds.Count() < 8) errs.Add("fewer than 8 guilds (7 players need 8)");
            foreach (var c in Cards)
            {
                if (c.Era < 1 || c.Era > 3) errs.Add($"{c.Name}: era {c.Era}");
                if (c.MinPlayers < 3 || c.MinPlayers > 7) errs.Add($"{c.Name}: min players {c.MinPlayers}");
                if (c.IsGuild && c.Era != 3) errs.Add($"{c.Name}: guild outside era III");
                foreach (var src in c.ChainFrom)
                {
                    var from = Cards.Where(x => x.Name == src).ToList();
                    if (from.Count == 0) errs.Add($"{c.Name}: chain source {src} missing");
                    else if (from.Any(x => x.Era >= c.Era)) errs.Add($"{c.Name}: chain source {src} is not from an earlier era");
                }
                // Copies of one name must be identical apart from the player count.
                var first = Cards.First(x => x.Name == c.Name);
                if (first.Era != c.Era || first.Colour != c.Colour || first.CostText != c.CostText || first.E.Text != c.E.Text || string.Join(";", first.ChainFrom) != string.Join(";", c.ChainFrom))
                    errs.Add($"{c.Name}: copies differ");
                if (Cards.Count(x => x.Name == c.Name && x.MinPlayers == c.MinPlayers) > 1) errs.Add($"{c.Name}: two copies with the same player count");
                if ((c.Colour == Colour.Raw || c.Colour == Colour.Crafted) && c.E.Produces.Count == 0) errs.Add($"{c.Name}: production card produces nothing");
                if (c.Colour == Colour.Science && c.E.Science < 0) errs.Add($"{c.Name}: science card without a symbol");
                if (c.Colour == Colour.Military && c.E.Shields <= 0) errs.Add($"{c.Name}: military card without shields");
                if (c.E.FreeBuild || c.E.DiscardBuild || c.E.LastCard || c.E.CopyGuild) errs.Add($"{c.Name}: monument-only effect on a card");
                if (c.E.HasLeaderOnly) errs.Add($"{c.Name}: leader-only effect on a card");
            }
            foreach (var m in Monuments) foreach (var side in m.Sides) if (side != null) foreach (var st in side)
                if (st.E.HasLeaderOnly) errs.Add($"{m.Name}: leader-only effect on a monument stage");
            if (Leaders.Count < 4 * 7) errs.Add($"{Leaders.Count} leaders, 7 seats need {4 * 7}");
            foreach (var l in Leaders)
            {
                if (l.Cost < 0 || l.Cost > 9) errs.Add($"{l.Name}: cost {l.Cost}");
                if (l.E.FreeBuild || l.E.DiscardBuild || l.E.LastCard || l.E.CopyGuild) errs.Add($"{l.Name}: monument-only effect on a leader");
                if (l.E.Produces.Count > 0) errs.Add($"{l.Name}: leaders do not produce goods");
                if (Names.Contains(l.Name)) errs.Add($"{l.Name}: leader shares a card name");
            }
            if (Monuments.Count != 7) errs.Add($"{Monuments.Count} monuments, expected 7");
            foreach (var m in Monuments)
                for (int s = 0; s < 2; s++)
                    if (m.Sides[s] == null || m.Sides[s].Length < 2 || m.Sides[s].Length > 4) errs.Add($"{m.Name} side {"AB"[s]}: {(m.Sides[s]?.Length ?? 0)} stages");
            if (Monuments.Select(m => m.StartGood).Distinct().Count() != Monuments.Count) errs.Add("two monuments start with the same good");
            return errs;
        }

        // ---------------------------------------------------------------- export

        /// <summary>The catalogue as JSON (machine-readable copy for docs and tools).</summary>
        public string ToJson()
        {
            var sb = new StringBuilder("{\n  \"cards\": [\n");
            string Q(string x) => "\"" + x.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            string Arr(IEnumerable<string> xs) => "[" + string.Join(", ", xs) + "]";
            string EffJson(Effects e) =>
                "{" + string.Join(", ", new[]
                {
                    $"\"production\": {Arr(e.Produces.Select(p => Q(p.ToString())))}",
                    $"\"points\": {e.Points}", $"\"shields\": {e.Shields}", $"\"coins\": {e.Coins}",
                    $"\"science\": {(e.Science < 0 ? "null" : Q(Sci.Codes[e.Science]))}",
                    $"\"coinsPer\": {Arr(e.CoinsPer.Select(c => Q(c.ToString())))}",
                    $"\"endPoints\": {Arr(e.EndPer.Select(c => Q(c.ToString())))}",
                    $"\"trade\": {Arr(e.Trades.Select(t => Q((t.Mask == Res.RawMask ? "raw" : "crafted") + "@" + ((t.Sides & 1) != 0 ? "L" : "") + ((t.Sides & 2) != 0 ? "R" : "") + "=" + t.Price)))}",
                    $"\"freeBuild\": {(e.FreeBuild ? "true" : "false")}", $"\"discardBuild\": {(e.DiscardBuild ? "true" : "false")}",
                    $"\"lastCard\": {(e.LastCard ? "true" : "false")}", $"\"copyGuild\": {(e.CopyGuild ? "true" : "false")}",
                }) + "}";
            for (int i = 0; i < Cards.Count; i++)
            {
                var c = Cards[i];
                sb.Append($"    {{\"id\": {c.Id}, \"name\": {Q(c.Name)}, \"era\": {c.Era}, \"colour\": {Q(Colours.Codes[(int)c.Colour])}, \"minPlayers\": {c.MinPlayers}, " +
                          $"\"coinCost\": {c.CoinCost}, \"cost\": {Arr(Enumerable.Range(0, Res.Count).SelectMany(r => Enumerable.Repeat(Q(Res.Codes[r]), c.Cost[r])))}, " +
                          $"\"chainsFrom\": {Arr(c.ChainFrom.Select(Q))}, \"effects\": {EffJson(c.E)}}}");
                sb.Append(i + 1 < Cards.Count ? ",\n" : "\n");
            }
            sb.Append("  ],\n  \"leaders\": [\n");
            for (int i = 0; i < Leaders.Count; i++)
            {
                var l = Leaders[i];
                sb.Append($"    {{\"id\": {l.Id}, \"name\": {Q(l.Name)}, \"coinCost\": {l.Cost}, \"effects\": {Q(l.E.Text)}}}");
                sb.Append(i + 1 < Leaders.Count ? ",\n" : "\n");
            }
            sb.Append("  ],\n  \"monuments\": [\n");
            for (int i = 0; i < Monuments.Count; i++)
            {
                var m = Monuments[i];
                sb.Append($"    {{\"id\": {m.Id}, \"name\": {Q(m.Name)}, \"startingGood\": {Q(Res.Codes[m.StartGood])}, \"sides\": [");
                for (int s = 0; s < 2; s++)
                {
                    sb.Append(Arr(m.Sides[s].Select(st => $"{{\"cost\": {Arr(Enumerable.Range(0, Res.Count).SelectMany(r => Enumerable.Repeat(Q(Res.Codes[r]), st.Cost[r])))}, \"effects\": {EffJson(st.E)}}}")));
                    if (s == 0) sb.Append(", ");
                }
                sb.Append("]}").Append(i + 1 < Monuments.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>The catalogue as Markdown tables (docs/cradle/CATALOGUE.md).</summary>
        public string ToMarkdown()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Cradle – card catalogue and monuments");
            sb.AppendLine();
            sb.AppendLine("Generated from `src/Cradle.Engine/Core/CatalogueData.cs` by `catan cradle-catalogue --md docs/cradle/CATALOGUE.md`");
            sb.AppendLine("(the same data as `catalogue.json`). Effects use the notation explained in RULES.md section 3.");
            sb.AppendLine();
            sb.AppendLine("Copies per table size (era III includes players + 1 guilds):");
            sb.AppendLine();
            sb.AppendLine("| Seats | Era I | Era II | Era III |");
            sb.AppendLine("|---|---|---|---|");
            for (int seats = 3; seats <= 7; seats++)
                sb.AppendLine($"| {seats} | {EraCards(1, seats).Count()} | {EraCards(2, seats).Count()} | {EraCards(3, seats).Count()} + {seats + 1} guilds |");
            for (int era = 1; era <= 3; era++)
            {
                sb.AppendLine();
                sb.AppendLine($"## Era {new[] { "", "I", "II", "III" }[era]}");
                sb.AppendLine();
                sb.AppendLine("| Id | Name | Colour | Min players | Cost | Chains from | Effects |");
                sb.AppendLine("|---|---|---|---|---|---|---|");
                foreach (var c in Cards.Where(x => x.Era == era).OrderBy(x => x.Colour).ThenBy(x => x.Name).ThenBy(x => x.MinPlayers))
                    sb.AppendLine($"| {c.Id} | {c.Name} | {Colours.Names[(int)c.Colour]} | {(c.IsGuild ? "drawn" : c.MinPlayers.ToString())} | {c.CostText} | {(c.ChainFrom.Length > 0 ? string.Join(", ", c.ChainFrom) : "")} | `{c.E.Text}` |");
            }
            sb.AppendLine();
            sb.AppendLine("## Leaders (leaders module, docs/cradle/LEADERS.md)");
            sb.AppendLine();
            sb.AppendLine("| Id | Name | Coin cost | Effects |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var l in Leaders) sb.AppendLine($"| {l.Id} | {l.Name} | {l.Cost} | `{l.E.Text}` |");
            sb.AppendLine();
            sb.AppendLine("## Monuments");
            sb.AppendLine();
            sb.AppendLine("| Monument | Starting good | Side | Stage | Cost | Effects |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var m in Monuments)
                for (int s = 0; s < 2; s++)
                    for (int k = 0; k < m.Sides[s].Length; k++)
                        sb.AppendLine($"| {(s == 0 && k == 0 ? m.Name : "")} | {(s == 0 && k == 0 ? Res.Names[m.StartGood] : "")} | {(k == 0 ? "AB"[s].ToString() : "")} | {k + 1} | {m.Sides[s][k].CostText} | `{m.Sides[s][k].E.Text}` |");
            return sb.ToString();
        }
    }
}
