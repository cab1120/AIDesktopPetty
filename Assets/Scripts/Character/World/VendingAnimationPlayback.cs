using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class VendingAnimationPlayback : MonoBehaviour
{
    internal const float ArrivalTime = 51f / 30f;
    internal const float ButtonTime = 90f / 30f;
    internal const float DepartureTime = 240f / 30f;
    internal const float IdleBlendDuration = 1.5f;
    private const float HomeTime = 310f / 30f;
    private const float EndTime = 450f / 30f;

    private const float PositionTolerance = 0.12f;
    private const float NavigationSyncTolerance = 0.002f;
    private const float RotationTolerance = 12f;
    private const float NavMeshSampleDistance = 0.4f;
    private const float CancelBlendDuration = 0.18f;
    private const float HomeSettleDuration = 0.9f;

    private static readonly int GetState = Animator.StringToHash("Base Layer.BuyDrink");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly int IsTurning = Animator.StringToHash("IsTurning");
    private static readonly int TurnDirection = Animator.StringToHash("TurnDirection");
    private static readonly MatchTargetWeightMask MatchOnGround =
        new MatchTargetWeightMask(new Vector3(1f, 0f, 1f), 1f);

    internal sealed class Request
    {
        internal readonly AnimationClip Clip;
        internal readonly WorldPOI Home;
        internal readonly WorldPOI Machine;
        internal readonly bool FaceReturnDirection;
        internal float Elapsed { get; set; } = -1f;

        internal Request(AnimationClip clip, WorldPOI home, WorldPOI machine, bool faceReturnDirection)
        {
            Clip = clip;
            Home = home;
            Machine = machine;
            FaceReturnDirection = faceReturnDirection;
        }
    }

    private Animator animator;
    private NavMeshAgent agent;
    private Request active;
    private Vector3 homePosition;
    private Vector3 machinePosition;
    private Vector3 landingPosition;
    private Quaternion homeRotation;
    private Quaternion machineRotation;
    private Quaternion returnRotation;
    private Quaternion landingRotation;
    private float landingVerticalMotion;
    private bool previousUpdatePosition;
    private bool previousUpdateRotation;
    private bool approachScheduled;
    private bool returnScheduled;
    private bool blendingToIdle;
    private string playbackError;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        agent = GetComponent<NavMeshAgent>();
        // OnAnimatorMove applies root motion only while this component owns playback.
        animator.applyRootMotion = true;
    }

    internal bool TryBegin(Request request, out string error)
    {
        if (active != null ||
            !animator.isActiveAndEnabled ||
            animator.runtimeAnimatorController == null ||
            !animator.HasState(0, GetState) || !animator.HasState(0, IdleState) ||
            !agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            error = "角色尚未准备好播放取饮料动画";
            return false;
        }

        if (request.Clip == null || request.Clip.isLooping ||
            Mathf.Abs(request.Clip.frameRate - 30f) > 0.1f ||
            Mathf.Abs(request.Clip.length - EndTime) > 1f / 30f)
        {
            error = "Get 动画需要以 30 fps 单次播放至第 450 帧";
            return false;
        }

        if (!TryResolveAnchor(request.Home, out homePosition, out homeRotation) ||
            !TryResolveAnchor(request.Machine, out machinePosition, out machineRotation))
        {
            error = "Home 或饮料机的站位、朝向或 NavMesh 无效";
            return false;
        }

        if (GroundDistance(transform.position, homePosition) > agent.stoppingDistance + 0.08f)
        {
            error = "角色需要先回到 Home 才能播放完整的取饮料动画";
            return false;
        }

        var path = new NavMeshPath();
        if (!agent.CalculatePath(machinePosition, path) || path.status != NavMeshPathStatus.PathComplete)
        {
            error = "饮料机站位在当前 NavMesh 上不可达";
            return false;
        }

        previousUpdatePosition = agent.updatePosition;
        previousUpdateRotation = agent.updateRotation;
        agent.isStopped = true;
        agent.ResetPath();
        agent.updatePosition = false;
        agent.updateRotation = false;

        active = request;
        approachScheduled = false;
        returnScheduled = false;
        blendingToIdle = false;
        returnRotation = homeRotation;
        if (request.FaceReturnDirection)
        {
            Vector3 heading = homePosition - machinePosition;
            heading.y = 0f;
            if (heading.sqrMagnitude > Mathf.Epsilon)
                returnRotation = Quaternion.LookRotation(heading);
        }
        playbackError = null;
        ResetLocomotion();
        animator.Play(GetState, 0, 0f);
        error = null;
        return true;
    }

    internal bool Tick(out string error)
    {
        error = playbackError;
        if (error != null)
            return true;

        if (!animator.isActiveAndEnabled || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            error = "取饮料动画失去了角色或导航绑定";
            return true;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (blendingToIdle)
        {
            if (animator.IsInTransition(0))
            {
                if (animator.GetNextAnimatorStateInfo(0).fullPathHash == IdleState)
                    return false;
            }
            else
            {
                if (state.fullPathHash == IdleState)
                {
                    if (!IsAtNavigationPosition())
                        error = "待机过渡结束时角色与导航位置未同步";

                    return true;
                }

                if (state.fullPathHash == GetState)
                    return false;
            }

            error = "取饮料回到待机的过渡被其他动画打断";
            return true;
        }

        if (state.fullPathHash != GetState)
        {
            if (active.Elapsed < 0f)
                return false;

            error = "取饮料动画被其他动画打断";
            return true;
        }

        float length = active.Clip.length;
        if (!approachScheduled && state.normalizedTime < ArrivalTime / length)
        {
            animator.MatchTarget(machinePosition, machineRotation, AvatarTarget.Root, MatchOnGround,
                Mathf.Max(0f, state.normalizedTime), ArrivalTime / length, false);
            approachScheduled = true;
        }

        if (!returnScheduled && active.Elapsed >= ArrivalTime && !animator.isMatchingTarget &&
            state.normalizedTime < HomeTime / length)
        {
            animator.MatchTarget(homePosition, returnRotation, AvatarTarget.Root, MatchOnGround,
                Mathf.Max(DepartureTime / length, state.normalizedTime), HomeTime / length, false);
            returnScheduled = true;
        }

        if (state.normalizedTime < 1f || active.Elapsed < 0f)
            return false;

        if (!MatchesAnchor(homePosition, homeRotation))
        {
            error = "取饮料动画结束时没有对齐 Home";
            return true;
        }

        if (GroundDistance(agent.nextPosition, homePosition) > NavigationSyncTolerance ||
            !IsAtNavigationPosition())
        {
            error = "取饮料动画结束时角色与 Home 导航位置未同步";
            return true;
        }

        ResetLocomotion();
        animator.CrossFadeInFixedTime(IdleState, IdleBlendDuration, 0, 0f);
        blendingToIdle = true;
        return false;
    }

    internal void Stop()
    {
        if (active == null)
            return;

        active = null;
        blendingToIdle = false;
        if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            if (animator.isMatchingTarget)
                animator.InterruptMatchTarget(false);

            ResetLocomotion();
            AnimatorStateInfo destination = animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0);
            if (destination.fullPathHash != IdleState)
                animator.CrossFadeInFixedTime(IdleState, CancelBlendDuration, 0, 0f);
        }

        if (agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            if (!IsAtNavigationPosition())
            {
                // A mid-clip cancellation can occur off the standing plane.
                Vector3 probe = transform.position;
                probe.y = agent.nextPosition.y;
                if (TrySample(probe, out Vector3 onNavMesh))
                    agent.Warp(onNavMesh);
            }

            agent.isStopped = true;
            agent.ResetPath();
        }

        agent.updatePosition = previousUpdatePosition;
        agent.updateRotation = previousUpdateRotation;
    }

    private void OnAnimatorMove()
    {
        if (active == null || playbackError != null || blendingToIdle)
            return;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != GetState)
            return;

        float elapsed = state.normalizedTime * active.Clip.length;

        if (active.Elapsed >= HomeTime)
        {
            // Reconcile the visible root with the stopped agent while Get still owns it.
            agent.nextPosition = homePosition;
            float blend = Mathf.SmoothStep(0f, 1f, (elapsed - HomeTime) / HomeSettleDuration);
            landingVerticalMotion += animator.deltaPosition.y;
            Vector3 position = Vector3.Lerp(landingPosition, agent.nextPosition, blend);
            position.y += landingVerticalMotion * (1f - blend);
            transform.SetPositionAndRotation(position, Quaternion.Slerp(landingRotation, homeRotation, blend));
        }
        else
        {
            animator.ApplyBuiltinRootMotion();
            if (elapsed >= HomeTime)
            {
                if (GroundDistance(transform.position, homePosition) > PositionTolerance)
                {
                    playbackError = "Get 第 310 帧未对齐 Home 的返程落点";
                    return;
                }

                landingPosition = transform.position;
                landingRotation = transform.rotation;
                landingVerticalMotion = 0f;
            }
        }

        if (active.Elapsed < ArrivalTime && elapsed >= ArrivalTime &&
            !MatchesAnchor(machinePosition, machineRotation))
        {
            playbackError = "Get 第 51 帧未对齐饮料机站位";
            return;
        }

        active.Elapsed = elapsed;
    }

    private bool TryResolveAnchor(WorldPOI poi, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (poi == null || poi.StandPoint == null || poi.LookTarget == null ||
            !TrySample(poi.StandPoint.position, out position))
            return false;

        rotation = Quaternion.Euler(0f, poi.LookTarget.eulerAngles.y, 0f);
        return true;
    }

    private bool TrySample(Vector3 position, out Vector3 onNavMesh)
    {
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };
        bool found = NavMesh.SamplePosition(position, out NavMeshHit hit, NavMeshSampleDistance, filter);
        onNavMesh = hit.position;
        return found;
    }

    private bool MatchesAnchor(Vector3 position, Quaternion rotation)
    {
        return GroundDistance(transform.position, position) <= PositionTolerance &&
            Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, rotation.eulerAngles.y)) <= RotationTolerance;
    }

    private bool IsAtNavigationPosition()
    {
        return (transform.position - agent.nextPosition).sqrMagnitude <=
            NavigationSyncTolerance * NavigationSyncTolerance;
    }

    private static float GroundDistance(Vector3 first, Vector3 second)
    {
        return Vector2.Distance(new Vector2(first.x, first.z), new Vector2(second.x, second.z));
    }

    private void ResetLocomotion()
    {
        animator.SetFloat(Speed, 0f);
        animator.SetBool(IsTurning, false);
        animator.SetFloat(TurnDirection, 0f);
    }

    private void OnDisable()
    {
        Stop();
    }
}
