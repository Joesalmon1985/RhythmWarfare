using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using CatanOutbreak;
using Cradle.Runner;
using Outbreak.Runner;
using CAT = Catan.Core;
using CR = Cradle.Core;
using OB = Outbreak.Core;

namespace Trio
{
    /// <summary>
    /// What a viewer or tool drives for CATAN + Outbreak + Cradle: one match with AI seats and human seats (policy name
    /// "human"), or a replay stepped action by action, with Rewind. All rules stay in <see cref="TrioGame"/>. AI seats
    /// are seeded exactly as in <see cref="TrioRunner"/>, so an all-AI session plays the same match as the runner.
    /// </summary>
    public sealed class TrioSession
    {
        public const string Human = "human";
        public TrioGame Game { get; private set; }
        public readonly TrioConfig Config;
        public readonly string[] Policies;
        public readonly string[] Names;
        private readonly ITrioPolicy[] _seats;
        public readonly List<TAction> Actions = new List<TAction>(8192);
        public readonly List<int> Actors = new List<int>(8192);
        public readonly List<string> Explanations = new List<string>(8192);
        /// <summary>Readable history of all three games and the links, newest last.</summary>
        public readonly List<string> Feed = new List<string>(16384);
        private readonly List<TAction> _replay;
        private readonly List<TAction> _legal = new List<TAction>(256);
        private int _catanLog, _outLog, _cradleLog, _trioLog, _turnSeen = -1, _inTurn;
        private Game _catanSeen;     // match rules: a new CATAN game has a new log
        public int MaxActionsPerTurn = 3000;

        public TrioSession(TrioConfig cfg, string[] policies, List<TAction> replay = null)
        {
            Config = cfg.Clone();
            Config.RecordEvents = true;
            Policies = policies;
            _replay = replay;
            Game = new TrioGame(Config);
            if (policies.Length != Game.N) throw new ArgumentException($"{policies.Length} policies for {Game.N} players.");
            Names = Enumerable.Range(0, Game.N).Select(p => "P" + (p + 1)).ToArray();
            _seats = new ITrioPolicy[Game.N];
            if (replay == null)
                for (int p = 0; p < Game.N; p++)
                    if (policies[p] != Human) _seats[p] = TrioPolicyFactory.Create(policies[p]);
            ResetSeats();
            SyncFeed();
        }

        public static TrioSession FromReplay(TrioReplay r) => new TrioSession(r.Config, r.Policies, r.Actions);

        public bool IsReplay => _replay != null;
        public int ReplayLength => _replay?.Count ?? 0;
        public bool IsOver => Game.IsOver || (IsReplay && Actions.Count >= _replay.Count);
        public int Decider => Game.IsOver ? -1 : Game.CurrentPlayer;
        public bool WaitingForHuman => !IsReplay && !Game.IsOver && Policies[Game.CurrentPlayer] == Human;
        public bool HasHuman => !IsReplay && Policies.Contains(Human);
        /// <summary>The seat whose hidden information (CATAN cards, Cradle hand) the viewer may show: the only human, or
        /// the deciding human in hot-seat play; -1 = spectator (AI-only matches and replays).</summary>
        public int ViewSeat
        {
            get
            {
                if (!HasHuman) return -1;
                var humans = Enumerable.Range(0, Game.N).Where(p => Policies[p] == Human).ToList();
                if (humans.Count == 1) return humans[0];
                return WaitingForHuman ? Game.CurrentPlayer : -1;
            }
        }
        public bool IsHuman(int p) => p >= 0 && p < Policies.Length && Policies[p] == Human;

        /// <summary>Plain text for an action, as the deciding player would read it.</summary>
        public string ActionText(TAction a)
        {
            switch (a.Kind)
            {
                case TKind.Combined:
                    switch (a.C.Kind)
                    {
                        case CKind.Catan:
                            int p = Game.Catan.CurrentPlayer < 0 ? 0 : Game.Catan.CurrentPlayer;
                            return MoveText.ForPlayer(Observation.For(Game.Catan, p), a.C.C, Names);
                        case CKind.Outbreak: return OutbreakText.Action(a.C.O, Game.Outbreak, Names);
                        default: return $"Medical Knight: clear {OB.Strain.Names[a.C.Strain]} from {OutbreakText.City(a.C.City)}";
                    }
                case TKind.Cradle: return CradleText.Action(a.D, Game.Cradle.Cat);
                case TKind.Cure: return $"Cure {OB.Strain.Names[a.Arg]} with your science set";
                default: return "Industry: " + Industry.AllocationText(a.Arg);
            }
        }
        public IReadOnlyList<TAction> Legal() { Game.GetLegalActions(_legal); return _legal; }

        private void ResetSeats()
        {
            for (int p = 0; p < Game.N; p++) _seats[p]?.Reset(p, Game.N, TrioRunner.SeatSeed(Config.Seed, p));
        }

