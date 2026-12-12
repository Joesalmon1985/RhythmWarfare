using System.Collections.Generic;
using System.Linq;
using CatanOutbreak;
using Trio;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak.World
{
    /// <summary>Where in the world a decision happens (play mode 4 marks each option of a guided choice there).</summary>
    public static class WorldChoices
    {
        /// <summary>The spot an action concerns: a village site, a road's middle, a hex's fields, a district, or the
        /// deciding player's capital (Cradle decisions, science cures, development cards).</summary>
        public static P2 Place(WorldStory story, TrioGame g, int seat, TAction a)
        {
            var plan = story.Plan;
            if (a.Kind != TKind.Combined) return story.Palace(g, seat);
            if (a.C.Kind == CKind.MedicalKnight) return plan.Geo.Centre[a.C.City];
            if (a.C.Kind == CKind.Outbreak)
            {
                var o = a.C.O; var ob = g.Outbreak;
                int here = ob.Location[ob.CurrentPlayer];
                switch (o.Type)
                {
                    case OB.ActionType.Move: case OB.ActionType.DirectFlight: case OB.ActionType.OpenFlight: case OB.ActionType.HospitalHop:
                        return plan.Geo.Centre[o.Arg];
                    case OB.ActionType.CoordinatorMove: return plan.Geo.Centre[o.Arg2];
                    case OB.ActionType.CoordinatorSwap: return plan.Geo.Centre[ob.Location[o.Arg]];
                    case OB.ActionType.PlayEvent:
                        int c = o.Arg == OB.Cards.EmergencyFlight ? o.Arg3 : o.Arg == OB.Cards.Lockdown ? -1 : o.Arg2;
                        return plan.Geo.Centre[c >= 0 && c < plan.Geo.Centre.Length ? c : here];
                    default: return plan.Geo.Centre[here];
                }
            }
            var cat = g.Catan;
            switch (a.C.C.Type)
            {
                case CAT.ActionType.PlaceSettlement: case CAT.ActionType.BuildCity: return plan.Site[a.C.C.Arg];
                case CAT.ActionType.PlaceRoad:
                {
                    var line = plan.Route(a.C.C.Arg);
                    return line[line.Count / 2];
                }
                case CAT.ActionType.MoveRobber:
                {
                    var patches = plan.PatchesOfHex[a.C.C.Arg];
                    return patches.Count > 0 ? plan.PatchPoint(plan.Patches[patches[0]], 0.5, 0.5) : story.Palace(g, seat);
                }
                case CAT.ActionType.StealFrom:
                {
                    var patches = plan.PatchesOfHex[cat.RobberHex];
                    return patches.Count > 0 ? plan.PatchPoint(plan.Patches[patches[0]], 0.5, 0.5) : story.Palace(g, seat);
                }
                default: return story.Palace(g, seat);
            }
        }

        /// <summary>The middle of a choice's places (where the camera looks) and how far apart they lie (how far back it stands).</summary>
        public static (P2 Centre, double Spread) Frame(IEnumerable<P2> places)
        {
            var list = places.ToList();
            if (list.Count == 0) return (new P2(0, 0), 0);
            var c = new P2(list.Average(p => p.X), list.Average(p => p.Z));
            return (c, list.Max(p => P2.Distance(p, c)));
        }
    }
}
