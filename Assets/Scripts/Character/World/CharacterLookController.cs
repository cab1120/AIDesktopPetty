
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CharacterNavigator))]
public sealed class CharacterLookController : MonoBehaviour
{
    private enum TurnMode
    {
        None,
        Approach,
        Look
    }

    [Header("转向速度（度/秒）")]
    [SerializeField] private float movingTurnSpeed = 220f;
    [SerializeField] private float stationaryTurnSpeed = 180f;

    [Header("行走方向约束")]
    [SerializeField] private float pauseTurnAngle = 50f;
    [SerializeField] private float resumeTurnAngle = 15f;

    [Header("终点朝向混合")]
    [SerializeField] private float finalBlendDistance = 0.25f;
    [SerializeField] private float maxBlendAngle = 25f;

    [Header("到达判定")]
    [SerializeField] private float angleTolerance = 1.5f;

    private NavMeshAgent agent;
    private CharacterNavigator navigator;

    private TurnMode mode = TurnMode.None;

    private bool activated;
    private bool originalUpdateRotation;

    // 本次动作要求的最终世界 Y 轴角度
    private float targetYaw;

    // 必须由导航完成回调明确通知
    private bool positionArrived;

    // 防止在临界角度附近反复暂停/恢复
    private bool holdingForTurn;
    
    /// <summary>
    /// 当前是否需要播放原地转身动画。
    /// </summary>
    public bool IsTurningInPlace
    {
        get
        {
            if (!activated)
                return false;

            bool turningState =
                holdingForTurn ||
                mode == TurnMode.Look ||
                (mode == TurnMode.Approach && positionArrived);

            return turningState &&
                   Mathf.Abs(TurnDirection) > 0.01f;
        }
    }

