using UnityEngine;

/// <summary>
/// Creates the viewer when Play starts, so no scene file is needed: open the project, press Play
/// (in any scene, including a new empty one) and a game starts.
/// </summary>
public static class ViewerBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (Object.FindAnyObjectByType<CatanViewer>() != null || Object.FindAnyObjectByType<OutbreakViewer>() != null) return;
        GameSwitch.Create(GameSwitch.FromCommandLine());
    }
}
