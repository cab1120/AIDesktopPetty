using System;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

[Serializable]
public sealed class HotReleaseDescriptor
{
    public const int ClientBuild = 3;
    public const int LuaApiVersion = 1;
    public const string LuaModule = "aidp.vending";

    public string packageName;
    public string packageVersion;
    public string contentVersion;
    public int requiredClientBuild;
    public int luaApiVersion;
    public string luaModule;
    public string luaSha256;
    public string configSha256;

    public static HotReleaseDescriptor Parse(string json)
    {
        var release = JsonUtility.FromJson<HotReleaseDescriptor>(json);
        if (release == null ||
            release.packageName != HotContentService.PackageName ||
            string.IsNullOrEmpty(release.packageVersion) ||
            !Regex.IsMatch(release.packageVersion, @"\A[A-Za-z0-9_-]{1,32}\z") ||
            release.packageVersion != release.contentVersion)
        {
            throw new InvalidOperationException("发布描述的包名或版本无效");
        }

        if (release.requiredClientBuild < 1 ||
            release.requiredClientBuild > ClientBuild ||
            release.luaApiVersion != LuaApiVersion ||
            release.luaModule != LuaModule)
        {
            throw new InvalidOperationException(
                "候选包与当前客户端或 Lua API 不兼容");
        }

        if (!ValidHash(release.luaSha256) || !ValidHash(release.configSha256))
            throw new InvalidOperationException("发布描述缺少有效的 SHA-256");

        return release;
    }

    public void Verify(byte[] scriptBytes, byte[] configBytes)
    {
        if (!string.Equals(luaSha256, Sha256(scriptBytes), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Lua 摘要与发布描述不一致");

        if (!string.Equals(configSha256, Sha256(configBytes), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("JSON 摘要与发布描述不一致");
    }

    public static string Sha256(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "")
                .ToLowerInvariant();
    }

    private static bool ValidHash(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
    }
}