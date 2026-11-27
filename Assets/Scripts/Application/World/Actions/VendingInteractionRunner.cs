using System;
using AIDesktopPetty.Application.World;
using UnityEngine;

public sealed class VendingInteractionRunner : MonoBehaviour
{
    [SerializeField] private WorldActionQueue queue;
    [SerializeField] private WorldPOIRegistry registry;
    [SerializeField] private string homePoiId = "sakuramachi.home";

    private const string Red = "sakuramachi.vending.red";
    private const string White = "sakuramachi.vending.white";
    private const int MaxCommands = 8;

    private WorldExperienceContext context;
    private VendingLuaFlow flow;
    private WorldActionRequest pending;
    private VendingFeedback feedback;
    private string targetId;

    private int commandCount;
    private float deadline;
    private bool arrived;
    private bool interacted;
    private bool feedbackPlayed;
    private bool stayed;
    private bool returnedHome;
    private bool closing;

    public bool IsRunning => flow != null;

    public void Bind(WorldExperienceContext newContext)
    {
        Cancel();
        context = newContext;
    }

    public void Unbind()
    {
        Cancel();
        context = null;
    }

    public bool TryStart(string vendingPoiId, out string error)
    {
        if (closing || IsRunning || !CanAdvance() || queue.IsBusy)
        {
            error = "饮料机交互当前不可用，或动作队列正忙";
            return false;
        }

        VendingContentConfig config = context.Lua.Config;
        if (config == null || homePoiId != config.homePoiId)
        {
            error = "场景 Home POI 与当前内容包配置不一致";
            return false;
        }
        
        string selected = vendingPoiId?.Trim();
        
        if (string.Equals(selected, Red, StringComparison.OrdinalIgnoreCase))
            selected = Red;
        else if (string.Equals(selected, White, StringComparison.OrdinalIgnoreCase))
            selected = White;
        else
        {
            error = "未知饮料机 POI";
            return false;
        }

        if (string.Equals(selected, homePoiId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            error = "Home 和饮料机必须是不同的 POI";
            return false;
        }

        if (!registry.TryGet(selected, out WorldPOI poi, out error) ||
            !registry.TryGet(homePoiId, out _, out error))
            return false;

        VendingFeedback selectedFeedback = poi.GetComponent<VendingFeedback>();
        if (selectedFeedback == null || !selectedFeedback.isActiveAndEnabled)
        {
            error = "饮料机反馈组件不可用";
            return false;
        }

        try
        {
            flow = context.Lua.OpenVendingFlow();
            feedback = selectedFeedback;
            targetId = selected;
            commandCount = 0;
            deadline = Time.realtimeSinceStartup + 60f;
            arrived = interacted = feedbackPlayed = stayed = returnedHome = false;

            queue.ActionFinished += OnActionFinished;
            ApplyCommands(flow.Start(targetId, homePoiId, config));

            if (!IsRunning || pending == null)
            {
                error = "Lua 没有成功提交首条动作";
                End(WorldActionStatus.Failure, error, abort: true);
                return false;
            }

            error = null;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            Fail(exception);
            return false;
        }
    }

    private bool CanAdvance()
    {
        return isActiveAndEnabled &&
               context != null && context.IsCurrent &&
               queue != null && queue.isActiveAndEnabled && queue.IsAccepting &&
               registry != null && registry.isActiveAndEnabled;
    }

    private void Update()
    {
        if (!IsRunning)
            return;

        if (!CanAdvance())
            Cancel();
        else if (Time.realtimeSinceStartup >= deadline)
            End(WorldActionStatus.Failure, "交互超时", abort: true);
    }

    private void OnActionFinished(
        WorldActionRequest request, WorldActionResult result)
    {
        if (!IsRunning || pending == null || request == null || result == null ||
            request.RequestId != pending.RequestId ||
            result.RequestId != pending.RequestId)
            return;

        pending = null;

        if (!CanAdvance() || result.Status == WorldActionStatus.Cancelled)
        {
            Cancel();
            return;
        }

        try
        {
            if (result.Status == WorldActionStatus.Success)
            {
                if (request.Kind == WorldActionKind.MoveToPOI)
                {
                    if (request.POIId == targetId)
                        arrived = true;
                    else if (request.POIId == homePoiId)
                        returnedHome = true;
                }
                else if (request.Kind == WorldActionKind.Wait)
                {
                    if (request.Parameter == "interact")
                        interacted = true;
                    else if (request.Parameter == "stay")
                        stayed = true;
                }
            }

            Debug.Log(
                $"[VendingLua] {request.RequestId} -> {result.Status}: {result.Detail}",
                this);
            ApplyCommands(flow.OnResult(result.Status));
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void ApplyCommands(VendingLuaFlow.Command command)
    {
        // 只有同步完成的 Feedback 可以在本次调用里继续推进。
        while (IsRunning)
        {
            if (!CanAdvance())
            {
                Cancel();
                return;
            }

            if (Time.realtimeSinceStartup >= deadline || ++commandCount > MaxCommands)
                throw new InvalidOperationException("超过交互时间或命令数量上限");

            Debug.Log($"[VendingLua] #{commandCount} {command.Kind}", this);

            switch (command.Kind)
            {
                case "MoveToPOI":
                    EnqueueMove(command.PoiId);
                    return;

                case "Wait":
                    EnqueueWait(command.Purpose, command.Seconds);
                    return;

                case "Feedback":
                    PlayFeedback();
                    if (!IsRunning)
                        return;
                    if (!CanAdvance())
                    {
                        Cancel();
                        return;
                    }
                    command = flow.OnResult(WorldActionStatus.Success);
                    break;

                case "Complete":
                    Complete(command.Status);
                    return;

                default:
                    throw new InvalidOperationException("未知 Lua 命令：" + command.Kind);
            }
        }
    }

    private void EnqueueMove(string poiId)
    {
        bool canApproach = poiId == targetId && !arrived;
        bool canReturn = poiId == homePoiId && stayed && !returnedHome;
        if (!canApproach && !canReturn)
            throw new InvalidOperationException("当前不允许前往该 POI");

        if (!registry.TryGet(poiId, out _, out string error))
            throw new InvalidOperationException(error);

        Enqueue(new WorldActionRequest(
            WorldActionKind.MoveToPOI, poiId: poiId, timeoutSeconds: 15f));
    }

    private void EnqueueWait(string purpose, double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) ||
            seconds < 0d || seconds > 10d)
            throw new InvalidOperationException("等待时长超出允许范围");

        bool canInteract = purpose == "interact" && arrived && !interacted && seconds > 0d;
        bool canStay = purpose == "stay" && feedbackPlayed && !stayed;
        if (!canInteract && !canStay)
            throw new InvalidOperationException("当前不允许执行该等待");

        float duration = (float)seconds;
        float timeout = canInteract ? Mathf.Max(2f, duration + 1f) : duration + 1f;

        Enqueue(new WorldActionRequest(
            WorldActionKind.Wait,
            parameter: purpose,
            durationSeconds: duration,
            timeoutSeconds: timeout));
    }

    private void Enqueue(WorldActionRequest request)
    {
        if (pending != null)
            throw new InvalidOperationException("已有待完成的饮料机动作");

        if (!queue.TryEnqueue(request, out string error))
            throw new InvalidOperationException(error);

        pending = request;
    }

    private void PlayFeedback()
    {
        if (!interacted || feedbackPlayed ||
            feedback == null || !feedback.isActiveAndEnabled)
            throw new InvalidOperationException("当前不能播放饮料机反馈");

        feedbackPlayed = true;
        
        LuaRuntimeService runtime = context.Lua;
        feedback.PlaySuccess(
            runtime.FeedbackClip,
            runtime.Config.MessageFor(targetId));
    }

    private void Complete(string status)
    {
        switch (status)
        {
            case "Success" when returnedHome:
                End(WorldActionStatus.Success, "已返回 Home", abort: false);
                return;
            case "Failure":
                End(WorldActionStatus.Failure, "Lua A 结束失败流程", abort: false);
                return;
            case "Cancelled":
                Cancel();
                return;
            default:
                throw new InvalidOperationException("Lua 声明了非法的流程终态");
        }
    }

    public void Cancel()
    {
        End(WorldActionStatus.Cancelled, "交互已取消", abort: true);
    }

    private void Fail(Exception exception)
    {
        Debug.LogException(exception, this);
        End(WorldActionStatus.Failure, exception.Message, abort: true);
    }

    private void End(WorldActionStatus status, string detail, bool abort)
    {
        if (!IsRunning || closing)
            return;

        closing = true;
        VendingLuaFlow oldFlow = flow;
        LuaRuntimeService runtime = context?.Lua;
        bool ownsPendingAction = pending != null;

        // CancelAll 会同步触发 ActionFinished，先关闭推进再取消。
        flow = null;
        pending = null;
        if (queue != null)
            queue.ActionFinished -= OnActionFinished;

        try
        {
            if (abort && ownsPendingAction && queue != null)
                queue.CancelAll();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }
        finally
        {
            try
            {
                if (runtime != null)
                    runtime.CloseVendingFlow(oldFlow, abort);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                targetId = null;
                feedback = null;
                closing = false;
                Debug.Log($"[VendingLua] End: {status} | {detail}", this);
            }
        }
    }

    private void OnDisable()
    {
        Unbind();
    }
}