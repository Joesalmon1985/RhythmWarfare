using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using CatanOutbreak;
using CR = Cradle.Core;
using CAT = Catan.Core;

namespace Trio
{
    /// <summary>
    /// CATAN + Outbreak + Cradle settings (docs/trio/RULES.md). The CATAN + Outbreak part is a normal
    /// <see cref="CombinedConfig"/> (changed with <see cref="CombinedSet"/>), the Cradle part a normal
    /// <see cref="CR.CradleConfig"/> (changed with <see cref="CradleSet"/>); the fields here are the two new
    /// interactions, the draft frequency and the three-game victory.
    /// </summary>
    public sealed class TrioConfig
    {
        public int Players = 4;                 // 3-6 (the CATAN range)
        public ulong Seed = 1;

        // ---- interaction 1: industrial production
        public bool Industry = true;
        /// <summary>P(success) for a CATAN resource with n mapped symbols is 1 - IndustryBase^n.</summary>
        public double IndustryBase = 0.5;
        /// <summary>Cradle good code = CATAN resource, comma separated (codes Cl Ti Or Gr Br Dy In; brick wood wool wheat ore).</summary>
        public string Mapping = DefaultMapping;
        public const string DefaultMapping = "Ti=wood,Cl=brick,Br=brick,Or=ore,In=ore,Dy=wool,Gr=wheat";
        /// <summary>Also count the monument's starting good (default off).</summary>
        public bool IndustryStartGood;
        /// <summary>Also count production on commerce cards (default off).</summary>
        public bool IndustryCommerce;
        /// <summary>Also count production on completed monument stages (default off).</summary>
        public bool IndustryMonument;
        /// <summary>Most industry cards per primary turn (one roll per resource already caps it at 5).</summary>
        public int IndustryMaxCards = 5;

        // ---- interaction 2: science cures
        public bool ScienceCures = true;

        // ---- Cradle drafting
        /// <summary>A Cradle drafting phase after every DraftEvery-th primary turn (1 = after every primary turn).</summary>
        public int DraftEvery = 1;
        /// <summary>Drafting rounds in each drafting phase.</summary>
        public int DraftRounds = 1;

        // ---- victory (collective survival = the CATAN + Outbreak CuresToWin, set through CombinedSet)
        /// <summary>The individual CATAN victory also needs all three Cradle eras completed.</summary>
        public bool RequireEras = true;
        /// <summary>CATAN games per match (docs/match/DECISIONS.md). 1 (default): the original three-game rules, the
        /// match ends with its one CATAN game. 2-3: the match rules: a 10-point win ends a CATAN game and a new one
        /// starts (2 settlements per player on the spots that gathered most; the last game runs on); the match ends
        /// when every disease is cured and Cradle is over; the winner has most CATAN wins (ties: Cradle score).</summary>
        public int CatanGames = 1;

        public int MaxTurns = 400;
        public bool RecordEvents = true;
        /// <summary>CATAN + Outbreak settings, "Name=value;Name=value" (CombinedConfig fields, e.g. "CuresToWin=4;Surges=5").</summary>
        public string CombinedSet = "";
        /// <summary>Cradle settings, "Name=value;Name=value" (CradleConfig fields, e.g. "StartCoins=3").</summary>
        public string CradleSet = "";
        /// <summary>Cradle's leaders module (docs/cradle/LEADERS.md), on by default since 12 Dec 2026; a CradleSet entry
        /// "Leaders=..." overrides it. Saved settings without this field are older matches and read as false.</summary>
        public bool CradleLeaders = true;
        /// <summary>Version of the match rules (<see cref="MatchCombinedDefaults"/>): 4 (default: version 3 tuned against the
        /// trained trio team); 3 = outbreak hexes, shield actions, faster infection (tuned on the tendency AIs); 2 = the
        /// leaders-on calibration; 1 = the first calibration (leaders off). Saved settings without this field are older
        /// matches and read as 1.</summary>
        public int MatchRules = 4;
        /// <summary>Match rules version 3 and later: a player's Outbreak turn gets one extra action for every
        /// ShieldsPerAction shields in their Cradle city, at most MaxShieldActions.</summary>
        public int ShieldsPerAction = 2;
        public int MaxShieldActions = 2;

