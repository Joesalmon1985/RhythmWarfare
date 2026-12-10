using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Catan.AI;
using Catan.Core;
using Catan.Runner;
using Catan.Training;

namespace Catan.Cli;

/// <summary>
/// JSON-lines environment server: one request per stdin line, one response per stdout line.
/// Requests: {"cmd":"spec"} | {"cmd":"reset", ...} | {"cmd":"step","action":id} | {"cmd":"close"}.
/// See python/README.md for the full protocol.
/// </summary>
public static class TrainServer
{
    public static int Run(Options o)
    {
        var stdin = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
        CatanEnv? env = null;
        string? line;
        while ((line = stdin.ReadLine()) != null)
        {
            if (line.Length == 0) continue;
            JsonObject resp;
            try
            {
                var req = JsonNode.Parse(line)!.AsObject();
                string cmd = req["cmd"]!.GetValue<string>();
                switch (cmd)
                {
                    case "spec": resp = Spec(); break;
                    case "reset":
                    {
                        var cfg = new EnvConfig
                        {
                            Players = req["players"]?.GetValue<int>() ?? 4,
                            Agents = req["agents"]?.GetValue<int>() ?? 1,
                            RandomizeSeats = req["randomize_seats"]?.GetValue<bool>() ?? true,
                            MaxTurns = req["max_turns"]?.GetValue<int>() ?? 500,
                            MaxProposalsPerTurn = req["max_proposals"]?.GetValue<int>() ?? 3,
                        };
                        if (req["opponents"] is JsonArray arr && arr.Count > 0) cfg.Opponents = arr.Select(x => x!.GetValue<string>()).ToArray();
                        foreach (var spec in cfg.Opponents) PolicyFactory.Create(spec); // validate early
                        cfg.Reward.VictoryPointShaping = req["vp_shaping"]?.GetValue<float>() ?? 0f;
                        cfg.Reward.Truncated = req["truncated_reward"]?.GetValue<float>() ?? 0f;
                        env = new CatanEnv(cfg);
                        ulong seed = req["seed"]?.GetValue<ulong>() ?? 1;
                        var r = env.Reset(seed);
                        resp = Result(r);
                        resp["agent_seats"] = new JsonArray(env.AgentSeats.Select(s => (JsonNode)s).ToArray());
                        resp["seat_policies"] = new JsonArray(env.SeatPolicies.Select(s => (JsonNode)s).ToArray());
                        resp["players"] = cfg.Players;
                        break;
                    }
                    case "step":
                        if (env == null) throw new InvalidOperationException("reset first");
                        resp = Result(env.Step(req["action"]!.GetValue<int>()));
                        break;
                    case "close": return 0;
                    default: throw new InvalidOperationException("unknown cmd " + cmd);
                }
            }
            catch (Exception e)
            {
                resp = new JsonObject { ["error"] = e.Message };
            }
            stdout.WriteLine(resp.ToJsonString());
            stdout.Flush();
        }
        return 0;
    }

