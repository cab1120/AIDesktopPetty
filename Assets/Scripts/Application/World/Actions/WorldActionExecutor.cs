
using System;
using UnityEngine;

public sealed class WorldActionExecutor : MonoBehaviour
{
    [SerializeField] private WorldPOIRegistry registry;
    [SerializeField] private CharacterFacade character;
    [SerializeField] private CharacterLookController lookController;
    [SerializeField] private Animator animator;

    private WorldActionRequest active;
    private CharacterMoveStatus? moveOutcome;
    private float finishAt;
    private int operationVersion;
    private bool emotePlaying;
    private bool arrivalNotified;
    private CharacterActionPlayback choreography;


    private static readonly int LocomotionHash =
        Animator.StringToHash("Base Layer.Locomotion");

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
    internal const string VendingFirstMoveFailureForTest = "test.vending.first_move_failure";
#endif

    private void Awake()
    {
        // Prepare root-motion ownership before Idea starts so the first action can blend from its live pose.
        TryPrepareChoreography();
    }

    private bool TryPrepareChoreography()
    {
        if (animator == null || !animator.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out _))
            return false;

        if (!animator.TryGetComponent(out choreography))
            choreography = animator.gameObject.AddComponent<CharacterActionPlayback>();
        return true;
    }

    public bool Begin(WorldActionRequest request, out string error)
    {
        Cancel();

        if (request == null)
        {
            error = "动作请求为空";
            return false;
        }
        

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        if (request.Kind == WorldActionKind.MoveToPOI &&
            request.Parameter == VendingFirstMoveFailureForTest)
        {
            error = "[故障注入] 首段饮料机移动失败";
            Debug.LogWarning(error, this);
            return false;
        }
#endif

        active = request;
        error = null;

        if (request.Choreography != null)
        {
            if (!TryPrepareChoreography())
            {
                error = "场景动作需要 Animator 和 NavMeshAgent 在同一角色对象上";
                return false;
            }

            return choreography.TryBegin(request.Choreography, out error);
        }

        switch (request.Kind)
        {
            
            case WorldActionKind.MoveToPOI:
            {
                if (!TryResolve(
                        request.POIId,
                        out WorldPOI poi,
                        out error))
                    break;

                if (character == null || !character.IsReady)
                {
                    error = "CharacterFacade 尚未准备好";
                    break;
                }

                if (poi.LookTarget == null)
                {
                    error = "POI 缺少 LookTarget";
                    break;
                }

                if (lookController == null)
                {
                    error = "CharacterLookController 未配置";
                    break;
                }

                int version = ++operationVersion;

                moveOutcome = null;
                arrivalNotified = false;

                // 先创建移动请求。
                character.MoveTo(
                    poi.StandPoint,
                    request.TimeoutSeconds,
                    status =>
                    {
                        if (version != operationVersion)
                            return;

                        moveOutcome = status;
                    });

                // 再接管移动朝向。
                // BeginApproach 会先让 Navigator 暂停位移，
                // 等路径方向可用、角色转向合理后再继续。
                if (!lookController.BeginApproach(
                        poi.LookTarget, out error))
                {
                    character.CancelCurrent();
                    break;
                }

                return true;
            }


            case WorldActionKind.LookAt:
            {
                if (!TryResolve(request.POIId, out WorldPOI poi,
                        out error))
                    break;

                if (poi.LookTarget == null)
                {
                    error = "POI 缺少 LookTarget";
                    break;
                }

                if (lookController == null ||
                    !lookController.BeginLook(
                        poi.LookTarget, out error))
                    break;

                return true;
            }

            case WorldActionKind.Wait:
                finishAt = Time.realtimeSinceStartup
                           + request.DurationSeconds;
                return true;

            case WorldActionKind.Speak:
                // M2-04 先输出调试台词
                Debug.Log("[World Speak] " + request.Parameter);
                return true;

            case WorldActionKind.PlayEmote:
            {
                string stateName = null;

                switch (request.Parameter)
                {
                    case "Wave":
                    case "Nod":
                    case "Interact":
                        stateName =
                            "Base Layer." + request.Parameter;
                        break;

                    default:
                        error = "不允许的表情动作";
                        break;
                }

                if (error != null)
                    break;

                if (animator == null ||
                    animator.runtimeAnimatorController == null)
                {
                    error = "Animator 未配置";
                    break;
                }

                int stateHash = Animator.StringToHash(stateName);

                if (!animator.HasState(0, stateHash) ||
                    !animator.HasState(0, LocomotionHash))
                {
                    error = $"Animator 缺少状态：{stateName}";
                    break;
                }

                animator.CrossFadeInFixedTime(
                    stateHash, 0.15f, 0, 0f);

                emotePlaying = true;
                finishAt = Time.realtimeSinceStartup
                           + request.DurationSeconds;

                return true;
            }

            default:
                error = "未知动作类型";
                break;
        }

        Cancel();
        return false;
    }

    // 返回 true 表示动作已经形成终态
    public bool Tick(out WorldActionResult result)
    {
        result = null;

        if (active == null)
            throw new InvalidOperationException(
                "当前没有正在执行的动作");

        if (active.Choreography != null)
        {
            if (!choreography.Tick(out string error))
                return false;

            result = error == null
                ? MakeResult(WorldActionStatus.Success, "场景动作已完成并回到待机")
                : MakeResult(WorldActionStatus.Failure, error);
            return true;
        }

        switch (active.Kind)
        {
            case WorldActionKind.MoveToPOI:
                if (!moveOutcome.HasValue)
                    return false;

                switch (moveOutcome.Value)
                {
                    
                    case CharacterMoveStatus.Success:
                    {
                        // 导航成功后，明确通知转向控制器。
                        if (!arrivalNotified)
                        {
                            if (!lookController.NotifyPositionArrived(
                                    out string notifyError))
                            {
                                result = MakeResult(
                                    WorldActionStatus.Failure,
                                    notifyError);

                                return true;
                            }

                            arrivalNotified = true;
                        }

                        // 位置已到达，但最终角度可能尚未完全对齐。
                        if (!lookController.TryFinishApproach(
                                out bool faceFinished,
                                out string faceError))
                        {
                            result = MakeResult(
                                WorldActionStatus.Failure,
                                faceError);

                            return true;
                        }

                        if (!faceFinished)
                            return false;

                        result = MakeResult(
                            WorldActionStatus.Success,
                            "位置和最终朝向均已完成");

                        return true;
                    }


                    case CharacterMoveStatus.Cancelled:
                        result = MakeResult(
                            WorldActionStatus.Cancelled, "移动取消");
                        break;

                    default:
                        result = MakeResult(
                            WorldActionStatus.Failure,
                            "移动失败：" + moveOutcome.Value);
                        break;
                }
                return true;

            case WorldActionKind.LookAt:
            {
                if (!lookController.TryStep(
                        out bool finished, out string error))
                {
                    result = MakeResult(
                        WorldActionStatus.Failure, error);
                    return true;
                }

                if (!finished)
                    return false;

                result = MakeResult(
                    WorldActionStatus.Success, "旋转完成");
                return true;
            }

            case WorldActionKind.Wait:
            case WorldActionKind.PlayEmote:
                if (Time.realtimeSinceStartup < finishAt)
                    return false;

                result = MakeResult(
                    WorldActionStatus.Success, "动作完成");
                return true;

            case WorldActionKind.Speak:
                result = MakeResult(
                    WorldActionStatus.Success, "调试台词已输出");
                return true;
        }

        result = MakeResult(
            WorldActionStatus.Failure, "未知动作");
        return true;
    }

    public void Cancel()
    {
        // 先使旧回调失效，再停止实际组件
        ++operationVersion;

        if (active?.Choreography != null)
        {
            choreography?.Stop();
            choreography = null;
        }
        else if (active != null &&
                 active.Kind == WorldActionKind.MoveToPOI)
        {
            character?.CancelCurrent();
        }

        lookController?.Cancel();

        if (emotePlaying && animator != null &&
            animator.runtimeAnimatorController != null &&
            animator.HasState(0, LocomotionHash))
        {
            animator.CrossFadeInFixedTime(
                LocomotionHash, 0.15f, 0, 0f);
        }

        emotePlaying = false;
        arrivalNotified = false;
        moveOutcome = null;
        active = null;
    }

    private bool TryResolve(
        string id,
        out WorldPOI poi,
        out string error)
    {
        poi = null;

        if (registry == null)
        {
            error = "POIRegistry 未绑定";
            return false;
        }

        return registry.TryGet(id, out poi, out error);
    }

    private WorldActionResult MakeResult(
        WorldActionStatus status,
        string detail)
    {
        return new WorldActionResult(
            active.RequestId, status, detail);
    }

    private void OnDisable()
    {
        Cancel();
    }
}