        public TrioConfig Clone() => (TrioConfig)MemberwiseClone();

        /// <summary>The match rules of docs/match/DECISIONS.md and docs/match/RULES.md: up to 3 CATAN games, and a
        /// Cradle drafting round every 6th primary turn (unless DraftEvery was already changed). The Outbreak settings
        /// of the match rules (<see cref="MatchCombinedDefaults"/>) apply whenever CatanGames &gt; 1.</summary>
        public TrioConfig WithMatchRules(int catanGames = 3)
        {
            var c = Clone();
            c.CatanGames = catanGames;
            if (c.DraftEvery == 1) c.DraftEvery = MatchDraftEvery;
            return c;
        }

        public const int MatchDraftEvery = 6;

        /// <summary>
        /// CATAN + Outbreak settings of the match rules (calibrated in docs/match/RULES.md for about 50% collective
        /// defeat of the heuristic table at every player count): an Outbreak turn every 6th primary turn, 5 cards per
        /// cure, no spread after the cures, and per player count:
        /// version 2 (leaders on): 3 players 7 surges, hand limit 6; 4 players 7 surges, hand limit 5; 5 players 7 surges;
        /// 6 players 8 surges, outbreak limit 9.
        /// version 1 (leaders off): 3-4 players 6 surges, hand limit 6; 5-6 players 8 surges, 5 actions per Outbreak turn.
        /// CombinedSet entries override these.
        /// </summary>
        public static string MatchCombinedDefaults(int players, int version = 4) =>
            "OutbreakEvery=6;CureCards=5;SpreadAfterCures=false;" + (version >= 4 ? MatchV4(players) : version == 3 ? MatchV3(players) : version <= 1
                ? (players <= 4 ? "Surges=6;OutbreakSet=HandLimit=6" : "Surges=8;OutbreakSet=ActionsPerTurn=5")
                : players <= 3 ? "Surges=7;OutbreakSet=HandLimit=6"
                : players == 4 ? "Surges=7;OutbreakSet=HandLimit=5"
                : players == 5 ? "Surges=7"
                : "Surges=8;OutbreakSet=OutbreakLimit=9");

        /// <summary>Match rules version 3: an outbreak shuts down the hexes around its city until
        /// it is treated below 3 cubes, Cradle shields give Outbreak actions (TrioGame), the infection track starts at 3
        /// cards (3,3,3,4,4,5,5), 7 surges, hand limit 6 at 3-4 players.</summary>
        public static string MatchV3(int players) =>
            "OutbreakBlocksHexes=true;Surges=7;OutbreakSet=SpreadTrack=3/3/3/4/4/5/5" + (players <= 4 ? ",HandLimit=6" : "");

        /// <summary>Match rules version 4 (default since 12 Dec 2026; tuned so the trained trio team survives about half its
        /// matches): version 3's links, 8 surges, 6 cards per cure, outbreak limit 6; infection track 5,5,5,6,6,7,7 and hand
        /// limit 6 at 3-4 players, 6,6,6,7,7,8,8 at 5-6 players; cubes per strain 16 (3 and 5 players) or 15 (4 and 6).</summary>
        public static string MatchV4(int players) =>
            "OutbreakBlocksHexes=true;Surges=8;CureCards=6;OutbreakSet=OutbreakLimit=6," + (players <= 3 ? "SpreadTrack=5/5/5/6/6/7/7,HandLimit=6,CubesPerStrain=16"
                : players == 4 ? "SpreadTrack=5/5/5/6/6/7/7,HandLimit=6,CubesPerStrain=15"
                : players == 5 ? "SpreadTrack=6/6/6/7/7/8/8,CubesPerStrain=16"
                : "SpreadTrack=6/6/6/7/7/8/8,CubesPerStrain=15");

        private static readonly FieldInfo[] Fields = typeof(TrioConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public override string ToString() =>
            string.Join(" ", Fields.Select(f => f.Name + "=" + Text(f.GetValue(this))));

        private static string Text(object v) =>
            v is string s ? (s.Length == 0 ? "-" : s) : v is double d ? d.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);

