using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Cradle.Core;

namespace Cradle.Runner
{
    /// <summary>One seat of one finished game (one CSV row) for the laboratory.</summary>
    public sealed class CradleSeatRecord
    {
        public int Game, Players, Seat, Rank, Monument, Side;
        public ulong Seed;
        public string Policy;
        public bool Won;
        public double WinShare;
        public int Total;
        public readonly int[] Category = new int[8];
        public readonly int[] ByColour = new int[Colours.Count];
        public readonly int[] ByEra = new int[3];
        public int TradeSpent, TradeIncome, Stages, StageCount, ScienceSets, Victories, Defeats, Sells, ChainBuilds, FreeBuilds, DiscardBuilds, Coins;
        public int Decisions;
        public double Ms;

        public bool MonumentDone => Stages == StageCount;

        public static List<CradleSeatRecord> From(int gameIndex, CradleRunner r, double ms)
        {
            var g = r.Game;
            var list = new List<CradleSeatRecord>(g.Players);
            int decisions = r.Actions.Count;
            for (int s = 0; s < g.Players; s++)
            {
                var c = g.Cities[s]; var sc = g.Final[s];
                var rec = new CradleSeatRecord
                {
                    Game = gameIndex, Seed = g.Config.Seed, Players = g.Players, Seat = s, Policy = r.Policies[s].Name,
                    Won = g.Winners.Contains(s), WinShare = g.Winners.Contains(s) ? 1.0 / g.Winners.Length : 0,
                    Total = sc.Total, Monument = c.Monument, Side = c.Side,
                    Rank = 1 + Enumerable.Range(0, g.Players).Count(o => g.Final[o].Total > sc.Total),
                    TradeSpent = c.TradeSpent, TradeIncome = c.TradeIncome, Stages = c.Stages, StageCount = c.StageCount,
                    ScienceSets = c.ScienceSets, Victories = c.Victories, Defeats = c.Defeats, Sells = c.Sold, ChainBuilds = c.ChainBuilds,
                    FreeBuilds = c.FreeBuilds, DiscardBuilds = c.DiscardBuilds, Coins = c.Coins, Decisions = decisions, Ms = ms,
                };
                for (int k = 0; k < 8; k++) rec.Category[k] = sc[k];
                foreach (int id in c.Built) { rec.ByColour[(int)g.Cat[id].Colour]++; rec.ByEra[g.Cat[id].Era - 1]++; }
                list.Add(rec);
            }
            return list;
        }

        public const string CsvHeader = "game,seed,players,seat,policy,monument,side,won,win_share,rank,total,military,treasury,monument_pts,civic,commerce,guilds,science,leaders_pts," +
            "raw,crafted,civic_cards,commerce_cards,military_cards,science_cards,guild_cards,era1,era2,era3,trade_spent,trade_income,stages,monument_done," +
            "science_sets,victories,defeats,sells,chain_builds,free_builds,discard_builds,coins,decisions,ms";

        public string ToCsv(Catalogue cat) => string.Join(",", new object[]
        {
            Game, Seed, Players, Seat, Policy, cat.Monuments[Monument].Name.Replace(' ', '_'), "AB"[Side], Won ? 1 : 0, WinShare.ToString("0.###", CultureInfo.InvariantCulture), Rank, Total,
        }.Concat(Category.Cast<object>()).Concat(ByColour.Cast<object>()).Concat(ByEra.Cast<object>()).Concat(new object[]
        {
            TradeSpent, TradeIncome, Stages, MonumentDone ? 1 : 0, ScienceSets, Victories, Defeats, Sells, ChainBuilds, FreeBuilds, DiscardBuilds, Coins, Decisions,
            Ms.ToString("0.00", CultureInfo.InvariantCulture),
        }));
    }

    /// <summary>Summary statistics over many seat records (text and JSON).</summary>
    public static class CradleStats
    {
        private sealed class Row
        {
            public string Key; public int Seats; public double Wins, Fair, Score; public double[] Cat = new double[8]; public double[] Col = new double[7];
            public double[] Era = new double[3]; public double Spent, Income, Stages, Done, Sets, Vic, Def, Sells, Chains;
        }

        private static List<Row> Rows(IEnumerable<CradleSeatRecord> recs, Func<CradleSeatRecord, string> key) =>
            recs.GroupBy(key).OrderBy(g => g.Key).Select(g =>
            {
                var r = new Row { Key = g.Key, Seats = g.Count() };
                foreach (var x in g)
                {
                    r.Wins += x.WinShare; r.Fair += 1.0 / x.Players; r.Score += x.Total;
                    for (int k = 0; k < 8; k++) r.Cat[k] += x.Category[k]; for (int k = 0; k < 7; k++) r.Col[k] += x.ByColour[k];
                    for (int e = 0; e < 3; e++) r.Era[e] += x.ByEra[e];
                    r.Spent += x.TradeSpent; r.Income += x.TradeIncome; r.Stages += x.Stages; r.Done += x.MonumentDone ? 1 : 0;
                    r.Sets += x.ScienceSets; r.Vic += x.Victories; r.Def += x.Defeats; r.Sells += x.Sells; r.Chains += x.ChainBuilds;
                }
                return r;
            }).ToList();

