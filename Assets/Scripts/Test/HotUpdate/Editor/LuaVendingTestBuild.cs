using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

public static class LuaVendingTestBuild
{
    [MenuItem("Tools/Hot Update/Build Lua Vending Test")]
    public static void BuildFromMenu()
    {
        if (EditorApplication.isPlaying ||
            !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        string folder = EditorUtility.OpenFolderPanel(
            "选择空的 Lua 验收输出目录", "", "");
        if (!string.IsNullOrEmpty(folder))
            Build(folder);
    }

    // 用 -executeMethod LuaVendingTestBuild.BuildFromCommandLine 调用。
    public static void BuildFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-luaVendingOutput");
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("需要 -luaVendingOutput <空目录>");

        Build(args[index + 1]);
    }

    private static void Build(string folder)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            throw new InvalidOperationException("请先切换到 Windows x86_64");

        string streamingAssets = "Assets/StreamingAssets";
        if (File.Exists(Path.Combine(streamingAssets, "config.json")) ||
            Directory.GetFiles(streamingAssets, "*.db*", SearchOption.AllDirectories).Length > 0)
            throw new InvalidOperationException("请使用不含本机配置和运行库的测试工程副本");

        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        if (Directory.GetFileSystemEntries(folder).Length != 0)
            throw new InvalidOperationException("请选择空输出目录");

        var options = new BuildPlayerOptions
        {
            scenes = new[]
            {
                "Assets/Scenes/SampleScene.unity",
                "Assets/Scenes/3DScene.unity"
            },
            locationPathName = Path.Combine(folder, "LuaVendingTest.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "AIDP_LUA_TEST_PROFILE" }
        };

        UnityEngine.Debug.Log("[LuaVendingBuild] Backend=" +
            PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone));

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Lua 验收 Player 构建失败：" + report.summary.result);
    }
}
