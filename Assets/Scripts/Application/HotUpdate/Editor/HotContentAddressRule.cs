using System;
using YooAsset.Editor;

public sealed class HotContentAddressRule : IAddressRule
{
    public string GetAssetAddress(AddressRuleData data)
    {
        switch (data.AssetPath)
        {
            case "Assets/HotContent/Lua/vending.lua.txt":
                return HotContentService.ScriptAddress;

            case "Assets/HotContent/Config/vending.json":
                return HotContentService.ConfigAddress;

            case "Assets/HotContent/Audio/feedback.mp3":
                return HotContentService.FeedbackAddress;

            default:
                throw new InvalidOperationException(
                    "HotContent 资源未配置地址：" + data.AssetPath);
        }
    }
}