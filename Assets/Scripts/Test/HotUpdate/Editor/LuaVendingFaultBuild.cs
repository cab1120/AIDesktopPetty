using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;

public static class LuaVendingFaultBuild
{
    private const string BadVersion = "C_bad";
    private const string RuntimeVersion = "C_runtime";
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    [MenuItem("Tools/Hot Update/Build Day 6 Fault Fixtures")]
    private static void BuildFromMenu()
    {
        if (EditorApplication.isPlaying)
            return;

        string output = EditorUtility.OpenFolderPanel("选择空的 Day 6 测试输出目录", "", "");
        if (!string.IsNullOrEmpty(output))
            BuildFixtures(output);
    }

    public static void BuildFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-luaVendingFaultRoot");
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("需要 -luaVendingFaultRoot <空目录>");

        BuildFixtures(args[index + 1]);
    }

    private static void BuildFixtures(string output)
    {
        output = HotReleaseExport.PrepareOutputDirectory(output);
        var collector = BundleCollectorSettingData.Setting.Packages
            .Single(package => package.PackageName == HotContentService.PackageName)
            .Groups.SelectMany(group => group.Collectors)
            .Single(item => item.CollectPath == HotReleaseExport.LuaPath);
        var original = (collector.CollectPath, collector.CollectorGUID, collector.UserData);
        string activeScript = File.ReadAllText(HotReleaseExport.LuaPath);
        string scratchGuid = AssetDatabase.CreateFolder(
            "Assets", "__LuaVendingFault_" + Guid.NewGuid().ToString("N"));
        string scratch = AssetDatabase.GUIDToAssetPath(scratchGuid);
        if (string.IsNullOrEmpty(scratch))
            throw new InvalidOperationException("无法创建临时 Lua 测试资源目录");

        string badOutput = Path.Combine(output, BadVersion);
        try
        {
            BuildCandidate(collector, scratch + "/syntax_error.lua.txt", badOutput,
                BadVersion, "-- Day 6: syntax error fixture\nreturn function(\n");
            BuildCandidate(collector, scratch + "/runtime_error.lua.txt",
                Path.Combine(output, RuntimeVersion), RuntimeVersion,
                "local createFlow = (function()\n" + activeScript + "\nend)()\n" + RuntimeFault);
        }
        finally
        {
            (collector.CollectPath, collector.CollectorGUID, collector.UserData) = original;
            if (!AssetDatabase.DeleteAsset(scratch))
                Debug.LogWarning("[HotContent] 请清理临时故障测试资源：" + scratch);
        }

        StageMissingBundles(badOutput, Path.Combine(output, "Bundle404"), BadVersion);

        var incompatible = HotReleaseExport.CreateDescriptor("C_bad_api");
        incompatible.luaApiVersion++;
        var incompatibleServer = Path.Combine(output, "Incompatible", "Server");
        Directory.CreateDirectory(incompatibleServer);
        HotReleaseExport.WriteDescriptor(Path.Combine(incompatibleServer, "release.json"), incompatible);
        Debug.Log("[HotContent] Day 6 fault fixtures ready: " + output);
    }

    private static void BuildCandidate(BundleCollector collector, string assetPath,
        string output, string version, string lua)
    {
        File.WriteAllText(assetPath, lua, Utf8);
        AssetDatabase.ImportAsset(assetPath,
            ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        collector.CollectPath = assetPath;
        collector.CollectorGUID = AssetDatabase.AssetPathToGUID(assetPath);
        collector.UserData = HotContentAddressRule.FixtureCollectorTag;
        HotReleaseExport.BuildAndStage(output, HotReleaseExport.CreateDescriptor(version, assetPath));
    }

    private static void StageMissingBundles(string fromOutput, string toOutput, string version)
    {
        string from = Path.Combine(fromOutput, "Server");
        string to = Path.Combine(toOutput, "Server");
        string toVersion = Path.Combine(to, version);
        Directory.CreateDirectory(toVersion);
        foreach (string extension in new[] { ".bytes", ".hash" })
        {
            string name = HotContentService.PackageName + "_" + version + extension;
            File.Copy(Path.Combine(from, version, name), Path.Combine(toVersion, name));
        }

        File.Copy(Path.Combine(from, "release.json"), Path.Combine(to, "release.json"));
    }

    private const string RuntimeFault = @"
local throwOnNextResult = true
return function()
    local flow = createFlow()
    local onResult = flow.OnResult
    local cancel = flow.Cancel
    local throwOnCancel = false

    flow.OnResult = function(result)
        if throwOnNextResult then
            throwOnNextResult = false
            throwOnCancel = true
            error('[Day 6 fault fixture] OnResult failed')
        end
        return onResult(result)
    end

    flow.Cancel = function()
        if throwOnCancel then
            error('[Day 6 fault fixture] Cancel failed')
        end
        return cancel()
    end

    return flow
end
";
}
