using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace Catan.AI
{
    /// <summary>
    /// Tunable weights for <see cref="HeuristicPolicy"/>. Every public field can be set from a text file of
    /// <c>Name = value</c> lines (resource weights as <c>Brick = 1.0</c> etc.), so strategies can be tried
    /// without changing code. <see cref="ToText"/> writes the same format.
    /// </summary>
    public sealed class HeuristicWeights
    {
        public string Name = "Balanced";

        // Value of one pip (1/36 chance per roll) of production, per resource.
        public double Brick = 1.0, Wood = 1.0, Wool = 0.8, Wheat = 1.0, Ore = 0.9;

        public double DiversityBonus = 1.5;       // per resource type a new settlement adds to my production
        public double GenericHarbourBonus = 1.0;
        public double SpecificHarbourBonus = 1.5; // scaled by my production of that resource
        public double CityBias = 4.0;
        public double SettlementBias = 5.0;
        public double RoadBias = 0.5;
        public double ExpansionWeight = 0.35;     // value of a road as a fraction of the spot it leads to
        public double DevCardBias = 3.0;
        public double LongestRoadBias = 2.0;
        public double LargestArmyBias = 2.0;
        public double LeaderTargetWeight = 1.0;   // robber: extra weight on hurting the leader
        public double TradeAcceptMargin = 0.2;    // accept if value received exceeds value given by this
        public double MonopolyMinCards = 3;
        public double SaveForGoal = 1.0;          // reluctance to spend cards the current goal needs
        public int MaxProposalsPerTurn = 2;
        public int RefuseTradesWithPlayersAtVp = 8;

        public double[] ResourceWeights => new[] { Brick, Wood, Wool, Wheat, Ore };

        public static HeuristicWeights Balanced() => new HeuristicWeights();

        public static HeuristicWeights Expansionist() => new HeuristicWeights
        {
            Name = "Expansionist",
            Brick = 1.3, Wood = 1.3, Wool = 0.8, Wheat = 0.9, Ore = 0.6,
            SettlementBias = 7.0, CityBias = 2.5, RoadBias = 1.2, ExpansionWeight = 0.5,
            DevCardBias = 1.5, LongestRoadBias = 4.0, LargestArmyBias = 1.0
        };

        public static HeuristicWeights Development() => new HeuristicWeights
        {
            Name = "Development",
            Brick = 0.7, Wood = 0.7, Wool = 1.1, Wheat = 1.3, Ore = 1.4,
            SettlementBias = 3.5, CityBias = 6.0, RoadBias = 0.2, ExpansionWeight = 0.25,
            DevCardBias = 5.5, LongestRoadBias = 0.5, LargestArmyBias = 4.0
        };

        public static HeuristicWeights Preset(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "balanced": return Balanced();
                case "expansionist": return Expansionist();
                case "development": return Development();
                default: return null;
            }
        }

        public static HeuristicWeights Load(string path) => Parse(File.ReadAllText(path));

        public static HeuristicWeights Parse(string text)
        {
            var w = new HeuristicWeights();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) throw new FormatException("Expected 'Name = value': " + line);
                string key = line.Substring(0, eq).Trim(), val = line.Substring(eq + 1).Trim();
                if (key.Equals("Preset", StringComparison.OrdinalIgnoreCase))
                {
                    w = Preset(val) ?? throw new FormatException("Unknown preset " + val);
                    continue;
                }
                var f = typeof(HeuristicWeights).GetField(key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                        ?? throw new FormatException("Unknown weight: " + key);
                if (f.FieldType == typeof(double)) f.SetValue(w, double.Parse(val, CultureInfo.InvariantCulture));
                else if (f.FieldType == typeof(int)) f.SetValue(w, int.Parse(val, CultureInfo.InvariantCulture));
                else f.SetValue(w, val);
            }
            return w;
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            foreach (var f in typeof(HeuristicWeights).GetFields(BindingFlags.Public | BindingFlags.Instance))
                sb.Append(f.Name).Append(" = ").Append(Convert.ToString(f.GetValue(this), CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }
    }
}
