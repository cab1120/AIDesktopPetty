using UnityEngine;

public sealed class WorldPOI : MonoBehaviour
{
    [Header("稳定的业务 ID")]
    [SerializeField] private string poiId;

    [Header("角色需要到达的位置")]
    [SerializeField] private Transform standPoint;

    [Header("未来用于 LookAt 的目标")]
    [SerializeField] private Transform lookTarget;

    [Header("是否允许交互")]
    [SerializeField] private bool interactable = true;

    public string POIId => poiId;
    public Transform StandPoint => standPoint;
    public Transform LookTarget => lookTarget;

    public bool IsAvailable =>
        isActiveAndEnabled && interactable;

    public bool TryValidate(out string error)
    {
        if (string.IsNullOrWhiteSpace(poiId))
        {
            error = $"{name}: POI ID 为空";
            return false;
        }

        if (standPoint == null)
        {
            error = $"{poiId}: 缺少 StandPoint";
            return false;
        }

        if (standPoint.gameObject.scene != gameObject.scene)
        {
            error = $"{poiId}: StandPoint 不属于当前世界场景";
            return false;
        }

        // LookTarget 在 M2-04 才要求具备。
        // 这里先允许为空，不阻塞导航测试。

        error = null;
        return true;
    }
}