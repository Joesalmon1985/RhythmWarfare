using System;
using System.IO;
public static class MonoHashes
{
    public static int Main(string[] args)
    {
        Console.WriteLine("Runtime: " + (Type.GetType("Mono.Runtime") != null ? "Mono" : "other"));
        File.WriteAllText(args[0], Catan.Runner.PlaybackSession.DeterminismReport(int.Parse(args[1]), 20261210));
        return 0;
    }
}
