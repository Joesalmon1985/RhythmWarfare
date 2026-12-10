using System;
using System.Collections.Generic;
using Catan.Core;

namespace Catan.Training
{
    /// <summary>
    /// Stable integer ids for actions, identical for every board size and player count (sized for the 30-hex
    /// board; ids for missing hexes/vertices/edges on the base board are simply never legal). Player targets are
    /// relative seats (1 = next player clockwise), so a network sees the same action space from any seat.
    /// Domestic proposals use a fixed catalogue of bundles with 1-2 cards on each side; the engine itself accepts
    /// any bundle, so this is a limit of the encoding only.
    /// </summary>
    public static class ActionCodec
    {
        public const int MaxHexes = 30, MaxVertices = 80, MaxEdges = 109, MaxPlayers = 6;

        public const int RollDice = 0, EndTurn = 1, BuyDevCard = 2, PlayKnight = 3, PlayRoadBuilding = 4, PlayYearOfPlenty = 5;
        public const int PlayMonopolyBase = 6;        // + resource
        public const int TakeResourceBase = 11;       // + resource
        public const int DiscardBase = 16;            // + resource
        public const int MaritimeBase = 21;           // + give*4 + (get index skipping give): 20 ids
        public const int AcceptTrade = 41, RejectTrade = 42, CancelTrade = 43;
        public const int ConfirmTradeBase = 44;       // + (relative seat - 1): 5 ids
        public const int StealBase = 49;              // + (relative seat - 1): 5 ids
        public const int MoveRobberBase = 54;         // + hex
        public const int SettlementBase = MoveRobberBase + MaxHexes;     // 84
        public const int CityBase = SettlementBase + MaxVertices;        // 164
        public const int RoadBase = CityBase + MaxVertices;              // 244
        public const int ProposeBase = RoadBase + MaxEdges;              // 353

        public static readonly int[] ProposalGive, ProposalGet;  // packed bundles
        public static readonly int Count;

        static ActionCodec()
        {
            var bundles = new List<int>();
            for (int a = 0; a < 5; a++) bundles.Add(One(a, 1));
            for (int a = 0; a < 5; a++) bundles.Add(One(a, 2));
            for (int a = 0; a < 5; a++) for (int b = a + 1; b < 5; b++) bundles.Add(One(a, 1) | One(b, 1));
            var give = new List<int>(); var get = new List<int>();
            foreach (int g in bundles)
                foreach (int w in bundles)
                {
                    bool overlap = false;
                    for (int r = 0; r < 5; r++) if (Bundle.Count(g, r) > 0 && Bundle.Count(w, r) > 0) overlap = true;
                    if (!overlap) { give.Add(g); get.Add(w); }
                }
            ProposalGive = give.ToArray(); ProposalGet = get.ToArray();
            Count = ProposeBase + ProposalGive.Length;
        }

        private static int One(int r, int n) => n << (6 * r);

        private static int Rel(int target, int me, int n) => (target - me + n) % n;
        private static int Abs(int rel, int me, int n) => (me + rel) % n;

        /// <summary>Id of an action taken by player <paramref name="me"/> in an n-player game, or -1 if not encodable.</summary>
        public static int Encode(GameAction a, int me, int n)
        {
            switch (a.Type)
            {
                case ActionType.RollDice: return RollDice;
                case ActionType.EndTurn: return EndTurn;
                case ActionType.BuyDevCard: return BuyDevCard;
                case ActionType.PlayKnight: return PlayKnight;
                case ActionType.PlayRoadBuilding: return PlayRoadBuilding;
                case ActionType.PlayYearOfPlenty: return PlayYearOfPlenty;
                case ActionType.PlayMonopoly: return PlayMonopolyBase + a.Arg;
                case ActionType.TakeResource: return TakeResourceBase + a.Arg;
                case ActionType.Discard: return DiscardBase + a.Arg;
                case ActionType.MaritimeTrade: return MaritimeBase + a.Arg * 4 + (a.Arg2 < a.Arg ? a.Arg2 : a.Arg2 - 1);
                case ActionType.AcceptTrade: return AcceptTrade;
                case ActionType.RejectTrade: return RejectTrade;
                case ActionType.CancelTrade: return CancelTrade;
                case ActionType.ConfirmTrade: return ConfirmTradeBase + Rel(a.Arg, me, n) - 1;
                case ActionType.StealFrom: return StealBase + Rel(a.Arg, me, n) - 1;
                case ActionType.MoveRobber: return MoveRobberBase + a.Arg;
                case ActionType.PlaceSettlement: return SettlementBase + a.Arg;
                case ActionType.BuildCity: return CityBase + a.Arg;
                case ActionType.PlaceRoad: return RoadBase + a.Arg;
                case ActionType.ProposeTrade:
                    for (int i = 0; i < ProposalGive.Length; i++)
                        if (ProposalGive[i] == a.Give && ProposalGet[i] == a.Get) return ProposeBase + i;
                    return -1;
            }
            return -1;
        }

