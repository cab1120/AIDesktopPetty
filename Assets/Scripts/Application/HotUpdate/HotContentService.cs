using System;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

public sealed class HotContentService : IDisposable
{
    public const string PackageName = "HotContent";
    public const string ScriptAddress = "hot/vending";
    public const string ConfigAddress = "hot/vending_config";
    public const string FeedbackAddress = "hot/feedback";

    private bool ownsYooAssets;
    private AssetHandle scriptHandle;
    private AssetHandle configHandle;
    private AssetHandle feedbackHandle;

    public string PackageVersion { get; private set; }
    public byte[] ScriptBytes { get; private set; }
    public VendingContentConfig Config { get; private set; }
    public AudioClip FeedbackClip { get; private set; }

    public IEnumerator<object> LoadBuiltin()
    {
        // 首周只有这个服务初始化 YooAsset。
        YooAssets.Initialize();
        ownsYooAssets = true;

        ResourcePackage package = YooAssets.CreatePackage(PackageName);

        var init = package.InitializePackageAsync(new OfflinePlayModeOptions
        {
            BuiltinFileSystemParameters =
                FileSystemParameters.CreateDefaultBuiltinFileSystemParameters()
        });
        yield return init;
        RequireSuccess("初始化内置包", init.Status, init.Error);

        var version = package.RequestPackageVersionAsync();
        yield return version;
        RequireSuccess("读取内置包版本", version.Status, version.Error);

        string packageVersion = version.PackageVersion;
        if (string.IsNullOrWhiteSpace(packageVersion))
            throw new InvalidOperationException("内置包版本为空");

        var manifest = package.LoadPackageManifestAsync(
            new LoadPackageManifestOptions(packageVersion, 60));
        yield return manifest;
        RequireSuccess("加载内置清单", manifest.Status, manifest.Error);

        scriptHandle = package.LoadAssetAsync<TextAsset>(ScriptAddress);
        yield return scriptHandle;
        byte[] bytes = ReadAsset<TextAsset>(scriptHandle, ScriptAddress).bytes;
        if (bytes.Length == 0)
            throw new InvalidOperationException("饮料机 Lua 脚本为空");

        configHandle = package.LoadAssetAsync<TextAsset>(ConfigAddress);
        yield return configHandle;
        var config = VendingContentConfig.Parse(
            ReadAsset<TextAsset>(configHandle, ConfigAddress).text);

        feedbackHandle = package.LoadAssetAsync<AudioClip>(config.feedbackAddress);
        yield return feedbackHandle;
        AudioClip clip = ReadAsset<AudioClip>(feedbackHandle, config.feedbackAddress);

        Release(ref scriptHandle);
        Release(ref configHandle);

        ScriptBytes = bytes;
        Config = config;
        FeedbackClip = clip;
        PackageVersion = packageVersion;
    }

    private static T ReadAsset<T>(AssetHandle handle, string address)
        where T : UnityEngine.Object
    {
        RequireSuccess(address, handle.Status, handle.Error);
        T asset = handle.AssetObject as T;
        if (asset == null)
            throw new InvalidOperationException("资源为空或类型错误：" + address);
        return asset;
    }

    private static void RequireSuccess(
        string step, EOperationStatus status, string error)
    {
        if (status != EOperationStatus.Succeeded)
            throw new InvalidOperationException(step + "失败：" + error);
    }

    private static void Release(ref AssetHandle handle)
    {
        AssetHandle old = handle;
        handle = null;
        old?.Release();
    }

    public void Dispose()
    {
        PackageVersion = null;
        ScriptBytes = null;
        Config = null;
        FeedbackClip = null;

        Release(ref scriptHandle);
        Release(ref configHandle);
        Release(ref feedbackHandle);

        if (ownsYooAssets)
        {
            ownsYooAssets = false;
            YooAssets.Destroy();
        }
    }
}