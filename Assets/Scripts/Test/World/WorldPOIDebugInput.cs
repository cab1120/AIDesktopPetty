using UnityEngine;

public sealed class WorldPOIDebugInput : MonoBehaviour
{
    [SerializeField] private WorldPOIRegistry registry;
    [SerializeField] private CharacterFacade facade;

    [SerializeField] private float timeoutSeconds = 12f;
    

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        
        if (Input.GetKeyDown(KeyCode.F1))
            InitializeActor();
        
        if (facade == null || !facade.IsReady)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1))
            MoveToPOI("sakuramachi.vending.red");

        if (Input.GetKeyDown(KeyCode.Alpha2))
            MoveToPOI("sakuramachi.vending.white");

        if (Input.GetKeyDown(KeyCode.Alpha3))
            MoveToPOI("sakuramachi.home");

        if (Input.GetKeyDown(KeyCode.Alpha4))
            facade.CancelCurrent();
#endif
    }
    
    private void InitializeActor()
    {
        if (facade == null)
            return;

        if (!facade.TryActivate(out string error))
            Debug.LogError($"角色初始化失败：{error}");
        else
            Debug.Log("角色导航初始化成功");
    }

    private void MoveToPOI(string id)
    {
        if (registry == null)
        {
            Debug.LogWarning("未配置 POIRegistry");
            return;
        }

        // 调试入口允许首次使用时建立索引。
        // 正式系统将在世界激活流程中完成此操作。
        if (!registry.IsInitialized &&
            !registry.TryBuild(out string buildError))
        {
            Debug.LogWarning(buildError);
            return;
        }

        if (!registry.TryGet(
                id, out WorldPOI poi, out string error))
        {
            Debug.LogWarning(error);
            return;
        }

        facade.MoveTo(
            poi.StandPoint,
            timeoutSeconds,
            result =>
            {
                if (this == null || !isActiveAndEnabled)
                    return;

                Debug.Log(
                    $"POI: {id}, 移动结果: {result}");
            });
    }
}