        public static GameAction Decode(int id, int me, int n)
        {
            if (id < 0 || id >= Count) throw new ArgumentOutOfRangeException(nameof(id));
            if (id == RollDice) return GameAction.Simple(ActionType.RollDice);
            if (id == EndTurn) return GameAction.Simple(ActionType.EndTurn);
            if (id == BuyDevCard) return GameAction.Simple(ActionType.BuyDevCard);
            if (id == PlayKnight) return GameAction.Simple(ActionType.PlayKnight);
            if (id == PlayRoadBuilding) return GameAction.Simple(ActionType.PlayRoadBuilding);
            if (id == PlayYearOfPlenty) return GameAction.Simple(ActionType.PlayYearOfPlenty);
            if (id < TakeResourceBase) return new GameAction(ActionType.PlayMonopoly, id - PlayMonopolyBase);
            if (id < DiscardBase) return new GameAction(ActionType.TakeResource, id - TakeResourceBase);
            if (id < MaritimeBase) return new GameAction(ActionType.Discard, id - DiscardBase);
            if (id < AcceptTrade)
            {
                int k = id - MaritimeBase, g = k / 4, j = k % 4;
                return new GameAction(ActionType.MaritimeTrade, g, j < g ? j : j + 1);
            }
            if (id == AcceptTrade) return GameAction.Simple(ActionType.AcceptTrade);
            if (id == RejectTrade) return GameAction.Simple(ActionType.RejectTrade);
            if (id == CancelTrade) return GameAction.Simple(ActionType.CancelTrade);
            if (id < StealBase) return new GameAction(ActionType.ConfirmTrade, Abs(id - ConfirmTradeBase + 1, me, n));
            if (id < MoveRobberBase) return new GameAction(ActionType.StealFrom, Abs(id - StealBase + 1, me, n));
            if (id < SettlementBase) return new GameAction(ActionType.MoveRobber, id - MoveRobberBase);
            if (id < CityBase) return new GameAction(ActionType.PlaceSettlement, id - SettlementBase);
            if (id < RoadBase) return new GameAction(ActionType.BuildCity, id - CityBase);
            if (id < ProposeBase) return new GameAction(ActionType.PlaceRoad, id - RoadBase);
            int p = id - ProposeBase;
            return new GameAction(ActionType.ProposeTrade, 0, 0, ProposalGive[p], ProposalGet[p]);
        }

        /// <summary>Legal action ids for the player who must decide now.</summary>
        public static void LegalIds(Game g, List<int> ids, List<GameAction> scratch)
        {
            ids.Clear();
            int me = g.CurrentPlayer;
            if (me < 0) return;
            g.GetLegalActions(scratch);
            foreach (var a in scratch)
            {
                int id = Encode(a, me, g.N);
                if (id >= 0) ids.Add(id);
            }
            if (g.CanProposeTrade(me))
                for (int i = 0; i < ProposalGive.Length; i++)
                    if (g.IsLegal(new GameAction(ActionType.ProposeTrade, 0, 0, ProposalGive[i], ProposalGet[i]))) ids.Add(ProposeBase + i);
        }

        public static string Name(int id)
        {
            var a = Decode(id, 0, 6);
            switch (a.Type)
            {
                case ActionType.ConfirmTrade: return $"ConfirmTrade(+{a.Arg})";
                case ActionType.StealFrom: return $"StealFrom(+{a.Arg})";
                default: return a.ToString();
            }
        }
    }
}
