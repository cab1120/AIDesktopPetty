using System;
using System.Collections.Generic;
using UnityEngine;
using System.IO;
using UnityEngine.Networking;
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

    public IEnumerator<object> Load(
        bool builtin, Action<HotUpdatePhase, string> report)
    {
        const string server = "http://127.0.0.1:8765";
        HotReleaseDescriptor release = null;

        if (builtin)
        {
            report(HotUpdatePhase.Checking, "读取内置 A");
        }
        else
        {
            report(HotUpdatePhase.Checking, "检查远端版本");

            using (UnityWebRequest request = UnityWebRequest.Get(server + "/release.json"))
            {
                request.timeout = 5;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    string message =
                        $"读取 release.json 失败（HTTP {request.responseCode}）：{request.error}";
                    long status = request.responseCode;
                    if (request.result == UnityWebRequest.Result.ConnectionError ||
                        (status >= 500 && status < 600))
                    {
                        throw new OriginUnavailableException(message);
                    }

                    throw new InvalidOperationException(message);
                }

                release = HotReleaseDescriptor.Parse(request.downloadHandler.text);
            }
        }

        YooAssets.Initialize();
        ownsYooAssets = true;
        ResourcePackage package = YooAssets.CreatePackage(PackageName);

        var builtinFiles = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
        InitializePackageOptions options;

        if (builtin)
        {
            options = new OfflinePlayModeOptions
            {
                BuiltinFileSystemParameters = builtinFiles
            };
        }
        else
        {
            var remote = new VersionRemote(server + "/" + release.packageVersion);
            string cacheRoot = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", "LuaTestCache", PackageName));

            options = new HostPlayModeOptions
            {
                BuiltinFileSystemParameters = builtinFiles,
                CacheFileSystemParameters =
                    FileSystemParameters.CreateDefaultSandboxFileSystemParameters(
                        remote, cacheRoot)
            };
        }

        var init = package.InitializePackageAsync(options);
        yield return init;
        RequireSuccess("初始化内容包", init.Status, init.Error);

        string packageVersion;
        if (builtin)
        {
            var version = package.RequestPackageVersionAsync();
            yield return version;
            RequireSuccess("读取内置包版本", version.Status, version.Error);
            packageVersion = version.PackageVersion;
        }
        else
        {
            packageVersion = release.packageVersion;
        }

        if (string.IsNullOrWhiteSpace(packageVersion))
            throw new InvalidOperationException("内容包版本为空");

        report(HotUpdatePhase.Checking, "读取清单 " + packageVersion);

        var manifest = package.LoadPackageManifestAsync(
            new LoadPackageManifestOptions(packageVersion, 15));
        yield return manifest;
        RequireSuccess("加载清单 " + packageVersion, manifest.Status, manifest.Error);

        if (!builtin)
        {
            var downloader = package.CreateResourceDownloader(
                new ResourceDownloaderOptions(2, 1));

            if (downloader.TotalDownloadCount > 0)
            {
                report(HotUpdatePhase.Downloading,
                    $"{packageVersion}：0/{downloader.TotalDownloadCount}");

                downloader.StartDownload();

                while (!downloader.IsDone)
                {
                    report(HotUpdatePhase.Downloading,
                        $"{packageVersion}：{downloader.CurrentDownloadCount}/" +
                        downloader.TotalDownloadCount);
                    yield return null;
                }

                RequireSuccess("下载候选包", downloader.Status, downloader.Error);
                Debug.Log($"[HotContent] Downloaded {packageVersion}: " +
                          $"{downloader.TotalDownloadCount} bundles");
            }
            else
            {
                Debug.Log($"[HotContent] {packageVersion}: no missing bundles");
            }
        }

        report(HotUpdatePhase.Preloading, "加载 Lua、JSON、音效 " + packageVersion);

        scriptHandle = package.LoadAssetAsync<TextAsset>(ScriptAddress);
        yield return scriptHandle;
        byte[] scriptBytes = ReadAsset<TextAsset>(scriptHandle, ScriptAddress).bytes;

        if (scriptBytes.Length == 0)
            throw new InvalidOperationException("饮料机 Lua 脚本为空");

        configHandle = package.LoadAssetAsync<TextAsset>(ConfigAddress);
        yield return configHandle;
        TextAsset configAsset = ReadAsset<TextAsset>(configHandle, ConfigAddress);

        report(HotUpdatePhase.Validating, "校验内容 " + packageVersion);
        release?.Verify(scriptBytes, configAsset.bytes);
        var config = VendingContentConfig.Parse(configAsset.text);

        report(HotUpdatePhase.Preloading, "加载反馈音效 " + packageVersion);
        feedbackHandle = package.LoadAssetAsync<AudioClip>(config.feedbackAddress);
        yield return feedbackHandle;
        AudioClip clip = ReadAsset<AudioClip>(feedbackHandle, config.feedbackAddress);

        Release(ref scriptHandle);
        Release(ref configHandle);

        ScriptBytes = scriptBytes;
        Config = config;
        FeedbackClip = clip;
        PackageVersion = packageVersion;
    }

    internal sealed class OriginUnavailableException : InvalidOperationException
    {
        public OriginUnavailableException(string message) : base(message) { }
    }

    private sealed class VersionRemote : IRemoteService
    {
        private readonly string directory;

        public VersionRemote(string directory)
        {
            this.directory = directory;
        }

        public IReadOnlyList<string> GetRemoteUrls(string fileName)
        {
            return new[] { directory + "/" + fileName };
        }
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

        var handles = new[] { scriptHandle, configHandle, feedbackHandle };
        scriptHandle = null;
        configHandle = null;
        feedbackHandle = null;

        foreach (var handle in handles)
        {
            try
            {
                handle?.Release();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        if (ownsYooAssets)
        {
            ownsYooAssets = false;
            YooAssets.Destroy();
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
            Debug.Log("[HotContent] YooAsset package destroyed: " + PackageName);
#endif
        }
    }
}