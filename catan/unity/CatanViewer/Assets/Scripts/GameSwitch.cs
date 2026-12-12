using System;
using UnityEngine;

/// <summary>
/// Chooses which game the viewer shows. The start screens switch between games; the command line can pick one at
/// start-up with -game catan|outbreak|combined|world|cradle|trio|watch (used by the self-tests).
/// </summary>
public static class GameSwitch
{
    public const string Catan = "catan", Outbreak = "outbreak", Combined = "combined", World = "world", Cradle = "cradle", Trio = "trio", Watch = "watch";

    public static string FromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-game") return args[i + 1].ToLowerInvariant();
        return Catan;
    }

    public static void Show(string game)
    {
        foreach (var v in UnityEngine.Object.FindObjectsByType<CatanViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<OutbreakViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<CombinedViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<WorldViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<CradleViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<TrioViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        foreach (var v in UnityEngine.Object.FindObjectsByType<WatchViewer>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(v.gameObject);
        Create(game);
    }

    public static void Create(string game)
    {
        if (game == Outbreak) new GameObject("Outbreak Viewer").AddComponent<OutbreakViewer>();
        else if (game == World) new GameObject("3D World Viewer").AddComponent<WorldViewer>();
        else if (game == Cradle) new GameObject("Cradle Viewer").AddComponent<CradleViewer>();
        else if (game == Trio) new GameObject("CATAN + Outbreak + Cradle Viewer").AddComponent<TrioViewer>();
        else if (game == Watch) new GameObject("Watch: the three games on one island").AddComponent<WatchViewer>();
        else if (game == Combined) new GameObject("CATAN + Outbreak Viewer").AddComponent<CombinedViewer>();
        else new GameObject("Catan Viewer").AddComponent<CatanViewer>();
    }
}