        public static string Summary(IList<CradleSeatRecord> recs, Catalogue cat, double seconds = 0, int threads = 1)
        {
            if (recs.Count == 0) return "no games\n";
            var sb = new StringBuilder();
            int games = recs.Select(r => r.Game).Distinct().Count();
            double decisions = recs.GroupBy(r => r.Game).Sum(g => g.First().Decisions);
            sb.AppendLine($"games {games}, seats {recs.Count}, decisions {decisions:0} ({decisions / games:0.0} per game), shared wins {recs.GroupBy(r => r.Game).Count(g => g.Count(x => x.Won) > 1)}");
            if (seconds > 0) sb.AppendLine($"throughput {games / seconds:0.0} games/s, {decisions / seconds:0} decisions/s on {threads} thread(s)");
            sb.AppendLine();
            sb.AppendLine("By policy (win rate = wins / seats, shared wins split; ratio = win rate / fair share 1/players):");
            sb.AppendLine($"  {"policy",-22} {"seats",6} {"win%",6} {"ratio",6} {"score",6} | {string.Join(" ", ScoreSheet.Categories.Select(c => (c.Length > 4 ? c.Substring(0, 4) : c).PadLeft(5)))}");
            foreach (var r in Rows(recs, x => x.Policy))
                sb.AppendLine($"  {r.Key,-22} {r.Seats,6} {100 * r.Wins / r.Seats,6:0.0} {r.Wins / r.Fair,6:0.00} {r.Score / r.Seats,6:0.0} | {string.Join(" ", r.Cat.Select(v => (v / r.Seats).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(5)))}");
            sb.AppendLine();
            sb.AppendLine("Cards built per seat by colour and era; trade; monument; science; conflicts; sells; chains:");
            sb.AppendLine($"  {"policy",-22} {string.Join(" ", Colours.Names.Select(c => (c.Length > 4 ? c.Substring(0, 4) : c).PadLeft(5)))} | {"I",4} {"II",4} {"III",4} | {"spent",5} {"income",6} | {"stages",6} {"done%",5} | {"sets",4} | {"wins",4} {"loss",4} | {"sells",5} {"chain",5}");
            foreach (var r in Rows(recs, x => x.Policy))
            {
                double n = r.Seats;
                sb.AppendLine($"  {r.Key,-22} {string.Join(" ", r.Col.Select(v => (v / n).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(5)))} | {r.Era[0] / n,4:0.0} {r.Era[1] / n,4:0.0} {r.Era[2] / n,4:0.0} | " +
                              $"{r.Spent / n,5:0.0} {r.Income / n,6:0.0} | {r.Stages / n,6:0.00} {100 * r.Done / n,5:0.0} | {r.Sets / n,4:0.00} | {r.Vic / n,4:0.0} {r.Def / n,4:0.0} | {r.Sells / n,5:0.0} {r.Chains / n,5:0.0}");
            }
            sb.AppendLine();
            sb.AppendLine("Win rate by player count:");
            foreach (var pc in recs.GroupBy(r => r.Players).OrderBy(g => g.Key))
                sb.AppendLine($"  {pc.Key} players ({pc.Select(r => r.Game).Distinct().Count()} games, fair {100.0 / pc.Key:0.0}%): " +
                              string.Join(", ", Rows(pc, x => x.Policy).Select(r => $"{r.Key} {100 * r.Wins / r.Seats:0.0}% (score {r.Score / r.Seats:0.0})")));
            sb.AppendLine();
            sb.AppendLine("Win rate by monument and side (all policies):");
            foreach (var r in Rows(recs, x => cat.Monuments[x.Monument].Name + " " + "AB"[x.Side]))
                sb.AppendLine($"  {r.Key,-20} {r.Seats,6} seats  ratio {r.Wins / r.Fair:0.00}  score {r.Score / r.Seats:0.0}  completed {100 * r.Done / r.Seats:0}%");
            sb.AppendLine();
            sb.AppendLine("Win rate by seat position:");
            sb.AppendLine("  " + string.Join(", ", Rows(recs, x => x.Seat.ToString()).Select(r => $"seat {r.Key}: ratio {r.Wins / r.Fair:0.00}")));
            return sb.ToString();
        }

        public static string Json(IList<CradleSeatRecord> recs)
        {
            var sb = new StringBuilder("{\n");
            int games = recs.Select(r => r.Game).Distinct().Count();
            sb.Append($"  \"games\": {games},\n  \"policies\": [\n");
            var rows = Rows(recs, x => x.Policy);
            string D(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; double n = r.Seats;
                sb.Append($"    {{\"policy\": \"{r.Key}\", \"seats\": {r.Seats}, \"winRate\": {D(r.Wins / n)}, \"ratio\": {D(r.Wins / r.Fair)}, \"score\": {D(r.Score / n)}, ");
                sb.Append("\"categories\": {" + string.Join(", ", ScoreSheet.Categories.Select((c, k) => $"\"{c.ToLowerInvariant()}\": {D(r.Cat[k] / n)}")) + "}, ");
                sb.Append("\"cardsByColour\": {" + string.Join(", ", Colours.Codes.Select((c, k) => $"\"{c}\": {D(r.Col[k] / n)}")) + "}, ");
                sb.Append($"\"cardsByEra\": [{D(r.Era[0] / n)}, {D(r.Era[1] / n)}, {D(r.Era[2] / n)}], \"tradeSpent\": {D(r.Spent / n)}, \"tradeIncome\": {D(r.Income / n)}, ");
                sb.Append($"\"stages\": {D(r.Stages / n)}, \"monumentCompleted\": {D(r.Done / n)}, \"scienceSets\": {D(r.Sets / n)}, \"militaryWins\": {D(r.Vic / n)}, ");
                sb.Append($"\"militaryLosses\": {D(r.Def / n)}, \"sells\": {D(r.Sells / n)}, \"chainBuilds\": {D(r.Chains / n)}}}");
                sb.Append(i + 1 < rows.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }
    }
}
