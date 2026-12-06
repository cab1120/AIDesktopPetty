using AIDesktopPetty.Character.World;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(NavMeshAgent))]
public sealed class CharacterActionPlayback : MonoBehaviour
{
    internal const float BlendDuration = 2.4f;
    private const float ReturnSettleDuration = 0.8f;
    private const float ReturnTravelTurnDuration = 0.48f;
    private const float ReturnHomeTurnDuration = 1.3f;
    private const float ReturnHomeTurnLead = 0.25f;
    private const float CancelBlendDuration = 0.2f;
    private const float NavMeshSampleDistance = 0.45f;
    private const float NavigationSyncTolerance = 0.002f;
    private const float AnchorTolerance = 0.12f;
    private const float MaxReturnCorrection = 0.30f;

    private static readonly int IdleState = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int ClipSpeed = Animator.StringToHash("ActionPlaybackSpeed");
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly MatchTargetWeightMask MatchOnGround =
        new MatchTargetWeightMask(new Vector3(1f, 0f, 1f), 1f);

    private enum Phase { Entering, Playing, Leaving }

    internal sealed class Request
    {
        internal readonly int State;
        internal readonly AnimationClip Clip;
        internal readonly WorldPOI Home;
        internal readonly WorldPOI Target;
        internal readonly float Arrival;
        internal readonly float Departure;
        internal readonly float Return;
        internal readonly float Feedback;
        internal readonly bool FaceReturnPath;
        internal readonly float SeatHeightOffset;
        internal readonly bool KeepFeetPlanted;
        internal readonly bool UseExactTargetPoint;
        internal readonly float HeadPitch;
        internal float Elapsed { get; set; } = -1f;
        internal float TimeoutSeconds => Clip.length + 2f * BlendDuration + 3f;
        internal float SettleSeconds => FaceReturnPath ? ReturnHomeTurnDuration : ReturnSettleDuration;

        internal Request(string state, AnimationClip clip, WorldPOI home, WorldPOI target,
            int arrivalFrame = 0, int departureFrame = 0, int returnFrame = 0, int feedbackFrame = 0,
            bool faceReturnPath = false, float seatHeightOffset = 0f, bool keepFeetPlanted = false,
            bool useExactTargetPoint = false, float headPitch = 0f)
        {
            State = Animator.StringToHash("Base Layer." + state);
            Clip = clip;
            Home = home;
            Target = target;
            Arrival = arrivalFrame / clip.frameRate;
            Departure = departureFrame / clip.frameRate;
            Return = returnFrame / clip.frameRate;
            Feedback = feedbackFrame / clip.frameRate;
            FaceReturnPath = faceReturnPath;
            SeatHeightOffset = seatHeightOffset;
            KeepFeetPlanted = keepFeetPlanted;
            UseExactTargetPoint = useExactTargetPoint;
            HeadPitch = headPitch;
        }
    }

    private readonly struct FootTarget
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;

