# Cradle – card catalogue and monuments

Generated from `src/Cradle.Engine/Core/CatalogueData.cs` by `catan cradle-catalogue --md docs/cradle/CATALOGUE.md`
(the same data as `catalogue.json`). Effects use the notation explained in RULES.md section 3.

Copies per table size (era III includes players + 1 guilds):

| Seats | Era I | Era II | Era III |
|---|---|---|---|
| 3 | 21 | 21 | 17 + 4 guilds |
| 4 | 28 | 28 | 23 + 5 guilds |
| 5 | 35 | 35 | 29 + 6 guilds |
| 6 | 42 | 42 | 35 + 7 guilds |
| 7 | 49 | 49 | 41 + 8 guilds |

## Era I

| Id | Name | Colour | Min players | Cost | Chains from | Effects |
|---|---|---|---|---|---|---|
| 6 | Barley Field | Raw | 3 | free |  | `prod:Gr` |
| 7 | Barley Field | Raw | 4 | free |  | `prod:Gr` |
| 4 | Copper Seam | Raw | 3 | free |  | `prod:Or` |
| 5 | Copper Seam | Raw | 7 | free |  | `prod:Or` |
| 2 | Felling Camp | Raw | 3 | free |  | `prod:Ti` |
| 3 | Felling Camp | Raw | 6 | free |  | `prod:Ti` |
| 13 | Hillfoot Mine | Raw | 7 | $1 |  | `prod:Or/Ti` |
| 12 | Marsh Furrows | Raw | 6 | $1 |  | `prod:Gr/Cl` |
| 9 | Millstream Plot | Raw | 3 | $1 |  | `prod:Gr/Or` |
| 11 | Orchard Terrace | Raw | 5 | $1 |  | `prod:Ti/Gr` |
| 10 | Ridge Workings | Raw | 4 | $1 |  | `prod:Or/Cl` |
| 0 | Riverbank Diggings | Raw | 3 | free |  | `prod:Cl` |
| 1 | Riverbank Diggings | Raw | 5 | free |  | `prod:Cl` |
| 8 | Wattle Hollow | Raw | 3 | $1 |  | `prod:Cl/Ti` |
| 16 | Dyer's Vats | Crafted | 3 | free |  | `prod:Dy` |
| 17 | Dyer's Vats | Crafted | 5 | free |  | `prod:Dy` |
| 18 | Reed Mill | Crafted | 3 | free |  | `prod:In` |
| 19 | Reed Mill | Crafted | 7 | free |  | `prod:In` |
| 14 | Smelting Hut | Crafted | 3 | free |  | `prod:Br` |
| 15 | Smelting Hut | Crafted | 6 | free |  | `prod:Br` |
| 20 | Hearth Shrine | Civic | 3 | Cl |  | `vp:2` |
| 21 | Hearth Shrine | Civic | 6 | Cl |  | `vp:2` |
| 22 | Moot Stone | Civic | 3 | free |  | `vp:1` |
| 23 | Moot Stone | Civic | 5 | free |  | `vp:1` |
| 24 | Public Well | Civic | 3 | Gr |  | `vp:2` |
| 26 | Spring Pavilion | Civic | 7 | Or |  | `vp:2` |
| 25 | Story Circle | Civic | 4 | Dy |  | `vp:2` |
| 28 | Downriver Wharf | Commerce | 3 | free |  | `trade:raw@R=1` |
| 33 | Downriver Wharf | Commerce | 7 | free |  | `trade:raw@R=1` |
| 30 | Night Market | Commerce | 4 | free |  | `trade:crafted@LR=2` |
| 29 | Tollhouse | Commerce | 3 | free |  | `coins:4` |
| 31 | Tollhouse | Commerce | 5 | free |  | `coins:4` |
| 27 | Upriver Wharf | Commerce | 3 | free |  | `trade:raw@L=1` |
| 32 | Upriver Wharf | Commerce | 6 | free |  | `trade:raw@L=1` |
| 35 | Lookout Cairn | Military | 3 | Cl |  | `shield:1` |
| 38 | Lookout Cairn | Military | 5 | Cl |  | `shield:1` |
| 34 | Palisade | Military | 3 | Ti |  | `shield:1` |
| 40 | Palisade | Military | 7 | Ti |  | `shield:1` |
| 36 | Slinger Camp | Military | 3 | Or Gr |  | `shield:2` |
| 37 | Spearmen's Yard | Military | 4 | Or |  | `shield:1` |
| 39 | Spearmen's Yard | Military | 6 | Or |  | `shield:1` |
| 42 | Herb Plot | Science | 3 | Gr |  | `sci:healing` |
| 47 | Herb Plot | Science | 6 | Gr |  | `sci:healing` |
| 45 | Sky Notches | Science | 4 | Ti |  | `sci:stars` |
| 41 | Star Mound | Science | 3 | Cl |  | `sci:stars` |
| 46 | Star Mound | Science | 5 | Cl |  | `sci:stars` |
| 44 | Tally Stones | Science | 4 | In |  | `sci:mechanics` |
| 43 | Tinker's Bench | Science | 3 | Br |  | `sci:mechanics` |
| 48 | Tinker's Bench | Science | 7 | Br |  | `sci:mechanics` |

