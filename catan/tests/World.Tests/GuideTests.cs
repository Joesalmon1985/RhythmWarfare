using System.Text;
using CatanOutbreak.World;
using Trio;

namespace World.Tests
{
    /// <summary>Play mode 4 (a faction in the world): the guided seat, its questions and where they happen.</summary>
    public class GuideTests
    {
        private static string Net()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(dir, "Catan.slnx"))) dir = Path.GetDirectoryName(dir);
            return Path.Combine(dir, "unity", "CatanViewer", "Assets", "StreamingAssets", "trio_nn.bin");
        }

        private static string Policy(int p) => $"nn:{Net()}@{new[] { "pragmatic", "altruistic", "opportunistic", "self-interested" }[p % 4]}";

        /// <summary>Plays a match with seat 0 guided; <paramref name="answer"/> picks the option for each question.</summary>
        private static (TrioSession s, TrioGuide guide) Play(int players, ulong seed, GuideFrequency f, Func<GuideChoice, int> answer, int stopAt = int.MaxValue)
        {
            var cfg = new TrioConfig { Players = players, Seed = seed }.WithMatchRules(3);
            var pol = Enumerable.Range(0, players).Select(p => p == 0 ? TrioSession.Human : Policy(p)).ToArray();
            var s = new TrioSession(cfg, pol);
            var guide = new TrioGuide(s, 0, Policy(0)) { Frequency = f };
            Run(s, guide, answer, stopAt);
            return (s, guide);
        }

        private static void Run(TrioSession s, TrioGuide guide, Func<GuideChoice, int> answer, int stopAt = int.MaxValue)
        {
            int guard = 0;
            while (!s.IsOver && s.Actions.Count < stopAt && guard++ < 100000)
            {
                if (s.WaitingForHuman)
                {
                    if (!guide.Advance() && guide.Pending != null) Assert.That(guide.Answer(answer(guide.Pending)), Is.True);
                }
                else Assert.That(s.Step(), Is.True);
            }
        }

        [Test]
        public void Answering_with_the_advisers_pick_plays_exactly_as_the_network()
        {
            if (!File.Exists(Net())) Assert.Ignore("no trio_nn.bin");
            for (int n = 3; n <= 6; n += 3)
            {
                var (s, guide) = Play(n, 7100 + (ulong)n, GuideFrequency.Often, c => 0);
                var cfg = new TrioConfig { Players = n, Seed = 7100 + (ulong)n }.WithMatchRules(3);
                var all = new TrioSession(cfg, Enumerable.Range(0, n).Select(Policy).ToArray());
                while (!all.IsOver && all.Step()) { }
                Assert.That(s.Game.StateHash(), Is.EqualTo(all.Game.StateHash()), $"{n} players");
                Assert.That(guide.Offered, Is.GreaterThan(0));
            }
        }

        [Test]
        public void Questions_are_rarer_or_more_frequent_as_chosen_and_cover_all_three_games()
        {
            if (!File.Exists(Net())) Assert.Ignore("no trio_nn.bin");
            var report = new StringBuilder("| frequency | matches | own decisions | questions per match | topics |\n|---|---|---|---|---|\n");
            var perMatch = new Dictionary<GuideFrequency, double>();
            var topicsSeen = new HashSet<ChoiceTopic>();
            foreach (GuideFrequency f in Enum.GetValues(typeof(GuideFrequency)))
            {
                int asked = 0, own = 0; var topics = new Dictionary<ChoiceTopic, int>();
                for (int m = 0; m < 4; m++)
                {
                    var (s, guide) = Play(3 + m, 7200 + (ulong)m, f, c => 0);
                    asked += guide.Offered; own += s.Actors.Count(a => a == 0);
                    foreach (var c in guide.Asked) { topics[c.Topic] = topics.GetValueOrDefault(c.Topic) + 1; topicsSeen.Add(c.Topic); }
                    foreach (var c in guide.Asked)
                    {
                        Assert.That(c.Options.Count, Is.InRange(2, 3));
                        Assert.That(c.Options.Select(o => o.Action).Distinct().Count(), Is.EqualTo(c.Options.Count));
                    }
                    Assert.That(guide.Asked.Count(c => c.Topic == ChoiceTopic.Found), Is.EqualTo(2), "both founding villages are asked");
                }
                perMatch[f] = asked / 4.0;
                report.AppendLine($"| {f} | 4 (3-6 players) | {own} | {asked / 4.0:0.#} | {string.Join(", ", topics.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value}"))} |");
            }
            TestContext.Out.WriteLine(report);
            var outFile = Environment.GetEnvironmentVariable("GUIDE_OUT");
            if (!string.IsNullOrEmpty(outFile)) File.WriteAllText(outFile, report.ToString());
            Assert.That(perMatch[GuideFrequency.Rare], Is.LessThan(perMatch[GuideFrequency.Some]));
            Assert.That(perMatch[GuideFrequency.Some], Is.LessThan(perMatch[GuideFrequency.Often]));
            Assert.That(perMatch[GuideFrequency.Some], Is.InRange(8, 80));
            Assert.That(topicsSeen.Overlaps(new[] { ChoiceTopic.Found, ChoiceTopic.Settle, ChoiceTopic.City, ChoiceTopic.Robber }), Is.True, "CATAN");
            Assert.That(topicsSeen.Overlaps(new[] { ChoiceTopic.Sanctuary, ChoiceTopic.Cure, ChoiceTopic.Teleport, ChoiceTopic.Scroll, ChoiceTopic.Event, ChoiceTopic.Walk, ChoiceTopic.Banish }), Is.True, "Outbreak");
            Assert.That(topicsSeen.Overlaps(new[] { ChoiceTopic.Draft, ChoiceTopic.Leader, ChoiceTopic.ScienceCure }), Is.True, "Cradle");
        }

        [Test]
        public void Own_answers_play_on_to_the_end_and_every_option_has_a_place()
        {
            if (!File.Exists(Net())) Assert.Ignore("no trio_nn.bin");
            var geo = Geography.Default;
            WorldStory story = null; WorldPlan plan = null;
            int placed = 0;
            int Answer(GuideChoice c, TrioSession s)
            {
                foreach (var o in c.Options)
                {
                    var at = WorldChoices.Place(story, s.Game, c.Seat, o.Action);
                    Assert.That(at.X, Is.InRange(geo.X0, geo.X0 + geo.W * geo.Cell), c.Topic.ToString());
                    Assert.That(at.Z, Is.InRange(geo.Z0, geo.Z0 + geo.H * geo.Cell), c.Topic.ToString());
                    placed++;
                }
                return c.Options.Count - 1;   // the adviser's least favourite of the options shown
            }
            var cfg = new TrioConfig { Players = 4, Seed = 7300 }.WithMatchRules(3);
            var s = new TrioSession(cfg, Enumerable.Range(0, 4).Select(p => p == 0 ? TrioSession.Human : Policy(p)).ToArray());
            plan = new WorldPlan(geo, s.Game.Combined.Map, s.Game.Catan.Board);
            story = new WorldStory(plan); story.Reset(s.Game);
            var guide = new TrioGuide(s, 0, Policy(0)) { Frequency = GuideFrequency.Some };
            int guard = 0;
            while (!s.IsOver && guard++ < 100000)
            {
                if (s.WaitingForHuman) { if (!guide.Advance() && guide.Pending != null) Assert.That(guide.Answer(Answer(guide.Pending, s)), Is.True); }
                else s.Step();
                story.Step(s.Game);
            }
            Assert.That(s.Game.IsOver, Is.True);
            Assert.That(guide.AnsweredOwn, Is.GreaterThan(0));
            Assert.That(placed, Is.GreaterThan(10));
            TestContext.Out.WriteLine($"{guide.Offered} questions, {guide.AnsweredOwn} answered against the adviser, {guide.AutoPlayed} decisions played by the adviser; {s.Game.ResultText}");
        }

        [Test]
        public void A_rewind_to_the_start_replays_the_same_match_and_a_rewind_midway_plays_on()
        {
            if (!File.Exists(Net())) Assert.Ignore("no trio_nn.bin");
            var (s, guide) = Play(4, 7400, GuideFrequency.Some, c => 0);
            var end = s.Game.StateHash(); int n = s.Actions.Count, asked = guide.Offered;
            s.Rewind(0); guide.Reset();
            Run(s, guide, c => 0);
            Assert.That(s.Game.StateHash(), Is.EqualTo(end));
            Assert.That(s.Actions.Count, Is.EqualTo(n));
            Assert.That(guide.Offered, Is.EqualTo(2 * asked));
            // midway, AI seats restart their per-turn count of trade proposals, so the course may differ: it must still end
            s.Rewind(n / 2); guide.Reset();
            Assert.That(s.Actions.Count, Is.EqualTo(n / 2));
            Run(s, guide, c => c.Options.Count - 1);
            Assert.That(s.Game.IsOver, Is.True);
        }

        [Test]
        public void Play_mode_advice_ranks_three_legal_options_with_the_suggestion_first()
        {
            if (!File.Exists(Net())) Assert.Ignore("no trio_nn.bin");
            var cfg = new TrioConfig { Players = 4, Seed = 7500 }.WithMatchRules(3);
            var s = new TrioSession(cfg, Enumerable.Range(0, 4).Select(Policy).ToArray());
            int ranked = 0, three = 0;
            for (int i = 0; i < 1500 && !s.IsOver; i++)
            {
                if (i % 7 == 0)
                {
                    var rank = s.Rank(Policy(s.Game.CurrentPlayer), 3, out _);
                    var legal = s.Legal();
                    Assert.That(rank.Count, Is.InRange(0, 3));
                    Assert.That(rank.All(x => legal.Contains(x.Action)), Is.True);
                    for (int k = 1; k < rank.Count; k++) Assert.That(rank[k].P, Is.LessThanOrEqualTo(rank[k - 1].P));
                    var top = s.Suggest(Policy(s.Game.CurrentPlayer), out _);
                    if (rank.Count > 0 && top.HasValue && legal.Contains(top.Value)) Assert.That(rank[0].Action, Is.EqualTo(top.Value));
                    if (rank.Count > 0) ranked++;
                    if (rank.Count == 3) three++;
                }
                s.Step();
            }
            Assert.That(ranked, Is.GreaterThan(50));
            Assert.That(three, Is.GreaterThan(10));
        }
    }
}
