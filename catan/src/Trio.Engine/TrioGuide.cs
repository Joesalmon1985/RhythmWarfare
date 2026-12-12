using System;
using System.Collections.Generic;
using System.Linq;
using CatanOutbreak;
using CAT = Catan.Core;
using OB = Outbreak.Core;
using CR = Cradle.Core;

namespace Trio
{
    /// <summary>What a guided choice is about (the question the faction is asked).</summary>
    public enum ChoiceTopic { Found, Settle, City, Robber, Steal, DevCard, Sanctuary, Cure, Teleport, Scroll, Event, Draft, Leader, ScienceCure, Walk, Banish }

    /// <summary>How often the guided seat is asked.</summary>
    public enum GuideFrequency { Rare, Some, Often }

    public sealed class GuideOption
    {
        public TAction Action;
        /// <summary>The adviser's probability for this option (1 for a heuristic adviser's pick, 0 for the rest).</summary>
        public double P;
        public string Text;
    }

    public sealed class GuideChoice
    {
        public ChoiceTopic Topic;
        public string Question;
        /// <summary>Best first: option 0 is the adviser's pick.</summary>
        public List<GuideOption> Options = new List<GuideOption>();
        public double Survival = double.NaN;
        /// <summary>Index in the session's action list where this choice is made.</summary>
        public int At;
        public int Seat;
    }

    /// <summary>
    /// A faction in the world (play mode 4): the seat is a person, but the adviser (the trained network, or a heuristic)
    /// plays every routine decision for them, and only consequential ones are put to the person: founding villages,
    /// settlements and cities, the robber, development cards, sanctuaries, cure rituals, teleport rites, scrolls, event
    /// cards, the capital's draft, leaders and science cures. A consequential decision is asked when the adviser is not
    /// sure (its top option below a confidence line) or it is one of the founding decisions, and not more often than the
    /// chosen frequency allows. Answering with option 0 every time plays exactly as the adviser would.
    /// </summary>
    public sealed class TrioGuide
    {
        public readonly TrioSession Session;
        public readonly int Seat;
        public GuideFrequency Frequency = GuideFrequency.Some;
        public GuideChoice Pending { get; private set; }
        public int Offered, AutoPlayed, AnsweredOwn;
        public readonly List<GuideChoice> Asked = new List<GuideChoice>();
        private readonly string _adviser;
        private ITrioPolicy _pol;
        private int _ownDecisions, _lastAsked = -1000;

        /// <summary>Own decisions between two questions, and the adviser's confidence above which nothing is asked.</summary>
        public static int Gap(GuideFrequency f) => f == GuideFrequency.Rare ? 40 : f == GuideFrequency.Some ? 12 : 4;
        public static double Confident(GuideFrequency f) => f == GuideFrequency.Rare ? 0.6 : f == GuideFrequency.Some ? 0.9 : 0.99;

        /// <summary>Moments big enough to be asked even when the adviser is sure (unless questions are rare): a cure
        /// ritual, a sanctuary, a city, a leader.</summary>
        public static bool Momentous(ChoiceTopic t) => t == ChoiceTopic.Cure || t == ChoiceTopic.Sanctuary || t == ChoiceTopic.City || t == ChoiceTopic.Leader;

        public TrioGuide(TrioSession session, int seat, string adviser)
        {
            if (!session.IsHuman(seat)) throw new ArgumentException($"seat {seat} is not a person's seat");
            Session = session; Seat = seat; _adviser = adviser;
            Reset();
        }

        public string AdviserName => _pol.Name;

        /// <summary>After a rewind: the adviser starts again from the match's start and replays its own seat's history.</summary>
        public void Reset()
        {
            _pol = TrioPolicyFactory.Create(_adviser);
            _pol.Reset(Seat, Session.Game.N, TrioRunner.SeatSeed(Session.Config.Seed, Seat));
            Pending = null; _ownDecisions = Session.Actors.Count(a => a == Seat); _lastAsked = -1000;
        }

        /// <summary>
        /// When the guided seat must decide and nothing is pending: plays a routine decision (true) or poses a choice
        /// (<see cref="Pending"/>, false). False too when it is not the seat's turn.
        /// </summary>
        public bool Advance()
        {
            if (Pending != null || !Session.WaitingForHuman || Session.Game.CurrentPlayer != Seat) return false;
            var g = Session.Game;
            var legal = Session.Legal().ToList();
            TAction a; string why;
            if (legal.Count == 1 && g.Stage != TStage.Combined) { a = legal[0]; why = null; }
            else a = _pol.Choose(new TrioObservation(g, Seat), legal, out why);
            var choice = Consider(a, legal);
            if (choice != null) { Pending = choice; Offered++; Asked.Add(choice); _lastAsked = _ownDecisions; return false; }
            if (!Session.ApplyHuman(a)) Session.ApplyHuman(TrioRunner.Fallback(Session.Legal().ToList()));
            _ownDecisions++; AutoPlayed++;
            return true;
        }

        /// <summary>Answers the pending choice with option <paramref name="option"/> (out of range: the adviser's pick).</summary>
        public bool Answer(int option)
        {
            if (Pending == null) return false;
            var c = Pending;
            int k = option >= 0 && option < c.Options.Count ? option : 0;
            if (!Session.ApplyHuman(c.Options[k].Action)) return false;
            if (k != 0) AnsweredOwn++;
            Pending = null; _ownDecisions++;
            return true;
        }

