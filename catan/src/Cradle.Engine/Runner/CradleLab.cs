using System.Linq;
using System.Text;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.Runner
{
    public static class CradleLab
    {
        /// <summary>
        /// One line per AI game (2-7 players, gamesPerCount each, heuristic and random seats): seed, players, winners,
        /// scores and final state hash. Identical text from two runtimes (Unity's Mono, .NET) shows identical games.
        /// </summary>
        public static string DeterminismReport(int gamesPerCount, ulong seed) => DeterminismReport(gamesPerCount, seed, null);

        /// <summary>As above; with <paramref name="network"/> ("nn:path") every even seat plays that network (listed as "nn").</summary>
        public static string DeterminismReport(int gamesPerCount, ulong seed, string network)
        {
            var sb = new StringBuilder("seed,players,policies,winners,scores,actions,hash\n");
            string[] pool = { "balanced", "industrial", "scientific", "militaristic", "civilian", "monument", "random" };
            for (int n = 2; n <= 7; n++)
                for (int i = 0; i < gamesPerCount; i++)
                {
                    ulong s = Rng.Mix(seed, (ulong)(n * 100000 + i));
                    var names = Enumerable.Range(0, n).Select(p => network != null && p % 2 == 0 ? "nn" : pool[(i + p) % pool.Length]).ToArray();
                    var r = CradleRunner.Create(new CradleConfig { Players = n, Seed = s, RecordEvents = false }, names.Select(x => x == "nn" ? network : x));
                    r.RecordExplanations = false;
                    r.RunToEnd();
                    var g = r.Game;
                    sb.Append(s).Append(',').Append(n).Append(',').Append(string.Join("|", names)).Append(',').Append(string.Join("|", g.Winners)).Append(',')
                      .Append(string.Join("|", g.Final.Select(f => f.Total))).Append(',').Append(r.Actions.Count).Append(',').Append(g.StateHash().ToString("x16")).Append('\n');
                }
            return sb.ToString();
        }
    }
}
