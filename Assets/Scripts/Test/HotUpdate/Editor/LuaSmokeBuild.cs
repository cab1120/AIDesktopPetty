using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class LuaSmokeBuild
{
    private const string ScenePath =
        "Assets/Scenes/Tests/LuaSmokeTest.unity";

    [MenuItem("Tools/Hot Update/Build Lua Smoke Test")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("请先退出 Play Mode。");
            return;
        }

        if (EditorUserBuildSettings.activeBuildTarget !=
            BuildTarget.StandaloneWindows64)
        {
            Debug.LogError(
                "请先将构建目标切换为 Windows x86_64。");
            return;
        }

        if (!File.Exists(ScenePath))
        {
            Debug.LogError(
                "测试场景不存在：" + ScenePath);
            return;
        }

        if (!EditorSceneManager
                .SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        string outputFolder = EditorUtility.OpenFolderPanel(
            "选择一个空的测试输出目录",
            "",
            "");

        if (string.IsNullOrEmpty(outputFolder))
            return;

        // 避免覆盖旧 Player，也避免与生产输出混放。
        if (Directory.GetFileSystemEntries(outputFolder).Length > 0)
        {
            Debug.LogError("请选择一个空目录。");
            return;
        }

        string outputPath = Path.Combine(
            outputFolder,
            "LuaSmokeTest.exe");

        Debug.Log(
            "[LuaSmokeBuild] Backend=" +
            PlayerSettings.GetScriptingBackend(
                BuildTargetGroup.Standalone));

        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development
        };

        BuildReport report =
            BuildPipeline.BuildPlayer(options);

        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException(
                "测试 Player 构建失败：" +
                report.summary.result);
        }

        Debug.Log(
            "[LuaSmokeBuild] Succeeded: " + outputPath);
    }
}