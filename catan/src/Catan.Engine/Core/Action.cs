using System;
using System.Text;

namespace Catan.Core
{
    public enum ActionType : byte
    {
        RollDice,
        EndTurn,
        PlaceSettlement,   // Arg = vertex (setup or paid build)
        PlaceRoad,         // Arg = edge (setup, paid build, or free from Road Building)
        BuildCity,         // Arg = vertex
        BuyDevCard,
        PlayKnight,
        PlayRoadBuilding,
        PlayYearOfPlenty,
        PlayMonopoly,      // Arg = resource
        TakeResource,      // Arg = resource (Year of Plenty pick)
        Discard,           // Arg = resource (one card)
        MoveRobber,        // Arg = hex
        StealFrom,         // Arg = player
        MaritimeTrade,     // Arg = give resource, Arg2 = get resource (ratio is the best the player has)
        ProposeTrade,      // Give / Get = packed bundles
        AcceptTrade,
        RejectTrade,
        ConfirmTrade,      // Arg = partner player
        CancelTrade
    }

    /// <summary>
    /// One decision. A small value type so legal-action lists don't allocate per action.
    /// Bundles (used only by ProposeTrade) are packed as five 6-bit counts.
    /// </summary>
    public readonly struct GameAction : IEquatable<GameAction>
    {
        public readonly ActionType Type;
        public readonly int Arg;
        public readonly int Arg2;
        public readonly int Give;
        public readonly int Get;

        public GameAction(ActionType type, int arg = 0, int arg2 = 0, int give = 0, int get = 0)
        { Type = type; Arg = arg; Arg2 = arg2; Give = give; Get = get; }

        public static GameAction Simple(ActionType t) => new GameAction(t);
        public static GameAction Propose(int[] give, int[] get) => new GameAction(ActionType.ProposeTrade, 0, 0, Bundle.Pack(give), Bundle.Pack(get));

        public bool Equals(GameAction o) => Type == o.Type && Arg == o.Arg && Arg2 == o.Arg2 && Give == o.Give && Get == o.Get;
        public override bool Equals(object obj) => obj is GameAction a && Equals(a);
        public override int GetHashCode() => ((int)Type * 397) ^ (Arg * 31 + Arg2) ^ (Give * 17) ^ (Get * 13);

        /// <summary>Compact, round-trippable text form used in replays.</summary>
        public string Serialize() => $"{(int)Type}:{Arg}:{Arg2}:{Give}:{Get}";

        public static GameAction Parse(string s)
        {
            var p = s.Split(':');
            return new GameAction((ActionType)int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4]));
        }

        public override string ToString()
        {
            switch (Type)
            {
                case ActionType.PlaceSettlement: return $"PlaceSettlement(v{Arg})";
                case ActionType.PlaceRoad: return $"PlaceRoad(e{Arg})";
                case ActionType.BuildCity: return $"BuildCity(v{Arg})";
                case ActionType.PlayMonopoly: return $"PlayMonopoly({Res.Names[Arg]})";
                case ActionType.TakeResource: return $"TakeResource({Res.Names[Arg]})";
                case ActionType.Discard: return $"Discard({Res.Names[Arg]})";
                case ActionType.MoveRobber: return $"MoveRobber(h{Arg})";
                case ActionType.StealFrom: return $"StealFrom(p{Arg})";
                case ActionType.MaritimeTrade: return $"MaritimeTrade({Res.Names[Arg]}->{Res.Names[Arg2]})";
                case ActionType.ProposeTrade: return $"ProposeTrade(give {Bundle.ToText(Give)} for {Bundle.ToText(Get)})";
                case ActionType.ConfirmTrade: return $"ConfirmTrade(p{Arg})";
                default: return Type.ToString();
            }
        }
    }

    public static class Bundle
    {
        public static int Pack(int[] c)
        {
            int x = 0;
            for (int r = 0; r < Res.Count; r++)
            {
                if (c[r] < 0 || c[r] > 63) throw new ArgumentOutOfRangeException(nameof(c));
                x |= c[r] << (6 * r);
            }
            return x;
        }
        public static int Count(int packed, int r) => (packed >> (6 * r)) & 63;
        public static int[] Unpack(int packed) { var a = new int[Res.Count]; for (int r = 0; r < Res.Count; r++) a[r] = Count(packed, r); return a; }
        public static int Total(int packed) { int t = 0; for (int r = 0; r < Res.Count; r++) t += Count(packed, r); return t; }
        public static string ToText(int packed)
        {
            var sb = new StringBuilder();
            for (int r = 0; r < Res.Count; r++)
            {
                int c = Count(packed, r);
                if (c == 0) continue;
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(c).Append(' ').Append(Res.Names[r]);
            }
            return sb.Length == 0 ? "nothing" : sb.ToString();
        }
    }
}