        /// <summary>Advances one AI decision or one replay action. False if a person must act or the match is over.</summary>
        public bool Step()
        {
            if (IsOver) return false;
            if (IsReplay) { Record(_replay[Actions.Count], Game.CurrentPlayer, null); return true; }
            int p = Game.CurrentPlayer;
            if (_seats[p] == null) return false;
            var legal = Legal();
            TAction a; string why = null;
            if (legal.Count == 1 && Game.Stage != TStage.Combined) a = legal[0];
            else a = _seats[p].Choose(new TrioObservation(Game, p), legal, out why);
            if (!TryRecord(a, p, why)) Record(TrioRunner.Fallback(Legal().ToList()), p, "(invalid choice replaced by a safe legal action)");
            if (Game.MatchTurn != _turnSeen) { _turnSeen = Game.MatchTurn; _inTurn = 0; }
            if (++_inTurn > MaxActionsPerTurn) Game.ForceTruncate();
            return true;
        }

        /// <summary>Applies a person's action for the seat that must decide. False (and nothing changes) if illegal.</summary>
        public bool ApplyHuman(TAction a)
        {
            if (!WaitingForHuman || !Game.IsLegal(a)) return false;
            Record(a, Game.CurrentPlayer, "you");
            return true;
        }

        private void Record(TAction a, int p, string why)
        {
            if (!TryRecord(a, p, why)) throw new InvalidOperationException($"Refused action {Actions.Count}: {a}");
        }

        private bool TryRecord(TAction a, int p, string why)
        {
            if (!Game.Apply(a)) return false;
            Actions.Add(a); Actors.Add(p); Explanations.Add(why);
            SyncFeed();
            return true;
        }

        private void SyncFeed()
        {
            var tl = Game.Log;
            bool spectator = !HasHuman;
            // Match rules: link events first up to a new CATAN game, so the old game's last events come before it.
            if (_catanSeen != Game.Catan)
            {
                if (_catanSeen != null)
                {
                    SyncLog(_catanSeen.Log, spectator, _catanSeen);
                    for (; _trioLog < tl.Count; _trioLog++)
                    {
                        var t = LinkText(tl[_trioLog]);
                        if (!string.IsNullOrEmpty(t)) Feed.Add("Link: " + t);
                    }
                }
                _catanSeen = Game.Catan; _catanLog = 0;
            }
            var ol = Game.Outbreak.Log; var dl = Game.Cradle.Log;
            SyncLog(Game.Catan.Log, spectator, Game.Catan);
            for (; _outLog < ol.Count; _outLog++)
            {
                var t = OutbreakText.Event(ol[_outLog], Game.Outbreak, Names);
                if (!string.IsNullOrEmpty(t)) Feed.Add("Outbreak: " + t);
            }
            for (; _cradleLog < dl.Count; _cradleLog++)
            {
                var e = dl[_cradleLog];
                if (e.Type == CR.CEventType.Committed) continue;
                var t = CradleText.Event(e, Game.Cradle);
                if (!string.IsNullOrEmpty(t)) Feed.Add("Cradle: " + t);
            }
            for (; _trioLog < tl.Count; _trioLog++)
            {
                var t = LinkText(tl[_trioLog]);
                if (!string.IsNullOrEmpty(t)) Feed.Add("Link: " + t);
            }
        }

        private void SyncLog(List<GameEvent> cl, bool spectator, Game catan)
        {
            for (; _catanLog < cl.Count; _catanLog++)
            {
                var t = Catan.Runner.EventText.Describe(cl[_catanLog], catan.Board, Names, spectator);
                if (!string.IsNullOrEmpty(t)) Feed.Add("CATAN: " + t);
            }
        }

        public string LinkText(TEvent e)
        {
            string P(int p) => p >= 0 && p < Names.Length ? Names[p] : "?";
            switch (e.Type)
            {
                case TEventType.IndustryAllocation: return $"{P(e.Player)} allocates either/or production: {Industry.AllocationText(e.A)}";
                case TEventType.IndustryRoll:
                    return $"{P(e.Player)} industry {CAT.Res.Names[e.A]} ({e.B} symbol{(e.B == 1 ? "" : "s")}, {Game.Config.SuccessChance(e.B) * 100:0}%): " +
                           (e.C == 0 ? "no card" : e.D == 1 ? "+1 " + CAT.Res.Names[e.A] : "success, but no card");
                case TEventType.IndustryNoCard: return $"{P(e.Player)} gets no {CAT.Res.Names[e.A]}: {(e.B == 1 ? "the bank is empty" : "the turn's industry limit is reached")}";
                case TEventType.ScienceSet: return $"{P(e.Player)} completes science set {e.A}" + (e.B == 1 ? " and may cure a disease" : "");
                case TEventType.ScienceCure: return $"{P(e.Player)} cures {OB.Strain.Names[e.A]} with science set {e.B}" + (e.C == 1 ? " (eradicated)" : "");
                case TEventType.ScienceSetWasted: return $"{P(e.Player)}'s science set {e.A} finds every disease already cured";
                case TEventType.DraftRoundStarted: return $"Cradle drafting: era {e.A}, round {e.B}";
                case TEventType.CradleFinished: return "Cradle is complete: " + (e.A >= 0 ? P(e.A) + " has the best Cradle score" : "the best Cradle score is shared");
                case TEventType.CatanGameEnded:
                    return $"CATAN game {e.A} " + (e.B == 1 ? "is scored at the end of the match: " : "is over: ") + (e.Player >= 0 ? P(e.Player) + " wins it" : "a tie, nobody wins it");
                case TEventType.CatanGameStarted:
                    return $"CATAN game {e.A} begins: roads and cities are gone, everyone keeps two settlements on their best spots; {P(e.B)} starts";
                case TEventType.GameEnded: return Game.ResultText;
                default: return null;
            }
        }

