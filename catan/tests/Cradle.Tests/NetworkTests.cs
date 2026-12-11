using Catan.Training;
using Cradle.Core;
using Cradle.Runner;
using Cradle.Training;

namespace Cradle.Tests;

/// <summary>The network's inputs hide private information; inference is deterministic; files round-trip.</summary>
public class NetworkTests
{
    static float[] Encode(CradleGame g, int seat)
    {
        var d = new CDecision();
        var legal = new List<CAction>();
        g.GetLegalActions(legal);
        var obs = new CradleObservation(g, seat);
        var own = new List<CAction>();
        // Legal actions are only the deciding seat's; encode the observation part for any seat.
        d.Build(obs, g.CurrentPlayer == seat ? legal : own);
        var dense = new float[CDecision.Size];
        for (int i = 0; i < d.Nnz; i++) dense[d.Idx[i]] += d.Val[i];
        return dense;
    }

    [Test]
    public void Inputs_do_not_change_when_hidden_information_changes()
    {
        // Two games identical except for hidden information: another seat's committed choice this round and the
        // contents of two other hands. Seat 0's network inputs must be identical.
        CradleGame Make(bool alter)
        {
            var g = new CradleGame(new CradleConfig { Players = 5, Seed = 31 });
            var legal = new List<CAction>();
            g.GetLegalActions(legal); g.Apply(legal[0]);
            g.GetLegalActions(legal); g.Apply(alter ? legal[^1] : legal[0]);
            if (alter)
            {
                var h3 = g.Hands[3].ToList(); var h4 = g.Hands[4].ToList();
                g.Hands[3].Clear(); g.Hands[3].AddRange(h4); g.Hands[4].Clear(); g.Hands[4].AddRange(h3);
            }
            return g;
        }
        var a = Make(false); var b = Make(true);
        Assert.That(a.StateHash(), Is.Not.EqualTo(b.StateHash()), "the games really differ");
        Assert.That(Encode(b, 0), Is.EqualTo(Encode(a, 0)));
    }

    [Test]
    public void Greedy_network_play_is_deterministic_and_files_round_trip()
    {
        var net = NeuralCradlePolicy.NewNetwork(5, hidden: 32);
        string path = Path.Combine(Path.GetTempPath(), $"cradle_nn_{Guid.NewGuid():N}.bin");
        net.Save(path);
        var loaded = NeuralCradlePolicy.Load(path);
        ulong Play(PolicyNetwork n)
        {
            var seats = new Cradle.AI.ICradlePolicy[] { new NeuralCradlePolicy(n), Cradle.AI.CradlePolicyFactory.Create("balanced"), new NeuralCradlePolicy(n) };
            var r = new CradleRunner(new CradleConfig { Players = 3, Seed = 12 }, seats);
            r.RunToEnd();
            Assert.That(CradleInvariants.Check(r.Game), Is.Null);
            return r.Game.StateHash();
        }
        Assert.That(Play(net), Is.EqualTo(Play(net)));
        Assert.That(Play(loaded), Is.EqualTo(Play(net)));
        File.Delete(path);
    }

    [Test]
    public void Action_ids_are_unique_per_type_and_name()
    {
        var cat = Catalogue.Standard;
        var ids = new HashSet<int>();
        foreach (ActionType t in new[] { ActionType.Build, ActionType.BuildFree, ActionType.Stage, ActionType.Sell, ActionType.DiscardBuild })
            foreach (var c in cat.Cards.GroupBy(c => c.NameId).Select(x => x.First()))
                Assert.That(ids.Add(CCodec.Id(new CAction(t, c.Id, 0, 0))), Is.True);
        Assert.That(ids.Add(CCodec.Id(new CAction(ActionType.Skip, -1, 0, 0))), Is.True);
        Assert.That(ids.Max(), Is.LessThan(CCodec.Count));
    }
}
