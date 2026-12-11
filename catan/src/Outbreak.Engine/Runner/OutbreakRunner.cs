using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Catan.Core;
using Outbreak.AI;
using Outbreak.Core;

namespace Outbreak.Runner
{
    /// <summary>Drives one game: asks the deciding seat's policy for an action and applies it.</summary>
    public sealed class OutbreakRunner
    {
        public readonly OutbreakGame Game;
        public readonly IOutbreakPolicy[] Policies;
        public readonly List<OAction> Actions = new List<OAction>(1024);
        public OAction LastAction { get; private set; }
        public int LastActor { get; private set; } = -1;
        public string LastExplanation { get; private set; }
        public bool RecordExplanations = true;
        private readonly List<OAction> _legal = new List<OAction>(256);

        public OutbreakRunner(OutbreakConfig cfg, IOutbreakPolicy[] policies)
        {
            Game = new OutbreakGame(cfg);
            if (policies.Length != Game.N) throw new ArgumentException($"{policies.Length} policies for {Game.N} players.");
            Policies = policies;
            for (int p = 0; p < Game.N; p++) policies[p].Reset(p, Game.N, Rng.Mix(Game.Config.Seed, (ulong)(p + 1)));
        }

        public static OutbreakRunner Create(OutbreakConfig cfg, IEnumerable<string> policyNames) =>
            new OutbreakRunner(cfg, policyNames.Select(OutbreakPolicyFactory.Create).ToArray());

        /// <summary>One decision. False when the game is over.</summary>
        public bool Step()
        {
            if (Game.IsOver) return false;
            Game.GetLegalActions(_legal);
            int p = Game.CurrentPlayer;
            var obs = new OutbreakObservation(Game, p);
            var a = Policies[p].Choose(obs, _legal, out string why);
            if (!Game.Apply(a)) throw new InvalidOperationException($"Policy {Policies[p].Name} (seat {p}) chose an illegal action: {a}");
            Actions.Add(a);
            LastAction = a; LastActor = p; LastExplanation = RecordExplanations ? why : null;
            return true;
        }

        public void RunToEnd() { while (Step()) { } }
    }

    /// <summary>A saved game: configuration, policy names and every action. Rebuilding replays the actions exactly.</summary>
    public sealed class OutbreakReplay
    {
        public const string Magic = "OUTBREAK-REPLAY 1";
        public OutbreakConfig Config;
        public string[] Policies;
        public List<OAction> Actions = new List<OAction>();
        public ulong FinalHash;

