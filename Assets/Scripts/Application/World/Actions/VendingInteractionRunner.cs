
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class VendingInteractionRunner : MonoBehaviour
{
    [Header("系统引用")]
    [SerializeField] private WorldActionQueue queue;
    [SerializeField] private WorldPOIRegistry registry;

    [Header("交互配置")]
    [SerializeField] private string homePoiId =
        "sakuramachi.home";

    [SerializeField] private bool hasInteractAnimation;
    [SerializeField] private float interactDuration = 1.2f;
    
    [Header("交互完成后的停留")]
    [SerializeField, Range(0f, 10f)]
    private float afterInteractionStaySeconds = 2.8f;

    private readonly Queue<WorldActionRequest> steps =
        new Queue<WorldActionRequest>();

    private WorldActionRequest activeStep;
    private bool running;

    // 当前交互的饮料机反馈组件
    private VendingFeedback activeFeedback;

    // 用于识别真正完成交互的动作
    private string interactRequestId;

    public bool IsRunning => running;

    private void OnEnable()
    {
        if (queue != null)
            queue.ActionFinished += OnActionFinished;
    }

    // =====================================================
    // 启动交互
    // =====================================================

    public bool TryStart(
        string vendingPoiId,
        out string error)
    {
        if (running)
        {
            error = "已有交互正在执行";
            return false;
        }

        if (queue == null ||
            registry == null ||
            !queue.IsAccepting ||
            queue.IsBusy)
        {
            error = "动作队列尚未就绪或正忙";
            return false;
        }

        // 1. 验证饮料机 POI
        if (!registry.TryGet(
                vendingPoiId,
                out WorldPOI vendingPoi,
                out error))
        {
            return false;
        }

        // 2. 验证 HomePOI
        if (!registry.TryGet(
                homePoiId,
                out _,
                out error))
        {
            return false;
        }

        // 3. 取得饮料机对应的反馈组件
        VendingFeedback feedback =
            vendingPoi.GetComponent<VendingFeedback>();

        if (feedback == null || !feedback.isActiveAndEnabled)
        {
            error =
                $"饮料机 {vendingPoiId} 缺少有效的 VendingFeedback";
            return false;
        }

        activeFeedback = feedback;

        // 4. 清理上次残留的流程数据
        steps.Clear();
        activeStep = null;
        interactRequestId = null;

        // =================================================
        // Step 1: 移动到饮料机
        // 当前 MoveToPOI 已包含最终朝向对齐
        // =================================================

        steps.Enqueue(new WorldActionRequest(
            WorldActionKind.MoveToPOI,
            poiId: vendingPoiId,
            timeoutSeconds: 15f));

        // =================================================
        // Step 2: 执行交互动作
        // =================================================

        WorldActionRequest interactionRequest;

        if (hasInteractAnimation)
        {
            interactionRequest = new WorldActionRequest(
                WorldActionKind.PlayEmote,
                parameter: "Interact",
                durationSeconds: interactDuration,
                timeoutSeconds: interactDuration + 2f);
        }
        else
        {
            // 暂时没有交互动画时使用 Wait 占位
            interactionRequest = new WorldActionRequest(
                WorldActionKind.Wait,
                durationSeconds: 0.7f,
                timeoutSeconds: 2f);
        }

        // 记录交互动作的唯一 ID
        // 后续只在这条动作成功时触发反馈
        interactRequestId = interactionRequest.RequestId;

        steps.Enqueue(interactionRequest);

        // =================================================
        // Step 3: 交互完成后原地停留
        // 等待期间音效与右上角字幕可以正常播放
        // =================================================

        if (afterInteractionStaySeconds > 0f)
        {
            steps.Enqueue(new WorldActionRequest(
                WorldActionKind.Wait,
                durationSeconds: afterInteractionStaySeconds,
                timeoutSeconds: afterInteractionStaySeconds + 1f));
        }

        // =================================================
        // Step 4: 返回 Home
        // =================================================

        steps.Enqueue(new WorldActionRequest(
            WorldActionKind.MoveToPOI,
            poiId: homePoiId,
            timeoutSeconds: 15f));


        running = true;

        // 只提交第一条动作
        // 后续动作由 ActionFinished 逐个触发
        return SubmitNext(out error);
    }

    // =====================================================
    // 提交下一步
    // =====================================================

    private bool SubmitNext(out string error)
    {
        error = null;

        if (!running)
        {
            error = "当前交互流程未运行";
            return false;
        }

        // 全部动作执行完毕
        if (steps.Count == 0)
        {
            Finish("交互全部完成");
            return true;
        }

        activeStep = steps.Dequeue();
        Debug.Log(
            $"[Vending] 准备提交动作：" +
            $"Kind={activeStep.Kind}, " +
            $"POI={activeStep.POIId}, " +
            $"Duration={activeStep.DurationSeconds:F2}, " +
            $"剩余步骤={steps.Count}");

        if (!queue.TryEnqueue(
                activeStep,
                out error))
        {
            string reason = error;
            Finish("提交动作失败：" + reason);
            return false;
        }

        return true;
    }

    // =====================================================
    // 动作完成事件
    // =====================================================

    private void OnActionFinished(
        WorldActionRequest request,
        WorldActionResult result)
    {
        // 已经取消、结束或没有当前动作
        if (!running || activeStep == null)
            return;

        if (request == null || result == null)
            return;

        // 只处理本流程当前提交的动作
        if (request.RequestId != activeStep.RequestId)
            return;

        activeStep = null;
        Debug.Log(
            $"[Vending] 动作完成：" +
            $"Kind={request.Kind}, " +
            $"Status={result.Status}, " +
            $"Detail={result.Detail}, " +
            $"剩余步骤={steps.Count}");

        // =================================================
        // 1. 失败或取消：立即终止流程
        // =================================================

        if (result.Status != WorldActionStatus.Success)
        {
            Finish(
                $"动作 {request.Kind} 未成功：" +
                $"{result.Status} / {result.Detail}");

            return;
        }

        // =================================================
        // 2. 判断是否刚刚完成了饮料机交互
        // =================================================

        if (request.RequestId == interactRequestId)
        {
            // 清空 ID，防止重复触发
            interactRequestId = null;

            // 当前交互真正成功后才播放音效和提示
            try
            {
                if (activeFeedback != null &&
                    activeFeedback.isActiveAndEnabled)
                {
                    activeFeedback.PlaySuccess();
                }
            }
            catch (Exception e)
            {
                // 表现层异常不能阻塞 ActionQueue
                Debug.LogException(e);
            }
        }

        // =================================================
        // 3. 继续执行下一步
        // =================================================

        if (!SubmitNext(out string error))
        {
            Debug.LogWarning(
                "[Vending] 无法继续执行：" + error);
        }
    }

    // =====================================================
    // 主动取消
    // =====================================================

    public void Cancel()
    {
        if (!running)
            return;

        // 必须先关闭流程
        // 防止 CancelAll 发出的事件导致继续提交动作
        running = false;

        ClearInteractionState();

        // 当前 Runner 独占队列
        // 取消当前与所有等待中的动作
        queue?.CancelAll();

        Debug.Log("[Vending] 交互已取消");
    }

    // =====================================================
    // 正常结束或失败中止
    // =====================================================

    private void Finish(string message)
    {
        running = false;

        ClearInteractionState();

        Debug.Log("[Vending] " + message);
    }

    // =====================================================
    // 统一清理交互状态
    // =====================================================

    private void ClearInteractionState()
    {
        activeStep = null;
        steps.Clear();

        activeFeedback = null;
        interactRequestId = null;
    }

    private void OnDisable()
    {
        if (queue != null)
            queue.ActionFinished -= OnActionFinished;

        Cancel();
    }
}