## Era II

| Id | Name | Colour | Min players | Cost | Chains from | Effects |
|---|---|---|---|---|---|---|
| 49 | Brickfield | Raw | 3 | $1 |  | `prod:2Cl` |
| 50 | Brickfield | Raw | 4 | $1 |  | `prod:2Cl` |
| 53 | Deep Adit | Raw | 3 | $1 |  | `prod:2Or` |
| 54 | Deep Adit | Raw | 6 | $1 |  | `prod:2Or` |
| 51 | Log Flume | Raw | 3 | $1 |  | `prod:2Ti` |
| 52 | Log Flume | Raw | 5 | $1 |  | `prod:2Ti` |
| 55 | Threshing Floor | Raw | 3 | $1 |  | `prod:2Gr` |
| 56 | Threshing Floor | Raw | 7 | $1 |  | `prod:2Gr` |
| 57 | Casting Pits | Crafted | 3 | free |  | `prod:Br` |
| 58 | Casting Pits | Crafted | 5 | free |  | `prod:Br` |
| 61 | Inkmakers' Row | Crafted | 3 | free |  | `prod:In` |
| 62 | Inkmakers' Row | Crafted | 7 | free |  | `prod:In` |
| 59 | Madder Works | Crafted | 3 | free |  | `prod:Dy` |
| 60 | Madder Works | Crafted | 6 | free |  | `prod:Dy` |
| 67 | Assembly Steps | Civic | 4 | Or Or Gr |  | `vp:4` |
| 68 | Assembly Steps | Civic | 5 | Or Or Gr |  | `vp:4` |
| 66 | Chronicle House | Civic | 4 | Ti Dy In | Story Circle | `vp:4` |
| 63 | Council Hall | Civic | 3 | Cl Cl Ti | Moot Stone | `vp:4` |
| 69 | Council Hall | Civic | 6 | Cl Cl Ti | Moot Stone | `vp:4` |
| 64 | Fire Sanctum | Civic | 3 | Cl Ti Dy | Hearth Shrine | `vp:3` |
| 70 | Fire Sanctum | Civic | 7 | Cl Ti Dy | Hearth Shrine | `vp:3` |
| 65 | Water Stair | Civic | 3 | Cl Or Gr | Public Well | `vp:4` |
| 71 | Caravan Rest | Commerce | 3 | Ti Ti |  | `prod:Cl/Ti/Or/Gr` |
| 76 | Caravan Rest | Commerce | 6 | Ti Ti |  | `prod:Cl/Ti/Or/Gr` |
| 72 | Crafts Fair | Commerce | 3 | Cl Gr |  | `prod:Br/Dy/In` |
| 77 | Crafts Fair | Commerce | 7 | Cl Gr |  | `prod:Br/Dy/In` |
| 74 | Dockside Ledger | Commerce | 4 | free |  | `coins:2*crafted@SLR` |
| 73 | Weighhouse | Commerce | 3 | free |  | `coins:1*raw@SLR` |
| 75 | Weighhouse | Commerce | 5 | free |  | `coins:1*raw@SLR` |
| 80 | Bowyers' Field | Military | 3 | Ti Ti Gr | Lookout Cairn | `shield:2` |
| 85 | Bowyers' Field | Military | 6 | Ti Ti Gr | Lookout Cairn | `shield:2` |
| 79 | Chariot Sheds | Military | 3 | Ti Or Gr | Spearmen's Yard | `shield:2` |
| 83 | Chariot Sheds | Military | 5 | Ti Or Gr | Spearmen's Yard | `shield:2` |
| 81 | Drill Square | Military | 4 | Or Gr Gr |  | `shield:2` |
| 86 | Drill Square | Military | 6 | Or Gr Gr |  | `shield:2` |
| 84 | Horse Lines | Military | 5 | Or Gr Gr |  | `shield:2` |
| 78 | Rampart | Military | 3 | Cl Cl Or | Palisade | `shield:2` |
| 87 | Rampart | Military | 7 | Cl Cl Or | Palisade | `shield:2` |
| 82 | Signal Tower | Military | 4 | Cl Ti |  | `shield:1 coins:2` |
| 90 | Cogwright Hall | Science | 3 | Or Or Br | Tinker's Bench | `sci:mechanics` |
| 96 | Cogwright Hall | Science | 7 | Or Or Br | Tinker's Bench | `sci:mechanics` |
| 89 | Healing House | Science | 3 | Ti Gr Dy | Herb Plot | `sci:healing` |
| 95 | Healing House | Science | 6 | Ti Gr Dy | Herb Plot | `sci:healing` |
| 93 | Infirmary Court | Science | 4 | Gr Gr Dy |  | `sci:healing` |
| 92 | Lens Grinders | Science | 3 | Cl Ti Br | Sky Notches | `sci:stars` |
| 91 | Scroll Room | Science | 3 | Ti Dy In | Tally Stones | `sci:mechanics` |
| 97 | Scroll Room | Science | 7 | Ti Dy In | Tally Stones | `sci:mechanics` |
| 88 | Star Platform | Science | 3 | Cl Cl In | Star Mound | `sci:stars` |
| 94 | Star Platform | Science | 5 | Cl Cl In | Star Mound | `sci:stars` |

