using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SmokeBuild
{
    public static void RunInEditor()
    {
        int code = AmberIndexSmoke.Run(out string report);
        Debug.Log(report);
        EditorApplication.Exit(code);
    }

    public static void BuildMono() => Build(ScriptingImplementation.Mono2x, "Mono");

    public static void BuildIl2Cpp() => Build(ScriptingImplementation.IL2CPP, "IL2CPP");

    private static void Build(ScriptingImplementation backend, string name)
    {
        const string scene = "Assets/Scenes/Main.unity";
        if (!File.Exists(scene))
        {
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single), scene);
        }

        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, backend);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.High);
        string output = Path.GetFullPath(Path.Combine("Builds", name, "UnitySmoke.exe"));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { scene },
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log("SmokeBuild " + name + ": " + report.summary.result + ", " + report.summary.totalErrors + " errors, " + output);
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