    /// <summary>
    /// 本帧实际转向方向：
    /// -1 左转，0 不转，+1 右转。
    /// </summary>
    public float TurnDirection { get; private set; }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        navigator = GetComponent<CharacterNavigator>();
    }

    // =====================================================
    // 生命周期
    // =====================================================

    public bool TryActivate(out string error)
    {
        if (activated)
        {
            error = null;
            return true;
        }

        if (navigator == null || !navigator.IsReady ||
            agent == null || !agent.isOnNavMesh)
        {
            error = "导航系统尚未准备好";
            return false;
        }

        originalUpdateRotation = agent.updateRotation;

        // Actor 的 Y 轴旋转统一交给 LookController。
        agent.updateRotation = false;

        activated = true;
        mode = TurnMode.None;
        positionArrived = false;
        holdingForTurn = false;

        error = null;
        return true;
    }

    public void Deactivate()
    {
        Cancel();

        if (activated && agent != null)
            agent.updateRotation = originalUpdateRotation;

        activated = false;
    }

    private void OnDisable()
    {
        Deactivate();
    }

    // =====================================================
    // 开始移动并指定最终朝向
    // 注意：应在 Navigator 启动移动后调用。
    // =====================================================

    public bool BeginApproach(
        Transform lookTarget,
        out string error)
    {
        if (!activated || lookTarget == null)
        {
            error = "LookController 未激活或目标无效";
            return false;
        }

        if (!navigator.HasActiveMove)
        {
            error = "当前没有有效的移动请求";
            return false;
        }

        targetYaw = lookTarget.eulerAngles.y;

        mode = TurnMode.Approach;
        positionArrived = false;

        // 从开始就暂停一帧，等待路径方向可用。
        holdingForTurn = true;
        navigator.SetTurningHold(true);

        error = null;
        return true;
    }

    // =====================================================
    // 单独 LookAt
    // =====================================================

    public bool BeginLook(
        Transform lookTarget,
        out string error)
    {
        if (!activated || lookTarget == null)
        {
            error = "LookController 未激活或目标无效";
            return false;
        }

        if (navigator.HasActiveMove)
        {
            error = "角色正在执行移动，不能独立转向";
            return false;
        }

        Cancel();

        targetYaw = lookTarget.eulerAngles.y;
        mode = TurnMode.Look;

        error = null;
        return true;
    }

    // =====================================================
    // 导航完成后由 Executor 明确通知
    // =====================================================

    public bool NotifyPositionArrived(out string error)
    {
        if (!activated || mode != TurnMode.Approach)
        {
            error = "当前不存在有效的 Approach 动作";
            return false;
        }

        positionArrived = true;
        holdingForTurn = false;

        navigator.SetTurningHold(false);

        error = null;
        return true;
    }

    // =====================================================
    // 每帧执行转向
    // =====================================================

    private void LateUpdate()
    {
        TurnDirection = 0f;
        
        if (!activated || agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh)
            return;

        // 单独转向，或者移动已完成后的最终朝向修正。
        if (mode == TurnMode.Look ||
            (mode == TurnMode.Approach && positionArrived))
        {
            TurnTo(targetYaw, stationaryTurnSpeed);
            return;
        }

        // 正在 MoveToPOI。
        if (mode == TurnMode.Approach)
        {
            // 可能已经收到 Navigator 成功回调，
            // 但 Executor 尚未通知位置到达。
            // 此时不能擅自朝向最终角度。
            if (!navigator.HasActiveMove)
                return;

            if (!TryGetTravelYaw(out float travelYaw))
            {
                // 路径尚未准备好：停止平移，
                // 不提前朝向最终目标。
                navigator.SetTurningHold(true);
                return;
            }

            FollowTravelDirection(travelYaw);
            return;
        }

        // 没有最终朝向任务时，
        // 独立移动仍然要面向行走方向。
        if (mode == TurnMode.None &&
            navigator.HasActiveMove &&
            TryGetTravelYaw(out float normalTravelYaw))
        {
            FollowTravelDirection(normalTravelYaw);
        }
    }

    // =====================================================
    // 获取当前路径的行走方向
    // =====================================================

    private bool TryGetTravelYaw(out float yaw)
    {
        yaw = 0f;

        if (agent.pathPending ||
            !agent.hasPath ||
            agent.pathStatus != NavMeshPathStatus.PathComplete)
            return false;

        // 指向当前路径的下一个拐角，而不是 POI 的中心。
        Vector3 direction =
            agent.steeringTarget - transform.position;

        direction.y = 0f;

        // 非常接近拐角时，退而采用终点方向。
        if (direction.sqrMagnitude < 0.0025f)
        {
            direction = agent.destination - transform.position;
            direction.y = 0f;
        }

        if (direction.sqrMagnitude < 0.0001f)
            return false;

        yaw = Mathf.Atan2(
            direction.x,
            direction.z) * Mathf.Rad2Deg;

        return true;
    }

    // =====================================================
    // 路径方向优先 + 大角度暂停
    // =====================================================

    private void FollowTravelDirection(float travelYaw)
    {
        float currentYaw = transform.eulerAngles.y;

        float facingError = Mathf.Abs(
            Mathf.DeltaAngle(currentYaw, travelYaw));

        // 使用两个不同角度阈值，避免抖动。
        if (holdingForTurn)
        {
            if (facingError <= resumeTurnAngle)
                holdingForTurn = false;
        }
        else if (facingError >= pauseTurnAngle)
        {
            holdingForTurn = true;
        }

        navigator.SetTurningHold(holdingForTurn);

        float desiredYaw = travelYaw;

        // 仅在最后一小段、最终朝向与行走方向
        // 本身就接近的情况下融合目标角度。
        if (mode == TurnMode.Approach &&
            !holdingForTurn)
        {
            float difference = Mathf.Abs(
                Mathf.DeltaAngle(travelYaw, targetYaw));

            float remaining = agent.remainingDistance;

            if (difference <= maxBlendAngle &&
                !float.IsInfinity(remaining) &&
                !float.IsNaN(remaining))
            {
                float distanceToStop = Mathf.Max(
                    0f,
                    remaining - agent.stoppingDistance);

                float ratio = Mathf.Clamp01(
                    1f - distanceToStop /
                    Mathf.Max(0.01f, finalBlendDistance));

                float weight = Mathf.SmoothStep(
                    0f, 1f, ratio);

                desiredYaw = Mathf.LerpAngle(
                    travelYaw,
                    targetYaw,
                    weight);
            }
        }

        float speed = holdingForTurn
            ? stationaryTurnSpeed
            : movingTurnSpeed;

        TurnTo(desiredYaw, speed);
    }

    // =====================================================
    // Y 轴最短角度旋转
    // =====================================================


    private void TurnTo(float desiredYaw, float speed)
    {
        float currentYaw = transform.eulerAngles.y;

        float nextYaw = Mathf.MoveTowardsAngle(
            currentYaw,
            desiredYaw,
            speed * Time.deltaTime);

        // DeltaAngle 会处理 0/360 度边界
        float rotatedAngle = Mathf.DeltaAngle(
            currentYaw, nextYaw);

        TurnDirection =
            Mathf.Abs(rotatedAngle) > 0.01f
                ? Mathf.Sign(rotatedAngle)
                : 0f;

        // 仍由 LookController 控制 Actor 朝向
        transform.rotation = Quaternion.Euler(
            0f, nextYaw, 0f);
    }


    // =====================================================
    // 完成条件
    // =====================================================

    public bool TryFinishApproach(
        out bool finished,
        out string error)
    {
        finished = false;

        if (!positionArrived)
        {
            error = "导航位置尚未到达";
            return false;
        }

        return TryFinish(
            TurnMode.Approach,
            out finished,
            out error);
    }

    public bool TryStep(
        out bool finished,
        out string error)
    {
        return TryFinish(
            TurnMode.Look,
            out finished,
            out error);
    }

    private bool TryFinish(
        TurnMode expected,
        out bool finished,
        out string error)
    {
        finished = false;

        if (!activated || mode != expected)
        {
            error = "当前转向操作已失效";
            return false;
        }

        float difference = Mathf.Abs(
            Mathf.DeltaAngle(
                transform.eulerAngles.y,
                targetYaw));

        if (difference <= angleTolerance)
        {
            transform.rotation =
                Quaternion.Euler(0f, targetYaw, 0f);

            mode = TurnMode.None;
            positionArrived = false;
            holdingForTurn = false;

            finished = true;
        }

        error = null;
        return true;
    }

    // =====================================================
    // 取消
    // =====================================================

    public void Cancel()
    {
        TurnDirection = 0f;
        
        // 释放转身暂停，避免下一次移动卡住。
        navigator?.SetTurningHold(false);

        mode = TurnMode.None;
        positionArrived = false;
        holdingForTurn = false;
    }
}
