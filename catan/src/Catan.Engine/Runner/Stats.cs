using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Catan.Core;

namespace Catan.Runner
{
    /// <summary>Summary of one finished game.</summary>
    public sealed class GameRecord
    {
        public ulong Seed;
        public int Players;
        public string[] Policies;
        public int Winner = -1;
        public int FirstPlayer;
        public bool Truncated;
        public int Turns, Actions, Rejected;
        public int[] FinalVp, PublicVp, Invalid;
        public int[] Roads, Settlements, Cities, DevBought, DevPlayed, Produced, Spent, Discarded;
        public int[] TradesProposed, TradesCompleted, Maritime, RobberMoves, Stolen;
        public int LongestRoadHolder, LargestArmyHolder;
        public ulong FinalHash;
        public double Milliseconds;

        public static GameRecord From(GameRunner r, string[] policies, double ms)
        {
            var g = r.Game;
            int n = g.N;
            var rec = new GameRecord
            {
                Seed = g.Config.Seed, Players = n, Policies = policies, Winner = g.Winner, FirstPlayer = g.FirstPlayer, Truncated = g.Truncated,
                Turns = g.Turn, Actions = g.ActionCount, Rejected = g.RejectedActionCount, Milliseconds = ms,
                FinalVp = new int[n], PublicVp = new int[n], Invalid = (int[])r.InvalidAttempts.Clone(),
                Roads = new int[n], Settlements = new int[n], Cities = new int[n], DevBought = new int[n], DevPlayed = new int[n],
                Produced = new int[n], Spent = new int[n], Discarded = new int[n], TradesProposed = new int[n], TradesCompleted = new int[n],
                Maritime = new int[n], RobberMoves = new int[n], Stolen = new int[n],
                LongestRoadHolder = g.LongestRoadHolder, LargestArmyHolder = g.LargestArmyHolder, FinalHash = g.StateHash()
            };
            for (int p = 0; p < n; p++)
            {
                var s = g.Stats[p];
                rec.FinalVp[p] = g.TotalVictoryPoints(p); rec.PublicVp[p] = g.PublicVictoryPoints(p);
                rec.Roads[p] = s.RoadsBuilt; rec.Settlements[p] = s.SettlementsBuilt; rec.Cities[p] = s.CitiesBuilt;
                rec.DevBought[p] = s.DevCardsBought; rec.DevPlayed[p] = s.DevCardsPlayed; rec.Produced[p] = s.ResourcesProduced;
                rec.Spent[p] = s.ResourcesSpent; rec.Discarded[p] = s.ResourcesDiscarded; rec.TradesProposed[p] = s.TradesProposed;
                rec.TradesCompleted[p] = s.TradesCompleted; rec.Maritime[p] = s.MaritimeTrades; rec.RobberMoves[p] = s.RobberMoves;
                rec.Stolen[p] = s.ResourcesStolen;
            }
            return rec;
        }

        public static string CsvHeader =>
            "seed,players,policies,first_player,winner,winner_policy,truncated,turns,actions,rejected,invalid,final_vp,roads,settlements,cities,dev_bought,dev_played,produced,spent,trades_proposed,trades_completed,maritime,robber_moves,ms";