    static JsonObject Result(StepResult r)
    {
        var o = new JsonObject
        {
            ["seat"] = r.Seat, ["done"] = r.Done, ["reward"] = r.Reward, ["invalid"] = r.Invalid,
            ["winner"] = r.Winner, ["truncated"] = r.Truncated,
        };
        if (!r.Done)
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < r.Observation.Length; i++)
            {
                if (i > 0) sb.Append(',');
                float v = r.Observation[i];
                if (v == 0f) sb.Append('0'); else if (v == 1f) sb.Append('1'); else sb.Append(v.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture));
            }
            sb.Append(']');
            o["obs"] = JsonNode.Parse(sb.ToString());
            o["legal"] = new JsonArray(r.Legal.Select(x => (JsonNode)x).ToArray());
        }
        else o["final_rewards"] = new JsonArray(r.FinalRewards.Select(x => (JsonNode)x).ToArray());
        return o;
    }

    static JsonObject Spec()
    {
        JsonObject Topo(bool ext)
        {
            var t = BoardTopology.Get(ext);
            return new JsonObject
            {
                ["hexes"] = t.HexCount, ["vertices"] = t.VertexCount, ["edges"] = t.EdgeCount,
                ["hex_vertices"] = new JsonArray(t.HexVertices.Select(a => (JsonNode)new JsonArray(a.Select(x => (JsonNode)x).ToArray())).ToArray()),
                ["edge_vertices"] = new JsonArray(Enumerable.Range(0, t.EdgeCount).Select(e => (JsonNode)new JsonArray(t.EdgeA[e], t.EdgeB[e])).ToArray()),
            };
        }
        return new JsonObject
        {
            ["obs_size"] = ObservationEncoder.Size,
            ["action_count"] = ActionCodec.Count,
            ["action_names"] = new JsonArray(Enumerable.Range(0, ActionCodec.Count).Select(i => (JsonNode)ActionCodec.Name(i)).ToArray()),
            ["policies"] = new JsonArray(PolicyFactory.Known.Select(p => (JsonNode)p).ToArray()),
            ["topology_base"] = Topo(false),
            ["topology_extended"] = Topo(true),
        };
    }

    /// <summary>
    /// Export trajectories of policy games to a binary file for offline learning (e.g. behaviour cloning).
    /// Header: "CTRJ", int32 version, int32 obs_size, int32 action_count, int32 mask_bytes, int64 records.
    /// Record: int32 game, int32 seat, int32 action_id, float32 final_reward, uint8 mask[mask_bytes], float32 obs[obs_size].
    /// </summary>
    public static int Export(Options o)
    {
        int games = o.Int("games", 100);
        int players = o.Int("players", 4);
        var pols = o.Get("policies", "balanced").Split(',', StringSplitOptions.TrimEntries);
        ulong baseSeed = o.ULong("seed", 1);
        string path = o.Get("out", "trajectories.bin");
        int maskBytes = (ActionCodec.Count + 7) / 8;
        using var fs = new FileStream(path, FileMode.Create);
        using var w = new BinaryWriter(fs);
        w.Write(Encoding.ASCII.GetBytes("CTRJ")); w.Write(1); w.Write(ObservationEncoder.Size); w.Write(ActionCodec.Count); w.Write(maskBytes);
        long countPos = fs.Position; w.Write(0L);
        long records = 0, skipped = 0;
        var obs = new Observation(); float[]? vec = null; var ids = new List<int>(); var scratch = new List<GameAction>();
        var mask = new byte[maskBytes];
        for (int gi = 0; gi < games; gi++)
        {
            var seatPols = Enumerable.Range(0, players).Select(i => pols[i % pols.Length]).ToArray();
            var cfg = new GameConfig { Players = players, Seed = Rng.Mix(baseSeed, (ulong)gi) };
            var runner = new GameRunner(cfg, seatPols.Select(PolicyFactory.Create).ToArray()) { RecordExplanations = false };
            var pending = new List<(int seat, int action, byte[] mask, float[] obs)>();
            while (!runner.Game.IsOver)
            {
                int p = runner.Game.CurrentPlayer;
                obs.Fill(runner.Game, p);
                vec = ObservationEncoder.Encode(obs, vec);
                ActionCodec.LegalIds(runner.Game, ids, scratch);
                Array.Clear(mask);
                foreach (int id in ids) mask[id >> 3] |= (byte)(1 << (id & 7));
                runner.Step();
                int aid = ActionCodec.Encode(runner.LastAction, p, players);
                if (aid < 0) { skipped++; continue; }
                pending.Add((p, aid, (byte[])mask.Clone(), (float[])vec.Clone()));
            }
            var g = runner.Game;
            foreach (var (seat, action, m, x) in pending)
            {
                w.Write(gi); w.Write(seat); w.Write(action);
                w.Write(g.Truncated ? 0f : g.Winner == seat ? 1f : -1f);
                w.Write(m);
                foreach (float f in x) w.Write(f);
                records++;
            }
        }
        fs.Position = countPos; w.Write(records);
        Console.WriteLine($"Exported {records} decisions from {games} games to {path} ({skipped} actions outside the codec skipped)");
        return 0;
    }
}
