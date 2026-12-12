using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Cradle.AI;
using Cradle.Core;
using Rng = Catan.Core.Rng;

namespace Cradle.Runner
{
    /// <summary>Drives one game: asks the deciding seat's policy for an action and applies it.</summary>
    public sealed class CradleRunner
    {
        public readonly CradleGame Game;
        public readonly ICradlePolicy[] Policies;   // one per seat; null for the neutral seat
        public readonly List<CAction> Actions = new List<CAction>(256);
        public CAction LastAction { get; private set; }
        public int LastActor { get; private set; } = -1;
        public string LastExplanation { get; private set; }
        public bool RecordExplanations = true;
        private readonly List<CAction> _legal = new List<CAction>(128);

        public CradleRunner(CradleConfig cfg, ICradlePolicy[] players)
        {
            Game = new CradleGame(cfg);
            if (players.Length != Game.Players) throw new ArgumentException($"{players.Length} policies for {Game.Players} players.");
            Policies = new ICradlePolicy[Game.N];
            for (int p = 0; p < Game.Players; p++)
            {
                Policies[p] = players[p];
                players[p].Reset(p, Game.Players, Rng.Mix(Game.Config.Seed, (ulong)(p + 1)));
            }
        }

        public static CradleRunner Create(CradleConfig cfg, IEnumerable<string> policyNames) =>
            new CradleRunner(cfg, policyNames.Select(CradlePolicyFactory.Create).ToArray());

        /// <summary>One decision. False when the game is over.</summary>
        public bool Step()
        {
            if (Game.IsOver) return false;
            Game.GetLegalActions(_legal);
            int p = Game.CurrentPlayer;
            string why = null;
            CAction a;
            if (_legal.Count == 1) a = _legal[0];            // a forced move is not shown to the policy
            else a = Policies[p].Choose(new CradleObservation(Game, p), _legal, out why);
            if (!_legal.Contains(a)) throw new InvalidOperationException($"Policy {Policies[p].Name} (seat {p}) chose an illegal action: {a}");
            Game.ApplyTrusted(a);
            Actions.Add(a);
            LastAction = a; LastActor = p;
            LastExplanation = RecordExplanations ? why : null;
            return true;
        }

        public void RunToEnd() { while (Step()) { } }

        public string[] PolicyNames => Enumerable.Range(0, Game.Players).Select(p => Policies[p].Name).ToArray();
    }

    /// <summary>A saved game: configuration, policy names and every action. Rebuilding replays the actions exactly.</summary>
    public sealed class CradleReplay
    {
        public const string Magic = "CRADLE-REPLAY 1";
        public CradleConfig Config;
        public string[] Policies;
        public List<CAction> Actions = new List<CAction>();
        public ulong FinalHash;

        public static CradleReplay From(CradleRunner r) => new CradleReplay
        {
            Config = r.Game.Config.Clone(), Policies = r.PolicyNames, Actions = new List<CAction>(r.Actions), FinalHash = r.Game.StateHash(),
        };

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Magic);
            sb.AppendLine("config " + CradleConfigText.Write(Config));
            sb.AppendLine("policies " + string.Join(",", Policies));
            sb.AppendLine("final " + FinalHash.ToString("x16"));
            sb.AppendLine("actions " + Actions.Count);
            foreach (var a in Actions) sb.AppendLine(a.ToString());
            return sb.ToString();
        }

        public static CradleReplay Parse(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != Magic) throw new FormatException("Not a Cradle replay.");
            var r = new CradleReplay();
            int i = 1;
            for (; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.StartsWith("config ")) r.Config = CradleConfigText.Read(l.Substring(7));
                else if (l.StartsWith("policies ")) r.Policies = l.Substring(9).Split(',');
                else if (l.StartsWith("final ")) r.FinalHash = Convert.ToUInt64(l.Substring(6), 16);
                else if (l.StartsWith("actions ")) { i++; break; }
            }
            for (; i < lines.Length; i++) if (lines[i].Trim().Length > 0) r.Actions.Add(CAction.Parse(lines[i]));
            return r;
        }

        /// <summary>Replays every action on a new game. Throws if any action is refused.</summary>
        public CradleGame Rebuild(int count = -1)
        {
            var g = new CradleGame(Config);
            int n = count < 0 ? Actions.Count : Math.Min(count, Actions.Count);
            for (int k = 0; k < n; k++)
                if (!g.Apply(Actions[k])) throw new InvalidOperationException($"Replay action {k} ({Actions[k]}) was refused.");
            return g;
        }
    }

    /// <summary>One line of key=value pairs for every public configuration field (replays, CSV, --set).</summary>
    public static class CradleConfigText
    {
        private static readonly FieldInfo[] Fields = typeof(CradleConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public static string Write(CradleConfig c) => string.Join(" ", Fields.Select(f =>
        {
            object v = f.GetValue(c);
            string s = v is int[] arr ? string.Join("/", arr) : v == null ? "-" : Convert.ToString(v, CultureInfo.InvariantCulture);
            return f.Name + "=" + s;
        }));

        public static CradleConfig Read(string text)
        {
            var c = new CradleConfig();
            if (!text.Contains("Leaders=")) c.Leaders = false;   // saved before the leaders module (12 Dec 2026)
            foreach (var part in text.Split(' '))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) Set(c, part.Substring(0, eq), part.Substring(eq + 1));
            }
            return c;
        }

        public static void Set(CradleConfig c, string name, string value)
        {
            var f = Fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("Unknown Cradle setting: " + name);
            if (f.FieldType == typeof(int[])) f.SetValue(c, value == "-" ? null : value.Split('/').Select(int.Parse).ToArray());
            else if (f.FieldType == typeof(int)) f.SetValue(c, int.Parse(value, CultureInfo.InvariantCulture));
            else if (f.FieldType == typeof(ulong)) f.SetValue(c, ulong.Parse(value, CultureInfo.InvariantCulture));
            else if (f.FieldType == typeof(bool)) f.SetValue(c, bool.Parse(value));
            else throw new ArgumentException("Unsupported setting type: " + name);
        }
    }
}