        /// <summary>A configuration saved in a replay: one written before the leaders module (no "CradleLeaders=") is
        /// read with the module off, and one written before match rules version 2 (no "MatchRules=") with version 1, so old
        /// replays still rebuild exactly.</summary>
        public static TrioConfig ParseSaved(string text)
        {
            var c = Parse(text);
            if (!text.Contains("CradleLeaders=")) c.CradleLeaders = false;   // saved before the leaders module
            if (!text.Contains("MatchRules=")) c.MatchRules = 1;              // saved before the leaders-on calibration
            return c;
        }

        /// <summary>Settings text (command line --set): fields not named keep their defaults, leaders on included.</summary>
        public static TrioConfig Parse(string text)
        {
            var c = new TrioConfig();
            foreach (var part in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) c.Set(part.Substring(0, eq), part.Substring(eq + 1));
            }
            return c;
        }

        public void Set(string name, string value)
        {
            var f = Fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("Unknown trio setting: " + name);
            object v = f.FieldType == typeof(string) ? (value == "-" ? "" : value)
                     : Convert.ChangeType(value, f.FieldType, CultureInfo.InvariantCulture);
            f.SetValue(this, v);
        }

        /// <summary>The CATAN resource (0 brick, 1 wood, 2 wool, 3 wheat, 4 ore) of each Cradle good, -1 if unmapped.</summary>
        public int[] ParseMapping()
        {
            var m = new int[CR.Res.Count];
            for (int i = 0; i < m.Length; i++) m[i] = -1;
            foreach (var kv in (Mapping ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = kv.IndexOf('=');
                if (eq <= 0) throw new ArgumentException("Mapping entry must be Good=resource: " + kv);
                int good = CR.Res.Parse(kv.Substring(0, eq).Trim());
                string res = kv.Substring(eq + 1).Trim().ToLowerInvariant();
                int r = Array.IndexOf(CAT.Res.Names, res);
                if (r < 0 && res != "-" && res != "none") throw new ArgumentException("Unknown CATAN resource in mapping: " + res);
                m[good] = r;
            }
            return m;
        }

        /// <summary>1 - IndustryBase^n, by repeated multiplication (no Math.Pow, so every runtime gives the same bits).</summary>
        public double SuccessChance(int n)
        {
            if (n <= 0) return 0;
            double f = 1;
            for (int i = 0; i < n; i++) f *= IndustryBase;
            return 1 - f;
        }

        public CombinedConfig ToCombined()
        {
            var c = new CombinedConfig { Players = Players, Seed = CAT.Rng.Mix(Seed, 0x7C0BUL), MaxTurns = MaxTurns, RecordEvents = RecordEvents };
            string set = CombinedSet ?? "";
            if (CatanGames > 1) set = MatchCombinedDefaults(Players, MatchRules) + ";" + set;   // the match rules' defaults first; given settings override
            string outbreakSet = "";
            foreach (var kv in set.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = kv.IndexOf('=');
                if (eq <= 0) continue;
                string name = kv.Substring(0, eq).Trim(), value = kv.Substring(eq + 1).Trim();
                // Outbreak settings accumulate (later ones win inside the Outbreak engine's own parsing).
                if (string.Equals(name, "OutbreakSet", StringComparison.OrdinalIgnoreCase)) { if (value == "-") value = ""; outbreakSet = outbreakSet.Length > 0 && value.Length > 0 ? outbreakSet + "," + value : outbreakSet + value; continue; }
                c.Set(name, value);
            }
            if (outbreakSet.Length > 0) c.OutbreakSet = outbreakSet;
            c.Players = Players; c.RecordEvents = RecordEvents;
            return c;
        }

        public CR.CradleConfig ToCradle()
        {
            var c = new CR.CradleConfig { Players = Players, Seed = CAT.Rng.Mix(Seed, 0x7C4DUL), RecordEvents = RecordEvents, Leaders = CradleLeaders };
            foreach (var kv in (CradleSet ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = kv.IndexOf('=');
                if (eq > 0) Cradle.Runner.CradleConfigText.Set(c, kv.Substring(0, eq).Trim(), kv.Substring(eq + 1).Trim());
            }
            c.Players = Players; c.RecordEvents = RecordEvents;
            return c;
        }
    }

    public enum TKind : byte { Combined, Cradle, Cure, Allocate }

    /// <summary>One decision: a CATAN + Outbreak action, a Cradle action, a science cure (strain) or an industry allocation (code).</summary>
    public readonly struct TAction : IEquatable<TAction>
    {
        public readonly TKind Kind;
        public readonly CAction C;
        public readonly CR.CAction D;
        public readonly int Arg;

        private TAction(TKind k, CAction c, CR.CAction d, int arg) { Kind = k; C = c; D = d; Arg = arg; }
        public static TAction Combined(CAction a) => new TAction(TKind.Combined, a, default, 0);
        public static TAction Cradle(CR.CAction a) => new TAction(TKind.Cradle, default, a, 0);
        public static TAction Cure(int strain) => new TAction(TKind.Cure, default, default, strain);
        public static TAction Allocate(int code) => new TAction(TKind.Allocate, default, default, code);

        public bool Equals(TAction o) => Kind == o.Kind && (Kind == TKind.Combined ? C.Equals(o.C) : Kind == TKind.Cradle ? D.Equals(o.D) : Arg == o.Arg);
        public override bool Equals(object obj) => obj is TAction o && Equals(o);
        public override int GetHashCode() => Kind == TKind.Combined ? C.GetHashCode() : Kind == TKind.Cradle ? D.GetHashCode() * 17 + 3 : Arg * 8 + (int)Kind;

        public string Serialize() =>
            Kind == TKind.Combined ? "X " + C.Serialize() : Kind == TKind.Cradle ? "D " + D : Kind == TKind.Cure ? "S " + Arg.ToString(CultureInfo.InvariantCulture) : "A " + Arg.ToString(CultureInfo.InvariantCulture);

        public override string ToString() =>
            Kind == TKind.Combined ? C.ToString() : Kind == TKind.Cradle ? "Cradle " + D : Kind == TKind.Cure ? "ScienceCure(strain " + Arg + ")" : "Allocate(" + Industry.AllocationText(Arg) + ")";

        public static TAction Parse(string s)
        {
            s = s.Trim();
            if (s.StartsWith("X ")) return Combined(CAction.Parse(s.Substring(2)));
            if (s.StartsWith("D ")) return Cradle(CR.CAction.Parse(s.Substring(2)));
            if (s.StartsWith("S ")) return Cure(int.Parse(s.Substring(2), CultureInfo.InvariantCulture));
            if (s.StartsWith("A ")) return Allocate(int.Parse(s.Substring(2), CultureInfo.InvariantCulture));
            throw new FormatException("Not a trio action: " + s);
        }
    }

    public enum TStage : byte { Combined, Cradle, Cure, Industry, Over }

    public enum TEventType : byte
    {
        PrimaryTurnEnded,     // Player = primary player, A = primary turns completed
        DraftRoundStarted,    // Player = primary player of the phase, A = era, B = round
        DraftRoundResolved,   // A = era, B = round (of the round just resolved)
        CradleFinished,       // A = Cradle winner (-1 shared)
        IndustryAllocation,   // Player, A = allocation code (either/or symbols per CATAN resource)
        IndustryRoll,         // Player, A = CATAN resource, B = symbols, C = 1 success / 0 failure, D = 1 card given, 0 none (see E)
        IndustryNoCard,       // Player, A = resource, B = 1 bank empty / 2 turn cap reached
        ScienceSet,           // Player, A = completed sets now (counted from established symbols), B = 1 cure pending / 0 no uncured disease left
        ScienceCure,          // Player, A = strain, B = set number it used, C = 1 if it eradicated the strain
        ScienceSetWasted,     // Player, A = set number (every disease already cured)
        GameEnded,            // A = winner (-1 none), B = 1 collective defeat, C = 1 truncated
        CatanGameEnded,       // match rules: Player = winner of that CATAN game (-1 none), A = CATAN game number, B = 1 if decided by most points at the end of the match
        CatanGameStarted,     // match rules: A = CATAN game number, B = first player
    }

    public readonly struct TEvent
    {
        public readonly TEventType Type;
        public readonly int Player, A, B, C, D, Turn;
        public TEvent(TEventType t, int player, int a, int b, int c, int d, int turn) { Type = t; Player = player; A = a; B = b; C = c; D = d; Turn = turn; }
        public override string ToString() => $"[t{Turn}] {Type} p{Player} {A} {B} {C} {D}";
    }
}
