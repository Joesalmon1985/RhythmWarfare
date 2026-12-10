using System.IO;
using Catan.Runner;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Runs the same determinism report as the CLI command "catan hashes", inside Unity's runtime.
/// Compare the two files: every line (seed, winner, action count, turns, final state hash) must match.
///   Editor:     menu Catan > Determinism Report
///   Batch mode: Unity -batchmode -projectPath . -executeMethod CatanDeterminismMenu.RunBatch -quit
/// </summary>
public static class CatanDeterminismMenu
{
    public const int GamesPerCount = 25;
    public const ulong Seed = 20261210;

    [MenuItem("Catan/Determinism Report")]
    public static void Run()
    {
        string path = Write();
        Debug.Log("Catan determinism report written to " + path);
        EditorUtility.RevealInFinder(path);
    }

    public static void RunBatch()
    {
        string path = Write();
        Debug.Log("Catan determinism report written to " + path);
        EditorApplication.Exit(0);
    }

    private static string Write()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Determinism"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "unity_hashes.txt");
        File.WriteAllText(path, PlaybackSession.DeterminismReport(GamesPerCount, Seed));
        return path;
    }
}
