using System;
using System.IO;
public static class MonoHashes
{
    public static int Main(string[] args)
    {
        Console.WriteLine("Runtime: " + (Type.GetType("Mono.Runtime") != null ? "Mono" : "other"));
        string game = args.Length > 2 ? args[2] : "catan";
        string text = game == "outbreak" ? Outbreak.Runner.OutbreakSession.DeterminismReport(int.Parse(args[1]), 20261210)
                    : game == "combined" ? CatanOutbreak.CombinedSession.DeterminismReport(int.Parse(args[1]), 20261210)
                    : Catan.Runner.PlaybackSession.DeterminismReport(int.Parse(args[1]), 20261210);
        File.WriteAllText(args[0], text);
        return 0;
    }
}
