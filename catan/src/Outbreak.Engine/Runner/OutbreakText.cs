using Outbreak.Core;

namespace Outbreak.Runner
{
    /// <summary>Plain-English text for actions, cards and events (CLI, explanations, viewer).</summary>
    public static class OutbreakText
    {
        public static string City(int c) => c >= 0 && c < Network.World.CityCount ? Network.World.Names[c] : "?";

        public static string Card(int c)
        {
            if (c == Cards.Surge) return "Surge";
            if (Cards.IsEvent(c)) return Cards.EventNames[c - Cards.Cities];
            return City(c) + " (" + Strain.Names[Network.World.Region[c]] + ")";
        }

        public static string Player(int p, OutbreakGame g, string[] names = null) =>
            names != null && p >= 0 && p < names.Length ? names[p] : (p >= 0 && g != null ? $"P{p + 1} {Roles.Names[g.Role[p]]}" : "?");

        public static string Action(OAction a, OutbreakGame g, string[] names = null)
        {
            switch (a.Type)
            {
                case ActionType.Move: return "move to " + City(a.Arg);
                case ActionType.DirectFlight: return a.Arg == a.Arg2 ? "fly direct to " + City(a.Arg) : $"fly to {City(a.Arg)} using {City(a.Arg2)}";
                case ActionType.OpenFlight: return "open flight to " + City(a.Arg);
                case ActionType.HospitalHop: return "hospital hop to " + City(a.Arg);
                case ActionType.BuildHospital: return "build a hospital" + (a.Arg2 >= 0 ? " (moved from " + City(a.Arg2) + ")" : "") + " using " + City(a.Arg);
                case ActionType.Treat: return "treat " + Strain.Names[a.Arg];
                case ActionType.Give: return $"give {City(a.Arg)} to {Player(a.Arg2, g, names)}";
                case ActionType.Take: return $"take {City(a.Arg)} from {Player(a.Arg2, g, names)}";
                case ActionType.Cure: return "discover the " + Strain.Names[a.Arg] + " cure";
                case ActionType.CoordinatorMove: return $"move {Player(a.Arg, g, names)} to {City(a.Arg2)}";
                case ActionType.CoordinatorSwap: return $"swap places with {Player(a.Arg, g, names)}";
                case ActionType.Pass: return g != null && g.Phase == Phase.Actions ? "end the action step" : "pass";
                case ActionType.Discard: return "discard " + Card(a.Arg);
                case ActionType.PlayEvent:
                    switch (a.Arg)
                    {
                        case Cards.EmergencyFlight: return $"play Emergency Flight: {Player(a.Arg2, g, names)} to {City(a.Arg3)}";
                        case Cards.FieldClinic: return "play Field Clinic in " + City(a.Arg2) + (a.Arg3 >= 0 ? " (moved from " + City(a.Arg3) + ")" : "");
                        case Cards.Lockdown: return "play Lockdown";
                        case Cards.QuarantineOrder: return "play Quarantine Order on " + City(a.Arg2);
                        case Cards.RapidResponse:
                            return "play Rapid Response in " + City(a.Arg2) + ": " + Strain.Names[a.Arg3] + (a.Arg4 >= 0 ? " and " + Strain.Names[a.Arg4] : "");
                    }
                    break;
            }
            return a.ToString();
        }

        public static string Event(OEvent e, OutbreakGame g, string[] names = null)
        {
            string P() => Player(e.Player, g, names);
            switch (e.Type)
            {
                case OEventType.GameStarted: return $"Game starts; {Player(e.A, g, names)} goes first.";
                case OEventType.RoleAssigned: return $"{P()} is the {Roles.Names[e.A]}.";
                case OEventType.Infected: return $"{City(e.A)}: +{e.C} {Strain.Names[e.B]}";
                case OEventType.Outbreak: return $"OUTBREAK in {City(e.A)} ({Strain.Names[e.B]}), {e.C} so far";
                case OEventType.PlacementPrevented: return $"{City(e.A)} is protected: no {Strain.Names[e.B]} placed";
                case OEventType.TurnStarted: return $"--- Turn {e.A}: {P()} ---";
                case OEventType.Moved: return $"{P()} moves {City(e.A)} -> {City(e.B)}";
                case OEventType.HospitalBuilt: return $"{P()} builds a hospital in {City(e.A)}" + (e.B >= 0 ? $" (moved from {City(e.B)})" : "");
                case OEventType.Treated: return $"{P()} treats {e.C} {Strain.Names[e.B]} in {City(e.A)}";
                case OEventType.Shared: return $"{P()} gives {City(e.B)} to {Player(e.A, g, names)}";
                case OEventType.Cured: return $"{P()} discovers the {Strain.Names[e.A]} cure!";
                case OEventType.Eradicated: return $"{Strain.Names[e.A]} is eradicated.";
                case OEventType.CardDrawn: return $"{P()} draws {Card(e.A)}";
                case OEventType.Surge: return $"SURGE: {City(e.A)} gets 3 cubes; spread rate now {e.B}";
                case OEventType.Discarded: return $"{P()} discards {Card(e.A)}";
                case OEventType.EventPlayed: return $"{P()} plays {Card(e.A)}";
                case OEventType.SpreadSkipped: return $"Lockdown: {e.A} spread card(s) skipped";
                case OEventType.TurnEnded: return null;
                case OEventType.CityHospital: return $"A CATAN city makes {City(e.A)} a hospital" + (e.B == 1 ? " (its standalone hospital returns to the supply)." : ".");
                case OEventType.CityHospitalRemoved:
                    return e.B == 2 ? $"No hospital is left, so one returns to {City(e.A)}."
                         : $"A new CATAN game begins: {City(e.A)} is no longer a city hospital" + (e.B == 1 ? " (its standalone hospital is back)." : ".");
                case OEventType.Won: return "All four cures found: the team wins!";
                case OEventType.Lost: return "The team loses: " + (Defeat)e.A switch
                {
                    Defeat.Outbreaks => "too many outbreaks.",
                    Defeat.Cubes => "a strain ran out of cubes.",
                    Defeat.PlayerDeck => "the player deck ran out.",
                    _ => "?",
                };
                case OEventType.Truncated: return "Safety limit reached: game stopped.";
            }
            return e.ToString();
        }
    }
}
