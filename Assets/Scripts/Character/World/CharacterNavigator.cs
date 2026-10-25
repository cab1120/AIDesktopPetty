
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
            if (!IsReady || agent.isStopped || agent.speed <= 0.001f)
                return 0f;

            return Mathf.Clamp01(
                agent.velocity.magnitude / agent.speed);
        }
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    // 只在场景 NavMesh 已经可用时调用
    public bool TryInitialize(out string error)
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

        if (!NavMesh.SamplePosition(
                oldPosition, out NavMeshHit hit,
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
        if (agent != null &&
            agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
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

    private void OnDisable()
    {
        Deactivate();
    }
}