## Era III

| Id | Name | Colour | Min players | Cost | Chains from | Effects |
|---|---|---|---|---|---|---|
| 101 | Cloud Terraces | Civic | 3 | Ti Ti Gr Br | Water Stair | `vp:5` |
| 109 | Cloud Terraces | Civic | 7 | Ti Ti Gr Br | Water Stair | `vp:5` |
| 102 | Golden Dome | Civic | 3 | Cl Ti Or Gr Br Dy In |  | `vp:8` |
| 99 | Grand Assembly | Civic | 3 | Cl Cl Ti Gr In | Council Hall | `vp:6` |
| 108 | Grand Assembly | Civic | 7 | Cl Cl Ti Gr In | Council Hall | `vp:6` |
| 100 | Hall of Records | Civic | 3 | Ti Ti Dy In | Chronicle House | `vp:5` |
| 105 | Hall of Records | Civic | 5 | Ti Ti Dy In | Chronicle House | `vp:5` |
| 103 | Oath Monolith | Civic | 4 | Cl Or Or Or |  | `vp:6` |
| 107 | Oath Monolith | Civic | 6 | Cl Or Or Or |  | `vp:6` |
| 98 | Sun Court | Civic | 3 | Cl Cl Or Or Dy | Fire Sanctum | `vp:7` |
| 106 | Sun Court | Civic | 6 | Cl Cl Or Or Dy | Fire Sanctum | `vp:7` |
| 104 | Triumphal Way | Civic | 5 | Or Gr Gr Br | Assembly Steps | `vp:5` |
| 113 | Festival Ground | Commerce | 5 | Cl Cl In |  | `coins:2*stages@S end:1*stages@S` |
| 116 | Free Port | Commerce | 7 | Ti Gr Dy |  | `trade:raw@LR=1 vp:1` |
| 111 | Merchant Quay | Commerce | 3 | Ti Gr Gr |  | `coins:1*commerce@S end:1*commerce@S` |
| 115 | Merchant Quay | Commerce | 7 | Ti Gr Gr |  | `coins:1*commerce@S end:1*commerce@S` |
| 110 | Pilgrim Road | Commerce | 3 | Ti Or Dy |  | `coins:2 end:1*colours@S` |
| 114 | Pilgrim Road | Commerce | 6 | Ti Or Dy |  | `coins:2 end:1*colours@S` |
| 112 | Veterans' Market | Commerce | 4 | Or Or Br |  | `coins:1*military@S end:1*military@S` |
| 118 | Bastion | Military | 3 | Cl Cl Cl Or | Rampart | `shield:3` |
| 123 | Bastion | Military | 5 | Cl Cl Cl Or | Rampart | `shield:3` |
| 121 | Battering Works | Military | 4 | Ti Or Or Br | Drill Square | `shield:3` |
| 119 | Cavalry Grounds | Military | 3 | Ti Or Gr Gr | Horse Lines | `shield:3` |
| 125 | Cavalry Grounds | Military | 6 | Ti Or Gr Gr | Horse Lines | `shield:3` |
| 124 | Fire Archers | Military | 5 | Ti Ti Gr Dy | Chariot Sheds | `shield:3` |
| 120 | Galley Docks | Military | 3 | Ti Ti Ti Br | Bowyers' Field | `shield:3` |
| 126 | Galley Docks | Military | 7 | Ti Ti Ti Br | Bowyers' Field | `shield:3` |
| 117 | Siege Yard | Military | 3 | Ti Ti Or Or |  | `shield:3` |
| 122 | Siege Yard | Military | 4 | Ti Ti Or Or |  | `shield:3` |
| 131 | Anatomy Hall | Science | 3 | Or Gr Gr In | Infirmary Court | `sci:healing` |
| 137 | Anatomy Hall | Science | 6 | Or Gr Gr In | Infirmary Court | `sci:healing` |
| 132 | Clockworks | Science | 3 | Cl Or Or Br | Scroll Room | `sci:mechanics` |
| 138 | Clockworks | Science | 7 | Cl Or Or Br | Scroll Room | `sci:mechanics` |
| 129 | Engine House | Science | 3 | Ti Or Or Br | Cogwright Hall | `sci:mechanics` |
| 135 | Engine House | Science | 5 | Ti Or Or Br | Cogwright Hall | `sci:mechanics` |
| 128 | Hospice of Mercy | Science | 3 | Ti Gr Gr Dy | Healing House | `sci:healing` |
| 134 | Hospice of Mercy | Science | 4 | Ti Gr Gr Dy | Healing House | `sci:healing` |
| 127 | Star Tower | Science | 3 | Cl Cl Ti Dy In | Star Platform | `sci:stars` |
| 133 | Star Tower | Science | 4 | Cl Cl Ti Dy In | Star Platform | `sci:stars` |
| 130 | Thinkers' Walk | Science | 3 | Ti Ti Br In | Lens Grinders | `sci:stars` |
| 136 | Thinkers' Walk | Science | 6 | Ti Ti Br In | Lens Grinders | `sci:stars` |
| 146 | Architects' Circle | Guild | drawn | Cl Ti Or Gr Br |  | `end:1*stages@SLR` |
| 140 | Artisans' Circle | Guild | drawn | Ti Ti Br Dy |  | `vp:2 end:1*crafted@SLR` |
| 143 | Captains' Circle | Guild | drawn | Or Or Gr Br |  | `shield:1 end:1*military@LR` |
| 139 | Masons' Circle | Guild | drawn | Cl Cl Or Or Gr |  | `end:1*raw@SLR` |
| 142 | Merchants' Circle | Guild | drawn | Ti Gr Gr In |  | `end:1*commerce@SLR` |
| 141 | Patrons' Circle | Guild | drawn | Cl Or Or Dy In |  | `end:1*civic@SLR/2` |
| 144 | Sages' Circle | Guild | drawn | Ti Ti Br Dy In |  | `sci:any` |
| 147 | Scholars' Circle | Guild | drawn | Ti Gr Gr Dy |  | `end:1*science@LR` |
| 145 | Wardens' Circle | Guild | drawn | Cl Cl Or Gr |  | `end:1*defeats@LR end:1*victories@S` |

