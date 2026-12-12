using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Trio;

namespace CatanOutbreak.World
{
    /// <summary>
    /// What the watch view may tell about each player (owner's choice: public information only, with a reveal toggle).
    /// Public: everything on the table, CATAN card counts (not their kinds), development card counts, public victory
    /// points, Outbreak hands (open in that game), Cradle cities and hand sizes. Revealed: CATAN hands by kind,
    /// development cards, hidden victory points, Cradle hands and leaders in reserve.
    /// </summary>
    public static class WorldHud
    {
        public static List<string> Lines(TrioGame g, int p, bool reveal)
        {
            var cat = g.Catan; var ob = g.Outbreak; var cr = g.Cradle; var city = cr.Cities[p];
            var lines = new List<string>();
            int cards = cat.Hand[p].Sum();
            string vp = reveal ? $"{cat.PublicVictoryPoints(p) + cat.HiddenVictoryPoints(p)} VP" : $"{cat.PublicVictoryPoints(p)} VP shown";
            string hand = reveal ? string.Join(" ", Enumerable.Range(0, Res.Count).Where(r => cat.Hand[p][r] > 0).Select(r => $"{cat.Hand[p][r]} {(Resource)r}")) : "";
            lines.Add($"CATAN: {vp}, {cards} cards{(reveal && cards > 0 ? " (" + hand + ")" : "")}, {cat.DevHand[p].Count} development cards"
                      + (reveal && cat.DevHand[p].Count > 0 ? " (" + string.Join(", ", cat.DevHand[p].Select(d => d.Card)) + ")" : ""));
            string held = string.Join(", ", ob.Hand[p].Select(c => c < Outbreak.Core.Cards.Cities ? Outbreak.Core.Network.World.Names[c] : Outbreak.Core.Cards.EventNames[c - Outbreak.Core.Cards.Cities]));
            lines.Add($"Outbreak: {Outbreak.Core.Roles.Names[ob.Role[p]]} in {Outbreak.Core.Network.World.Names[ob.Location[p]]}; holds {(held.Length > 0 ? held : "nothing")}");
            string mon = city.Monument >= 0 ? $"{cr.Cat.Monuments[city.Monument].Name} {city.Stages}/{cr.Cat.Monuments[city.Monument].Sides[city.Side].Length}" : "no monument";
            lines.Add($"Cradle: {city.Built.Count} buildings, {mon}, {city.Coins} coins, {city.Shields} shields, {city.Leaders.Count} leaders, {cr.Hands[p].Count} cards in hand"
                      + (reveal && cr.Hands[p].Count > 0 ? " (" + string.Join(", ", cr.Hands[p].Select(c => cr.Cat[c].Name)) + ")" : "")
                      + (reveal && cr.LeaderReserve[p].Count > 0 ? "; reserve: " + string.Join(", ", cr.LeaderReserve[p].Select(l => cr.Cat.Leaders[l].Name)) : ""));
            return lines;
        }

        /// <summary>Whether the kinds of goods in a moment may be shown: always when revealed; otherwise only goods every
        /// player saw (production, starting goods, discards, trades, building costs, sales at the coast, industry).
        /// Thefts stay plain sacks.</summary>
        public static bool GoodsKindVisible(Moment m, bool reveal) => reveal || m.Text != "stolen";

        /// <summary>Goods lying in a camp: their kinds may be shown only when revealed (over time a stash would tell what was stolen).</summary>
        public static bool StashKindsVisible(bool reveal) => reveal;
    }
}