        public static OutbreakReplay From(OutbreakRunner r) => new OutbreakReplay
        {
            Config = r.Game.Config.Clone(),
            Policies = r.Policies.Select(p => p.Name).ToArray(),
            Actions = new List<OAction>(r.Actions),
            FinalHash = r.Game.StateHash(),
        };

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Magic);
            sb.AppendLine("config " + ConfigText.Write(Config));
            sb.AppendLine("policies " + string.Join(",", Policies));
            sb.AppendLine("final " + FinalHash.ToString("x16"));
            sb.AppendLine("actions " + Actions.Count);
            foreach (var a in Actions) sb.AppendLine(a.ToString());
            return sb.ToString();
        }

        public static OutbreakReplay Parse(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != Magic) throw new FormatException("Not an Outbreak replay.");
            var r = new OutbreakReplay();
            int i = 1;
            for (; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.StartsWith("config ")) r.Config = ConfigText.Read(l.Substring(7));
                else if (l.StartsWith("policies ")) r.Policies = l.Substring(9).Split(',');
                else if (l.StartsWith("final ")) r.FinalHash = Convert.ToUInt64(l.Substring(6), 16);
                else if (l.StartsWith("actions ")) { i++; break; }
            }
            for (; i < lines.Length; i++) if (lines[i].Trim().Length > 0) r.Actions.Add(OAction.Parse(lines[i]));
            return r;
        }

        /// <summary>Replays every action on a new game. Throws if any action is refused.</summary>
        public OutbreakGame Rebuild()
        {
            var g = new OutbreakGame(Config);
            for (int k = 0; k < Actions.Count; k++)
                if (!g.Apply(Actions[k])) throw new InvalidOperationException($"Replay action {k} ({Actions[k]}) was refused.");
            return g;
        }
    }

    /// <summary>One line of key=value pairs for every public configuration field (replays, CSV, experiment logs).</summary>
    public static class ConfigText
    {
        private static readonly FieldInfo[] Fields = typeof(OutbreakConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public static string Write(OutbreakConfig c)
        {
            var parts = new List<string>();
            foreach (var f in Fields)
            {
                object v = f.GetValue(c);
                string s = v is int[] arr ? string.Join("/", arr) : v == null ? "-" : Convert.ToString(v, CultureInfo.InvariantCulture);
                parts.Add(f.Name + "=" + s);
            }
            return string.Join(" ", parts);
        }

        public static OutbreakConfig Read(string text)
        {
            var c = new OutbreakConfig();
            foreach (var part in text.Split(' '))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                Set(c, part.Substring(0, eq), part.Substring(eq + 1));
            }
            return c;
        }

        /// <summary>Sets one field by name (also used by the CLI's --set name=value options).</summary>
        public static void Set(OutbreakConfig c, string name, string value)
        {
            var f = Fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("Unknown Outbreak setting: " + name);
            if (f.FieldType == typeof(int[])) f.SetValue(c, value == "-" ? null : value.Split('/').Select(int.Parse).ToArray());
            else if (f.FieldType == typeof(int)) f.SetValue(c, int.Parse(value, CultureInfo.InvariantCulture));
            else if (f.FieldType == typeof(ulong)) f.SetValue(c, ulong.Parse(value, CultureInfo.InvariantCulture));
            else if (f.FieldType == typeof(bool)) f.SetValue(c, bool.Parse(value));
            else throw new ArgumentException("Unsupported setting type: " + name);
        }
    }

    /// <summary>Per-game results for the laboratory (one CSV row each).</summary>
    public sealed class OutbreakRecord
    {
        public ulong Seed; public int Players, Surges; public string Policies, Roles;
        public bool Won, Truncated; public Defeat Defeat;
        public int Turns, Cures, Eradications, Outbreaks, CubesTreated, Actions, Shares, HospitalsBuilt, EventsPlayed, Prevented, SurgesDrawn;
        public double Ms;

        public static OutbreakRecord From(OutbreakRunner r, double ms)
        {
            var g = r.Game;
            int erad = 0; for (int x = 0; x < Strain.Count; x++) if (g.Eradicated[x]) erad++;
            return new OutbreakRecord
            {
                Seed = g.Config.Seed, Players = g.N, Surges = g.Config.Surges,
                Policies = string.Join("|", r.Policies.Select(p => p.Name)),
                Roles = string.Join("|", g.Role.Select(x => Core.Roles.Names[x])),
                Won = g.Won, Truncated = g.Truncated, Defeat = g.Defeat,
                Turns = g.Turn, Cures = g.CuredCount, Eradications = erad, Outbreaks = g.Outbreaks,
                CubesTreated = g.CubesTreated, Actions = g.ActionCount, Shares = g.Shares, HospitalsBuilt = g.HospitalsBuilt,
                EventsPlayed = g.EventsPlayed, Prevented = g.CubesPrevented, SurgesDrawn = g.SurgesDrawn, Ms = ms,
            };
        }

        public const string CsvHeader = "seed,players,surges,policies,roles,won,defeat,truncated,turns,cures,eradications,outbreaks,cubes_treated,actions,shares,hospitals_built,events_played,cubes_prevented,surges_drawn,ms";
        public string ToCsv() => string.Join(",", Seed, Players, Surges, Policies, Roles, Won ? 1 : 0, Defeat, Truncated ? 1 : 0, Turns, Cures, Eradications,
            Outbreaks, CubesTreated, Actions, Shares, HospitalsBuilt, EventsPlayed, Prevented, SurgesDrawn, Ms.ToString("0.00", CultureInfo.InvariantCulture));
    }

    /// <summary>Summary statistics over many records.</summary>
    public static class OutbreakStats
    {
        public static string Summary(IList<OutbreakRecord> recs)
        {
            if (recs.Count == 0) return "no games";
            var sb = new StringBuilder();
            int n = recs.Count;
            double Pct(int k) => 100.0 * k / n;
            int won = recs.Count(r => r.Won);
            sb.AppendLine($"games {n}: won {won} ({Pct(won):0.0}%), lost to outbreaks {Pct(recs.Count(r => r.Defeat == Defeat.Outbreaks)):0.0}%, " +
                          $"to cubes {Pct(recs.Count(r => r.Defeat == Defeat.Cubes)):0.0}%, to the player deck {Pct(recs.Count(r => r.Defeat == Defeat.PlayerDeck)):0.0}%, " +
                          $"truncated {recs.Count(r => r.Truncated)}");
            sb.AppendLine($"means: turns {recs.Average(r => r.Turns):0.0}, cures {recs.Average(r => r.Cures):0.00}, eradications {recs.Average(r => r.Eradications):0.00}, " +
                          $"outbreaks {recs.Average(r => r.Outbreaks):0.00}, cubes treated {recs.Average(r => r.CubesTreated):0.0}, actions {recs.Average(r => r.Actions):0.0}, " +
                          $"shares {recs.Average(r => r.Shares):0.00}, hospitals built {recs.Average(r => r.HospitalsBuilt):0.00}, events {recs.Average(r => r.EventsPlayed):0.00}, " +
                          $"cubes prevented {recs.Average(r => r.Prevented):0.0}");
            sb.AppendLine($"time per game {recs.Average(r => r.Ms):0.0} ms");
            foreach (var grp in recs.GroupBy(r => r.Players).OrderBy(x => x.Key))
                sb.AppendLine($"  {grp.Key} players: {grp.Count()} games, won {100.0 * grp.Count(r => r.Won) / grp.Count():0.0}%");
            foreach (var grp in recs.GroupBy(r => r.Surges).OrderBy(x => x.Key))
                sb.AppendLine($"  {grp.Key} surges: {grp.Count()} games, won {100.0 * grp.Count(r => r.Won) / grp.Count():0.0}%");
            foreach (var grp in recs.GroupBy(r => r.Policies).OrderBy(x => x.Key))
                sb.AppendLine($"  team {grp.Key}: {grp.Count()} games, won {100.0 * grp.Count(r => r.Won) / grp.Count():0.0}%");
            // Role effectiveness: win rate of games that include each role, against the overall rate.
            sb.AppendLine("  role present -> win rate (overall " + Pct(won).ToString("0.0") + "%):");
            for (int role = 0; role < Core.Roles.Count; role++)
            {
                string name = Core.Roles.Names[role];
                var with = recs.Where(r => r.Roles.Split('|').Contains(name)).ToList();
                if (with.Count > 0) sb.AppendLine($"    {name,-14} {with.Count,6} games, won {100.0 * with.Count(r => r.Won) / with.Count:0.0}%");
            }
            return sb.ToString();
        }
    }
}
