
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public sealed class CharacterNavigator : MonoBehaviour
{
    [Header("NavMesh 绑定")]
    [SerializeField] private float initialSnapDistance = 1.2f;
    [SerializeField] private float maxVerticalCorrection = 1.0f;
    [SerializeField] private float targetSampleDistance = 0.4f;

    [Header("移动")]
    [SerializeField] private float arrivalTolerance = 0.08f;
    [SerializeField] private float stoppingVelocity = 0.1f;
    
    [Header("短距离行走优化")]
    [SerializeField] private bool adaptiveShortMove = true;

    [SerializeField, Min(0.1f)]
    private float shortPathThreshold = 1.5f;

    [SerializeField, Min(0.1f)]
    private float preferredShortMoveSeconds = 1.2f;

    [SerializeField, Min(0.1f)]
    private float minimumShortMoveSpeed = 0.45f;

    private float normalMoveSpeed;
    private float moveStartedAt;
    
    
    /// <summary>
    /// 是否仍有一条尚未完成的移动请求。
    /// 注意：即使 NavMeshAgent 暂停行走，也算正在执行移动。
    /// </summary>
    public bool HasActiveMove => currentCallback != null;

    /// <summary>
    /// 为原地转向临时暂停或恢复导航位移。
    /// 不清除 NavMesh 路径，也不取消移动请求。
    /// </summary>
    public void SetTurningHold(bool hold)
    {
        if (!IsReady || !HasActiveMove)
            return;

        agent.isStopped = hold;
    }


    private NavMeshAgent agent;
    private Coroutine runningRoutine;
    private Action<CharacterMoveStatus> currentCallback;
    private bool ready;

    public bool IsReady =>
        ready && agent != null &&
        agent.isActiveAndEnabled &&
        agent.isOnNavMesh;

    public float NormalizedSpeed
    {
        get
        {
            if (!IsReady ||
                agent.isStopped ||
                normalMoveSpeed <= 0.001f)
            {
                return 0f;
            }

            return Mathf.Clamp01(
                agent.velocity.magnitude / normalMoveSpeed);
        }
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        normalMoveSpeed = agent.speed;
    }

    // 只在场景 NavMesh 已经可用时调用
    public bool TryInitialize(out string error, Transform startPoint = null)
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (IsReady)
        {
            error = null;
            return true;
        }

        // 必须先定位，再启用 Agent
        if (agent.enabled)
            agent.enabled = false;

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };

        Vector3 oldPosition = transform.position;
        Vector3 samplePosition = startPoint != null ? startPoint.position : oldPosition;

        if (!NavMesh.SamplePosition(
                samplePosition, out NavMeshHit hit,
                initialSnapDistance, filter))
        {
            error = "角色附近没有匹配 Agent Type 的 NavMesh";
            return false;
        }

        float verticalDifference =
            Mathf.Abs(hit.position.y - oldPosition.y);

        if (verticalDifference > maxVerticalCorrection)
        {
            error = $"导航高度差过大：{verticalDifference:F3}";
            return false;
        }

        Debug.Log(
            $"[Navigator] 初始位置 {oldPosition}, " +
            $"NavMesh {hit.position}");

        transform.position = hit.position;

        agent.updatePosition = true;
        agent.updateRotation = true;
        agent.enabled = true;

        if (!agent.isOnNavMesh)
        {
            agent.enabled = false;
            error = "Agent 启用后仍未绑定 NavMesh";
            return false;
        }

        agent.isStopped = true;
        agent.ResetPath();

        ready = true;
        error = null;
        return true;
    }

    public void MoveTo(
        Transform target,
        float timeoutSeconds,
        Action<CharacterMoveStatus> completed)
    {
        // 第一版只允许一个移动操作
        Cancel();

        if (!IsReady || target == null)
        {
            InvokeSafely(completed, CharacterMoveStatus.Unreachable);
            return;
        }

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };

        if (!NavMesh.SamplePosition(
                target.position, out NavMeshHit hit,
                targetSampleDistance, filter))
        {
            InvokeSafely(completed, CharacterMoveStatus.Unreachable);
            return;
        }

        // 预先计算路径，不直接盲目 SetDestination
        var path = new NavMeshPath();

        if (!agent.CalculatePath(hit.position, path) ||
            path.status != NavMeshPathStatus.PathComplete)
        {
            InvokeSafely(completed, CharacterMoveStatus.Unreachable);
            return;
        }
        
        float pathLength = CalculatePathLength(path);

        // 扣除 Agent 的停止范围，估算实际移动距离
        float travelDistance = Mathf.Max(
            0f,
            pathLength - agent.stoppingDistance);

        float selectedSpeed = normalMoveSpeed;

        if (adaptiveShortMove &&
            travelDistance < shortPathThreshold)
        {
            float expectedSpeed =
                travelDistance / preferredShortMoveSeconds;

            float minSpeed = Mathf.Min(
                minimumShortMoveSpeed,
                normalMoveSpeed);

            selectedSpeed = Mathf.Clamp(
                expectedSpeed,
                minSpeed,
                normalMoveSpeed);
        }

        agent.speed = selectedSpeed;

        Debug.Log(
            $"[Navigator] Path={pathLength:F2}, " +
            $"Travel={travelDistance:F2}, " +
            $"Speed={selectedSpeed:F2}");

        agent.isStopped = false;

        if (!agent.SetPath(path))
        {
            agent.isStopped = true;
            InvokeSafely(completed, CharacterMoveStatus.Unreachable);
            return;
        }

        currentCallback = completed;

        runningRoutine = StartCoroutine(
            MonitorMovement(
                target,
                Mathf.Max(0.1f, timeoutSeconds)));
    }

    private IEnumerator MonitorMovement(
        Transform target,
        float timeoutSeconds)
    {
        float deadline =
            Time.realtimeSinceStartup + timeoutSeconds;

        yield return null;

        while (true)
        {
            if (!IsReady || target == null)
            {
                Complete(CharacterMoveStatus.Cancelled);
                yield break;
            }

            if (Time.realtimeSinceStartup >= deadline)
            {
                Complete(CharacterMoveStatus.Timeout);
                yield break;
            }

            if (!agent.pathPending)
            {
                if (agent.pathStatus !=
                    NavMeshPathStatus.PathComplete)
                {
                    Complete(CharacterMoveStatus.Unreachable);
                    yield break;
                }

                bool arrived =
                    !float.IsInfinity(agent.remainingDistance) &&
                    agent.remainingDistance <=
                    agent.stoppingDistance + arrivalTolerance &&
                    agent.velocity.magnitude <= stoppingVelocity;

                if (arrived)
                {
                    Complete(CharacterMoveStatus.Success);
                    yield break;
                }
            }

            yield return null;
        }
    }

    private void Complete(CharacterMoveStatus status)
    {
        var callback = currentCallback;

        currentCallback = null;
        runningRoutine = null;

        StopAgent();
        InvokeSafely(callback, status);
    }

    public void Cancel()
    {
        if (runningRoutine != null)
        {
            StopCoroutine(runningRoutine);
            runningRoutine = null;
        }

        var callback = currentCallback;
        currentCallback = null;

        StopAgent();

        if (callback != null)
            InvokeSafely(callback, CharacterMoveStatus.Cancelled);
    }

    public void Deactivate()
    {
        Cancel();
        ready = false;

        if (agent != null && agent.enabled)
            agent.enabled = false;
    }

    private void StopAgent()
    {
        if (agent == null)
            return;

        if (agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        // 恢复正常最大速度，不影响下一次移动
        agent.speed = normalMoveSpeed;
    }

    private static void InvokeSafely(
        Action<CharacterMoveStatus> callback,
        CharacterMoveStatus status)
    {
        if (callback == null)
            return;

        try
        {
            callback(status);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }
    
    private static float CalculatePathLength(NavMeshPath path)
    {
        if (path == null || path.corners.Length < 2)
            return 0f;

        Vector3[] corners = path.corners;
        float length = 0f;

        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(
                corners[i - 1],
                corners[i]);
        }

        return length;
    }

    private void OnDisable()
    {
        Deactivate();
    }
}