        /// <summary>Rebuilds the match from the start up to <paramref name="count"/> actions (step back, scrub).</summary>
        public void Rewind(int count)
        {
            count = Math.Max(0, Math.Min(count, Actions.Count));
            var keep = Actions.Take(count).ToList();
            var actors = Actors.Take(count).ToList();
            var why = Explanations.Take(count).ToList();
            Game = new TrioGame(Config);
            Actions.Clear(); Actors.Clear(); Explanations.Clear(); Feed.Clear();
            _catanLog = _outLog = _cradleLog = _trioLog = 0; _turnSeen = -1; _inTurn = 0; _catanSeen = null;
            SyncFeed();
            ResetSeats();
            for (int i = 0; i < keep.Count; i++) Record(keep[i], actors[i], why[i]);
        }

        public TrioReplay ToReplay() => new TrioReplay
        {
            Config = Config.Clone(), Policies = (string[])Policies.Clone(), Actions = new List<TAction>(Actions), FinalHash = Game.StateHash(),
        };

        /// <summary>A suggestion for the deciding seat from a trio policy (advice). Null if none.</summary>
        public TAction? Suggest(string policy, out string explanation)
        {
            explanation = null;
            if (Game.IsOver) return null;
            int p = Game.CurrentPlayer;
            var pol = TrioPolicyFactory.Create(policy);
            pol.Reset(p, Game.N, TrioRunner.SeatSeed(Config.Seed, p));
            var a = pol.Choose(new TrioObservation(Game, p), Legal(), out explanation);
            return Game.IsLegal(a) ? a : (TAction?)null;
        }

        /// <summary>
        /// The adviser's best <paramref name="k"/> options for the deciding seat with their probability, best first (a
        /// trio network ranks every legal option; a heuristic gives its one pick at 100%). Trade proposals, which the
        /// viewers do not offer a person, are left out.
        /// </summary>
        public List<(TAction Action, double P)> Rank(string policy, int k, out string explanation)
        {
            explanation = null;
            var list = new List<(TAction, double)>();
            if (Game.IsOver) return list;
            int p = Game.CurrentPlayer;
            var pol = TrioPolicyFactory.Create(policy);
            pol.Reset(p, Game.N, TrioRunner.SeatSeed(Config.Seed, p));
            var legal = Legal().ToList();
            var a = pol.Choose(new TrioObservation(Game, p), legal, out explanation);
            if (pol is NeuralTrioPolicy nn && nn.LastRanking.Count > 0)
            {
                foreach (var (act, pr) in nn.LastRanking)
                {
                    if (list.Count >= k) break;
                    if (legal.Contains(act) && !(act.Kind == TKind.Combined && act.C.Kind == CKind.Catan && act.C.C.Type == CAT.ActionType.ProposeTrade)) list.Add((act, pr));
                }
            }
            else if (legal.Contains(a)) list.Add((a, 1.0));
            return list;
        }

        /// <summary>One line per AI match (3-6 players, gamesPerCount each): seed, players, result, turns, actions and
        /// final state hash, for comparing runtimes (Unity's Mono, .NET).</summary>
        public static string DeterminismReport(int gamesPerCount, ulong seed, string[] pool = null, string cradleSet = "")
        {
            var sb = new StringBuilder("seed,players,policies,result,catan_turns,actions,hash\n");
            pool = pool ?? new[] { "pragmatic", "altruistic", "self-interested", "opportunistic", "plain:pragmatic|balanced", "random" };
            for (int n = 3; n <= 6; n++)
                for (int i = 0; i < gamesPerCount; i++)
                {
                    ulong s = Rng.Mix(seed, (ulong)(n * 100000 + i));
                    var names = Enumerable.Range(0, n).Select(p => pool[(i + p) % pool.Length]).ToArray();
                    var r = TrioRunner.Create(new TrioConfig { Players = n, Seed = s, RecordEvents = false, CradleSet = cradleSet ?? "" }, names);
                    r.RunToEnd();
                    var g = r.Game;
                    sb.Append(s).Append(',').Append(n).Append(',').Append(string.Join("|", names)).Append(',').Append(g.ResultText).Append(',')
                      .Append(g.Catan.Turn).Append(',').Append(r.Actions.Count).Append(',').Append(g.StateHash().ToString("x16")).Append('\n');
                }
            return sb.ToString();
        }
    }
}