## Leaders (leaders module, docs/cradle/LEADERS.md)

| Id | Name | Coin cost | Effects |
|---|---|---|---|
| 0 | Kiln Mother | 3 | `cheap:civic` |
| 1 | Spear Quartermaster | 3 | `cheap:military` |
| 2 | Lamp Scholar | 3 | `cheap:science` |
| 3 | Caravan Broker | 2 | `cheap:commerce` |
| 4 | Circle Steward | 4 | `cheap:guild` |
| 5 | Stone Diviner | 3 | `cheap:stage` |
| 6 | Old Shield-Bearer | 4 | `shield:2` |
| 7 | Drum Captain | 3 | `shield:1 end:1*victories@S` |
| 8 | Truce Keeper | 2 | `vp:1 end:1*defeats@S` |
| 9 | Sky Watcher | 5 | `sci:stars` |
| 10 | Root Healer | 5 | `sci:healing` |
| 11 | Gear Wright | 5 | `sci:mechanics` |
| 12 | Wandering Sage | 7 | `sci:any` |
| 13 | Purse Keeper | 1 | `coins:4` |
| 14 | Ford Toll-Keeper | 2 | `toll:1` |
| 15 | Line Keeper | 3 | `chaincoins:2` |
| 16 | Altar Priest | 2 | `stagecoins:2` |
| 17 | Market Crier | 1 | `sellplus:2` |
| 18 | Talent Seeker | 2 | `leaderdisc:2` |
| 19 | Hearth Chronicler | 4 | `end:1*civic@S` |
| 20 | Master of Crafts | 3 | `end:1*crafted@S end:1*raw@S/2` |
| 21 | Exalted Builder | 4 | `end:2*stages@S` |
| 22 | Storyteller | 3 | `vp:3` |
| 23 | Venerable Founder | 6 | `vp:6` |
| 24 | Envoy of Peoples | 3 | `end:1*leaders@LR` |
| 25 | Keeper of Colours | 4 | `end:1*colours@S` |
| 26 | Dye Factor | 3 | `trade:crafted@LR=2` |
| 27 | Harbour Master | 3 | `trade:raw@LR=1` |
| 28 | War Singer | 3 | `end:1*military@S` |
| 29 | Merchant Patron | 3 | `coins:1*commerce@S end:1*commerce@S` |

