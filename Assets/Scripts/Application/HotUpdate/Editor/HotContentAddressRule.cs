using System;
using YooAsset.Editor;

public sealed class HotContentAddressRule : IAddressRule
{
    internal const string FixtureCollectorTag = "lua-vending-day6-fixture";

    public string GetAssetAddress(AddressRuleData data)
    {
        if (data.UserData == FixtureCollectorTag && data.AssetPath == data.CollectPath &&
            data.AssetPath.StartsWith("Assets/__LuaVendingFault_", StringComparison.Ordinal))
        {
            return HotContentService.ScriptAddress;
        }

        switch (data.AssetPath)
        {
            case "Assets/HotContent/Lua/vending.lua.txt":
                return HotContentService.ScriptAddress;

            case "Assets/HotContent/Config/vending.json":
                return HotContentService.ConfigAddress;

            case "Assets/HotContent/Audio/feedback_b.wav":
                return HotContentService.FeedbackAddress;

            default:
                throw new InvalidOperationException(
                    "HotContent 资源未配置地址：" + data.AssetPath);
        }
    }
}