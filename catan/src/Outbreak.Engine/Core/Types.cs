using System;

namespace Outbreak.Core
{
    /// <summary>Strains, one per region: 0 Green (Americas), 1 Violet (Europe), 2 Amber (Africa and the Middle East), 3 Teal (Asia-Pacific).</summary>
    public static class Strain
    {
        public const int Count = 4;
        public static readonly string[] Names = { "Green", "Violet", "Amber", "Teal" };
    }

    public enum Role { FieldSurgeon = 0, Geneticist = 1, Courier = 2, Coordinator = 3, Builder = 4, Sentinel = 5, Navigator = 6 }

    public static class Roles
    {
        public const int Count = 7;
        public static readonly string[] Names = { "Field Surgeon", "Geneticist", "Courier", "Coordinator", "Builder", "Sentinel", "Navigator" };
    }

    /// <summary>Player cards: 0..47 city cards (card id = city id), then the five events.</summary>
    public static class Cards
    {
        public const int Cities = 48;
        public const int EmergencyFlight = 48, FieldClinic = 49, Lockdown = 50, QuarantineOrder = 51, RapidResponse = 52;
        public const int Count = 53;
        public const int Surge = -1;   // in the player deck only; never held
        public static bool IsEvent(int c) => c >= Cities && c < Count;
        public static readonly string[] EventNames = { "Emergency Flight", "Field Clinic", "Lockdown", "Quarantine Order", "Rapid Response" };
    }

    /// <summary>Who must decide now, and what kind of decision it is.</summary>
    public enum Phase
    {
        Actions,       // the active player chooses an action (or plays one of their events, or passes)
        Discard,       // a player above the hand limit discards a card or plays an event
        EventWindow,   // a player holding events may play one or pass
        GameOver,
    }

    /// <summary>Which intervention point an <see cref="Phase.EventWindow"/> is (RULES section 9).</summary>
    public enum WindowPoint { None, AfterActions, BetweenDraws, Recycle, BeforeSpread }

    public enum ActionType : byte
    {
        Move,            // Arg = city
        DirectFlight,    // Arg = city, Arg2 = card discarded (the city's card, or for the Navigator any card of its colour)
        OpenFlight,      // Arg = city
        HospitalHop,     // Arg = city
        BuildHospital,   // Arg = card discarded, Arg2 = city whose hospital is moved here (-1 if one is in supply)
        Treat,           // Arg = strain
        Give,            // Arg = card, Arg2 = receiving player
        Take,            // Arg = card, Arg2 = player giving it
        Cure,            // Arg = strain, Mask = the cards discarded
        CoordinatorMove, // Arg = player moved, Arg2 = city (neighbour of that player's city)
        CoordinatorSwap, // Arg = player swapped with
        Pass,            // end the action step / end the event window for this player
        PlayEvent,       // Arg = event card, Arg2/Arg3/Arg4 = targets (see OutbreakGame.ApplyEvent)
        Discard,         // Arg = card
    }

    /// <summary>One decision. Small value type; Mask is a set of card ids (bit i = card i).</summary>
    public readonly struct OAction : IEquatable<OAction>
    {
        /// <summary>Number of <see cref="ActionType"/> values.</summary>
        public const int TypeCount = (int)ActionType.Discard + 1;
        public readonly ActionType Type;
        public readonly int Arg, Arg2, Arg3, Arg4;
        public readonly ulong Mask;

        public OAction(ActionType type, int arg = 0, int arg2 = -1, int arg3 = -1, int arg4 = -1, ulong mask = 0)
        { Type = type; Arg = arg; Arg2 = arg2; Arg3 = arg3; Arg4 = arg4; Mask = mask; }

        public bool Equals(OAction o) => Type == o.Type && Arg == o.Arg && Arg2 == o.Arg2 && Arg3 == o.Arg3 && Arg4 == o.Arg4 && Mask == o.Mask;
        public override bool Equals(object obj) => obj is OAction o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Type, Arg, Arg2, Arg3, Arg4, Mask);
        public override string ToString() => $"{Type} {Arg} {Arg2} {Arg3} {Arg4} {Mask:x}";

        public static OAction Parse(string s)
        {
            var p = s.Trim().Split(' ');
            return new OAction((ActionType)Enum.Parse(typeof(ActionType), p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]),
                               Convert.ToUInt64(p[5], 16));
        }
    }

    public enum Defeat { None, Outbreaks, Cubes, PlayerDeck }

    public enum OEventType : byte
    {
        GameStarted,       // A = first player
        RoleAssigned,      // Player, A = role
        Infected,          // A = city, B = strain, C = cubes added
        Outbreak,          // A = city, B = strain, C = outbreak count after
        PlacementPrevented,// A = city, B = strain (Sentinel or Quarantine Order)
        TurnStarted,       // Player, A = turn number
        Moved,             // Player, A = from, B = to, C = action type
        HospitalBuilt,     // Player, A = city, B = city it was moved from (-1)
        Treated,           // Player, A = city, B = strain, C = cubes removed
        Shared,            // Player (giver), A = receiver, B = card
        Cured,             // Player, A = strain
        Eradicated,        // A = strain
        CardDrawn,         // Player, A = card (-1 surge)
        Surge,             // A = city struck, B = spread rate after
        Discarded,         // Player, A = card
        EventPlayed,       // Player, A = event card, B/C = main targets
        SpreadSkipped,     // A = cards skipped (Lockdown)
        TurnEnded,         // Player
        Won,
        Lost,              // A = (int)Defeat
        Truncated,
        CityHospital,      // combined game: A = city, B = 1 if a standalone hospital there went back to the supply
        CityHospitalRemoved, // three-game match: a new CATAN game began and the CATAN city at A is no longer a hospital; B = 1 the standalone hospital it had replaced is back, 2 a hospital returned to the start city
    }

    public readonly struct OEvent
    {
        public readonly OEventType Type;
        public readonly int Player, A, B, C, Turn;
        public OEvent(OEventType t, int player, int a, int b, int c, int turn) { Type = t; Player = player; A = a; B = b; C = c; Turn = turn; }
        public override string ToString() => $"[t{Turn}] {Type} p{Player} {A} {B} {C}";
    }
}
