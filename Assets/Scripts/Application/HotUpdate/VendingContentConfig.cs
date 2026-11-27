using System;
using UnityEngine;

[Serializable]
public sealed class VendingContentConfig
{
    public const string Home = "sakuramachi.home";
    public const string Red = "sakuramachi.vending.red";
    public const string White = "sakuramachi.vending.white";

    public int schemaVersion;
    public string homePoiId;
    public string redPoiId;
    public string whitePoiId;
    public float interactSeconds;
    public float staySeconds;
    public string redMessage;
    public string whiteMessage;
    public string feedbackAddress;

    public static VendingContentConfig Parse(string json)
    {
        var config = JsonUtility.FromJson<VendingContentConfig>(json);

        if (config == null || config.schemaVersion != 1)
            throw new InvalidOperationException("饮料机配置版本不支持");

        if (config.homePoiId != Home ||
            config.redPoiId != Red ||
            config.whitePoiId != White)
            throw new InvalidOperationException("饮料机配置包含未知 POI");

        if (!ValidSeconds(config.interactSeconds) ||
            !ValidSeconds(config.staySeconds))
            throw new InvalidOperationException("饮料机等待时长必须大于 0 且不超过 10 秒");

        if (!ValidMessage(config.redMessage) ||
            !ValidMessage(config.whiteMessage))
            throw new InvalidOperationException("饮料机提示为空或过长");

        if (config.feedbackAddress != HotContentService.FeedbackAddress)
            throw new InvalidOperationException("饮料机音效地址不受支持");

        return config;
    }

    public string MessageFor(string poiId)
    {
        if (poiId == redPoiId)
            return redMessage;
        if (poiId == whitePoiId)
            return whiteMessage;

        throw new InvalidOperationException("没有该饮料机的反馈配置");
    }

    private static bool ValidSeconds(float seconds)
    {
        return seconds > 0f && seconds <= 10f;
    }

    private static bool ValidMessage(string text)
    {
        return !string.IsNullOrWhiteSpace(text) && text.Length <= 100;
    }
}