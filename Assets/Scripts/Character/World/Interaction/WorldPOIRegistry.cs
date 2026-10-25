
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class WorldPOIRegistry : MonoBehaviour
{
    private readonly Dictionary<string, WorldPOI> entries =
        new Dictionary<string, WorldPOI>(
            StringComparer.OrdinalIgnoreCase);

    private bool initialized;

    public bool IsInitialized => initialized;

    public bool TryBuild(out string error)
    {
        initialized = false;
        entries.Clear();

        // 只搜索本 Registry 下的 POI，
        // 不使用全场景 FindObjectsOfType。
        var points = GetComponentsInChildren<WorldPOI>(true);

        foreach (var poi in points)
        {
            if (!poi.TryValidate(out error))
            {
                entries.Clear();
                return false;
            }

            string id = poi.POIId.Trim();

            if (entries.ContainsKey(id))
            {
                error = $"发现重复的 POI ID: {id}";
                entries.Clear();
                return false;
            }

            entries.Add(id, poi);
        }

        if (entries.Count == 0)
        {
            error = "当前世界没有配置任何 POI";
            return false;
        }

        initialized = true;
        error = null;
        return true;
    }

    public bool TryGet(
        string poiId,
        out WorldPOI poi,
        out string error)
    {
        poi = null;

        if (!initialized)
        {
            error = "POIRegistry 尚未初始化";
            return false;
        }

        if (string.IsNullOrWhiteSpace(poiId) ||
            !entries.TryGetValue(poiId.Trim(), out poi) ||
            poi == null)
        {
            poi = null;
            error = $"POI 不存在: {poiId}";
            return false;
        }

        if (!poi.IsAvailable)
        {
            poi = null;
            error = $"POI 当前不可用: {poiId}";
            return false;
        }

        if (!poi.TryValidate(out error))
        {
            poi = null;
            return false;
        }

        error = null;
        return true;
    }

    public void Clear()
    {
        initialized = false;
        entries.Clear();
    }

    private void OnDisable()
    {
        Clear();
    }
}
