
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class WorldActionQueue : MonoBehaviour
{
    [SerializeField] private WorldActionExecutor executor;
    [SerializeField, Min(1)] private int maxPending = 4;

    private readonly Queue<WorldActionRequest> pending =
        new Queue<WorldActionRequest>();

    private readonly HashSet<string> usedRequestIds =
        new HashSet<string>(StringComparer.Ordinal);

    private WorldActionRequest current;
    private Func<bool> contextValidator;

    private bool accepting;
    private float deadline;

    public bool IsAccepting => accepting;
    public int PendingCount => pending.Count;
    public bool IsBusy =>
        current != null || pending.Count > 0;

    public event Action<WorldActionRequest, WorldActionResult>
        ActionFinished;

    public void Activate(Func<bool> isContextValid)
    {
        Deactivate();

        if (isContextValid == null)
            throw new ArgumentNullException(nameof(isContextValid));

        contextValidator = isContextValid;
        accepting = true;
    }

    public bool TryEnqueue(
        WorldActionRequest request,
        out string error)
    {
        if (!accepting || !IsContextValid())
        {
            error = "当前世界不接受动作";
            return false;
        }

        if (executor == null)
        {
            error = "缺少 ActionExecutor";
            return false;
        }

        if (!Validate(request, out error))
            return false;

        if (usedRequestIds.Contains(request.RequestId))
        {
            error = "重复 RequestId";
            return false;
        }

        if (pending.Count >= maxPending)
        {
            error = "动作等待队列已满";
            return false;
        }

        // 避免同一目标的连续重复移动
        if (request.Kind == WorldActionKind.MoveToPOI)
        {
            if (IsSameMove(current, request))
            {
                error = "相同移动正在执行";
                return false;
            }

            foreach (var waiting in pending)
            {
                if (IsSameMove(waiting, request))
                {
                    error = "相同移动已在排队";
                    return false;
                }
            }
        }

        usedRequestIds.Add(request.RequestId);
        pending.Enqueue(request);

        error = null;
        return true;
    }

    private void Update()
    {
        if (!accepting)
            return;

        if (!IsContextValid())
        {
            Deactivate();
            return;
        }

        if (current == null)
        {
            StartNext();
            return;
        }

        if (Time.realtimeSinceStartup >= deadline)
        {
            FinishCurrent(new WorldActionResult(
                current.RequestId,
                WorldActionStatus.Failure,
                "动作执行超时"));

            return;
        }

        try
        {
            if (executor.Tick(out WorldActionResult result))
                FinishCurrent(result);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            FinishCurrent(new WorldActionResult(
                current.RequestId,
                WorldActionStatus.Failure,
                "执行器异常"));
        }
    }

    private void StartNext()
    {
        if (pending.Count == 0)
            return;

        current = pending.Dequeue();

        deadline = Time.realtimeSinceStartup
                   + current.TimeoutSeconds;

        try
        {
            if (!executor.Begin(current, out string error))
            {
                FinishCurrent(new WorldActionResult(
                    current.RequestId,
                    WorldActionStatus.Failure,
                    error));
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            FinishCurrent(new WorldActionResult(
                current.RequestId,
                WorldActionStatus.Failure,
                "启动动作异常"));
        }
    }

    private void FinishCurrent(WorldActionResult result)
    {
        var request = current;
        current = null;

        try
        {
            executor?.Cancel();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }

        if (request != null)
            Publish(request, result);
    }

    public void CancelCurrent()
    {
        if (current == null)
            return;

        FinishCurrent(new WorldActionResult(
            current.RequestId,
            WorldActionStatus.Cancelled,
            "手动取消"));
    }

    internal void CancelRequest(WorldActionRequest request)
    {
        if (ReferenceEquals(current, request))
        {
            CancelCurrent();
            return;
        }

        bool removed = false;
        int count = pending.Count;
        for (int i = 0; i < count; i++)
        {
            WorldActionRequest next = pending.Dequeue();
            if (ReferenceEquals(next, request))
                removed = true;
            else
                pending.Enqueue(next);
        }

        if (removed)
        {
            Publish(request, new WorldActionResult(
                request.RequestId, WorldActionStatus.Cancelled, "等待中的动作已取消"));
        }
    }

    public void CancelAll()
    {
        CancelCurrent();

        while (pending.Count > 0)
        {
            var request = pending.Dequeue();

            Publish(request, new WorldActionResult(
                request.RequestId,
                WorldActionStatus.Cancelled,
                "等待中的动作已取消"));
        }
    }

    public void Deactivate()
    {
        // 先禁止新请求，避免终态回调重入时重新入队
        accepting = false;

        CancelAll();

        contextValidator = null;
        usedRequestIds.Clear();
    }

    private bool IsContextValid()
    {
        if (contextValidator == null)
            return false;

        try
        {
            return contextValidator();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            return false;
        }
    }

    private static bool IsSameMove(
        WorldActionRequest a,
        WorldActionRequest b)
    {
        return a != null && b != null &&
               a.Kind == WorldActionKind.MoveToPOI &&
               b.Kind == WorldActionKind.MoveToPOI &&
               string.Equals(
                   a.POIId, b.POIId,
                   StringComparison.OrdinalIgnoreCase);
    }

    private static bool Validate(
        WorldActionRequest request,
        out string error)
    {
        error = null;

        if (request == null ||
            string.IsNullOrWhiteSpace(request.RequestId))
        {
            error = "无效的请求";
            return false;
        }

        if (float.IsNaN(request.TimeoutSeconds) ||
            float.IsInfinity(request.TimeoutSeconds) ||
            request.TimeoutSeconds <= 0f ||
            request.TimeoutSeconds > 60f)
        {
            error = "Timeout 必须在 0 到 60 秒之间";
            return false;
        }

        switch (request.Kind)
        {
            case WorldActionKind.MoveToPOI:
            case WorldActionKind.LookAt:
                if (string.IsNullOrWhiteSpace(request.POIId))
                    error = "缺少 POIId";
                break;

            case WorldActionKind.Speak:
                if (string.IsNullOrWhiteSpace(request.Parameter) ||
                    request.Parameter.Length > 200)
                    error = "台词不能为空，且不超过 200 字符";
                break;

            case WorldActionKind.PlayEmote:
                if (request.Choreography != null)
                    break;

                if (request.Parameter != "Wave" &&
                    request.Parameter != "Nod" &&
                    request.Parameter != "Interact")
                    error = "未允许的表情动作";
                else if (request.DurationSeconds <= 0f ||
                         request.DurationSeconds > 10f)
                    error = "动作时长无效";
                break;

            case WorldActionKind.Wait:
                if (float.IsNaN(request.DurationSeconds) ||
                    float.IsInfinity(request.DurationSeconds) ||
                    request.DurationSeconds < 0f ||
                    request.DurationSeconds > 10f)
                    error = "等待时长无效";
                break;

            default:
                error = "未知动作类型";
                break;
        }

        return error == null;
    }

    private void Publish(
        WorldActionRequest request,
        WorldActionResult result)
    {
        var handlers = ActionFinished;
        if (handlers == null)
            return;

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<WorldActionRequest, WorldActionResult>)
                    handler)(request, result);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    private void OnDisable()
    {
        Deactivate();
    }
}
