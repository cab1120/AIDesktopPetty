
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public sealed class WorldNavMoveDebug : MonoBehaviour
{
    [Header("测试目标")]
    [SerializeField] private Transform redVendingPoint;
    [SerializeField] private Transform whiteVendingPoint;

    [Header("移动配置")]
    [SerializeField] private float timeoutSeconds = 10f;
    [SerializeField] private float targetSampleRadius = 0.5f;

    [Header("可选动画")]
    [SerializeField] private Animator animator;

    private NavMeshAgent agent;
    private Coroutine moveRoutine;

    private static readonly int SpeedId =
        Animator.StringToHash("Speed");

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }
    
    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();

        Debug.Log(
            $"[NavDebug] Actor Position: {transform.position}, " +
            $"Agent Enabled: {agent.isActiveAndEnabled}, " +
            $"IsOnNavMesh: {agent.isOnNavMesh}, " +
            $"AgentTypeID: {agent.agentTypeID}");

        NavMeshQueryFilter filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };

        bool found = NavMesh.SamplePosition(
            transform.position,
            out NavMeshHit hit,
            2f,
            filter);

        if (found)
        {
            Debug.Log(
                $"[NavDebug] 找到附近 NavMesh: {hit.position}, " +
                $"距离: {Vector3.Distance(transform.position, hit.position):F3}");
        }
        else
        {
            Debug.LogWarning(
                "[NavDebug] 角色 2 单位范围内没有找到匹配的 NavMesh");
        }
    }


    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
            StartMove(redVendingPoint);

        if (Input.GetKeyDown(KeyCode.Alpha2))
            StartMove(whiteVendingPoint);

        if (Input.GetKeyDown(KeyCode.Alpha4))
            CancelMove();

        UpdateAnimation();
    }

    private void StartMove(Transform target)
    {
        if (target == null)
        {
            Debug.LogWarning("目标未配置");
            return;
        }

        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            Debug.LogWarning("角色没有处于有效 NavMesh 上");
            return;
        }

        // 调试阶段新命令替换旧命令
        CancelMove();

        // 将目标投影到附近的 NavMesh
        if (!NavMesh.SamplePosition(
                target.position,
                out NavMeshHit hit,
                targetSampleRadius,
                agent.areaMask))
        {
            Debug.LogWarning("目标附近没有可行走区域");
            return;
        }

        agent.isStopped = false;
        agent.ResetPath();

        if (!agent.SetDestination(hit.position))
        {
            Debug.LogWarning("设置寻路目标失败");
            return;
        }

        moveRoutine = StartCoroutine(MoveRoutine());
    }

    private IEnumerator MoveRoutine()
    {
        float deadline =
            Time.realtimeSinceStartup + timeoutSeconds;

        // 给寻路系统至少一帧开始计算
        yield return null;

        while (true)
        {
            if (!agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                Debug.LogWarning("移动被中断：Agent 无效");
                moveRoutine = null;
                yield break;
            }

            if (Time.realtimeSinceStartup >= deadline)
            {
                Debug.LogWarning("移动超时");
                agent.ResetPath();
                moveRoutine = null;
                yield break;
            }

            if (!agent.pathPending)
            {
                if (agent.pathStatus != NavMeshPathStatus.PathComplete)
                {
                    Debug.LogWarning(
                        $"无法到达：{agent.pathStatus}");

                    agent.ResetPath();
                    moveRoutine = null;
                    yield break;
                }

                bool arrived =
                    !float.IsInfinity(agent.remainingDistance) &&
                    agent.remainingDistance <=
                        agent.stoppingDistance + 0.05f &&
                    (!agent.hasPath ||
                     agent.velocity.sqrMagnitude < 0.01f);

                if (arrived)
                {
                    Debug.Log("成功到达目标");
                    agent.ResetPath();
                    moveRoutine = null;
                    yield break;
                }
            }

            yield return null;
        }
    }

    private void UpdateAnimation()
    {
        if (animator == null ||
            animator.runtimeAnimatorController == null)
            return;

        float speed = 0f;

        if (agent.isActiveAndEnabled &&
            agent.isOnNavMesh &&
            agent.speed > 0.001f)
        {
            speed = Mathf.Clamp01(
                agent.velocity.magnitude / agent.speed);
        }

        animator.SetFloat(
            SpeedId,
            speed,
            0.15f,
            Time.deltaTime);
    }

    private void CancelMove()
    {
        if (moveRoutine != null)
        {
            StopCoroutine(moveRoutine);
            moveRoutine = null;
        }

        if (agent != null &&
            agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
    }

    private void OnDisable()
    {
        CancelMove();

        if (animator != null &&
            animator.runtimeAnimatorController != null)
        {
            animator.SetFloat(SpeedId, 0f);
        }
    }
}