        public string ToCsv()
        {
            string J(int[] a) => string.Join(";", a);
            return string.Join(",", Seed, Players, string.Join(";", Policies), FirstPlayer, Winner, Winner >= 0 ? Policies[Winner] : "", Truncated ? 1 : 0,
                Turns, Actions, Rejected, J(Invalid), J(FinalVp), J(Roads), J(Settlements), J(Cities), J(DevBought), J(DevPlayed),
                J(Produced), J(Spent), J(TradesProposed), J(TradesCompleted), J(Maritime), J(RobberMoves),
                Milliseconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Aggregates many game records into the statistics the CLI reports.</summary>
    public sealed class BatchStats
    {
        public readonly List<GameRecord> Games = new List<GameRecord>();
        public double WallSeconds;

        public void Add(GameRecord r) { lock (Games) Games.Add(r); }

        public string Report()
        {
            var sb = new StringBuilder();
            var gs = Games;
            int n = gs.Count;
            if (n == 0) return "No games.";
            int done = gs.Count(g => g.Winner >= 0), trunc = gs.Count(g => g.Truncated);
            long actions = gs.Sum(g => (long)g.Actions);
            sb.AppendLine($"Games: {n}  completed with a winner: {done}  truncated (no winner): {trunc}");
            sb.AppendLine($"Average turns: {gs.Where(g => g.Winner >= 0).DefaultIfEmpty().Average(g => g?.Turns ?? 0):0.0}  average decisions: {gs.Average(g => g.Actions):0}");
            sb.AppendLine($"Invalid actions attempted by policies: {gs.Sum(g => g.Invalid.Sum())}  rejected by engine (incl. those): {gs.Sum(g => g.Rejected)}");
            if (WallSeconds > 0)
                sb.AppendLine($"Throughput: {n / WallSeconds:0.0} games/s, {actions / WallSeconds:0} decisions/s ({WallSeconds:0.00} s wall)");

            sb.AppendLine();
            sb.AppendLine("Win rate by policy (wins / seats played):");
            var seats = new Dictionary<string, int>(); var wins = new Dictionary<string, int>();
            var vpSum = new Dictionary<string, double>();
            foreach (var g in gs)
                for (int p = 0; p < g.Players; p++)
                {
                    string k = g.Policies[p];
                    seats[k] = seats.TryGetValue(k, out var s) ? s + 1 : 1;
                    vpSum[k] = (vpSum.TryGetValue(k, out var v) ? v : 0) + g.FinalVp[p];
                    if (g.Winner == p) wins[k] = wins.TryGetValue(k, out var w) ? w + 1 : 1;
                }
            foreach (var k in seats.Keys.OrderBy(x => x))
            {
                int w = wins.TryGetValue(k, out var x) ? x : 0;
                sb.AppendLine($"  {k,-14} {w,6} / {seats[k],-6} = {100.0 * w / seats[k],5:0.0}%   avg final VP {vpSum[k] / seats[k]:0.00}");
            }

            sb.AppendLine();
            sb.AppendLine("Win rate by seating position (1st = the player who places and moves first):");
            foreach (var grp in gs.GroupBy(g => g.Players).OrderBy(x => x.Key))
            {
                var line = new StringBuilder($"  {grp.Key} players ({grp.Count()} games):");
                for (int k = 0; k < grp.Key; k++)
                    line.Append($" {k + 1}{(k == 0 ? "st" : k == 1 ? "nd" : k == 2 ? "rd" : "th")} {100.0 * grp.Count(g => g.Winner >= 0 && (g.Winner - g.FirstPlayer + g.Players) % g.Players == k) / grp.Count():0.0}%");
                sb.AppendLine(line.ToString());
            }

            double per(Func<GameRecord, int[]> f) => gs.Average(g => f(g).Sum() / (double)g.Players);
            sb.AppendLine();
            sb.AppendLine("Per player per game (averages):");
            sb.AppendLine($"  roads {per(g => g.Roads):0.00}  settlements {per(g => g.Settlements):0.00}  cities {per(g => g.Cities):0.00}");
            sb.AppendLine($"  dev cards bought {per(g => g.DevBought):0.00}  played {per(g => g.DevPlayed):0.00}");
            sb.AppendLine($"  resources produced {per(g => g.Produced):0.0}  spent on building {per(g => g.Spent):0.0}  discarded {per(g => g.Discarded):0.0}");
            sb.AppendLine($"  trades proposed {per(g => g.TradesProposed):0.00}  completed {per(g => g.TradesCompleted) / 2:0.00} (as proposer or partner: {per(g => g.TradesCompleted):0.00})  maritime {per(g => g.Maritime):0.00}");
            sb.AppendLine($"  robber moves {per(g => g.RobberMoves):0.00}  cards stolen {per(g => g.Stolen):0.00}");
            sb.AppendLine($"  final VP {per(g => g.FinalVp):0.00}");
            return sb.ToString();
        }
    }
}
