
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class VendingInteractionRunner : MonoBehaviour
{
    [SerializeField] private WorldActionQueue queue;
    [SerializeField] private WorldPOIRegistry registry;

    [Header("交互配置")]
    [SerializeField] private string homePoiId =
        "sakuramachi.home";

    [SerializeField] private bool hasInteractAnimation;
    [SerializeField] private float interactDuration = 1.2f;

    private readonly Queue<WorldActionRequest> steps =
        new Queue<WorldActionRequest>();

    private WorldActionRequest activeStep;
    private bool running;

    public bool IsRunning => running;

    private void OnEnable()
    {
        if (queue != null)
            queue.ActionFinished += OnActionFinished;
    }

    public bool TryStart(
        string vendingPoiId,
        out string error)
    {
        if (running)
        {
            error = "已有交互正在执行";
            return false;
        }

        if (queue == null || registry == null ||
            !queue.IsAccepting || queue.IsBusy)
        {
            error = "动作队列尚未就绪或正忙";
            return false;
        }

        if (!registry.TryGet(
                vendingPoiId, out _, out error))
            return false;

        if (!registry.TryGet(
                homePoiId, out _, out error))
            return false;

        steps.Clear();

        // 位置和指定朝向同时完成
        steps.Enqueue(new WorldActionRequest(
            WorldActionKind.MoveToPOI,
            poiId: vendingPoiId,
            timeoutSeconds: 15f));

        // 暂时没有 Interact 动画时使用占位等待
        if (hasInteractAnimation)
        {
            steps.Enqueue(new WorldActionRequest(
                WorldActionKind.PlayEmote,
                parameter: "Interact",
                durationSeconds: interactDuration,
                timeoutSeconds: interactDuration + 2f));
        }
        else
        {
            steps.Enqueue(new WorldActionRequest(
                WorldActionKind.Wait,
                durationSeconds: 0.7f,
                timeoutSeconds: 2f));
        }

        steps.Enqueue(new WorldActionRequest(
            WorldActionKind.Speak,
            parameter: "好啦，我们回去吧！"));

        steps.Enqueue(new WorldActionRequest(
            WorldActionKind.MoveToPOI,
            poiId: homePoiId,
            timeoutSeconds: 15f));

        running = true;
        activeStep = null;

        SubmitNext();

        error = running ? null : "提交交互动作失败";
        return running;
    }

    private void SubmitNext()
    {
        if (!running)
            return;

        if (steps.Count == 0)
        {
            Finish("交互全部完成");
            return;
        }

        activeStep = steps.Dequeue();

        if (!queue.TryEnqueue(
                activeStep, out string error))
        {
            Finish("提交动作失败：" + error);
        }
    }

    private void OnActionFinished(
        WorldActionRequest request,
        WorldActionResult result)
    {
        if (!running || activeStep == null)
            return;

        if (request.RequestId != activeStep.RequestId)
            return;

        activeStep = null;

        if (result.Status != WorldActionStatus.Success)
        {
            Finish(
                $"动作 {request.Kind} 未成功：" +
                $"{result.Status} / {result.Detail}");
            return;
        }

        SubmitNext();
    }

    
    public void Cancel()
    {
        if (!running)
            return;

        // 必须先关闭流程，避免取消事件触发后续提交
        running = false;
        activeStep = null;
        steps.Clear();

        // 当前阶段 Runner 独占队列：
        // 取消执行中的动作和尚未开始的请求
        queue?.CancelAll();

        Debug.Log("[Vending] 交互已取消");
    }


    private void Finish(string message)
    {
        running = false;
        activeStep = null;
        steps.Clear();

        Debug.Log("[Vending] " + message);
    }

    private void OnDisable()
    {
        if (queue != null)
            queue.ActionFinished -= OnActionFinished;

        Cancel();
    }
}
