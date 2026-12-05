using System;
using AIDesktopPetty.Application.World;
using UnityEngine;

public sealed class VendingInteractionRunner : MonoBehaviour
{
    [SerializeField] private WorldActionQueue queue;
    [SerializeField] private WorldPOIRegistry registry;
    [SerializeField] private WorldToastPresenter failureToast;
    [SerializeField] private string homePoiId = "sakuramachi.home";
    [SerializeField] private VendingPresentation redPresentation;
    [SerializeField] private VendingPresentation whitePresentation;

    internal const string RedId = "sakuramachi.vending.red";
    internal const string WhiteId = "sakuramachi.vending.white";
    private const int MaxCommands = 8;

    [Serializable]
    private sealed class VendingPresentation
    {
        [SerializeField] private AnimationClip clip;
        [SerializeField] private int arrivalFrame;
        [SerializeField] private int buttonFrame;
        [SerializeField] private int departureFrame;
        [SerializeField] private int homeFrame;
        [SerializeField] private bool useExactTargetPoint;

        public bool HasClip => clip != null;

        public CharacterActionPlayback.Request Create(string state, WorldPOI home, WorldPOI machine, bool faceReturnPath) =>
            new CharacterActionPlayback.Request(
                state, clip, home, machine, arrivalFrame, departureFrame, homeFrame, buttonFrame,
                faceReturnPath: faceReturnPath, useExactTargetPoint: useExactTargetPoint);
    }

    private WorldExperienceContext context;
    private VendingLuaFlow flow;
    private WorldActionRequest pending;
    private VendingFeedback feedback;
    private string primaryPoiId;
    private string fallbackPoiId;
    private string targetId;
    private int approachAttempts;
    private bool primaryApproachFailed;

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
    private bool injectFirstMoveFailure;
#endif

    private int commandCount;
    private float deadline;
    private bool arrived;
    private bool interacted;
    private bool feedbackPlayed;
    private bool stayed;
    private bool returnedHome;
    private bool closing;
    private PresentationPhase presentationPhase;

    private enum PresentationPhase
    {
        None,
        Approach,
        Interact,
        Stay,
        Return
    }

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

    internal bool TryStart(string vendingPoiId, out string error)
    {
        return TryStartInternal(vendingPoiId, false, out error);
    }

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
    internal bool TryStartWithFirstMoveFailureForTest(string vendingPoiId, out string error)
    {
        return TryStartInternal(vendingPoiId, true, out error);
    }
#endif

    private bool TryStartInternal(string vendingPoiId, bool failFirstMove, out string error)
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
        
        if (string.Equals(selected, RedId, StringComparison.OrdinalIgnoreCase))
            selected = RedId;
        else if (string.Equals(selected, WhiteId, StringComparison.OrdinalIgnoreCase))
            selected = WhiteId;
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

        if (!registry.TryGet(homePoiId, out _, out error))
            return false;

