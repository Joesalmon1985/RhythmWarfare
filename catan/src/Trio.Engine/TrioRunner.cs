using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using CatanOutbreak;
using Cradle.AI;
using Cradle.Runner;
using Outbreak.Core;
using Outbreak.Runner;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio
{
    /// <summary>
    /// What one seat may know. CATAN + Outbreak information is the seat's <see cref="CombinedObservation"/> (other
    /// players' development cards and the decks hidden). Cradle information is the seat's
    /// <see cref="CR.CradleObservation"/> (the table and its own hand; other hands and this round's committed choices
    /// hidden: only whether a seat has chosen). Trio facts below are public: Cradle cities are on the table, so every
    /// seat's industry symbols and science sets are public. The real game is never exposed.
    /// </summary>
    public sealed class TrioObservation
    {
        private readonly TrioGame _g;
        public readonly int Me;
        private CombinedObservation _co;
        private CR.CradleObservation _cr;

        public TrioObservation(TrioGame g, int me) { _g = g; Me = me; }

        public TStage Stage => _g.Stage;
        public TrioConfig Config => _g.Config;
        public CombinedConfig CombinedConfig => _g.Combined.Config;
        public int N => _g.N;
        public int Turn => _g.Catan.Turn;
        public int TurnPlayer => _g.TurnPlayer;
        public int PrimaryTurns => _g.PrimaryTurns;
        public int DraftPrimary => _g.DraftPrimary;
        public CombinedObservation Combined => _co ?? (_co = new CombinedObservation(_g.Combined, Me));
        public CR.CradleObservation Cradle => _cr ?? (_cr = new CR.CradleObservation(_g.Cradle, Me));

        // Public trio facts.
        public int[] Map => _g.Map;
        public Industry.Symbols IndustrySymbols(int p) => _g.IndustrySymbols(p);
        public int EstablishedSets(int p) => _g.EstablishedSets(p);
        public int SetsUsed(int p) => _g.SetsUsed[p];
        public int Science(int p, int symbol) => _g.Cradle.Cities[p].Science[symbol];
        public int ScienceCures => _g.ScienceCures;
        public int CuredCount => _g.Outbreak.CuredCount;
        public bool Cured(int strain) => _g.Outbreak.Cured[strain];
        public int Era => _g.Cradle.Era;
        public int Round => _g.Cradle.Round;
        public bool CradleOver => _g.Cradle.IsOver;
        /// <summary>Drafting rounds still to come (0 once era III is over).</summary>
        public int DraftRoundsLeft => _g.Cradle.IsOver ? 0 : (3 - _g.Cradle.Era) * CR.CradleGame.Rounds + (CR.CradleGame.Rounds - _g.Cradle.Round) + 1;
        public int IndustryCards(int p) => _g.IndustryCards[p];
        public int Bank(int r) => _g.Catan.Bank[r];
        /// <summary>The allocations on offer (industry stage, deciding seat only), else empty.</summary>
        public IReadOnlyList<int> Allocations => _g.Stage == TStage.Industry && _g.CurrentPlayer == Me ? _g.Allocations : (IReadOnlyList<int>)new int[0];
        // Match rules (public): the match turn, the CATAN games started and won.
        public bool MatchRules => _g.MatchRules;
        public int MatchTurn => _g.MatchTurn;
        public int CatanGamesStarted => _g.CatanGamesStarted;
        public int CatanWins(int p) => _g.CatanWins[p];
        // Match rules v3 (public): shields and the Outbreak actions they give.
        public bool ShieldActions => _g.ShieldActions;
        public int Shields(int p) => _g.Cradle.Cities[p].Shields;
        public int ShieldBonus(int p) => _g.ShieldBonus(p);
    }

    public interface ITrioPolicy
    {
        string Name { get; }
        void Reset(int seat, int players, ulong seed);
        TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation);
    }

    /// <summary>Uniformly random legal actions (validation).</summary>
    public sealed class RandomTrioPolicy : ITrioPolicy
    {
        private Rng _rng;
        public string Name => "random";
        public void Reset(int seat, int players, ulong seed) => _rng = new Rng(seed);
        public TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            explanation = null;
            return legal[_rng.Next(legal.Count)];
        }
    }

    /// <summary>
    /// The baseline: a CATAN + Outbreak policy for those decisions and a standalone Cradle policy for drafting, each
    /// unaware of the new interactions; a science cure takes the first uncured strain and an allocation the first code.
    /// Name: "plain:&lt;combined policy&gt;|&lt;cradle policy&gt;".
    /// </summary>
    public sealed class PlainTrioPolicy : ITrioPolicy
    {
        public readonly ICombinedPolicy CombinedPolicy;
        public readonly ICradlePolicy CradlePolicy;
        private readonly string _name;
        private readonly List<CAction> _c = new List<CAction>(256);
        private readonly List<CR.CAction> _d = new List<CR.CAction>(128);

        public PlainTrioPolicy(ICombinedPolicy c, ICradlePolicy d, string name) { CombinedPolicy = c; CradlePolicy = d; _name = name; }
        public string Name => _name;
        public void Reset(int seat, int players, ulong seed)
        {
            CombinedPolicy.Reset(seat, players, Rng.Mix(seed, 1));
            CradlePolicy.Reset(seat, players, Rng.Mix(seed, 2));
        }

        public TAction Choose(TrioObservation obs, IReadOnlyList<TAction> legal, out string explanation)
        {
            explanation = null;
            switch (obs.Stage)
            {
                case TStage.Combined:
                    _c.Clear(); foreach (var a in legal) _c.Add(a.C);
                    return TAction.Combined(CombinedPolicy.Choose(obs.Combined, _c, out explanation));
                case TStage.Cradle:
                    _d.Clear(); foreach (var a in legal) _d.Add(a.D);
                    return TAction.Cradle(CradlePolicy.Choose(obs.Cradle, _d, out explanation));
                default: return legal[0];
            }
        }
    }

    public static class TrioPolicyFactory
    {
        /// <summary>Extra names: the trio heuristic and networks register here.</summary>
        public static Func<string, ITrioPolicy> Extra;
        public static readonly List<string> Known = new List<string> { "random", "plain:<combined>|<cradle> (e.g. plain:pragmatic|balanced)",
            "<tendency>[/catan/outbreak][:settings][|cradle style][#TrioWeight=v;...] (altruistic, self-interested, pragmatic, opportunistic)",
            "nn:<file>[@tendency][#noadv][#sample] or trionn:<file>... (trio network, docs/trio/NETWORK.md)" };

        public static ITrioPolicy Create(string name)
        {
            string s = name.Trim();
            if (s == "random") return new RandomTrioPolicy();
            if (s.StartsWith("plain:"))
            {
                string body = s.Substring(6);
                int bar = body.LastIndexOf('|');
                string c = bar >= 0 ? body.Substring(0, bar) : body, d = bar >= 0 ? body.Substring(bar + 1) : "balanced";
                return new PlainTrioPolicy(CombinedPolicyFactory.Create(c), CradlePolicyFactory.Create(d), s);
            }
            var nn = NeuralTrioPolicy.TryCreate(s);   // the trio network: nn:path or trionn:path [@tendency][#noadv][#sample]
            if (nn != null) return nn;
            var h = TrioHeuristic.TryCreate(s);
            if (h != null) return h;
            var p = Extra?.Invoke(s);
            if (p != null) return p;
            throw new ArgumentException($"Unknown trio policy '{name}'. Known: {string.Join(", ", Known)}");
        }
    }

    /// <summary>Drives one game.</summary>
    public sealed class TrioRunner
    {
        public readonly TrioGame Game;
        public readonly ITrioPolicy[] Seats;
        public readonly List<TAction> Actions = new List<TAction>(8192);
        public readonly int[] InvalidAttempts;
        public int MaxActionsPerTurn = 3000;
        public TAction LastAction { get; private set; }
        public int LastActor { get; private set; } = -1;
        public string LastExplanation { get; private set; }
        private readonly List<TAction> _legal = new List<TAction>(256);
        private int _turnSeen = -1, _inTurn;

        public TrioRunner(TrioConfig cfg, ITrioPolicy[] seats)
        {
            Game = new TrioGame(cfg);
            if (seats.Length != Game.N) throw new ArgumentException("One policy per player.");
            Seats = seats;
            InvalidAttempts = new int[seats.Length];
            for (int p = 0; p < seats.Length; p++) seats[p].Reset(p, seats.Length, SeatSeed(cfg.Seed, p));
        }

        public static ulong SeatSeed(ulong seed, int p) => Rng.Mix(seed, 0x7A0UL + (ulong)p);

        public static TrioRunner Create(TrioConfig cfg, IEnumerable<string> names) =>
            new TrioRunner(cfg, names.Select(TrioPolicyFactory.Create).ToArray());

        public bool Step()
        {
            if (Game.IsOver) return false;
            int p = Game.CurrentPlayer;
            if (p < 0 || p >= Seats.Length)
                throw new InvalidOperationException($"No player to act although the match is not over: seed {Game.Config.Seed}, players {Game.N}, stage {Game.Stage}, " +
                    $"combined stage {Game.Combined.Stage}, Outbreak phase {Game.Outbreak.Phase}, defeat {Game.Outbreak.Defeat}, CATAN game {Game.CatanGamesStarted}, match turn {Game.MatchTurn}");
            Game.GetLegalActions(_legal);
            TAction a; string why = null;
            if (_legal.Count == 1 && Game.Stage != TStage.Combined) a = _legal[0];   // a forced Cradle/cure/allocation choice
            else a = Seats[p].Choose(new TrioObservation(Game, p), _legal, out why);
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

        public bool ApplyExternal(TAction a, string why = null)
        {
            int p = Game.CurrentPlayer;
            if (!Game.Apply(a)) { if (p >= 0) InvalidAttempts[p]++; return false; }
            Actions.Add(a); LastAction = a; LastActor = p; LastExplanation = why;
            return true;
        }

        public static TAction Fallback(IReadOnlyList<TAction> legal)
        {
            foreach (var a in legal) if (a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.EndTurn) return a;
            foreach (var a in legal) if (a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.RejectTrade) return a;
            foreach (var a in legal) if (a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.CancelTrade) return a;
            foreach (var a in legal) if (a.Kind == TKind.Combined && a.C.Kind == CKind.Outbreak && a.C.O.Type == OB.ActionType.Pass) return a;
            return legal[0];
        }

        public void RunToEnd() { while (Step()) { } }
    }

    /// <summary>A saved three-game match: settings, seat names and every action.</summary>
    public sealed class TrioReplay
    {
        public const string Magic = "CATAN-OUTBREAK-CRADLE-REPLAY 1";
        public TrioConfig Config;
        public string[] Policies;
        public List<TAction> Actions = new List<TAction>();
        public ulong FinalHash;

        public static TrioReplay From(TrioRunner r) => new TrioReplay
        {
            Config = r.Game.Config.Clone(), Policies = r.Seats.Select(s => s.Name).ToArray(),
            Actions = new List<TAction>(r.Actions), FinalHash = r.Game.StateHash(),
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

        public static TrioReplay Parse(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != Magic) throw new FormatException("Not a CATAN + Outbreak + Cradle replay.");
            var r = new TrioReplay();
            int i = 1;
            for (; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.StartsWith("config ")) r.Config = TrioConfig.ParseSaved(l.Substring(7));
                else if (l.StartsWith("policies ")) r.Policies = l.Substring(9).Split(',');
                else if (l.StartsWith("final ")) r.FinalHash = Convert.ToUInt64(l.Substring(6), 16);
                else if (l.StartsWith("actions ")) { i++; break; }
            }
            for (; i < lines.Length; i++) if (lines[i].Trim().Length > 0) r.Actions.Add(TAction.Parse(lines[i]));
            return r;
        }

        /// <summary>Replays every action on a new game; throws if one is refused. Runner truncation (if any) is
        /// reapplied when the actions run out before the game ends.</summary>
        public TrioGame Rebuild(int count = -1)
        {
            var g = new TrioGame(Config);
            int n = count < 0 ? Actions.Count : Math.Min(count, Actions.Count);
            for (int k = 0; k < n; k++)
                if (!g.Apply(Actions[k])) throw new InvalidOperationException($"Replay action {k} ({Actions[k]}) was refused.");
            if (count < 0 && !g.IsOver && g.StateHash() != FinalHash) g.ForceTruncate();
            return g;
        }
    }

    /// <summary>Integrity checks for the three-game match, on top of the CATAN + Outbreak and Cradle invariants.</summary>
    public static class TrioInvariants
    {
        public static string Check(TrioGame g)
        {
            var sb = new StringBuilder();
            string c = CombinedInvariants.Check(g.Combined);
            if (!string.IsNullOrEmpty(c)) sb.Append(c);
            string d = CradleInvariants.Check(g.Cradle);
            if (!string.IsNullOrEmpty(d)) sb.Append("Cradle: " + d + "; ");
            if (g.MatchRules)
            {
                // Match rules: several CATAN games; the match ends with Outbreak won and Cradle over, or a defeat.
                if (g.CatanGamesStarted < 1 || g.CatanGamesStarted > g.Config.CatanGames) sb.Append($"{g.CatanGamesStarted} CATAN games started; ");
                int decided = 0, wins = 0;
                foreach (int w in g.CatanGameWinners) if (w >= 0) decided++;
                for (int p = 0; p < g.N; p++) wins += g.CatanWins[p];
                if (wins != decided) sb.Append("CATAN win counts disagree with the game winners; ");
                int finished = g.CatanGameWinners.Count;
                if (finished != g.CatanGamesStarted - 1 && !(g.IsOver && finished == g.CatanGamesStarted) && !(g.IsOver && finished == g.CatanGamesStarted - 1))
                    sb.Append($"{finished} CATAN games finished of {g.CatanGamesStarted}; ");
                if (g.IsOver && g.Winner >= 0)
                {
                    if (g.CollectiveDefeat) sb.Append("a winner in a collective defeat; ");
                    if (g.Outbreak.CuredCount < g.Combined.Config.CuresToWin) sb.Append("a match winner before every disease was cured; ");
                    if (!g.Cradle.IsOver) sb.Append("a match winner before Cradle was over; ");
                    for (int p = 0; p < g.N; p++) if (g.CatanWins[p] > g.CatanWins[g.Winner]) sb.Append("the match winner does not have the most CATAN wins; ");
                }
                if (g.IsOver && g.CollectiveDefeat != g.Combined.CollectiveDefeat) sb.Append("collective defeat differs from the combined game; ");
                if (!g.IsOver && g.Combined.IsOver) sb.Append("the combined game is over but the match is not; ");
            }
            else
            {
            if (g.IsOver != g.Combined.IsOver) sb.Append($"trio over {g.IsOver} but combined over {g.Combined.IsOver}; ");
            if (g.Winner != (g.IsOver ? g.Combined.Winner : -1)) sb.Append("trio winner differs from the combined winner; ");
            }
            if (g.Winner >= 0 && !g.MatchRules)
            {
                if (g.Config.RequireEras && !g.Cradle.IsOver) sb.Append("a winner before the three Cradle eras were completed; ");
                if (g.Outbreak.CuredCount < g.Combined.Config.CuresToWin) sb.Append("a winner before collective survival was secured; ");
                if (g.Catan.TotalVictoryPoints(g.Winner) < GameConfig.VictoryPointsToWin) sb.Append("a winner without 10 VP; ");
            }
            // Cures: every cured strain was found either conventionally (Cure action) or by science.
            if (g.Outbreak.CuresDiscovered + g.ScienceCures != g.Outbreak.CuredCount)
                sb.Append($"cures {g.Outbreak.CuredCount} but {g.Outbreak.CuresDiscovered} conventional + {g.ScienceCures} science; ");
            int pending = g.CureQueue.Count;
            for (int p = 0; p < g.N; p++)
            {
                int sets = g.EstablishedSets(p);
                if (g.SetsUsed[p] > sets) sb.Append($"P{p + 1} used {g.SetsUsed[p]} science sets but has {sets}; ");
                if (g.Stage != TStage.Cradle && !g.IsOver && g.SetsUsed[p] != sets) sb.Append($"P{p + 1} has an uncounted science set; ");
            }
            if (g.ScienceCures > 0 && !g.Config.ScienceCures) sb.Append("a science cure while science cures are off; ");
            if (pending > 0 != (g.Stage == TStage.Cure)) sb.Append($"{pending} pending science cures in stage {g.Stage}; ");
            switch (g.Stage)
            {
                case TStage.Cradle:
                    if (g.Cradle.IsOver || g.Cradle.CurrentPlayer < 0) sb.Append("Cradle stage without a Cradle decision; ");
                    if (g.Combined.Stage != CStage.Catan || g.Catan.Phase != CAT.Phase.PreRoll) sb.Append("Cradle stage outside the turn change; ");
                    break;
                case TStage.Industry:
                    if (g.Catan.Phase != CAT.Phase.PreRoll || g.Catan.HasRolled) sb.Append("industry allocation after the turn began; ");
                    if (g.Allocations.Count < 2) sb.Append("industry stage without a real choice; ");
                    break;
                case TStage.Cure:
                    if (g.Outbreak.AllCured) sb.Append("a pending science cure with every disease cured; ");
                    break;
            }
            for (int p = 0; p < g.N; p++)
                if (g.IndustryCards[p] > g.IndustrySuccesses[p] || g.IndustryRolls[p] < g.IndustrySuccesses[p]) sb.Append($"P{p + 1} industry counters inconsistent; ");
            if (g.DraftRoundsPlayed > g.PrimaryTurns * g.Config.DraftRounds) sb.Append("more drafting rounds than primary turns allow; ");
            return sb.ToString();
        }

        /// <summary>Throws rejected actions at the game (wrong stage or kind, bad strains and codes, random actions)
        /// and checks each left the state unchanged.</summary>
        public static string ProbeIllegal(TrioGame g, Rng rng, int probes = 6)
        {
            ulong h = g.StateHash();
            for (int i = 0; i < probes; i++)
            {
                TAction a;
                switch (rng.Next(5))
                {
                    case 0: a = TAction.Cure(rng.Next(7) - 1); break;
                    case 1: a = TAction.Allocate(rng.Next(1 << 12) - 3); break;
                    case 2: a = TAction.Cradle(new CR.CAction((CR.ActionType)rng.Next(CR.CAction.TypeCount), rng.Next(200) - 3, rng.Next(5), rng.Next(5))); break;
                    case 3: a = TAction.Combined(CAction.Knight(rng.Next(52) - 2, rng.Next(6) - 1)); break;
                    default: a = TAction.Combined(CAction.Catan(new GameAction((CAT.ActionType)rng.Next(20), rng.Next(120) - 5, rng.Next(7) - 1))); break;
                }
                if (g.IsLegal(a)) continue;
                if (a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.ProposeTrade) continue;
                if (g.Apply(a)) return "illegal action accepted: " + a;
                if (g.StateHash() != h) return "rejected action changed the state: " + a;
            }
            return null;
        }
    }
}