        private GuideChoice Consider(TAction pick, List<TAction> legal)
        {
            var g = Session.Game;
            var topic = TopicOf(pick, g);
            if (topic == null) return null;
            var t = topic.Value;
            bool founding = t == ChoiceTopic.Found || t == ChoiceTopic.ScienceCure || t == ChoiceTopic.Leader && Frequency != GuideFrequency.Rare;
            int gap = founding ? 1 : Gap(Frequency);
            if (_ownDecisions - _lastAsked < gap) return null;
            var rank = (_pol as NeuralTrioPolicy)?.LastRanking;
            var options = new List<GuideOption>();
            if (rank != null && rank.Count > 0)
            {
                bool sureAnyway = founding || Momentous(t) && Frequency != GuideFrequency.Rare;
                if (!sureAnyway && rank[0].P >= Confident(Frequency)) return null;
                foreach (var (act, p) in rank)
                {
                    if (options.Count == 3) break;
                    if (!legal.Contains(act) || IsProposal(act)) continue;
                    if (options.Count > 0 && p < 0.01 && !sureAnyway) continue;
                    options.Add(new GuideOption { Action = act, P = p, Text = Session.ActionText(act) });
                }
            }
            else
            {
                options.Add(new GuideOption { Action = pick, P = 1, Text = Session.ActionText(pick) });
                foreach (var act in legal)
                {
                    if (options.Count == 3) break;
                    if (act.Equals(pick) || IsProposal(act) || TopicOf(act, g) != t) continue;
                    options.Add(new GuideOption { Action = act, P = 0, Text = Session.ActionText(act) });
                }
            }
            if (options.Count < 2 || !options[0].Action.Equals(pick)) return null;
            double survival = (_pol as NeuralTrioPolicy)?.LastValue ?? double.NaN;
            return new GuideChoice { Topic = t, Question = Question(t), Options = options, Survival = survival, At = Session.Actions.Count, Seat = Seat };
        }

        private static bool IsProposal(TAction a) => a.Kind == TKind.Combined && a.C.Kind == CKind.Catan && a.C.C.Type == CAT.ActionType.ProposeTrade;

        /// <summary>The topic of a decision worth asking about; null for a routine one (rolling, trading, building roads,
        /// passing...). Walking and banishing are asked only when the adviser is unsure.</summary>
        public static ChoiceTopic? TopicOf(TAction a, TrioGame g)
        {
            switch (a.Kind)
            {
                case TKind.Cure: return ChoiceTopic.ScienceCure;
                case TKind.Allocate: return null;
                case TKind.Cradle:
                    switch (a.D.Type)
                    {
                        case CR.ActionType.LeaderPick: case CR.ActionType.Recruit: return ChoiceTopic.Leader;
                        case CR.ActionType.Skip: return null;
                        default: return ChoiceTopic.Draft;
                    }
            }
            if (a.C.Kind == CKind.MedicalKnight) return null;
            if (a.C.Kind == CKind.Outbreak)
            {
                switch (a.C.O.Type)
                {
                    case OB.ActionType.BuildHospital: return ChoiceTopic.Sanctuary;
                    case OB.ActionType.Cure: return ChoiceTopic.Cure;
                    case OB.ActionType.DirectFlight: case OB.ActionType.OpenFlight: case OB.ActionType.HospitalHop: case OB.ActionType.CoordinatorSwap: return ChoiceTopic.Teleport;
                    case OB.ActionType.Give: case OB.ActionType.Take: return ChoiceTopic.Scroll;
                    case OB.ActionType.PlayEvent: return ChoiceTopic.Event;
                    case OB.ActionType.Move: case OB.ActionType.CoordinatorMove: return ChoiceTopic.Walk;
                    case OB.ActionType.Treat: return ChoiceTopic.Banish;
                    default: return null;
                }
            }
            switch (a.C.C.Type)
            {
                case CAT.ActionType.PlaceSettlement:
                    var ph = g.Catan.Phase;
                    return ph == CAT.Phase.SetupSettlement ? ChoiceTopic.Found : ChoiceTopic.Settle;
                case CAT.ActionType.BuildCity: return ChoiceTopic.City;
                case CAT.ActionType.MoveRobber: return ChoiceTopic.Robber;
                case CAT.ActionType.StealFrom: return ChoiceTopic.Steal;
                case CAT.ActionType.PlayKnight: case CAT.ActionType.PlayMonopoly: case CAT.ActionType.PlayYearOfPlenty: case CAT.ActionType.PlayRoadBuilding: case CAT.ActionType.BuyDevCard:
                    return ChoiceTopic.DevCard;
                default: return null;
            }
        }

        public static string Question(ChoiceTopic t)
        {
            switch (t)
            {
                case ChoiceTopic.Found: return "Where should your people found a village?";
                case ChoiceTopic.Settle: return "Your porters have the goods for a new village. What should they do?";
                case ChoiceTopic.City: return "Your people could raise a city. What should they do?";
                case ChoiceTopic.Robber: return "Your raiders must make camp. Where?";
                case ChoiceTopic.Steal: return "Whom do your raiders rob?";
                case ChoiceTopic.DevCard: return "The elders' fire: what should your people do?";
                case ChoiceTopic.Sanctuary: return "Your shaman could raise a sanctuary. What now?";
                case ChoiceTopic.Cure: return "Your shaman holds the scrolls for a cure ritual. What now?";
                case ChoiceTopic.Teleport: return "A rite could carry your shaman across the island. Where?";
                case ChoiceTopic.Scroll: return "A scroll could change hands. What now?";
                case ChoiceTopic.Event: return "An event card could turn things. What now?";
                case ChoiceTopic.Draft: return "Your capital's council chooses this round's card.";
                case ChoiceTopic.Leader: return "A leader could join your capital. Whom?";
                case ChoiceTopic.Walk: return "Where should your shaman walk next?";
                case ChoiceTopic.Banish: return "Which demons should your shaman banish?";
                default: return "Your scholars can cure a disease. Which one?";
            }
        }
    }
}
