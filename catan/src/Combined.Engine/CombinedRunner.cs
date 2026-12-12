using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Outbreak.AI;
using Outbreak.Core;
using Outbreak.Runner;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>
    /// What one seat may know. CATAN information is the seat's CATAN <see cref="Observation"/> (other players'
    /// development cards and the decks stay hidden). Outbreak information is public except the deck orders, which
    /// <see cref="Outbreak"/> re-randomises. Combined facts below are all public. The real game is never exposed.
    /// </summary>
    public sealed class CombinedObservation
    {
        private readonly CombinedGame _g;
        public readonly int Me;
        public readonly Observation Catan;
        private OutbreakObservation _ob;

        public CombinedObservation(CombinedGame g, int me)
        {
            _g = g; Me = me;
            Catan = Observation.For(g.Catan, me);
        }

        public CStage Stage => _g.Stage;
        public CombinedConfig Config => _g.Config;
        public IslandMap Map => _g.Map;
        public int N => _g.N;
        public int TurnPlayer => _g.TurnPlayer;
        public int CatanTurn => _g.Catan.Turn;
        /// <summary>Outbreak view (built on first use: it copies and re-randomises the hidden decks).</summary>
        public OutbreakObservation Outbreak => _ob ?? (_ob = new OutbreakObservation(_g.Outbreak, Me));

        // Public Outbreak facts, cheap to read without building the Outbreak view.
        public int CubesOn(int city) => _g.Outbreak.CubesOn(city);
        public int Cubes(int city, int strain) => _g.Outbreak.Cubes[city, strain];
        /// <summary>The city is in outbreak (public): with OutbreakBlocksHexes its touching hexes produce nothing.</summary>
        public bool InOutbreak(int city) => _g.Outbreak.InOutbreak(city);
        public int OutbreakStrain(int city) => _g.Outbreak.OutbreakStrain[city];
        /// <summary>The hex produces nothing because a touching city is in outbreak (only with OutbreakBlocksHexes).</summary>
        public bool HexBlocked(int h) => _g.Config.OutbreakBlocksHexes && _g.HexInOutbreak(h);
        public bool Infected(int vertex) => _g.Infected(vertex);
        public bool Cured(int strain) => _g.Outbreak.Cured[strain];
        public int CuredCount => _g.Outbreak.CuredCount;
        public int Outbreaks => _g.Outbreak.Outbreaks;
        public int OutbreakLimit => _g.Outbreak.Config.OutbreakLimit;
        public int Supply(int strain) => _g.Outbreak.Supply[strain];
        public int SpreadRate => _g.Outbreak.SpreadRate;
        public bool Hospital(int city) => _g.Outbreak.Hospital[city];
        public int Location(int p) => _g.Outbreak.Location[p];
        public int Role(int p) => _g.Outbreak.Role[p];
        public int OutbreakHandCount(int p) => _g.Outbreak.Hand[p].Count;
        public int PublicVictoryPoints(int p) => _g.Catan.PublicVictoryPoints(p);
        public int MyVictoryPoints => _g.Catan.TotalVictoryPoints(Me);
        public int LostToInfection(int p) => _g.Catan.Stats[p].ResourcesLostToInfection;
    }

    public interface ICombinedPolicy
    {
        string Name { get; }
        void Reset(int seat, int players, ulong seed);
        CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation);
    }

    /// <summary>Uniformly random legal actions (validation).</summary>
    public sealed class RandomCombinedPolicy : ICombinedPolicy
    {
        private Rng _rng;
        public string Name => "random";
        public void Reset(int seat, int players, ulong seed) => _rng = new Rng(seed);
        public CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            explanation = null;
            return legal[_rng.Next(legal.Count)];
        }
    }

    /// <summary>
    /// A CATAN policy for CATAN decisions and an Outbreak policy for Outbreak decisions, each unaware of the other
    /// game (the baseline the combined AI is compared with). Never plays the medical Knight.
    /// </summary>
    public sealed class CompositePolicy : ICombinedPolicy
    {
        public readonly IPolicy CatanPolicy;
        public readonly IOutbreakPolicy OutbreakPolicy;
        private readonly string _name;
        private readonly List<GameAction> _c = new List<GameAction>(128);
        private readonly List<OAction> _o = new List<OAction>(256);

        public CompositePolicy(IPolicy c, IOutbreakPolicy o, string name) { CatanPolicy = c; OutbreakPolicy = o; _name = name; }
        public string Name => _name;
        public void Reset(int seat, int players, ulong seed)
        {
            CatanPolicy.Reset(seat, players, Rng.Mix(seed, 1));
            OutbreakPolicy.Reset(seat, players, Rng.Mix(seed, 2));
        }

        public CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            if (obs.Stage == CStage.Outbreak)
            {
                _o.Clear(); foreach (var a in legal) _o.Add(a.O);
                return CAction.Outbreak(OutbreakPolicy.Choose(obs.Outbreak, _o, out explanation));
            }
            _c.Clear(); foreach (var a in legal) if (a.Kind == CKind.Catan) _c.Add(a.C);
            return CAction.Catan(CatanPolicy.Choose(obs.Catan, _c, out explanation));
        }
    }

    public static class CombinedPolicyFactory
    {
        /// <summary>Extra names (the combined AI registers its tendencies here).</summary>
        public static Func<string, ICombinedPolicy> Extra;
        public static readonly List<string> Known = new List<string> { "random", "<catan>+<outbreak> (e.g. development+containment)",
            "altruistic", "self-interested", "pragmatic", "opportunistic", "<tendency>/<catan style>/<outbreak style>", "<tendency>:Setting=value;...", "nn:<file> or nn:<file>@<tendency> (combined network)" };

        public static ICombinedPolicy Create(string name)
        {
            string s = name.Trim();
            if (s == "random") return new RandomCombinedPolicy();
            var nn = NeuralCombinedPolicy.TryCreate(s);
            if (nn != null) return nn;
            int plus = s.IndexOf('+');
            var t = Tendency.Parse(s);
            if (t != null) return new CombinedHeuristic(t);
            if (plus > 0) return new CompositePolicy(PolicyFactory.Create(s.Substring(0, plus)), OutbreakPolicyFactory.Create(s.Substring(plus + 1)), s);
            var p = Extra?.Invoke(s);
            if (p != null) return p;
            throw new ArgumentException($"Unknown combined policy '{name}'. Known: {string.Join(", ", Known)}");
        }
    }

    /// <summary>Drives one combined game.</summary>
    public sealed class CombinedRunner
    {
        public readonly CombinedGame Game;
        public readonly ICombinedPolicy[] Seats;
        public readonly List<CAction> Actions = new List<CAction>(4096);
        public readonly int[] InvalidAttempts;
        public int MaxActionsPerTurn = 3000;
        public CAction LastAction { get; private set; }
        public int LastActor { get; private set; } = -1;
        public string LastExplanation { get; private set; }
        private readonly List<CAction> _legal = new List<CAction>(256);
        private int _turnSeen = -1, _inTurn;

        public CombinedRunner(CombinedConfig cfg, ICombinedPolicy[] seats)
        {
            Game = new CombinedGame(cfg);
            if (seats.Length != Game.N) throw new ArgumentException("One policy per player.");
            Seats = seats;
            InvalidAttempts = new int[seats.Length];
            for (int p = 0; p < seats.Length; p++) seats[p].Reset(p, seats.Length, Rng.Mix(cfg.Seed, 0xC0UL + (ulong)p));
        }

        public static CombinedRunner Create(CombinedConfig cfg, IEnumerable<string> names) =>
            new CombinedRunner(cfg, names.Select(CombinedPolicyFactory.Create).ToArray());

        public bool Step()
        {
            if (Game.IsOver) return false;
            int p = Game.CurrentPlayer;
            Game.GetLegalActions(_legal);
            var obs = new CombinedObservation(Game, p);
            var a = Seats[p].Choose(obs, _legal, out string why);
            if (!Game.Apply(a))
            {
                InvalidAttempts[p]++;
                a = Fallback(_legal);
                why = "(invalid choice replaced by a safe legal action)";
                if (!Game.Apply(a)) throw new InvalidOperationException("Fallback rejected: " + a);
            }
            Actions.Add(a); LastAction = a; LastActor = p; LastExplanation = why;
            if (Game.Catan.Turn != _turnSeen) { _turnSeen = Game.Catan.Turn; _inTurn = 0; }
            if (++_inTurn > MaxActionsPerTurn) Game.ForceTruncate();
            return true;
        }

        public bool ApplyExternal(CAction a, string why = null)
        {
            int p = Game.CurrentPlayer;
            if (!Game.Apply(a)) { if (p >= 0) InvalidAttempts[p]++; return false; }
            Actions.Add(a); LastAction = a; LastActor = p; LastExplanation = why;
            return true;
        }

        private static CAction Fallback(List<CAction> legal)
        {
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.EndTurn) return a;
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.RejectTrade) return a;
            foreach (var a in legal) if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.CancelTrade) return a;
            foreach (var a in legal) if (a.Kind == CKind.Outbreak && a.O.Type == OB.ActionType.Pass) return a;
            return legal[0];
        }

        public void RunToEnd() { while (Step()) { } }
    }

    /// <summary>A saved combined game: settings, seat names and every action.</summary>
    public sealed class CombinedReplay
    {
        public const string Magic = "CATAN-OUTBREAK-REPLAY 1";
        public CombinedConfig Config;
        public string[] Policies;
        public List<CAction> Actions = new List<CAction>();
        public ulong FinalHash;

        public static CombinedReplay From(CombinedRunner r) => new CombinedReplay
        {
            Config = r.Game.Config.Clone(), Policies = r.Seats.Select(s => s.Name).ToArray(),
            Actions = new List<CAction>(r.Actions), FinalHash = r.Game.StateHash(),
        };

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Magic);
            sb.AppendLine("config " + Config);
            sb.AppendLine("policies " + string.Join(",", Policies));
            sb.AppendLine("final " + FinalHash.ToString("x16"));
            sb.AppendLine("actions " + Actions.Count);
            foreach (var a in Actions) sb.AppendLine(a.Serialize());
            return sb.ToString();
        }

        public static CombinedReplay Parse(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != Magic) throw new FormatException("Not a CATAN + Outbreak replay.");
            var r = new CombinedReplay();
            int i = 1;
            for (; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.StartsWith("config ")) r.Config = CombinedConfig.Parse(l.Substring(7));
                else if (l.StartsWith("policies ")) r.Policies = l.Substring(9).Split(',');
                else if (l.StartsWith("final ")) r.FinalHash = Convert.ToUInt64(l.Substring(6), 16);
                else if (l.StartsWith("actions ")) { i++; break; }
            }
            for (; i < lines.Length; i++) if (lines[i].Trim().Length > 0) r.Actions.Add(CAction.Parse(lines[i]));
            return r;
        }

        /// <summary>Replays every action on a new game; throws if one is refused. Runner truncation (if any) is
        /// reapplied when the actions run out before the game ends.</summary>
        public CombinedGame Rebuild()
        {
            var g = new CombinedGame(Config);
            for (int k = 0; k < Actions.Count; k++)
                if (!g.Apply(Actions[k])) throw new InvalidOperationException($"Replay action {k} ({Actions[k]}) was refused.");
            if (!g.IsOver && g.StateHash() != FinalHash) g.ForceTruncate();
            return g;
        }
    }

    /// <summary>Integrity checks for the combined game (on top of each engine's own invariants).</summary>
    public static class CombinedInvariants
    {
        public static string Check(CombinedGame g)
        {
            var sb = new StringBuilder();
            string c = Invariants.Check(g.Catan);
            if (c != null && c.Length > 0) sb.Append("CATAN: " + c + "; ");
            string o = OutbreakInvariants.Check(g.Outbreak);
            if (o != null && o.Length > 0) sb.Append("Outbreak: " + o + "; ");
            bool over = g.Catan.IsOver || g.Outbreak.IsOver;
            if (g.IsOver != over) sb.Append($"combined over {g.IsOver} but CATAN over {g.Catan.IsOver}, Outbreak over {g.Outbreak.IsOver}; ");
            if (g.Outbreak.Won) sb.Append("Outbreak declared a standalone win inside the combined game; ");
            if (g.Stage == CStage.Outbreak)
            {
                if (g.Config.OutbreakEvery > 1) { if (g.Catan.Phase != CAT.Phase.Main && !g.BetweenCatanGames) sb.Append("Outbreak turn while CATAN is not in its main phase; "); }
                else if (g.BetweenCatanGames)
                {
                    if (g.Outbreak.Active != (g.Catan.Player1 + g.N - 1) % g.N) sb.Append("Outbreak turn between CATAN games out of order; ");
                    if (g.Catan.Phase != CAT.Phase.PreRoll || g.Catan.Turn != 1) sb.Append("new CATAN game not waiting at its first turn; ");
                }
                else
                {
                    if (g.Outbreak.Active != g.Catan.Player1) sb.Append("Outbreak turn of a player who is not the CATAN turn player; ");
                    if (g.Catan.Phase != CAT.Phase.Main) sb.Append("Outbreak turn while CATAN is not in its main phase; ");
                    if (g.Catan.Config.PairedPlayers && !g.Catan.InPairedPhase) sb.Append("Outbreak turn before the paired phase; ");
                }
            }
            if (g.Stage == CStage.Catan && g.Catan.Turn > 0 && g.Config.OutbreakEvery <= 1 && g.Outbreak.Active != g.Catan.Player1)
                sb.Append($"turn order out of step (CATAN {g.Catan.Player1}, Outbreak {g.Outbreak.Active}); ");
            if (g.Winner >= 0)
            {
                if (g.Outbreak.CuredCount < g.Config.CuresToWin) sb.Append("a winner before the required cures; ");
                if (g.Catan.TotalVictoryPoints(g.Winner) < GameConfig.VictoryPointsToWin) sb.Append("a winner without 10 VP; ");
                if (g.CollectiveDefeat) sb.Append("a winner and a collective defeat; ");
            }
            if (g.CollectiveDefeat && g.Outbreak.Defeat == Defeat.None) sb.Append("collective defeat without an Outbreak defeat; ");
            var cityIn = new bool[OB.Cards.Cities];
            for (int v = 0; v < g.Catan.Topo.VertexCount; v++) if (g.Catan.VertexOwner[v] >= 0 && g.Catan.VertexCity[v]) cityIn[g.Map.DistrictOfVertex[v]] = true;
            for (int d = 0; d < OB.Cards.Cities; d++)
                if (g.Outbreak.CityHospital[d] != (cityIn[d] && g.Config.CitiesAreHospitals)) sb.Append($"district {d}: city hospital {g.Outbreak.CityHospital[d]} but CATAN city {cityIn[d]}; ");
            if (g.Outbreak.AllCured && g.Outbreak.Phase == OB.Phase.EventWindow
                && (g.Outbreak.Window == WindowPoint.BetweenDraws || g.Outbreak.Window == WindowPoint.Recycle
                    || g.Outbreak.Window == WindowPoint.BeforeSpread && !g.Config.SpreadAfterCures))
                sb.Append("a draw window (or, under rules v1, an infection window) after every strain was cured; ");
            return sb.ToString();
        }

        /// <summary>Throws rejected actions at the game (wrong stage, bad Knight targets, random CATAN and Outbreak
        /// actions) and checks each left the state unchanged.</summary>
        public static string ProbeIllegal(CombinedGame g, Rng rng, int probes = 6)
        {
            ulong h = g.StateHash();
            for (int i = 0; i < probes; i++)
            {
                CAction a;
                switch (rng.Next(3))
                {
                    case 0: a = CAction.Knight(rng.Next(52) - 2, rng.Next(6) - 1); break;
                    case 1: a = CAction.Catan(new GameAction((CAT.ActionType)rng.Next(20), rng.Next(120) - 5, rng.Next(7) - 1)); break;
                    default: a = CAction.Outbreak(new OAction((OB.ActionType)rng.Next(OAction.TypeCount), rng.Next(60) - 3, rng.Next(8) - 1, rng.Next(50) - 1, rng.Next(5) - 1, (ulong)rng.Next(1 << 20))); break;
                }
                if (g.IsLegal(a)) continue;
                if (a.Kind == CKind.Catan && a.C.Type == CAT.ActionType.ProposeTrade) continue;
                if (g.Apply(a)) return "illegal action accepted: " + a;
                if (g.StateHash() != h) return "rejected action changed the state: " + a;
            }
            return null;
        }
    }
}