## Monuments

| Monument | Starting good | Side | Stage | Cost | Effects |
|---|---|---|---|---|---|
| Kiln Terraces | Clay | A | 1 | Cl Cl | `vp:3` |
|  |  |  | 2 | Ti Ti Gr | `prod:Cl/Ti/Or/Gr` |
|  |  |  | 3 | Cl Cl Cl Dy | `vp:7` |
|  |  | B | 1 | Ti Ti | `coins:3 vp:2` |
|  |  |  | 2 | Or Gr Gr | `shield:1 vp:2` |
|  |  |  | 3 | Cl Cl Cl In | `vp:5` |
| Cedar Ark | Timber | A | 1 | Ti Ti | `vp:3` |
|  |  |  | 2 | Or Or Gr | `freebuild` |
|  |  |  | 3 | Ti Ti Ti Br | `vp:7` |
|  |  | B | 1 | Cl Gr | `trade:raw@LR=1` |
|  |  |  | 2 | Ti Ti Or | `vp:3` |
|  |  |  | 3 | Ti Ti Ti In | `vp:6` |
| Ember Forge | Ore | A | 1 | Or Or | `vp:3` |
|  |  |  | 2 | Cl Cl Ti | `shield:2` |
|  |  |  | 3 | Or Or Or Br | `vp:7` |
|  |  | B | 1 | Cl Ti | `shield:1 coins:2` |
|  |  |  | 2 | Or Or Gr | `shield:1 vp:2` |
|  |  |  | 3 | Or Or Gr Br | `vp:5` |
| Great Granary | Grain | A | 1 | Gr Gr | `vp:3` |
|  |  |  | 2 | Cl Ti Or | `prod:Br/Dy/In` |
|  |  |  | 3 | Gr Gr Gr In | `vp:7` |
|  |  | B | 1 | Ti Gr | `vp:2 coins:2` |
|  |  |  | 2 | Cl Cl Or | `lastcard` |
|  |  |  | 3 | Gr Gr Gr Br | `vp:6` |
| Bronze Gate | Bronze | A | 1 | Cl Ti | `vp:3` |
|  |  |  | 2 | Or Or Gr | `discardbuild` |
|  |  |  | 3 | Cl Cl Ti Ti | `vp:7` |
|  |  | B | 1 | Or Gr | `vp:2 discardbuild` |
|  |  |  | 2 | Cl Cl Ti | `vp:2 discardbuild` |
|  |  |  | 3 | Ti Ti Or In | `vp:4` |
| Star Archive | Ink | A | 1 | Cl Ti | `vp:3` |
|  |  |  | 2 | Gr Gr Dy | `sci:any` |
|  |  |  | 3 | Or Or Br Dy | `vp:7` |
|  |  | B | 1 | Ti Gr | `coins:3 vp:1` |
|  |  |  | 2 | Cl Cl Or Dy | `sci:any vp:1` |
|  |  |  | 3 | Ti Or Or In | `vp:6` |
| Saffron Pavilion | Dye | A | 1 | Gr Gr | `vp:3` |
|  |  |  | 2 | Ti Ti Or | `lastcard` |
|  |  |  | 3 | Cl Cl Gr Gr | `vp:7` |
|  |  | B | 1 | Cl Or | `vp:2 coins:2` |
|  |  |  | 2 | Ti Ti Gr | `copyguild` |
|  |  |  | 3 | Cl Or Or Br | `vp:5` |
