
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Playables;

public enum WelcomeEndReason
{
    Completed,
    Skipped,
    Interrupted
}

public sealed class WelcomeSequenceController : MonoBehaviour
{
    private enum SequenceState
    {
        Idle,
        Playing,
        Returning
    }

    [Header("镜头")]
    [SerializeField] private Camera worldCamera;
    [SerializeField] private Transform welcomeCameraPose;
    [SerializeField] private PlayableDirector director;

    [Header("返回原机位")]
    [SerializeField, Min(0.01f)]
    private float returnSeconds = 0.6f;

    [SerializeField, Min(0.01f)]
    private float skipReturnSeconds = 0.25f;

    [Header("可选欢迎 UI")]
    [SerializeField] private CanvasGroup welcomeOverlay;

    private SequenceState state = SequenceState.Idle;
    private Coroutine returnRoutine;

    private Vector3 savedPosition;
    private Quaternion savedRotation;
    private float savedFov;
    private bool hasSnapshot;

    public bool IsActive => state != SequenceState.Idle;

    public event Action<WelcomeEndReason> Finished;

    private void OnEnable()
    {
        if (director != null)
            director.stopped += OnDirectorStopped;
    }

    public bool TryPlay(out string error)
    {
        if (IsActive)
        {
            error = "欢迎演出已经在运行";
            return false;
        }

        if (worldCamera == null ||
            !worldCamera.isActiveAndEnabled ||
            welcomeCameraPose == null ||
            director == null ||
            director.playableAsset == null)
        {
            error = "摄像机、演出姿态或 Timeline 未正确配置";
            return false;
        }

        Transform cam = worldCamera.transform;

        if (cam == welcomeCameraPose ||
            cam.IsChildOf(welcomeCameraPose) ||
            welcomeCameraPose.IsChildOf(cam))
        {
            error = "WelcomeCameraPose 必须独立于真实 Camera";
            return false;
        }

        double duration = director.playableAsset.duration;

        if (duration <= 0 ||
            double.IsNaN(duration) ||
            double.IsInfinity(duration))
        {
            error = "Timeline 时长无效";
            return false;
        }

        savedPosition = cam.position;
        savedRotation = cam.rotation;
        savedFov = worldCamera.fieldOfView;
        hasSnapshot = true;

        // 与实际固定机位同步初始姿态
        welcomeCameraPose.SetPositionAndRotation(
            savedPosition, savedRotation);

        if (welcomeOverlay != null)
            welcomeOverlay.alpha = 0f;

        director.extrapolationMode = DirectorWrapMode.None;
        director.timeUpdateMode =
            DirectorUpdateMode.UnscaledGameTime;
        director.time = 0;

        state = SequenceState.Playing;

        try
        {
            director.Play();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            AbortForWorldExit();
            error = "启动 Timeline 失败";
            return false;
        }

        error = null;
        return true;
    }

    private void Update()
    {
        if (state != SequenceState.Playing ||
            director == null)
            return;

        // 独立判断自然播放结束
        double duration = director.playableAsset.duration;

        if (director.time >= duration - 0.02d)
            BeginReturn(WelcomeEndReason.Completed, true);
    }

    private void LateUpdate()
    {
        if (state != SequenceState.Playing ||
            worldCamera == null ||
            welcomeCameraPose == null)
            return;

        // Timeline 驱动 Pose，本组件驱动真正的 Camera
        worldCamera.transform.SetPositionAndRotation(
            welcomeCameraPose.position,
            welcomeCameraPose.rotation);
    }

    public void Skip()
    {
        if (state == SequenceState.Playing)
            BeginReturn(WelcomeEndReason.Skipped, true);
    }

    private void OnDirectorStopped(PlayableDirector source)
    {
        if (source != director ||
            state != SequenceState.Playing)
            return;

        bool nearEnd =
            director.time >=
            director.playableAsset.duration - 0.05d;

        // 外部停止不能直接视为成功
        BeginReturn(
            nearEnd
                ? WelcomeEndReason.Completed
                : WelcomeEndReason.Interrupted,
            false);
    }

    private void BeginReturn(
        WelcomeEndReason reason,
        bool stopDirector)
    {
        if (state != SequenceState.Playing)
            return;

        // 先改状态，防止 Stop 的事件导致重入
        state = SequenceState.Returning;

        if (stopDirector && director != null)
            director.Stop();

        if (welcomeOverlay != null)
            welcomeOverlay.alpha = 0f;

        float duration =
            reason == WelcomeEndReason.Skipped
                ? skipReturnSeconds
                : returnSeconds;

        returnRoutine = StartCoroutine(
            ReturnCamera(reason, duration));
    }

    private IEnumerator ReturnCamera(
        WelcomeEndReason reason,
        float duration)
    {
        if (worldCamera == null)
        {
            Complete(reason);
            yield break;
        }

        Transform cam = worldCamera.transform;

        Vector3 fromPosition = cam.position;
        Quaternion fromRotation = cam.rotation;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float t = Mathf.Clamp01(elapsed / duration);
            t = t * t * (3f - 2f * t);

            cam.position = Vector3.Lerp(
                fromPosition, savedPosition, t);

            cam.rotation = Quaternion.Slerp(
                fromRotation, savedRotation, t);

            yield return null;
        }

        RestoreCamera();
        Complete(reason);
    }

    private void Complete(WelcomeEndReason reason)
    {
        returnRoutine = null;
        state = SequenceState.Idle;

        var handlers = Finished;
        if (handlers == null)
            return;

        foreach (Delegate item in handlers.GetInvocationList())
        {
            try
            {
                ((Action<WelcomeEndReason>)item)(reason);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    // M1 世界退出时应主动调用
    public void AbortForWorldExit()
    {
        if (!IsActive)
            return;

        state = SequenceState.Idle;

        if (returnRoutine != null)
        {
            StopCoroutine(returnRoutine);
            returnRoutine = null;
        }

        if (director != null)
            director.Stop();

        if (welcomeOverlay != null)
            welcomeOverlay.alpha = 0f;

        RestoreCamera();

        // 注意：退出不发送 Completed / Skipped
    }

    private void RestoreCamera()
    {
        if (!hasSnapshot || worldCamera == null)
            return;

        worldCamera.transform.SetPositionAndRotation(
            savedPosition, savedRotation);

        worldCamera.fieldOfView = savedFov;

        hasSnapshot = false;
    }

    private void OnDisable()
    {
        if (director != null)
            director.stopped -= OnDirectorStopped;

        AbortForWorldExit();
    }
}
