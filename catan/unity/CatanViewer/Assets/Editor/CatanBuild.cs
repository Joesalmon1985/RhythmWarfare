using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the Windows player: one empty scene (the viewer creates itself at start-up) plus the engine and the
/// trained network in StreamingAssets. Menu: Catan > Build Windows Player, or from the command line:
/// unity build ... --execute-method CatanBuild.BuildWindows   (optional -catanOut &lt;folder&gt;).
/// </summary>
public static class CatanBuild
{
    private const string Scene = "Assets/Scenes/Main.unity";

    [MenuItem("Catan/Build Windows Player")]
    public static void BuildWindows()
    {
        if (!File.Exists(Scene))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Scene));
            var s = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(s, Scene);
        }
        IncludeShader("Unlit/Color");   // BoardRenderer finds it by name at run time, so the build must carry it
        PlayerSettings.companyName = "Back to Basics";
        PlayerSettings.productName = "CATAN vs AI";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;

        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../out/player"));
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-catanOut") outDir = Path.GetFullPath(args[i + 1]);

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = Path.Combine(outDir, "CatanVsAI.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log($"Catan build: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {outDir}");
        if (report.summary.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(1);
    }

    private static void IncludeShader(string name)
    {
        var shader = Shader.Find(name);
        if (shader == null) throw new Exception("Shader not found: " + name);
        var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
        list.InsertArrayElementAtIndex(list.arraySize);
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
    }
}
