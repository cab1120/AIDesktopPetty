using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

public static class HotReleaseExport
{
    private const string Day5Version = "B001";
    internal const string LuaPath = "Assets/HotContent/Lua/vending.lua.txt";
    private const string ConfigPath = "Assets/HotContent/Config/vending.json";

    [MenuItem("Tools/Hot Update/Export Release")]
    private static void Export()
    {
        string versionFile = EditorUtility.OpenFilePanel(
            "选择构建产物中的 HotContent.version", "", "version");
        if (string.IsNullOrEmpty(versionFile))
            return;

        string version = File.ReadAllText(versionFile).Trim();
        HotReleaseDescriptor descriptor = CreateDescriptor(version);
        string directory = Path.GetDirectoryName(versionFile);

        if (Path.GetFileName(versionFile) != HotContentService.PackageName + ".version")
            throw new InvalidOperationException("请选择 HotContent.version");

        VerifyManifest(directory, version);

        string path = EditorUtility.SaveFilePanel(
            "保存远端发布描述", "", "release", "json");
        if (!string.IsNullOrEmpty(path))
            WriteDescriptor(path, descriptor);
    }

    [MenuItem("Tools/Hot Update/Build and Stage B001")]
    private static void BuildAndStageFromMenu()
    {
        if (EditorApplication.isPlaying)
            return;

        string output = EditorUtility.OpenFolderPanel("选择空的 B001 输出目录", "", "");
        if (!string.IsNullOrEmpty(output))
            BuildAndStageB001(output);
    }

    public static void BuildAndStageFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-luaVendingReleaseRoot");
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("需要 -luaVendingReleaseRoot <空目录>");

        BuildAndStageB001(args[index + 1]);
    }

    private static void BuildAndStageB001(string output)
    {
        output = PrepareOutputDirectory(output);
        BuildAndStage(output, CreateDescriptor(Day5Version));
    }

    internal static string PrepareOutputDirectory(string output)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            throw new InvalidOperationException("请先切换到 Windows x86_64");

        output = Path.GetFullPath(output);
        string assetsRoot = Path.GetFullPath(Application.dataPath);
        if (output.Equals(assetsRoot, StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith(assetsRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("请选择 Assets 以外的输出目录");

        Directory.CreateDirectory(output);
        if (Directory.GetFileSystemEntries(output).Length != 0)
            throw new InvalidOperationException("请选择空输出目录");

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        return output;
    }

    internal static void BuildAndStage(string output, HotReleaseDescriptor descriptor)
    {
        string version = descriptor.packageVersion;
        string packageName = HotContentService.PackageName;
        var settings = BundleCollectorSettingData.Setting;
        var shaderRule = DefaultBundlePackRule.CreateShadersPackRuleResult();

        var parameters = new ScriptableBuildParameters
        {
            BuildOutputRoot = Path.Combine(output, "Build"),
            BundledFileRoot = BundleBuilderHelper.GetStreamingAssetsRoot(),
            BuildPipeline = EBuildPipeline.ScriptableBuildPipeline.ToString(),
            BuildBundleType = (int)EBundleType.AssetBundle,
            BuildTarget = BuildTarget.StandaloneWindows64,
            PackageName = packageName,
            PackageVersion = version,
            VerifyBuildingResult = true,
            EnableSharePackRule = true,
            FileNameStyle = EFileNameStyle.HashName,
            BundledCopyOption = EBundledCopyOption.None,
            CompressOption = ECompressOption.LZ4,
            BuiltinShadersBundleName = shaderRule.GetBundleName(
                packageName, settings.UniqueBundleName)
        };

        var result = new ScriptableBuildPipeline().Run(parameters, true);
        if (!result.Success)
            throw new InvalidOperationException(version + " 资源构建失败：" + result.ErrorInfo);

        string buildDirectory = result.OutputPackageDirectory;
        VerifyManifest(buildDirectory, version);
        string[] bundles = Directory.GetFiles(buildDirectory, "*.bundle");
        if (bundles.Length == 0)
            throw new InvalidOperationException(version + " 构建结果缺少 Bundle");

        string server = Path.Combine(output, "Server");
        string versionDirectory = Path.Combine(server, version);
        Directory.CreateDirectory(versionDirectory);

        foreach (string bundle in bundles)
            File.Copy(bundle, Path.Combine(versionDirectory, Path.GetFileName(bundle)));

        foreach (string extension in new[] { ".bytes", ".hash" })
        {
            string name = packageName + "_" + version + extension;
            File.Copy(Path.Combine(buildDirectory, name), Path.Combine(versionDirectory, name));
        }

        WriteDescriptor(Path.Combine(server, "release.json"), descriptor);
        Debug.Log($"[HotContent] {version} ready for local staging: {server}");
    }

    internal static HotReleaseDescriptor CreateDescriptor(string version, string luaPath = LuaPath)
    {
        var lua = AssetDatabase.LoadAssetAtPath<TextAsset>(luaPath);
        var config = AssetDatabase.LoadAssetAtPath<TextAsset>(ConfigPath);
        if (lua == null || config == null)
            throw new InvalidOperationException("找不到待发布的 Lua 或 JSON");

        VendingContentConfig.Parse(config.text);
        var descriptor = new HotReleaseDescriptor
        {
            packageName = HotContentService.PackageName,
            packageVersion = version,
            contentVersion = version,
            requiredClientBuild = HotReleaseDescriptor.ClientBuild,
            luaApiVersion = HotReleaseDescriptor.LuaApiVersion,
            luaModule = HotReleaseDescriptor.LuaModule,
            luaSha256 = HotReleaseDescriptor.Sha256(lua.bytes),
            configSha256 = HotReleaseDescriptor.Sha256(config.bytes)
        };

        return HotReleaseDescriptor.Parse(JsonUtility.ToJson(descriptor));
    }

    private static void VerifyManifest(string directory, string version)
    {
        string prefix = Path.Combine(directory, HotContentService.PackageName + "_" + version);
        if (!File.Exists(prefix + ".bytes") || !File.Exists(prefix + ".hash"))
            throw new InvalidOperationException("所选目录缺少该版本的清单或摘要");
    }

    internal static void WriteDescriptor(string path, HotReleaseDescriptor descriptor)
    {
        File.WriteAllText(path, JsonUtility.ToJson(descriptor, true), new UTF8Encoding(false));
    }
}