        try
        {
            flow = context.Lua.OpenVendingFlow();
            primaryPoiId = selected;
            fallbackPoiId = selected == config.redPoiId ? config.whitePoiId : config.redPoiId;
            approachAttempts = 0;
            primaryApproachFailed = false;
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
            injectFirstMoveFailure = failFirstMove;
#endif
            commandCount = 0;
            deadline = Time.realtimeSinceStartup + 60f;
            arrived = interacted = feedbackPlayed = stayed = returnedHome = false;

            queue.ActionFinished += OnActionFinished;
            ApplyCommands(flow.Start(primaryPoiId, homePoiId, config, fallbackPoiId));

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
        else if (pending?.Choreography != null)
        {
            try
            {
                AdvancePresentation(pending.Choreography);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }
    }

    private void OnActionFinished(
        WorldActionRequest request, WorldActionResult result)
    {
        if (!IsRunning || pending == null || request == null || result == null ||
            request.RequestId != pending.RequestId ||
            result.RequestId != pending.RequestId)
            return;

        if (!CanAdvance() || result.Status == WorldActionStatus.Cancelled)
        {
            pending = null;
            Cancel();
            return;
        }

        try
        {
            if (request.Choreography != null)
            {
                if (result.Status == WorldActionStatus.Success)
                {
                    AdvancePresentation(request.Choreography);
                    if (!IsRunning)
                        return;

                    if (presentationPhase != PresentationPhase.Return)
                        throw new InvalidOperationException("取饮料动画结束前未收到 Lua 返回 Home 指令");

                    returnedHome = true;
                }

                presentationPhase = PresentationPhase.None;
            }

            pending = null;

            // Only the matching first approach can authorize the alternate POI.
            if (result.Status == WorldActionStatus.Failure &&
                request.Kind == WorldActionKind.MoveToPOI &&
                approachAttempts == 1 && request.POIId == primaryPoiId && !arrived)
            {
                primaryApproachFailed = true;
            }

            if (result.Status == WorldActionStatus.Success)
            {
                if (request.Kind == WorldActionKind.MoveToPOI && request.Choreography == null)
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

    private void AdvancePresentation(CharacterActionPlayback.Request animation)
    {
        // Lua still advances one logical step at a time while the queue owns the whole clip.
        while (IsRunning)
        {
            switch (presentationPhase)
            {
                case PresentationPhase.Approach when animation.Elapsed >= animation.Arrival:
                    arrived = true;
                    break;
                case PresentationPhase.Interact when animation.Elapsed >= animation.Feedback:
                    interacted = true;
                    break;
                case PresentationPhase.Stay when animation.Elapsed >= animation.Departure:
                    stayed = true;
                    break;
                default:
                    return;
            }

            presentationPhase = PresentationPhase.None;
            ApplyCommands(flow.OnResult(WorldActionStatus.Success));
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
        bool goingHome = poiId == homePoiId;
        bool firstApproach = approachAttempts == 0 && poiId == primaryPoiId;
        bool fallbackApproach = approachAttempts == 1 &&
            primaryApproachFailed && poiId == fallbackPoiId;
        bool allowed = goingHome
            ? stayed && !returnedHome
            : !arrived && (firstApproach || fallbackApproach);

        if (!allowed)
            throw new InvalidOperationException("当前阶段不允许前往该 POI");

        if (!registry.TryGet(poiId, out WorldPOI poi, out string error))
            throw new InvalidOperationException(error);

        if (goingHome)
        {
            if (pending?.Choreography != null)
            {
                presentationPhase = PresentationPhase.Return;
                return;
            }

            Enqueue(new WorldActionRequest(
                WorldActionKind.MoveToPOI, poiId: poiId, timeoutSeconds: 15f));
            return;
        }

        VendingFeedback nextFeedback = poi.GetComponent<VendingFeedback>();
        if (nextFeedback == null || !nextFeedback.isActiveAndEnabled)
            throw new InvalidOperationException("饮料机反馈组件不可用：" + poiId);

        string parameter = null;
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        if (firstApproach && injectFirstMoveFailure)
            parameter = WorldActionExecutor.VendingFirstMoveFailureForTest;
#endif
        bool red = poiId == RedId;
        VendingPresentation presentation = red ? redPresentation : whitePresentation;
        CharacterActionPlayback.Request choreography = null;
        if (presentation != null && presentation.HasClip)
        {
            if (!registry.TryGet(homePoiId, out WorldPOI home, out error))
                throw new InvalidOperationException(error);

            choreography = presentation.Create(red ? "BuyDrinkRed" : "BuyDrink", home, poi, faceReturnPath: red);
        }

        var request = new WorldActionRequest(WorldActionKind.MoveToPOI,
            poiId: poiId, parameter: parameter, timeoutSeconds: choreography?.TimeoutSeconds ?? 15f)
        {
            Choreography = choreography
        };
        Enqueue(request);
        if (choreography != null)
            presentationPhase = PresentationPhase.Approach;

        targetId = poiId;
        feedback = nextFeedback;
        approachAttempts++;
        Debug.Log($"[VendingLua] Approach #{approachAttempts}: {targetId}", this);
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

        if (pending?.Choreography != null)
        {
            presentationPhase = canInteract ? PresentationPhase.Interact : PresentationPhase.Stay;
            return;
        }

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
                End(WorldActionStatus.Failure, "Lua 结束失败流程", abort: pending != null);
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
        if (IsRunning)
            End(WorldActionStatus.Failure, exception.Message, abort: true);
        else
            ShowFailure();
    }

    private void ShowFailure()
    {
        if (CanAdvance() && failureToast != null)
            failureToast.Show("饮料机交互失败，请重试");
    }

    private void End(WorldActionStatus status, string detail, bool abort)
    {
        if (!IsRunning || closing)
            return;

        closing = true;
        VendingLuaFlow oldFlow = flow;
        LuaRuntimeService runtime = context?.Lua;
        WorldActionRequest ownedRequest = pending;

        // CancelAll 会同步触发 ActionFinished，先关闭推进再取消。
        flow = null;
        pending = null;
        presentationPhase = PresentationPhase.None;
        if (queue != null)
            queue.ActionFinished -= OnActionFinished;

        try
        {
            if (abort && ownedRequest != null && queue != null)
                queue.CancelRequest(ownedRequest);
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
                VendingFeedback oldFeedback = feedbackPlayed ? feedback : null;
                feedbackPlayed = false;
                primaryPoiId = null;
                fallbackPoiId = null;
                targetId = null;
                feedback = null;
                closing = false;
                if (status != WorldActionStatus.Success && oldFeedback != null)
                    oldFeedback.StopSuccess();

                Debug.Log($"[VendingLua] End: {status} | {detail}", this);
                if (status == WorldActionStatus.Failure)
                    ShowFailure();
            }
        }
    }

    private void OnDisable()
    {
        Unbind();
    }
}
