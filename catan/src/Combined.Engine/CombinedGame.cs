using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Catan.Core;
using Outbreak.Core;
using Outbreak.Runner;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>When a player with enough victory points (and all required cures found) wins.</summary>
    public enum VictoryTiming
    {
        /// <summary>Default: as in CATAN, only during that player's own CATAN turn (checked after every CATAN action
        /// of the turn, including the first one, so cures found earlier count from the start of their turn).</summary>
        OwnCatanTurn,
        /// <summary>Alternative: also at the end of that player's own Outbreak turn (e.g. right after their cure).</summary>
        OwnCatanOrOutbreakTurn,
    }

    /// <summary>Combined-game settings. Every interaction can be switched off for balance experiments.</summary>
    public sealed class CombinedConfig
    {
        public int Players = 4;                  // 3-6 (the CATAN range); 5-6 use the extended board and paired players
        public ulong Seed = 1;
        /// <summary>Surge cards in the Outbreak player deck; 0 = by player count (rules v2: 3 players 6, 4 players 5, 5 players 4, 6 players 3).</summary>
        public int Surges = 0;
        /// <summary>Cards of one colour needed for a cure in the combined game (rules v2: 3; standalone Outbreak uses 4).</summary>
        public int CureCards = 3;
        /// <summary>Rules v2: after all cures disease keeps spreading every Outbreak turn (no player cards are drawn).
        /// False (rules v1): after all cures there are no draws and no infections.</summary>
        public bool SpreadAfterCures = true;
        public int EffectiveSurges => Surges > 0 ? Surges : Players <= 3 ? 6 : Players == 4 ? 5 : Players == 5 ? 4 : 3;
        /// <summary>Cures that must be discovered before anyone can win by victory points (0 = plain CATAN victory).</summary>
        public int CuresToWin = 4;
        public VictoryTiming Timing = VictoryTiming.OwnCatanTurn;
        public bool InfectionBlocksProduction = true;
        /// <summary>Three-game match (rules v3): a city in outbreak (it outbroke and has not been treated below 3 cubes of
        /// that strain since) stops every CATAN hex touching its district from producing, for everyone. Default off.</summary>
        public bool OutbreakBlocksHexes;
        public bool CitiesAreHospitals = true;
        public bool MedicalKnight = true;
        public int MaxTurns = 400;
        public bool RecordEvents = true;
        /// <summary>Extra Outbreak settings, "Name=value,Name=value" (e.g. "CureCards=5,HandLimit=7").</summary>
        public string OutbreakSet = "";
        /// <summary>Outbreak cadence. 1 (default, rules v2): every primary turn ends with that player's Outbreak turn.
        /// K &gt; 1 (match rules): only every K-th primary turn ends with an Outbreak turn, taken by the next player in
        /// Outbreak's own turn order, so the Outbreak game stretches over K times as many CATAN turns.</summary>
        public int OutbreakEvery = 1;

        public CombinedConfig Clone() => (CombinedConfig)MemberwiseClone();

        private static readonly FieldInfo[] Fields = typeof(CombinedConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public override string ToString() =>
            string.Join(" ", Fields.Select(f => f.Name + "=" + (f.GetValue(this) is string s ? (s.Length == 0 ? "-" : s) : Convert.ToString(f.GetValue(this), CultureInfo.InvariantCulture))));

        public static CombinedConfig Parse(string text)
        {
            var c = new CombinedConfig();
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
                    ?? throw new ArgumentException("Unknown combined setting: " + name);
            object v = f.FieldType == typeof(string) ? (value == "-" ? "" : value)
                     : f.FieldType.IsEnum ? Enum.Parse(f.FieldType, value, true)
                     : Convert.ChangeType(value, f.FieldType, CultureInfo.InvariantCulture);
            f.SetValue(this, v);
        }
    }

    public enum CKind : byte { Catan, Outbreak, MedicalKnight }

    /// <summary>One combined decision: a CATAN action, an Outbreak action, or the medical Knight (City, Strain).</summary>
    public readonly struct CAction : IEquatable<CAction>
    {
        public readonly CKind Kind;
        public readonly GameAction C;
        public readonly OAction O;
        public readonly int City, Strain;

        private CAction(CKind k, GameAction c, OAction o, int city, int strain) { Kind = k; C = c; O = o; City = city; Strain = strain; }
        public static CAction Catan(GameAction a) => new CAction(CKind.Catan, a, default, -1, -1);
        public static CAction Outbreak(OAction a) => new CAction(CKind.Outbreak, default, a, -1, -1);
        public static CAction Knight(int city, int strain) => new CAction(CKind.MedicalKnight, default, default, city, strain);

        public bool Equals(CAction o) => Kind == o.Kind && (Kind == CKind.Catan ? C.Equals(o.C) : Kind == CKind.Outbreak ? O.Equals(o.O) : City == o.City && Strain == o.Strain);
        public override bool Equals(object obj) => obj is CAction o && Equals(o);
        public override int GetHashCode() => Kind == CKind.Catan ? C.GetHashCode() : Kind == CKind.Outbreak ? O.GetHashCode() * 31 + 1 : City * 8 + Strain + 77;

        /// <summary>Round-trippable text (replays).</summary>
        public string Serialize() =>
            Kind == CKind.Catan ? "C " + C.Serialize() : Kind == CKind.Outbreak ? "O " + O : $"K {City} {Strain}";
        public override string ToString() =>
            Kind == CKind.Catan ? "CATAN " + C : Kind == CKind.Outbreak ? "Outbreak " + O : $"MedicalKnight(city {City}, strain {Strain})";

        public static CAction Parse(string s)
        {
            s = s.Trim();
            if (s.StartsWith("C ")) return Catan(GameAction.Parse(s.Substring(2)));
            if (s.StartsWith("O ")) return Outbreak(OAction.Parse(s.Substring(2)));
            if (s.StartsWith("K "))
            {
                var p = s.Substring(2).Split(' ');
                return Knight(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture));
            }
            throw new FormatException("Not a combined action: " + s);
        }
    }

    public enum CStage : byte { Catan, Outbreak, Over }

    /// <summary>
    /// CATAN + Outbreak (docs/combined/RULES.md). Wraps one CATAN game and one Outbreak game played by the same seats:
    /// each primary player's CATAN turn (including the paired player's phase with 5-6 players) is followed by that
    /// player's Outbreak turn, then play passes on. Interactions: infected districts produce nothing; CATAN cities are
    /// hospitals; a Knight may be played as a medical Knight; a player wins with 10 VP only once the required cures
    /// are found; an Outbreak defeat is a defeat for everyone. All rule checks stay in the two engines.
    /// </summary>
    public sealed class CombinedGame
    {
        public readonly CombinedConfig Config;
        public Game Catan { get; private set; }
        /// <summary>CATAN games played in this game (three-game match: a new one may start after a win).</summary>
        public int CatanGames { get; private set; } = 1;
        private bool _skipCatanEndTurn;
        /// <summary>Three-game match: the winning turn's Outbreak turn is running after a new CATAN game began (whose
        /// first turn waits for it), so CATAN is at the start of the next player's turn.</summary>
        public bool BetweenCatanGames => _skipCatanEndTurn && Stage == CStage.Outbreak;
        public readonly OutbreakGame Outbreak;
        public readonly IslandMap Map;
        public readonly int N;
        public CStage Stage { get; private set; } = CStage.Catan;
        public int Winner { get; private set; } = -1;
        public bool CollectiveDefeat { get; private set; }
        public bool Truncated { get; private set; }
        public int ActionCount { get; private set; }
        public int RejectedActionCount { get; private set; }
        /// <summary>CATAN turn number of the turn in which the last required cure was found (-1 if not yet).</summary>
        public int CuresCompleteTurn { get; private set; } = -1;
        public int MedicalKnights, CityHospitals, HospitalsReturned;
        public readonly int[] MedicalKnightsBy;
        /// <summary>Turns in which an Outbreak turn was played, per primary player.</summary>
        public int OutbreakTurns { get; private set; }
        /// <summary>Primary turns completed: the CATAN turn (with the paired phase) and its Outbreak turn, if any, are over.</summary>
        public int PrimaryTurnsCompleted { get; private set; }
        /// <summary>Primary turns whose CATAN part is over (cadence counter).</summary>
        private int _primaryEnded;
        private bool Cadence => Config.OutbreakEvery > 1;

        private int _outbreakTurn;
        private readonly List<GameAction> _catanLegal = new List<GameAction>(128);
        private readonly List<OAction> _outLegal = new List<OAction>(256);

        public CombinedGame(CombinedConfig config)
        {
            Config = config.Clone();
            if (Config.Players < 3 || Config.Players > 6) throw new ArgumentException("The combined game is for 3-6 players.");
            if (Config.OutbreakEvery < 1) throw new ArgumentException("OutbreakEvery must be at least 1.");
            N = Config.Players;
            Catan = NewCatan();
            var oc = new OutbreakConfig
            {
                Players = N, Seed = Rng.Mix(Config.Seed, 0x0B7BUL), Surges = Config.EffectiveSurges, CureCards = Config.CureCards, SpreadAfterAllCures = Config.SpreadAfterCures, FirstPlayer = Catan.FirstPlayer,
                EndOnAllCures = false, MaxTurns = int.MaxValue / 2, RecordEvents = Config.RecordEvents,
            };
            if (!string.IsNullOrEmpty(Config.OutbreakSet))
                foreach (var kv in Config.OutbreakSet.Split(','))
                {
                    int eq = kv.IndexOf('=');
                    if (eq > 0) ConfigText.Set(oc, kv.Substring(0, eq).Trim(), kv.Substring(eq + 1).Trim());
                }
            oc.FirstPlayer = Catan.FirstPlayer; oc.EndOnAllCures = false; oc.Players = N;
            Outbreak = new OutbreakGame(oc);
            Map = IslandMap.For(Catan.Config.Extended);
            WireCatan();
            MedicalKnightsBy = new int[N];
            if (Config.CuresToWin <= 0) CuresCompleteTurn = 0;
            // With very few cubes the initial infections can already run a strain out: the game is lost at setup.
            if (Outbreak.IsOver) { CollectiveDefeat = Outbreak.Defeat != Defeat.None; Truncated = !CollectiveDefeat; Stage = CStage.Over; }
        }

        /// <summary>True when a district touching the hex is in outbreak (<see cref="CombinedConfig.OutbreakBlocksHexes"/>).</summary>
        public bool HexInOutbreak(int h)
        {
            foreach (int v in Catan.Topo.HexVertices[h]) if (Outbreak.InOutbreak(Map.DistrictOfVertex[v])) return true;
            return false;
        }

        /// <summary>Optional hook (three-game match): extra actions for the Outbreak player whose turn starts.</summary>
        public Func<int, int> OutbreakTurnBonus;

        private void EnterOutbreakTurn()
        {
            Stage = CStage.Outbreak;
            _outbreakTurn = Outbreak.Turn;
            OutbreakTurns++;
            if (OutbreakTurnBonus != null) Outbreak.AddTurnActions(OutbreakTurnBonus(Outbreak.Active));
        }

        private Game NewCatan() => new Game(new GameConfig { Players = N, Seed = Rng.Mix(Config.Seed, 0xCA7A4UL), MaxTurns = Config.MaxTurns, RecordEvents = Config.RecordEvents });

        private void WireCatan()
        {
            Catan.ProductionBlocked = v => Config.InfectionBlocksProduction && Outbreak.CubesOn(Map.DistrictOfVertex[v]) > 0;
            Catan.HexProductionBlocked = Config.OutbreakBlocksHexes ? HexInOutbreak : (Func<int, bool>)null;
            Catan.VictoryGate = p => Outbreak.CuredCount >= Config.CuresToWin;
        }

        /// <summary>
        /// Three-game match (docs/match/DECISIONS.md): after a CATAN win, starts a new CATAN game on the same board while
        /// the Outbreak game goes on. Player p starts with settlements on spots[p] (two vertices); every CATAN city stops
        /// being a hospital. If the Outbreak turn of the primary player of the winning turn (with 5-6 players the winner
        /// may be the paired player) is still due, the game continues with it and the new CATAN game's first turn
        /// belongs to the next player; otherwise the new game starts with the next Outbreak player's CATAN turn.
        /// Additive: existing games never call this. Returns the new CATAN game (its VictoryGate is the combined one;
        /// callers may replace it).
        /// </summary>
        public Game StartNextCatanGame(int[][] spots)
        {
            if (Stage != CStage.Over || Winner < 0 || CollectiveDefeat) throw new InvalidOperationException("A new CATAN game starts only after a CATAN win.");
            int primary = Catan.Player1;
            bool outbreakDue;
            int first;
            if (Cadence)
            {
                // The winning turn counts as a primary turn; it ends with an Outbreak turn if one is due.
                _primaryEnded++;
                outbreakDue = _primaryEnded % Config.OutbreakEvery == 0;
                first = (primary + 1) % N;
                if (!outbreakDue) PrimaryTurnsCompleted++;
            }
            else
            {
                outbreakDue = Outbreak.Active == primary;
                first = outbreakDue ? (primary + 1) % N : Outbreak.Active;
            }
            Catan = NewCatan();
            CatanGames++;
            WireCatan();
            Catan.StartFromPreset(spots, first, 0x9A3E00UL + (ulong)CatanGames);
            CityHospitals = 0;
            Outbreak.RemoveCityHospitals();
            Winner = -1;
            if (outbreakDue)
            {
                EnterOutbreakTurn();
                _skipCatanEndTurn = true;
            }
            else Stage = CStage.Catan;
            return Catan;
        }

        public bool IsOver => Stage == CStage.Over;
        public int CurrentPlayer => Stage == CStage.Catan ? Catan.CurrentPlayer : Stage == CStage.Outbreak ? Outbreak.CurrentPlayer : -1;
        /// <summary>The primary player whose turn it is (CATAN Player1; during setup, -1).</summary>
        public int TurnPlayer => Catan.Turn > 0 ? Catan.Player1 : -1;

        /// <summary>True when a building on this vertex produces nothing now.</summary>
        public bool Infected(int vertex) => Outbreak.CubesOn(Map.DistrictOfVertex[vertex]) > 0;

        /// <summary>True if <paramref name="a"/> is the CATAN action that ends the primary turn (and so starts the Outbreak turn).</summary>
        private bool EndsPrimaryTurn(GameAction a) =>
            a.Type == CAT.ActionType.EndTurn && Catan.Phase == CAT.Phase.Main && (!Catan.Config.PairedPlayers || Catan.InPairedPhase);

        public void GetLegalActions(List<CAction> list)
        {
            list.Clear();
            if (Stage == CStage.Catan)
            {
                Catan.GetLegalActions(_catanLegal);
                bool knight = false;
                foreach (var a in _catanLegal) { list.Add(CAction.Catan(a)); if (a.Type == CAT.ActionType.PlayKnight) knight = true; }
                if (knight && Config.MedicalKnight)
                    for (int c = 0; c < OB.Cards.Cities; c++)
                        for (int s = 0; s < OB.Strain.Count; s++)
                            if (Outbreak.Cubes[c, s] > 0) list.Add(CAction.Knight(c, s));
            }
            else if (Stage == CStage.Outbreak)
            {
                Outbreak.GetLegalActions(_outLegal);
                foreach (var a in _outLegal) list.Add(CAction.Outbreak(a));
            }
        }

        public bool IsLegal(CAction a)
        {
            switch (Stage)
            {
                case CStage.Catan:
                    if (a.Kind == CKind.Catan) return Catan.IsLegal(a.C);
                    if (a.Kind == CKind.MedicalKnight)
                        return Config.MedicalKnight && a.City >= 0 && a.City < OB.Cards.Cities && a.Strain >= 0 && a.Strain < OB.Strain.Count
                               && Outbreak.Cubes[a.City, a.Strain] > 0 && Catan.IsLegal(GameAction.Simple(CAT.ActionType.PlayKnight));
                    return false;
                case CStage.Outbreak: return a.Kind == CKind.Outbreak && Outbreak.IsLegal(a.O);
                default: return false;
            }
        }

        /// <summary>Applies an action for the current decider. False (state unchanged) if illegal. CATAN trade proposals,
        /// which are never in the legal list, are accepted when CATAN accepts them.</summary>
        public bool Apply(CAction a)
        {
            if (IsOver) { RejectedActionCount++; return false; }
            if (Stage == CStage.Catan)
            {
                if (a.Kind == CKind.MedicalKnight)
                {
                    if (!IsLegal(a)) { RejectedActionCount++; return false; }
                    int p = Catan.CurrentPlayer;
                    Catan.PlayKnightWithoutRobber();
                    Outbreak.MedicalKnight(p, a.City, a.Strain);
                    MedicalKnights++; MedicalKnightsBy[p]++;
                }
                else if (a.Kind == CKind.Catan)
                {
                    if (EndsPrimaryTurn(a.C) && Cadence)
                    {
                        if (!Catan.IsLegal(a.C)) { RejectedActionCount++; return false; }
                        _primaryEnded++;
                        if (_primaryEnded % Config.OutbreakEvery == 0)
                        {
                            // An Outbreak turn is due: the next player in Outbreak order takes it before the turn passes on.
                            EnterOutbreakTurn();
                        }
                        else
                        {
                            if (!Catan.Apply(a.C)) throw new InvalidOperationException("CATAN refused a legal end of turn.");
                            PrimaryTurnsCompleted++;
                        }
                    }
                    else if (EndsPrimaryTurn(a.C))
                    {
                        if (!Catan.IsLegal(a.C)) { RejectedActionCount++; return false; }
                        // The CATAN turn is over; the same player's Outbreak turn comes before the turn passes on.
                        if (Outbreak.Active != Catan.Player1) throw new InvalidOperationException($"Turn order out of step: CATAN {Catan.Player1}, Outbreak {Outbreak.Active}.");
                        EnterOutbreakTurn();
                    }
                    else
                    {
                        if (!Catan.Apply(a.C)) { RejectedActionCount++; return false; }
                        if (a.C.Type == CAT.ActionType.BuildCity && Config.CitiesAreHospitals)
                        {
                            CityHospitals++;
                            if (Outbreak.AddCityHospital(Map.DistrictOfVertex[a.C.Arg])) HospitalsReturned++;
                        }
                    }
                }
                else { RejectedActionCount++; return false; }
                ActionCount++;
                AfterCatan();
                return true;
            }
            // Outbreak stage.
            if (a.Kind != CKind.Outbreak || !Outbreak.Apply(a.O)) { RejectedActionCount++; return false; }
            ActionCount++;
            if (CuresCompleteTurn < 0 && Outbreak.CuredCount >= Config.CuresToWin) CuresCompleteTurn = Catan.Turn;
            if (Outbreak.IsOver)
            {
                if (Outbreak.Defeat != Defeat.None) CollectiveDefeat = true; else Truncated = true;
                Stage = CStage.Over;
                return true;
            }
            if (Outbreak.Turn != _outbreakTurn)
            {
                // The Outbreak turn ended: optionally a win check for the turn player, then the CATAN turn passes on.
                Stage = CStage.Catan;
                PrimaryTurnsCompleted++;
                if (Config.Timing == VictoryTiming.OwnCatanOrOutbreakTurn) Catan.RecheckWin();
                if (_skipCatanEndTurn) _skipCatanEndTurn = false;     // a new CATAN game already starts with the next player
                else if (!Catan.IsOver && !Catan.Apply(GameAction.Simple(CAT.ActionType.EndTurn)))
                    throw new InvalidOperationException("CATAN refused the end of turn after the Outbreak turn.");
                AfterCatan();
            }
            return true;
        }

        private void AfterCatan()
        {
            if (!Catan.IsOver) return;
            if (Catan.Winner >= 0) Winner = Catan.Winner; else Truncated = true;
            Stage = CStage.Over;
        }

        /// <summary>Ends the game as truncated (runner safety limits).</summary>
        public void ForceTruncate() { if (IsOver) return; Truncated = true; Stage = CStage.Over; Catan.ForceTruncate(3); }

        public ulong StateHash()
        {
            ulong h = Rng.Mix(Catan.StateHash(), Outbreak.StateHash());
            h = Rng.Mix(h, (ulong)Stage * 131UL + (ulong)(Winner + 1) * 7UL + (CollectiveDefeat ? 3UL : 0UL) + (Truncated ? 5UL : 0UL));
            h = Rng.Mix(h, (ulong)(MedicalKnights * 1000 + CityHospitals));
            if (Cadence) h = Rng.Mix(h, (ulong)_primaryEnded * 977UL + (ulong)PrimaryTurnsCompleted);   // only with the cadence: default hashes unchanged
            return h;
        }

        public string ResultText =>
            !IsOver ? "in progress" : Winner >= 0 ? $"P{Winner + 1} wins" : CollectiveDefeat ? $"everyone loses ({Outbreak.Defeat})" : "stopped (turn limit)";
    }
}
