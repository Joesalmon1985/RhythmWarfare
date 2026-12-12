using System.Diagnostics;
using System.Globalization;
using Catan.AI;
using Catan.Cli;
using Catan.Core;
using Catan.Runner;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine(Cli.Help);
    return 0;
}
var opts = Cli.ParseOptions(args.Skip(1).ToArray());
Outbreak.Training.NeuralOutbreakPolicy.Register();
Cradle.Training.NeuralCradlePolicy.Register();
try
{
    switch (args[0])
    {
        case "play": return Commands.Play(opts);
        case "batch": return Commands.Batch(opts, tournament: false);
        case "tournament": return Commands.Batch(opts, tournament: true);
        case "replay": return Commands.ReplayCmd(opts);
        case "bench": return Commands.Bench(opts);
        case "validate": return Commands.Validate(opts);
        case "outbreak-validate": return OutbreakCommands.Validate(opts);
        case "outbreak-play": return OutbreakCommands.Play(opts);
        case "outbreak-batch": return OutbreakCommands.Batch(opts);
        case "outbreak-replay": return OutbreakCommands.Replay(opts);
        case "outbreak-bench": return OutbreakCommands.Bench(opts);
        case "outbreak-train-bc": return OutbreakTrainer.BehaviourCloning(opts);
        case "combined-validate": return CombinedCommands.Validate(opts);
        case "combined-play": return CombinedCommands.Play(opts);
        case "combined-batch": return CombinedCommands.Batch(opts);
        case "combined-replay": return CombinedCommands.Replay(opts);
        case "combined-bench": return CombinedCommands.Bench(opts);
        case "outbreak-train-ppo": return OutbreakTrainer.Ppo(opts);
        case "combined-train-bc": return CombinedTrainer.BehaviourCloning(opts);
        case "combined-train-ppo": return CombinedTrainer.Ppo(opts);
        case "combined-nn-eval": return CombinedTrainer.Eval(opts);
        case "outbreak-nn-eval": return OutbreakTrainer.Eval(opts);
        case "cradle-catalogue": return CradleCommands.CatalogueCmd(opts);
        case "cradle-validate": return CradleCommands.Validate(opts);
        case "cradle-play": return CradleCommands.Play(opts);
        case "cradle-batch": return CradleCommands.Batch(opts, tournament: false);
        case "cradle-tournament": return CradleCommands.Batch(opts, tournament: true);
        case "cradle-replay": return CradleCommands.Replay(opts);
        case "cradle-bench": return CradleCommands.Bench(opts);
        case "cradle-weights": return CradleCommands.Weights(opts);
        case "cradle-hashes": return CradleCommands.Hashes(opts);
        case "cradle-train-bc": return CradleTrainer.BehaviourCloning(opts);
        case "cradle-train-ppo": return CradleTrainer.Ppo(opts);
        case "cradle-nn-eval": return CradleTrainer.Eval(opts);
        case "trio-play": return TrioCommands.Play(opts);
        case "trio-batch": return TrioCommands.Batch(opts);
        case "trio-balance": return TrioCommands.Balance(opts);
        case "trio-validate": return TrioCommands.Validate(opts);
        case "trio-replay": return TrioCommands.Replay(opts);
        case "trio-bench": return TrioCommands.Bench(opts);
        case "trio-hashes": return TrioCommands.Hashes(opts);
        case "trio-train-bc": return TrioTrainer.BehaviourCloning(opts);
        case "trio-train-ppo": return TrioTrainer.Ppo(opts);
        case "trio-nn-eval": return TrioTrainer.Eval(opts);
        case "weights": Console.Write(HeuristicWeights.Preset(opts.Get("preset", "balanced"))!.ToText()); return 0;
        case "train-server": return TrainServer.Run(opts);
        case "export": return TrainServer.Export(opts);
        case "train-bc": return Trainer.BehaviourCloning(opts);
        case "train-ppo": return Trainer.Ppo(opts);
        case "nn-eval": return Trainer.Eval(opts);
        case "skill-table": return SkillTable.Run(opts);
        case "scenario-mine": return ScenarioCommands.Mine(opts);
        case "scenario-regret": return ScenarioCommands.Regret(opts);
        case "scenario-label": return ScenarioCommands.Label(opts);
        case "skill-gate": return ScenarioCommands.Gate(opts);
        case "outbreak-gate": return OutbreakGate.Run(opts);
        case "skill-train": return SkillTrain.Run(opts);
        case "outbreak-skill-train": return OutbreakSkill.Run(opts);
        case "combined-hashes":
        {
            var text = CatanOutbreak.CombinedSession.DeterminismReport(opts.Int("games", 10), opts.ULong("seed", 20261210));
            var outPath = opts.Get("out", "");
            if (outPath.Length > 0) File.WriteAllText(outPath, text); else Console.Write(text);
            return 0;
        }
        case "outbreak-hashes":
        {
            var text = Outbreak.Runner.OutbreakSession.DeterminismReport(opts.Int("games", 25), opts.ULong("seed", 20261210));
            var outPath = opts.Get("out", "");
            if (outPath.Length > 0) File.WriteAllText(outPath, text); else Console.Write(text);
            return 0;
        }
        case "hashes":
        {
            var text = PlaybackSession.DeterminismReport(opts.Int("games", 25), opts.ULong("seed", 20261210));
            var outPath = opts.Get("out", "");
            if (outPath.Length > 0) File.WriteAllText(outPath, text); else Console.Write(text);
            return 0;
        }
        default: Console.Error.WriteLine("Unknown command. " + Cli.Help); return 2;
    }
}
catch (ArgumentException e)
{
    Console.Error.WriteLine("Error: " + e.Message);
    return 2;
}
