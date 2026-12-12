using System.Text;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using Trio;

namespace World.Tests
{
    /// <summary>
    /// The acceptance checks of docs/world/WORLD_V2_DESIGN.md over every replay (the 18 of out/replays/trio_2026-12-12 and
    /// the 16 of out/replays/trio_v4_2026-12-12; both git-ignored, made by their make.sh). ACCEPT_OUT=file writes a report.
    /// </summary>
    public class WorldAcceptanceTests
    {
        private static string Root()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            while (!File.Exists(Path.Combine(dir, "Catan.slnx"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        [Test]
        public void Every_replay_passes_the_world_acceptance_checks()
        {
            var files = new[] { "trio_2026-12-12", "trio_v4_2026-12-12" }
                .Select(d => Path.Combine(Root(), "out", "replays", d)).Where(Directory.Exists)
                .SelectMany(d => Directory.GetFiles(d, "*.replay").OrderBy(x => x)).ToList();
            if (files.Count == 0) Assert.Ignore("no replays (out/replays/*/make.sh)");
            var geo = Geography.Default;
            var topo = geo.Topology();
            var report = new StringBuilder();
            report.AppendLine("# World v2 acceptance (WORLD_V2_DESIGN.md)");
            report.AppendLine();
            report.AppendLine($"Geography: {topo.Found.Count} of 97 links walkable, path touches {topo.PathTouches}, wrong district {topo.WrongDistrict}, district touches {topo.DistrictTouches.Count}, stray {topo.Stray}: {(topo.Valid(97) ? "valid" : "INVALID")}; {geo.PathCrossings.Count} crossings as gorges under stone arches.");
            report.AppendLine();
            report.AppendLine("| replay | players | actions | CATAN games | final state | roads on trails | pip rule | demons = cubes | Cradle cards shown | resets keep | public view | rewind | ledger |");
            report.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            var failures = new List<string>();
            foreach (var f in files)
            {
                var rep = TrioReplay.Parse(File.ReadAllText(f));
                var g = new TrioGame(rep.Config);
                var plan = new WorldPlan(geo, g.Combined.Map, g.Catan.Board);
                var story = new WorldStory(plan); story.Reset(g);
                bool roadsOk = true, pipsOk = true, demonsOk = true, cradleOk = true, resetsOk = true, publicOk = true, rewindOk = true, ledgerOk = true;
                int games = g.CatanGamesStarted;
                var capital = new Dictionary<int, P2>();
                var sanctuaries = new HashSet<int>();
                int mid = rep.Actions.Count / 2;
                string midWorld = null;
                for (int i = 0; i < rep.Actions.Count; i++)
                {
                    if (!g.Apply(rep.Actions[i])) { failures.Add($"{Path.GetFileName(f)}: action {i} rejected"); break; }
                    story.Step(g);
                    if (story.Goods.Corrections != 0) ledgerOk = false;
                    bool reset = g.CatanGamesStarted != games;
                    if (!reset && i % 40 != 0 && i != mid && i != rep.Actions.Count - 1) continue;
                    var objs = story.Objects.Values.ToList();
                    var cat = g.Catan; var ob = g.Outbreak;
                    // roads: only along existing trails
                    for (int e = 0; e < cat.Topo.EdgeCount; e++)
                        if (cat.EdgeOwner[e] >= 0)
                            foreach (int li in plan.EdgeLinks[e]) if (!Network.World.Linked(geo.LinkA[li], geo.LinkB[li])) roadsOk = false;
                    // the pip rule
                    for (int v = 0; v < cat.Topo.VertexCount; v++)
                        if (cat.VertexOwner[v] >= 0)
                            foreach (int h in cat.Topo.VertexHexes[v])
                                if (objs.Count(o => o.Kind == ObjectKind.Production && o.Key.StartsWith($"prod v{v} h{h} ")) != WorldPlan.ProductionBuildings(cat.Board.HexNumber[h], cat.VertexCity[v])) pipsOk = false;
                    // every demon is a cube
                    int cubes = 0; for (int c = 0; c < 48; c++) cubes += ob.CubesOn(c);
                    if (objs.Count(o => o.Kind == ObjectKind.Demon) != cubes) demonsOk = false;
                    // every Cradle card built is a building
                    for (int p = 0; p < g.N; p++)
                        if (story.History.Anchor[p] >= 0 && objs.Count(o => o.Kind == ObjectKind.CradleBuilding && o.Owner == p) != g.Cradle.Cities[p].Built.Count) cradleOk = false;
                    // persistence: capitals never move; standalone sanctuaries survive resets; no road survives one
                    foreach (var o in objs.Where(o => o.Kind == ObjectKind.Palace))
                    {
                        if (capital.TryGetValue(o.Owner, out var at) && P2.Distance(at, o.At) > 1e-9) resetsOk = false;
                        capital[o.Owner] = o.At;
                    }
                    var nowSanct = new HashSet<int>(Enumerable.Range(0, 48).Where(c => objs.Any(o => o.Key == "sanctuary c" + c)));
                    if (reset)
                    {
                        if (objs.Any(o => o.Kind == ObjectKind.Road)) resetsOk = false;
                        if (objs.Any(o => o.Kind == ObjectKind.CitySanctuary)) resetsOk = false;
                        foreach (int c in sanctuaries) if (!nowSanct.Contains(c) && ob.Hospital[c]) resetsOk = false;
                        games = g.CatanGamesStarted;
                    }
                    sanctuaries = nowSanct;
                    // the public view
                    for (int p = 0; p < g.N; p++)
                    {
                        var pub = string.Join(" ", WorldHud.Lines(g, p, false));
                        foreach (var name in Enum.GetNames(typeof(Resource))) if (pub.Contains(" " + name)) publicOk = false;
                    }
                    if (i == mid) midWorld = string.Join("|", objs.Select(o => o.ToString()).OrderBy(x => x));
                }
                // rewind: the world rebuilt at the midpoint from the history equals the world reached step by step
                if (midWorld != null)
                {
                    var g2 = new TrioGame(rep.Config);
                    for (int i = 0; i <= mid; i++) g2.Apply(rep.Actions[i]);
                    var st2 = new WorldStory(plan, WorldHistory.Replay(rep.Config, rep.Actions, mid + 1)); st2.Reset(g2);
                    rewindOk = string.Join("|", st2.Objects.Values.Select(o => o.ToString()).OrderBy(x => x)) == midWorld;
                }
                bool final = g.StateHash() == rep.FinalHash;
                string Y(bool b) => b ? "yes" : "**NO**";
                report.AppendLine($"| {Path.GetFileName(Path.GetDirectoryName(f))}/{Path.GetFileNameWithoutExtension(f)} | {g.N} | {rep.Actions.Count} | {g.CatanGamesStarted} | {Y(final)} | {Y(roadsOk)} | {Y(pipsOk)} | {Y(demonsOk)} | {Y(cradleOk)} | {Y(resetsOk)} | {Y(publicOk)} | {Y(rewindOk)} | {Y(ledgerOk)} |");
                foreach (var (ok, what) in new[] { (final, "final state"), (roadsOk, "roads"), (pipsOk, "pip rule"), (demonsOk, "demons"), (cradleOk, "Cradle cards"), (resetsOk, "resets"), (publicOk, "public view"), (rewindOk, "rewind"), (ledgerOk, "ledger") })
                    if (!ok) failures.Add($"{Path.GetFileName(f)}: {what}");
            }
            report.AppendLine();
            report.AppendLine(failures.Count == 0 ? $"All {files.Count} replays pass every check." : "Failures: " + string.Join("; ", failures));
            TestContext.Out.WriteLine(report.ToString());
            var outFile = Environment.GetEnvironmentVariable("ACCEPT_OUT");
            if (!string.IsNullOrEmpty(outFile)) File.WriteAllText(outFile, report.ToString());
            Assert.That(topo.Valid(97), Is.True);
            Assert.That(failures, Is.Empty);
        }
    }
}
