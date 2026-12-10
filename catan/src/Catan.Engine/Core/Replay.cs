using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Catan.Core
{
    /// <summary>
    /// A replay is the game configuration plus every applied action (and the AI's explanation for it).
    /// Re-applying the actions to a new <see cref="Game"/> with the same configuration reproduces the game
    /// exactly, including dice, because all randomness comes from the seeded engine generator.
    /// Plain text: one header field per line, then one "a" line per action.
    /// </summary>
    public sealed class Replay
    {
        public GameConfig Config = new GameConfig();
        public string[] Policies = new string[0];
        public readonly List<GameAction> Actions = new List<GameAction>();
        public readonly List<string> Explanations = new List<string>();
        public int ForcedTruncation = -1;   // runner-level truncation reason, if any
        public ulong FinalHash;
        public int Winner = -1;

        public const string Magic = "CATAN-REPLAY 1";

        public void Save(string path) => File.WriteAllText(path, ToText());

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append(Magic).Append('\n');
            sb.Append("players ").Append(Config.Players).Append('\n');
            sb.Append("seed ").Append(Config.Seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("layout ").Append(Config.Layout).Append('\n');
            sb.Append("maxturns ").Append(Config.MaxTurns).Append('\n');
            sb.Append("maxactions ").Append(Config.MaxActions).Append('\n');
            for (int p = 0; p < Policies.Length; p++) sb.Append("policy ").Append(p).Append(' ').Append(Policies[p]).Append('\n');
            for (int i = 0; i < Actions.Count; i++)
            {
                sb.Append("a ").Append(Actions[i].Serialize());
                string why = i < Explanations.Count ? Explanations[i] : null;
                if (!string.IsNullOrEmpty(why)) sb.Append(" | ").Append(why.Replace('\n', ' '));
                sb.Append('\n');
            }
            if (ForcedTruncation >= 0) sb.Append("forcetruncate ").Append(ForcedTruncation).Append('\n');
            sb.Append("result ").Append(Winner).Append(' ').Append(FinalHash.ToString(CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }

        public static Replay Load(string path) => Parse(File.ReadAllText(path));

        public static Replay Parse(string text)
        {
            var r = new Replay();
            var pol = new List<string>();
            var lines = text.Replace("\r", "").Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != Magic) throw new FormatException("Not a CATAN replay.");
            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Length == 0) continue;
                int sp = line.IndexOf(' ');
                string key = sp < 0 ? line : line.Substring(0, sp), rest = sp < 0 ? "" : line.Substring(sp + 1);
                switch (key)
                {
                    case "players": r.Config.Players = int.Parse(rest, CultureInfo.InvariantCulture); break;
                    case "seed": r.Config.Seed = ulong.Parse(rest, CultureInfo.InvariantCulture); break;
                    case "layout": r.Config.Layout = (BoardLayout)Enum.Parse(typeof(BoardLayout), rest); break;
                    case "maxturns": r.Config.MaxTurns = int.Parse(rest, CultureInfo.InvariantCulture); break;
                    case "maxactions": r.Config.MaxActions = int.Parse(rest, CultureInfo.InvariantCulture); break;
                    case "policy":
                    {
                        int s2 = rest.IndexOf(' ');
                        pol.Add(rest.Substring(s2 + 1));
                        break;
                    }
                    case "a":
                    {
                        int bar = rest.IndexOf(" | ", StringComparison.Ordinal);
                        string act = bar < 0 ? rest : rest.Substring(0, bar);
                        r.Actions.Add(GameAction.Parse(act.Trim()));
                        r.Explanations.Add(bar < 0 ? null : rest.Substring(bar + 3));
                        break;
                    }
                    case "forcetruncate": r.ForcedTruncation = int.Parse(rest, CultureInfo.InvariantCulture); break;
                    case "result":
                    {
                        var p = rest.Split(' ');
                        r.Winner = int.Parse(p[0], CultureInfo.InvariantCulture);
                        r.FinalHash = ulong.Parse(p[1], CultureInfo.InvariantCulture);
                        break;
                    }
                }
            }
            r.Policies = pol.ToArray();
            return r;
        }

        /// <summary>Re-simulate the replay into a fresh game. Throws if any recorded action is illegal.</summary>
        public Game Rebuild(int upToAction = int.MaxValue)
        {
            var g = new Game(Config);
            int n = Math.Min(upToAction, Actions.Count);
            for (int i = 0; i < n; i++)
                if (!g.Apply(Actions[i])) throw new InvalidOperationException($"Replay action {i} ({Actions[i]}) is illegal.");
            if (n == Actions.Count && ForcedTruncation >= 0) g.ForceTruncate(ForcedTruncation);
            return g;
        }

        public static Replay From(Runner.GameRunner runner, string[] policyNames)
        {
            var r = new Replay { Config = runner.Game.Config.Clone(), Policies = policyNames };
            r.Actions.AddRange(runner.Actions);
            r.Explanations.AddRange(runner.Explanations);
            var g = runner.Game;
            bool engineTruncated = false;
            foreach (var e in g.Log) if (e.Type == EventType.GameTruncated && e.A != 2) engineTruncated = true;
            if (g.Truncated && !engineTruncated) r.ForcedTruncation = 2;
            r.Winner = g.Winner;
            r.FinalHash = g.StateHash();
            return r;
        }
    }
}
