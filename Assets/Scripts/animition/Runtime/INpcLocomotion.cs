using System;
using UnityEngine;

namespace Sakuramachi.Town
{

    // A scene may expose a physical crossing. Scheduling and the railway clock remain outside the actor.
    public interface INpcCrossing
    {
        bool IsHazard(Vector3 position);
        bool Split(Vector3 from,Vector3 destination,out Vector3 wait,out Vector3 exit);
        bool Landing(Vector3 from,Vector3 to,int index,out Vector3 point);
        bool Window(float metres,bool entered);
        bool Cleared(Vector3 position,Vector3 exit);
    }

    // Candidate probes never install a path, change speed or stop an existing request.
    internal interface INpcPathQuery
    {
        bool Candidate(Vector3 point, Vector3 player, out Vector3 ground, out float length);
        bool ClearCorridor(Vector3 a, Vector3 b);
    }

    public interface INpcFollowSource
    {
        Transform Player {get;}
        bool InFlight {get;}
        int HistoryVersion {get;}
        Vector3 ViewForward {get;}
    }

    public interface INpcLocomotion
    {
        MoveSnapshot Current { get; }
        StartReply TryStart(MoveRequest request, Action<MoveResult> onEnded);
        CancelReply Cancel(MoveHandle handle);
    }

    public enum MoveMode { None, To, Follow }
    public enum MoveQuality { Normal, Precise }
    public enum MovePhase { Idle, Planning, Turning, Moving, Braking, Aligning, Holding, WaitingForCrossing, Crossing, Cancelling, Faulted }
    public enum MoveReason { None, Disabled, NoCompletePath, TargetLost, AlignmentFailed, Blocked, AnimationStalled, CrossingBlocked }
    public enum MoveOutcome { Succeeded, Cancelled, Failed }
    public enum StartStatus { Accepted, Invalid, NotReady, Busy, Unreachable }
    public enum CancelReply { Cancelling, AlreadyCancelling, NotCurrent, Ending }

    public readonly struct MoveRequest
    {
        public readonly MoveMode Mode;
        public readonly Vector3 Position;
        public readonly float? FinalYaw;
        public readonly MoveQuality Quality;
        public readonly Transform Target;
        MoveRequest(MoveMode mode, Vector3 p, float? yaw, MoveQuality quality, Transform target)
        {
            Mode=mode; Position=p; FinalYaw=yaw; Quality=quality; Target=target;
        }
        public static MoveRequest To(Vector3 position,float? finalYaw=null,MoveQuality quality=MoveQuality.Normal)
            => new MoveRequest(MoveMode.To,position,finalYaw,quality,null);
        public static MoveRequest Follow(Transform target)
            => new MoveRequest(MoveMode.Follow,default,null,MoveQuality.Normal,target);
    }

    // Reference identity makes a handle an unforgeable token, even across reuse of instance IDs.
    public sealed class MoveHandle
    {
        public long RequestId { get; }
        internal MoveHandle(long id) { RequestId=id; }
    }

    public readonly struct StartReply
    {
        public readonly StartStatus Status;
        public readonly MoveHandle Handle;
        public long RequestId => Handle?.RequestId ?? 0;
        internal StartReply(StartStatus status,MoveHandle handle=null) { Status=status; Handle=handle; }
    }

    public readonly struct MoveResult
    {
        public readonly MoveHandle Handle;
        public long RequestId => Handle.RequestId;
        public readonly MoveOutcome Outcome;
        public readonly MoveReason Reason;
        public readonly Vector3 Position;
        public readonly float AngleError;
        internal MoveResult(MoveHandle handle,MoveOutcome outcome,MoveReason reason,Vector3 position,float error)
        {
            Handle=handle; Outcome=outcome; Reason=reason; Position=position; AngleError=error;
        }
    }

    public struct MoveSnapshot
    {
        public long RequestId { get; internal set; }
        public MoveMode Mode { get; internal set; }
        public MovePhase Phase { get; internal set; }
        public MoveReason Reason { get; internal set; }
        public float Speed { get; internal set; }
        public float Remaining { get; internal set; }
        public float AngleError { get; internal set; }
        public bool Crossing { get; internal set; }
        public bool CancelPending { get; internal set; }
    }
}