        internal FootTarget(Transform foot)
        {
            Position = foot.position;
            Rotation = foot.rotation;
        }
    }

    private Animator animator;
    private NavMeshAgent agent;
    private HeadNeckCalibration headCalibration;
    private Request active;
    private Phase phase;
    private Vector3 homePosition;
    private Vector3 targetPosition;
    private Vector3 landingPosition;
    private Quaternion homeRotation;
    private Quaternion targetRotation;
    private Quaternion travelRotation;
    private Quaternion departureRotation;
    private Quaternion authoredRotation;
    private Quaternion displayedRotation;
    private Quaternion landingRotation;
    private float landingElapsed;
    private float landingVerticalMotion;
    private float seatHeightApplied;
    private bool previousUpdatePosition;
    private bool previousUpdateRotation;
    private bool returnScheduled;
    private bool preparingMatchingRotation;
    private FootTarget leftFoot;
    private FootTarget rightFoot;
    private string playbackError;

    internal static bool IsPlayingIdea(Animator source) =>
        source != null && source.isActiveAndEnabled && source.isInitialized &&
        source.runtimeAnimatorController != null && !source.IsInTransition(0) &&
        source.GetCurrentAnimatorStateInfo(0).fullPathHash == IdleState && source.GetFloat(Speed) < 0.02f;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        agent = GetComponent<NavMeshAgent>();
        headCalibration = GetComponentInParent<HeadNeckCalibration>();
        animator.applyRootMotion = true;
    }

    internal bool TryBegin(Request request, out string error)
    {
        if (active != null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null ||
            !animator.HasState(0, request.State) || !animator.HasState(0, IdleState) ||
            !agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            error = "角色尚未准备好播放场景动作";
            return false;
        }

        if (request.Clip.isLooping || request.Clip.length <= 0f ||
            (request.Target != null && !(request.Arrival > 0f && request.Arrival < request.Departure &&
                request.Departure < request.Return && request.Return + request.SettleSeconds < request.Clip.length &&
                (request.Feedback == 0f || (request.Feedback >= request.Arrival && request.Feedback < request.Departure)))))
        {
            error = "场景动作片段或时间点配置无效";
            return false;
        }

        if (!TryResolveAnchor(request.Home, out homePosition, out homeRotation) ||
            GroundDistance(transform.position, homePosition) > agent.stoppingDistance + 0.08f)
        {
            error = "角色需要在 Home 开始场景动作";
            return false;
        }

        if (request.Target != null &&
            (!TryResolveAnchor(request.Target, out targetPosition, out targetRotation) || !CanReach(targetPosition)))
        {
            error = "场景动作目标站位、朝向或导航路径无效";
            return false;
        }

        if (request.Target != null && request.UseExactTargetPoint)
        {
            // Validate the walkable area first, then use the calibrated contact XZ.
            Vector3 point = request.Target.StandPoint.position;
            targetPosition = new Vector3(point.x, targetPosition.y, point.z);
        }

        if (request.KeepFeetPlanted && !TryCaptureFeet())
        {
            error = "伸懒腰动画需要 Humanoid 脚部绑定";
            return false;
        }

        travelRotation = homeRotation;
        if (request.FaceReturnPath)
        {
            Vector3 heading = homePosition - targetPosition;
            heading.y = 0f;
            if (heading.sqrMagnitude > 0.001f)
                travelRotation = Quaternion.LookRotation(heading);
        }

        previousUpdatePosition = agent.updatePosition;
        previousUpdateRotation = agent.updateRotation;
        agent.isStopped = true;
        agent.ResetPath();
        agent.updatePosition = false;
        agent.updateRotation = false;

        active = request;
        phase = Phase.Entering;
        returnScheduled = false;
        preparingMatchingRotation = false;
        seatHeightApplied = 0f;
        playbackError = null;
        animator.SetFloat(Speed, 0f);
        // Let the full entry blend reach the authored starting pose before the clip clock and root start.
        animator.SetFloat(ClipSpeed, 0f);
        animator.CrossFadeInFixedTime(request.State, BlendDuration, 0, 0f);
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
            error = "场景动作失去了角色或导航绑定";
            return true;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool transitioning = animator.IsInTransition(0);
        if (phase == Phase.Entering)
        {
            if (transitioning || state.fullPathHash == IdleState)
                return false;
            if (state.fullPathHash != active.State)
            {
                error = "场景动作的入场过渡被打断";
                return true;
            }

            phase = Phase.Playing;
            if (active.Target != null)
                MatchTarget(targetPosition, targetRotation, 0f, active.Arrival);
            animator.SetFloat(ClipSpeed, 1f);
            return false;
        }

        if (phase == Phase.Leaving)
        {
            if (transitioning || state.fullPathHash == active.State)
                return false;
            if (state.fullPathHash != IdleState || !IsAtNavigationPosition())
                error = "待机过渡结束时，角色动画或导航位置未同步";
            return true;
        }

        if (transitioning || state.fullPathHash != active.State)
        {
            error = "场景动作被其他动画打断";
            return true;
        }

        if (active.Target != null && !returnScheduled && active.Elapsed >= active.Arrival &&
            !animator.isMatchingTarget && active.Elapsed < active.Return)
        {
            MatchTarget(homePosition, homeRotation, Mathf.Max(active.Departure, active.Elapsed), active.Return);
            returnScheduled = true;
        }

        if (active.Elapsed + 0.0001f < active.Clip.length)
            return false;

        if (!IsAtNavigationPosition())
        {
            error = "场景动作结束时角色与导航位置未同步";
            return true;
        }

        animator.SetFloat(Speed, 0f);
        animator.SetFloat(ClipSpeed, 0f);
        animator.CrossFadeInFixedTime(IdleState, BlendDuration, 0, 0f);
        phase = Phase.Leaving;
        return false;
    }

    private void MatchTarget(Vector3 position, Quaternion rotation, float start, float end)
    {
        float length = active.Clip.length;
        animator.MatchTarget(position, rotation, AvatarTarget.Root, MatchOnGround,
            start / length, end / length, false);
    }

    private void Update()
    {
        // MatchTarget evaluates from the authored heading. Restore it before the next Animator update.
        if (preparingMatchingRotation)
            transform.rotation = authoredRotation;
    }

    private void LateUpdate()
    {
        if (active == null || active.HeadPitch == 0f || headCalibration == null)
            return;

        float weight;
        if (phase == Phase.Playing)
        {
            weight = 1f;
        }
        else if (animator.IsInTransition(0))
        {
            float blend = Mathf.SmoothStep(0f, 1f, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            weight = phase == Phase.Entering ? blend : 1f - blend;
        }
        else
        {
            weight = animator.GetCurrentAnimatorStateInfo(0).fullPathHash == active.State ? 1f : 0f;
        }

        headCalibration.ActionHeadPitch = active.HeadPitch * weight;
    }

    private bool TryCaptureFeet()
    {
        if (!animator.isHuman)
            return false;

        Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (left == null || right == null)
            return false;

        leftFoot = new FootTarget(left);
        rightFoot = new FootTarget(right);
        return true;
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || active == null || !active.KeepFeetPlanted)
            return;

        float weight = 1f;
        if (phase == Phase.Leaving)
        {
            weight = animator.IsInTransition(0)
                ? 1f - Mathf.SmoothStep(0f, 1f, animator.GetAnimatorTransitionInfo(0).normalizedTime)
                : 0f;
        }

        ApplyFootTarget(AvatarIKGoal.LeftFoot, leftFoot, weight);
        ApplyFootTarget(AvatarIKGoal.RightFoot, rightFoot, weight);
    }

    private void ApplyFootTarget(AvatarIKGoal goal, FootTarget target, float weight)
    {
        animator.SetIKPositionWeight(goal, weight);
        animator.SetIKRotationWeight(goal, weight);
        animator.SetIKPosition(goal, target.Position);
        animator.SetIKRotation(goal, target.Rotation);
    }

    private void OnAnimatorMove()
    {
        if (active == null || phase != Phase.Playing || playbackError != null)
            return;
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != active.State)
            return;

        float elapsed = Mathf.Min(state.normalizedTime * active.Clip.length, active.Clip.length);
        if (active.Target != null)
        {
            if (active.Elapsed >= active.Return)
            {
                agent.nextPosition = homePosition;
                float blend = Mathf.SmoothStep(0f, 1f, (elapsed - landingElapsed) / active.SettleSeconds);
                landingVerticalMotion += animator.deltaPosition.y;
                Vector3 position = Vector3.Lerp(landingPosition, agent.nextPosition, blend);
                position.y += landingVerticalMotion * (1f - blend);
                Quaternion rotation = active.FaceReturnPath ? ReturnFacing(elapsed) :
                    Quaternion.Slerp(landingRotation, homeRotation, blend);
                transform.SetPositionAndRotation(position, rotation);
            }
            else
            {
                animator.ApplyBuiltinRootMotion();
                if (active.SeatHeightOffset > 0f)
                    FitSeatHeight(elapsed);
                if (active.FaceReturnPath && elapsed >= active.Departure)
                    FaceReturnTravel(elapsed);
                if (active.Elapsed < active.Arrival && elapsed >= active.Arrival &&
                    (GroundDistance(transform.position, targetPosition) > AnchorTolerance ||
                     Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, targetRotation.eulerAngles.y)) > 18f))
                {
                    playbackError = "场景动作未在指定帧对齐目标站位";
                    return;
                }

                if (elapsed >= active.Return)
                {
                    if (GroundDistance(transform.position, homePosition) > MaxReturnCorrection)
                    {
                        playbackError = "场景动作的返程落点离 Home 过远";
                        return;
                    }

                    landingElapsed = elapsed;
                    landingPosition = transform.position;
                    landingRotation = transform.rotation;
                    landingVerticalMotion = 0f;
                    preparingMatchingRotation = false;
                }
            }
        }

        active.Elapsed = elapsed;
    }

    private void FaceReturnTravel(float elapsed)
    {
        if (!preparingMatchingRotation)
            departureRotation = transform.rotation;

        authoredRotation = transform.rotation;
        displayedRotation = ReturnFacing(elapsed);
        transform.rotation = displayedRotation;
        preparingMatchingRotation = true;
    }

    private Quaternion ReturnFacing(float elapsed)
    {
        float turnToTravel = Mathf.SmoothStep(0f, 1f, (elapsed - active.Departure) / ReturnTravelTurnDuration);
        float turnHome = Mathf.SmoothStep(0f, 1f, (elapsed - active.Return + ReturnHomeTurnLead) / ReturnHomeTurnDuration);
        Quaternion facing = Quaternion.Slerp(departureRotation, travelRotation, turnToTravel);
        return Quaternion.Slerp(facing, homeRotation, turnHome);
    }

    private void FitSeatHeight(float elapsed)
    {
        const float LoweringSeconds = 1f;
        const float RisingSeconds = 1.1f;
        float amount = Mathf.SmoothStep(0f, 1f, (elapsed - active.Arrival + LoweringSeconds) / LoweringSeconds);
        amount *= 1f - Mathf.SmoothStep(0f, 1f, (elapsed - active.Departure) / RisingSeconds);
        float seatHeight = active.SeatHeightOffset * amount;
        Vector3 position = transform.position;
        position.y += seatHeight - seatHeightApplied;
        transform.position = position;
        seatHeightApplied = seatHeight;
    }

    internal void Stop()
    {
        if (active == null)
            return;

        if (preparingMatchingRotation)
        {
            transform.rotation = displayedRotation;
            preparingMatchingRotation = false;
        }

        active = null;
        if (headCalibration != null)
            headCalibration.ActionHeadPitch = 0f;
        if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            if (animator.isMatchingTarget)
                animator.InterruptMatchTarget(false);

            animator.SetFloat(Speed, 0f);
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
                Vector3 probe = transform.position;
                probe.y = agent.nextPosition.y;
                if (TrySample(probe, out Vector3 onNavMesh))
                    agent.Warp(onNavMesh);
                else
                    agent.Warp(agent.nextPosition);
            }

            agent.isStopped = true;
            agent.ResetPath();
        }

        agent.updatePosition = previousUpdatePosition;
        agent.updateRotation = previousUpdateRotation;
    }

    private bool CanReach(Vector3 position)
    {
        var path = new NavMeshPath();
        return agent.CalculatePath(position, path) && path.status == NavMeshPathStatus.PathComplete;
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
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        bool found = NavMesh.SamplePosition(position, out NavMeshHit hit, NavMeshSampleDistance, filter);
        onNavMesh = hit.position;
        return found;
    }

    private bool IsAtNavigationPosition() =>
        (transform.position - agent.nextPosition).sqrMagnitude <= NavigationSyncTolerance * NavigationSyncTolerance;

    private static float GroundDistance(Vector3 first, Vector3 second) =>
        Vector2.Distance(new Vector2(first.x, first.z), new Vector2(second.x, second.z));

    private void OnDisable() => Stop();
}
