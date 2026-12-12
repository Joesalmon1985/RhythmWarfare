namespace Cradle.Core
{
    /// <summary>
    /// The Cradle card catalogue and monuments as data (docs/cradle/CATALOGUE.md is generated from it with
    /// <c>catan cradle-catalogue</c>). One card copy per line:
    /// <code>Name | era | colour | min players | cost | chains from | effects</code>
    /// Cost: goods codes (Cl Ti Or Gr Br Dy In), "$n" for coins, "-" for free. Chains from: names separated by ";".
    /// Effects (space separated):
    ///   prod:Cl  prod:2Ti  prod:Cl/Ti (either/or, chosen each use)  ·  vp:n  ·  shield:n  ·  sci:stars|healing|mechanics|any
    ///   coins:n (once, when built)  ·  coins:n*THING@SCOPE[/d] (once, per thing)  ·  end:n*THING@SCOPE[/d] (final scoring)
    ///   trade:raw|crafted@L|R|LR=price (your price for buying those goods from that neighbour)
    ///   monuments only: freebuild (once per era build a hand card free) · discardbuild (build a discarded card free)
    ///                   lastcard (also play the last card of each era) · copyguild (copy a neighbour's guild at scoring)
    /// THING: a colour (raw crafted civic commerce military science guild), stages, victories, defeats, colours.
    /// SCOPE: S you, L left neighbour, R right neighbour (any combination). /d: one per d things.
    /// Monument lines: <code>M | name | starting good | side | cost : effects ; cost : effects ; ...</code>
    /// Leader lines (leaders module): <code>L | name | coin cost | effects</code>, with the card effects above plus
    ///   cheap:COLOUR|stage (one good less on cards of that colour / monument stages) · toll:n (coins in a round in which
    ///   neighbours bought your goods) · chaincoins:n · stagecoins:n · sellplus:n · leaderdisc:n (later leaders cost less);
    ///   THING may also be "leaders" (recruited leaders).
    /// </summary>
    public static class CatalogueData
    {
        public const string Text = @"
# ---------------------------------------------------------------- Era I (49 copies: 21 for 3 players, +7 per extra player)
Riverbank Diggings | 1 | raw | 3 | - | - | prod:Cl
Riverbank Diggings | 1 | raw | 5 | - | - | prod:Cl
Felling Camp       | 1 | raw | 3 | - | - | prod:Ti
Felling Camp       | 1 | raw | 6 | - | - | prod:Ti
Copper Seam        | 1 | raw | 3 | - | - | prod:Or
Copper Seam        | 1 | raw | 7 | - | - | prod:Or
Barley Field       | 1 | raw | 3 | - | - | prod:Gr
Barley Field       | 1 | raw | 4 | - | - | prod:Gr
Wattle Hollow      | 1 | raw | 3 | $1 | - | prod:Cl/Ti
Millstream Plot    | 1 | raw | 3 | $1 | - | prod:Gr/Or
Ridge Workings     | 1 | raw | 4 | $1 | - | prod:Or/Cl
Orchard Terrace    | 1 | raw | 5 | $1 | - | prod:Ti/Gr
Marsh Furrows      | 1 | raw | 6 | $1 | - | prod:Gr/Cl
Hillfoot Mine      | 1 | raw | 7 | $1 | - | prod:Or/Ti
Smelting Hut       | 1 | crafted | 3 | - | - | prod:Br
Smelting Hut       | 1 | crafted | 6 | - | - | prod:Br
Dyer's Vats        | 1 | crafted | 3 | - | - | prod:Dy
Dyer's Vats        | 1 | crafted | 5 | - | - | prod:Dy
Reed Mill          | 1 | crafted | 3 | - | - | prod:In
Reed Mill          | 1 | crafted | 7 | - | - | prod:In
Hearth Shrine      | 1 | civic | 3 | Cl | - | vp:2
Hearth Shrine      | 1 | civic | 6 | Cl | - | vp:2
Moot Stone         | 1 | civic | 3 | - | - | vp:1
Moot Stone         | 1 | civic | 5 | - | - | vp:1
Public Well        | 1 | civic | 3 | Gr | - | vp:2
Story Circle       | 1 | civic | 4 | Dy | - | vp:2
Spring Pavilion    | 1 | civic | 7 | Or | - | vp:2
Upriver Wharf      | 1 | commerce | 3 | - | - | trade:raw@L=1
Downriver Wharf    | 1 | commerce | 3 | - | - | trade:raw@R=1
Tollhouse          | 1 | commerce | 3 | - | - | coins:4
Night Market       | 1 | commerce | 4 | - | - | trade:crafted@LR=2
Tollhouse          | 1 | commerce | 5 | - | - | coins:4
Upriver Wharf      | 1 | commerce | 6 | - | - | trade:raw@L=1
Downriver Wharf    | 1 | commerce | 7 | - | - | trade:raw@R=1
Palisade           | 1 | military | 3 | Ti | - | shield:1
Lookout Cairn      | 1 | military | 3 | Cl | - | shield:1
Slinger Camp       | 1 | military | 3 | Or Gr | - | shield:2
Spearmen's Yard    | 1 | military | 4 | Or | - | shield:1
Lookout Cairn      | 1 | military | 5 | Cl | - | shield:1
Spearmen's Yard    | 1 | military | 6 | Or | - | shield:1
Palisade           | 1 | military | 7 | Ti | - | shield:1
Star Mound         | 1 | science | 3 | Cl | - | sci:stars
Herb Plot          | 1 | science | 3 | Gr | - | sci:healing
Tinker's Bench     | 1 | science | 3 | Br | - | sci:mechanics
Tally Stones       | 1 | science | 4 | In | - | sci:mechanics
Sky Notches        | 1 | science | 4 | Ti | - | sci:stars
Star Mound         | 1 | science | 5 | Cl | - | sci:stars
Herb Plot          | 1 | science | 6 | Gr | - | sci:healing
Tinker's Bench     | 1 | science | 7 | Br | - | sci:mechanics
# ---------------------------------------------------------------- Era II (49 copies)
Brickfield         | 2 | raw | 3 | $1 | - | prod:2Cl
Brickfield         | 2 | raw | 4 | $1 | - | prod:2Cl
Log Flume          | 2 | raw | 3 | $1 | - | prod:2Ti
Log Flume          | 2 | raw | 5 | $1 | - | prod:2Ti
Deep Adit          | 2 | raw | 3 | $1 | - | prod:2Or
Deep Adit          | 2 | raw | 6 | $1 | - | prod:2Or
Threshing Floor    | 2 | raw | 3 | $1 | - | prod:2Gr
Threshing Floor    | 2 | raw | 7 | $1 | - | prod:2Gr
Casting Pits       | 2 | crafted | 3 | - | - | prod:Br
Casting Pits       | 2 | crafted | 5 | - | - | prod:Br
Madder Works       | 2 | crafted | 3 | - | - | prod:Dy
Madder Works       | 2 | crafted | 6 | - | - | prod:Dy
Inkmakers' Row     | 2 | crafted | 3 | - | - | prod:In
Inkmakers' Row     | 2 | crafted | 7 | - | - | prod:In
Council Hall       | 2 | civic | 3 | Cl Cl Ti | Moot Stone | vp:4
Fire Sanctum       | 2 | civic | 3 | Ti Cl Dy | Hearth Shrine | vp:3
Water Stair        | 2 | civic | 3 | Or Gr Cl | Public Well | vp:4
Chronicle House    | 2 | civic | 4 | Ti In Dy | Story Circle | vp:4
Assembly Steps     | 2 | civic | 4 | Or Or Gr | - | vp:4
Assembly Steps     | 2 | civic | 5 | Or Or Gr | - | vp:4
Council Hall       | 2 | civic | 6 | Cl Cl Ti | Moot Stone | vp:4
Fire Sanctum       | 2 | civic | 7 | Ti Cl Dy | Hearth Shrine | vp:3
Caravan Rest       | 2 | commerce | 3 | Ti Ti | - | prod:Cl/Ti/Or/Gr
Crafts Fair        | 2 | commerce | 3 | Cl Gr | - | prod:Br/Dy/In
Weighhouse         | 2 | commerce | 3 | - | - | coins:1*raw@SLR
Dockside Ledger    | 2 | commerce | 4 | - | - | coins:2*crafted@SLR
Weighhouse         | 2 | commerce | 5 | - | - | coins:1*raw@SLR
Caravan Rest       | 2 | commerce | 6 | Ti Ti | - | prod:Cl/Ti/Or/Gr
Crafts Fair        | 2 | commerce | 7 | Cl Gr | - | prod:Br/Dy/In
Rampart            | 2 | military | 3 | Cl Cl Or | Palisade | shield:2
Chariot Sheds      | 2 | military | 3 | Ti Or Gr | Spearmen's Yard | shield:2
Bowyers' Field     | 2 | military | 3 | Ti Ti Gr | Lookout Cairn | shield:2
Drill Square       | 2 | military | 4 | Or Gr Gr | - | shield:2
Signal Tower       | 2 | military | 4 | Ti Cl | - | shield:1 coins:2
Chariot Sheds      | 2 | military | 5 | Ti Or Gr | Spearmen's Yard | shield:2
Horse Lines        | 2 | military | 5 | Gr Gr Or | - | shield:2
Bowyers' Field     | 2 | military | 6 | Ti Ti Gr | Lookout Cairn | shield:2
Drill Square       | 2 | military | 6 | Or Gr Gr | - | shield:2
Rampart            | 2 | military | 7 | Cl Cl Or | Palisade | shield:2
Star Platform      | 2 | science | 3 | Cl Cl In | Star Mound | sci:stars
Healing House      | 2 | science | 3 | Gr Ti Dy | Herb Plot | sci:healing
Cogwright Hall     | 2 | science | 3 | Or Or Br | Tinker's Bench | sci:mechanics
Scroll Room        | 2 | science | 3 | Ti In Dy | Tally Stones | sci:mechanics
Lens Grinders      | 2 | science | 3 | Br Cl Ti | Sky Notches | sci:stars
Infirmary Court    | 2 | science | 4 | Gr Gr Dy | - | sci:healing
Star Platform      | 2 | science | 5 | Cl Cl In | Star Mound | sci:stars
Healing House      | 2 | science | 6 | Gr Ti Dy | Herb Plot | sci:healing
Cogwright Hall     | 2 | science | 7 | Or Or Br | Tinker's Bench | sci:mechanics
Scroll Room        | 2 | science | 7 | Ti In Dy | Tally Stones | sci:mechanics
# ---------------------------------------------------------------- Era III (41 copies: 17 for 3 players, +6 per extra player; plus players+1 guilds)
Sun Court          | 3 | civic | 3 | Or Or Cl Cl Dy | Fire Sanctum | vp:7
Grand Assembly     | 3 | civic | 3 | Cl Cl Ti Gr In | Council Hall | vp:6
Hall of Records    | 3 | civic | 3 | Ti Ti In Dy | Chronicle House | vp:5
Cloud Terraces     | 3 | civic | 3 | Ti Ti Gr Br | Water Stair | vp:5
Golden Dome        | 3 | civic | 3 | Cl Ti Or Gr Br Dy In | - | vp:8
Oath Monolith      | 3 | civic | 4 | Or Or Or Cl | - | vp:6
Triumphal Way      | 3 | civic | 5 | Or Gr Gr Br | Assembly Steps | vp:5
Hall of Records    | 3 | civic | 5 | Ti Ti In Dy | Chronicle House | vp:5
Sun Court          | 3 | civic | 6 | Or Or Cl Cl Dy | Fire Sanctum | vp:7
Oath Monolith      | 3 | civic | 6 | Or Or Or Cl | - | vp:6
Grand Assembly     | 3 | civic | 7 | Cl Cl Ti Gr In | Council Hall | vp:6
Cloud Terraces     | 3 | civic | 7 | Ti Ti Gr Br | Water Stair | vp:5
Pilgrim Road       | 3 | commerce | 3 | Or Ti Dy | - | coins:2 end:1*colours@S
Merchant Quay      | 3 | commerce | 3 | Gr Gr Ti | - | coins:1*commerce@S end:1*commerce@S
Veterans' Market   | 3 | commerce | 4 | Or Or Br | - | coins:1*military@S end:1*military@S
Festival Ground    | 3 | commerce | 5 | Cl Cl In | - | coins:2*stages@S end:1*stages@S
Pilgrim Road       | 3 | commerce | 6 | Or Ti Dy | - | coins:2 end:1*colours@S
Merchant Quay      | 3 | commerce | 7 | Gr Gr Ti | - | coins:1*commerce@S end:1*commerce@S
Free Port          | 3 | commerce | 7 | Ti Gr Dy | - | trade:raw@LR=1 vp:1
Siege Yard         | 3 | military | 3 | Ti Ti Or Or | - | shield:3
Bastion            | 3 | military | 3 | Cl Cl Cl Or | Rampart | shield:3
Cavalry Grounds    | 3 | military | 3 | Gr Gr Or Ti | Horse Lines | shield:3
Galley Docks       | 3 | military | 3 | Ti Ti Ti Br | Bowyers' Field | shield:3
Battering Works    | 3 | military | 4 | Or Or Ti Br | Drill Square | shield:3
Siege Yard         | 3 | military | 4 | Ti Ti Or Or | - | shield:3
Bastion            | 3 | military | 5 | Cl Cl Cl Or | Rampart | shield:3
Fire Archers       | 3 | military | 5 | Ti Ti Gr Dy | Chariot Sheds | shield:3
Cavalry Grounds    | 3 | military | 6 | Gr Gr Or Ti | Horse Lines | shield:3
Galley Docks       | 3 | military | 7 | Ti Ti Ti Br | Bowyers' Field | shield:3
Star Tower         | 3 | science | 3 | Cl Cl Ti In Dy | Star Platform | sci:stars
Hospice of Mercy   | 3 | science | 3 | Gr Gr Ti Dy | Healing House | sci:healing
Engine House       | 3 | science | 3 | Or Or Br Ti | Cogwright Hall | sci:mechanics
Thinkers' Walk     | 3 | science | 3 | Ti Ti Br In | Lens Grinders | sci:stars
Anatomy Hall       | 3 | science | 3 | Or Gr Gr In | Infirmary Court | sci:healing
Clockworks         | 3 | science | 3 | Or Or Cl Br | Scroll Room | sci:mechanics
Star Tower         | 3 | science | 4 | Cl Cl Ti In Dy | Star Platform | sci:stars
Hospice of Mercy   | 3 | science | 4 | Gr Gr Ti Dy | Healing House | sci:healing
Engine House       | 3 | science | 5 | Or Or Br Ti | Cogwright Hall | sci:mechanics
Thinkers' Walk     | 3 | science | 6 | Ti Ti Br In | Lens Grinders | sci:stars
Anatomy Hall       | 3 | science | 6 | Or Gr Gr In | Infirmary Court | sci:healing
Clockworks         | 3 | science | 7 | Or Or Cl Br | Scroll Room | sci:mechanics
# ---------------------------------------------------------------- Era III guilds (players + 1 of these 9 are shuffled into the era III deck)
Masons' Circle     | 3 | guild | 3 | Cl Cl Or Or Gr | - | end:1*raw@SLR
Artisans' Circle   | 3 | guild | 3 | Ti Ti Br Dy | - | vp:2 end:1*crafted@SLR
Patrons' Circle    | 3 | guild | 3 | Or Or Cl In Dy | - | end:1*civic@SLR/2
Merchants' Circle  | 3 | guild | 3 | Gr Gr Ti In | - | end:1*commerce@SLR
Captains' Circle   | 3 | guild | 3 | Or Or Gr Br | - | shield:1 end:1*military@LR
Sages' Circle      | 3 | guild | 3 | Ti Ti In Dy Br | - | sci:any
Wardens' Circle    | 3 | guild | 3 | Cl Cl Gr Or | - | end:1*defeats@LR end:1*victories@S
Architects' Circle | 3 | guild | 3 | Cl Ti Or Gr Br | - | end:1*stages@SLR
Scholars' Circle   | 3 | guild | 3 | Gr Gr Ti Dy | - | end:1*science@LR
# ---------------------------------------------------------------- Monuments (side A, side B), each with a starting good
M | Kiln Terraces   | Cl | A | Cl Cl : vp:3 ; Ti Ti Gr : prod:Cl/Ti/Or/Gr ; Cl Cl Cl Dy : vp:7
M | Kiln Terraces   | Cl | B | Ti Ti : coins:3 vp:2 ; Gr Gr Or : shield:1 vp:2 ; Cl Cl Cl In : vp:5
M | Cedar Ark       | Ti | A | Ti Ti : vp:3 ; Or Or Gr : freebuild ; Ti Ti Ti Br : vp:7
M | Cedar Ark       | Ti | B | Cl Gr : trade:raw@LR=1 ; Ti Ti Or : vp:3 ; Ti Ti Ti In : vp:6
M | Ember Forge     | Or | A | Or Or : vp:3 ; Cl Cl Ti : shield:2 ; Or Or Or Br : vp:7
M | Ember Forge     | Or | B | Cl Ti : shield:1 coins:2 ; Or Or Gr : shield:1 vp:2 ; Or Or Gr Br : vp:5
M | Great Granary   | Gr | A | Gr Gr : vp:3 ; Cl Ti Or : prod:Br/Dy/In ; Gr Gr Gr In : vp:7
M | Great Granary   | Gr | B | Gr Ti : vp:2 coins:2 ; Cl Cl Or : lastcard ; Gr Gr Gr Br : vp:6
M | Bronze Gate     | Br | A | Cl Ti : vp:3 ; Or Or Gr : discardbuild ; Cl Cl Ti Ti : vp:7
M | Bronze Gate     | Br | B | Or Gr : vp:2 discardbuild ; Cl Cl Ti : vp:2 discardbuild ; Ti Ti Or In : vp:4
M | Star Archive    | In | A | Cl Ti : vp:3 ; Gr Gr Dy : sci:any ; Or Or Dy Br : vp:7
M | Star Archive    | In | B | Ti Gr : coins:3 vp:1 ; Cl Cl Or Dy : sci:any vp:1 ; Or Or Ti In : vp:6
M | Saffron Pavilion | Dy | A | Gr Gr : vp:3 ; Ti Ti Or : lastcard ; Cl Cl Gr Gr : vp:7
M | Saffron Pavilion | Dy | B | Cl Or : vp:2 coins:2 ; Ti Ti Gr : copyguild ; Or Or Cl Br : vp:5
# ---------------------------------------------------------------- Leaders (leaders module, docs/cradle/LEADERS.md): L | name | coin cost | effects
L | Kiln Mother          | 3 | cheap:civic
L | Spear Quartermaster  | 3 | cheap:military
L | Lamp Scholar         | 3 | cheap:science
L | Caravan Broker       | 2 | cheap:commerce
L | Circle Steward       | 4 | cheap:guild
L | Stone Diviner        | 3 | cheap:stage
L | Old Shield-Bearer    | 4 | shield:2
L | Drum Captain         | 3 | shield:1 end:1*victories@S
L | Truce Keeper         | 2 | vp:1 end:1*defeats@S
L | Sky Watcher          | 5 | sci:stars
L | Root Healer          | 5 | sci:healing
L | Gear Wright          | 5 | sci:mechanics
L | Wandering Sage       | 7 | sci:any
L | Purse Keeper         | 1 | coins:4
L | Ford Toll-Keeper     | 2 | toll:1
L | Line Keeper          | 3 | chaincoins:2
L | Altar Priest         | 2 | stagecoins:2
L | Market Crier         | 1 | sellplus:2
L | Talent Seeker        | 2 | leaderdisc:2
L | Hearth Chronicler    | 4 | end:1*civic@S
L | Master of Crafts     | 3 | end:1*crafted@S end:1*raw@S/2
L | Exalted Builder      | 4 | end:2*stages@S
L | Storyteller          | 3 | vp:3
L | Venerable Founder    | 6 | vp:6
L | Envoy of Peoples     | 3 | end:1*leaders@LR
L | Keeper of Colours    | 4 | end:1*colours@S
L | Dye Factor           | 3 | trade:crafted@LR=2
L | Harbour Master       | 3 | trade:raw@LR=1
L | War Singer           | 3 | end:1*military@S
L | Merchant Patron      | 3 | coins:1*commerce@S end:1*commerce@S
";
    }
}
