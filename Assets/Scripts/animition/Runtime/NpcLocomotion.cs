using System;
using UnityEngine;
using static Sakuramachi.Town.NpcGaitPlanner;

namespace Sakuramachi.Town
{
    [DefaultExecutionOrder(80),DisallowMultipleComponent,RequireComponent(typeof(NpcNavigation))]
    public sealed class NpcLocomotion : MonoBehaviour, INpcLocomotion
    {
        public NpcRootMotion motor;
        public NpcNavigation Navigation {get;private set;}
        Animator animator;
        NpcMotionProfile profile;
        MoveHandle active;
        MoveRequest request;
        Action<MoveResult> callback;
        long nextId,plannedId;
        MovePhase phase;
        MoveReason reason;
        bool accepting,cancel,settling,running,blockedPose,interrupt;
        int planFrame,retries;
        float speed,progress,previousDistance,age,stalled,rest;
        Vector3 travelOrigin;
        MoveReason pending;
        bool fault;
        NpcRoute route;
        NpcFollowPlanner follow;
        NpcMotionPlayback playback;

        public INpcFollowSource FollowSource { get; set; }
        INpcCrossing gate;
        public INpcCrossing CrossingGate
        {
            get => gate;
            set
            {
                gate = value;
                if (route != null) route.Gate = value;
            }
        }

        public float SideOffset => follow.SideOffset;
        public float PlannedPace => follow.PlannedPace;
        public float RendezvousExtra => follow.RendezvousExtra;
        public Vector3 FollowAim => follow.FollowAim;
        bool Following => request.Mode == MoveMode.Follow;
        bool tracking => Following && follow.Tracking && route.Stage == Transit.None;
        bool Yielding => Following && follow.Yielding;
        bool Ending => cancel || pending != MoveReason.None;
        bool Locked => route != null && route.Locked;
        bool OnGoal => route.AtGoal(Accuracy);

        void Hold()
        {
            route.Stop();
            follow.Hold();
            settling = interrupt = false;
            playback.Clear();
            Enter(MovePhase.Holding);
        }

        void Yield()
        {
            follow.Yield();
            route.AbandonCrossing();
            interrupt = true;
            if (Turning || settling || phase == MovePhase.Braking) return;
            if (Walking) Brake(Navigation.Remaining);
            else Hold();
        }

        bool FollowFrame(float dt)
        {
            var action = follow.Evaluate(dt, speed, phase, settling, Locked, Ending,
                route.Stage, route.Guided, route.Destination);
            switch (action)
            {
                case FollowAction.Wait: return true;
                case FollowAction.Lost:
                    if (Ending) return false;
                    if (Locked) { pending = MoveReason.TargetLost; return false; }
                    Fail(MoveReason.TargetLost);
                    return true;
                case FollowAction.Yield:
                    Yield();
                    return phase == MovePhase.Holding;
                case FollowAction.Interrupt:
                    interrupt = true;
                    return false;
                case FollowAction.Face:
                    Turn(follow.FaceAngle, false);
                    return false;
                case FollowAction.Plan:
                case FollowAction.Redirect:
                    if (!route.SetRoute(follow.FollowAim, .1f))
                    {
                        Fail(MoveReason.NoCompletePath);
                        return true;
                    }
                    if (action == FollowAction.Plan)
                    {
                        retries = 0;
                        Enter(MovePhase.Planning);
                    }
                    return false;
                case FollowAction.NoPath:
                    Fail(MoveReason.NoCompletePath);
                    return true;
                default: return false;
            }
        }

        public bool RecoverAfterInspection()
        {
            if(!fault || active!=null || !isActiveAndEnabled || !Navigation.Ready ||
               CrossingGate==null || CrossingGate.IsHazard(transform.position))return false;
            fault=false;reason=MoveReason.None;phase=MovePhase.Idle;
            return true;
        }

        void Interlock()
        {
            fault=true;
            Fail(MoveReason.CrossingBlocked);
        }

        void UpdateCrossing(float dt)
        {
            bool waiting = route.Stage == Transit.Wait;
            if (waiting && cancel) { Finish(MoveOutcome.Cancelled); return; }
            var action = waiting ? route.TryCross(Accuracy) : route.Advance(dt, Accuracy, cancel, Ending);
            switch (action)
            {
                case RouteAction.Wait: return;
                case RouteAction.BeginCrossing:
                    // Half a walk cycle leaves the next short stop on its leading support.
                    Forward(.50f, false);
                    phase = MovePhase.Crossing;
                    return;
                case RouteAction.Cleared:
                    if (Following) follow.Yield();
                    if (Ending || Following) { Brake(Navigation.Remaining, true); return; }
                    if (!route.Resume(Accuracy)) { Fail(MoveReason.NoCompletePath); return; }
                    if (OnGoal) { Settle(); return; }
                    running = Navigation.Remaining > 9;
                    Enter(MovePhase.Moving);
                    return;
                case RouteAction.StopBeforeEntry:
                    plannedId = 0;
                    Settle();
                    return;
                case RouteAction.Unsafe: Interlock(); return;
                case RouteAction.NoPath: Fail(MoveReason.NoCompletePath); return;
                case RouteAction.DeferNoPath:
                    pending = MoveReason.NoCompletePath;
                    break;
            }
            Navigation.SetSpeed(profile.walk);
        }

        public MoveSnapshot Current => new MoveSnapshot{
            RequestId=active?.RequestId??0,Mode=active==null?MoveMode.None:request.Mode,
            Phase=phase,Reason=reason,Speed=speed,Remaining=Navigation?Navigation.Remaining:0,
            AngleError=AngleError,CancelPending=cancel,Crossing=Locked
        };
        float AngleError => request.FinalYaw.HasValue ? Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y,request.FinalYaw.Value)):0;
        float Accuracy => request.Quality==MoveQuality.Precise?.03f:.10f;
        float AngleLimit => request.Quality==MoveQuality.Precise?2f:5f;
        public bool CommitAllowed => active!=null && !blockedPose && plannedId==active.RequestId && planFrame==Time.frameCount &&
            (Walking||Turning) && motor.enabled && animator.enabled && animator.speed>0;
        public bool Walking => phase==MovePhase.Moving || phase==MovePhase.Braking || phase==MovePhase.Crossing;
        public bool Turning => phase==MovePhase.Turning || phase==MovePhase.Aligning;

        // Called by the motor only for the frame and ticket approved in Update.
        internal bool TryGetStep(out MotionStep step)
        {
            step = default;
            if (!CommitAllowed) return false;
            step = new MotionStep(playback, Navigation, route, Turning, phase == MovePhase.Braking,
                cancel || Yielding, Ending, age);
            return true;
        }

        void Awake()
        {
            Navigation=GetComponent<NpcNavigation>();
            route = new NpcRoute(Navigation) { Gate = gate };
            follow = new NpcFollowPlanner(transform, Navigation);
            if(!motor)return;
            profile=motor.Profile;
            animator=motor.GetComponent<Animator>();
            playback = new NpcMotionPlayback(animator, profile);
        }
        void OnEnable(){accepting=true;}
        void OnDisable()
        {
            accepting=false;
            // Finish clears the active crossing. Preserve the safety interlock
            // before notifying listeners, even if they re-enable us immediately.
            if(Locked)fault=true;
            if(active!=null)Finish(MoveOutcome.Failed,MoveReason.Disabled);
        }

        public StartReply TryStart(MoveRequest r,Action<MoveResult> onEnded)
        {
            if(active!=null)return new StartReply(StartStatus.Busy);
            if(!accepting || fault || !Navigation || !Navigation.Ready || !profile || !motor || !profile.Matches(animator) ||
               !motor.isActiveAndEnabled || !animator.isActiveAndEnabled || motor.Owner!=this || route.Hazard(transform.position))
                return new StartReply(StartStatus.NotReady);
            bool isFollow=r.Mode==MoveMode.Follow;
            if(isFollow && (!r.Target || !r.Target.gameObject.activeInHierarchy || r.Target.IsChildOf(transform) ||
               (FollowSource!=null && FollowSource.Player!=r.Target)))return new StartReply(StartStatus.Invalid);
            if((!isFollow && r.Mode!=MoveMode.To) || !Finite(r.Position.x) || !Finite(r.Position.y) || !Finite(r.Position.z) ||
               !Finite(r.FinalYaw??0) || (r.Quality!=MoveQuality.Normal && r.Quality!=MoveQuality.Precise))
                return new StartReply(StartStatus.Invalid);
            if(!isFollow && !route.SetRoute(r.Position,r.Quality==MoveQuality.Precise?.03f:.1f))
                return new StartReply(StartStatus.Unreachable);
            request=r; callback=onEnded; active=new MoveHandle(++nextId);
            reason=MoveReason.None;
            retries=0;stalled=0;running=false;settling=false;
            interrupt=false;
            if(isFollow){follow.Begin(r.Target, FollowSource, gate);Hold();}
            else Enter(MovePhase.Planning);
            return new StartReply(StartStatus.Accepted,active);
        }
        static bool Finite(float f) => !float.IsInfinity(f) && !float.IsNaN(f);
        public CancelReply Cancel(MoveHandle handle)
        {
            if(handle==null || handle!=active)return CancelReply.NotCurrent;
            if(pending!=MoveReason.None)return CancelReply.Ending;
            if(cancel)return CancelReply.AlreadyCancelling;
            cancel=true;
            return CancelReply.Cancelling;
        }

        void Enter(MovePhase state)
        {
            blockedPose=false;
            phase=state;
            age=progress=rest=0;
            previousDistance=Navigation.Remaining;
            travelOrigin=transform.position;
        }

        void Finish(MoveOutcome outcome,MoveReason why=MoveReason.None)
        {
            var result=new MoveResult(active,outcome,why,transform.position,AngleError);
            var deliver=callback;
            active=null; callback=null; plannedId=0; cancel=false;
            if(Navigation)route.Stop();
            speed=0; request=default; reason=why; phase=fault?MovePhase.Faulted:MovePhase.Idle;
            pending=MoveReason.None;
            follow.End();
            if(!settling && animator && animator.isActiveAndEnabled && animator.isInitialized)
                playback.Idle();
            else playback.Clear();
            settling=false;
            deliver?.Invoke(result);
        }

        void Fail(MoveReason why) => Finish(MoveOutcome.Failed,why);

        void Turn(float angle,bool final)
        {
            Navigation.SetSpeed(0);
            if(Mathf.Abs(angle)<18f)
            {
                // No validated micro-pivot in this library. Do not spin a planted pair of feet.
                Fail(MoveReason.AlignmentFailed);
                return;
            }
            playback.Turn(angle);
            Enter(final ? MovePhase.Aligning : MovePhase.Turning);
        }

        void UpdateTurn()
        {
            if (playback.TurnDone(cancel || interrupt, out bool stopped))
            {
                bool align = phase == MovePhase.Aligning;
                playback.Clear();
                if (stopped || align || cancel || interrupt || (Following && follow.Facing)) Settle();
                else { Enter(MovePhase.Planning); Plan(); }
            }
            else if (age > playback.TurnTimeout) Fail(MoveReason.AnimationStalled);
        }

        void Settle()
        {
            if(settling)return;
            // Once the exit is clear these stops have no remaining destination.
            // Letting the simulated agent finish an obsolete path during the
            // idle blend must not replace the pending completion reason.
            if(!Locked && (cancel || pending!=MoveReason.None || Yielding))
                Navigation.Stop();
            else Navigation.SetSpeed(0);
            settling=true;
            Enter(cancel?MovePhase.Cancelling:MovePhase.Planning);
            playback.Idle();
        }

        void Plan()
        {
            if(cancel){Settle();return;}
            if(OnGoal)
            {
                if(route.Stage==Transit.Approach)
                {
                    float gapToExit=route.ExitAngle;
                    if(Mathf.Abs(gapToExit)>=18)Turn(gapToExit,false);
                    else Settle();
                }
                else if(AngleError>AngleLimit)Turn(Mathf.DeltaAngle(transform.eulerAngles.y,request.FinalYaw.Value),true);
                else Settle();
                return;
            }
            Vector3 aim=Navigation.Steering;
            if(aim.sqrMagnitude<.001f)
            {
                if(age>1)Fail(MoveReason.NoCompletePath);
                return;
            }
            float gap=Vector3.SignedAngle(transform.forward,aim,Vector3.up);
            if(Mathf.Abs(gap)>=18){Turn(gap,false);return;}
            float length=Navigation.Remaining;
            running=length>11f && (Navigation.CornerDistance>6 || Navigation.CornerAngle<15);
            if(tracking){Forward(.12f,false);return;}
            if(length<.9f){Brake(length);return;}
            var start=profile.Find(running?"Run02_Start":"Walk01_Start");
            float reserve=profile.Find(running?"Run02_StopShort":"Walk01_StopShort").displacement.z;
            if(length>start.displacement.z+reserve+(running?3.6f:1.6f) && Navigation.CornerDistance>start.displacement.z+.6f)
            {
                playback.StartStep(start, running);
                Enter(MovePhase.Moving);
                Navigation.SetSpeed(running ? profile.run : profile.walk);
            }
            else
            {
                // Choose the entry phase so that the last full stride can join the stop on the same foot.
                float phase=Mathf.Repeat(-(length-reserve)/profile.Find("Walk01").displacement.z-.06f,1);
                Forward(phase,false);
            }
        }

        void Forward(float phase, bool fast)
        {
            playback.Forward(phase, fast, route.Stage == Transit.None);
            running = fast;
            Enter(MovePhase.Moving);
            Navigation.SetSpeed(fast ? profile.run : profile.walk);
        }

        void Brake(float distance, bool coast = false)
        {
            if (phase == MovePhase.Braking) return;
            bool fast = playback.Brake(distance, cancel, cancel || Yielding || coast,
                phase == MovePhase.Planning, coast ? speed : -1f);
            Enter(MovePhase.Braking);
            Navigation.SetSpeed(fast ? profile.run : profile.walk);
        }

        void Pace(float desired) => Navigation.SetSpeed(playback.Pace(desired, tracking, Time.deltaTime));

        void UpdateTravel()
        {
            float length=Navigation.Remaining;
            if(phase==MovePhase.Braking)
            {
                if(playback.StepDone(true))
                {
                    if(cancel || pending!=MoveReason.None || Yielding || OnGoal){Settle();return;}
                    if(++retries>1 || length<.09f){Fail(MoveReason.AlignmentFailed);return;}
                    Enter(MovePhase.Planning);playback.Clear();return;
                }
                if(age>playback.StepTimeout)Fail(MoveReason.AnimationStalled);
                return;
            }
            if(cancel){Brake(length);return;}
            if(playback.Starting)
            {
                if(playback.StepDone(false))
                    Forward(playback.LoopEntry(running),running);
                else if(age>playback.StartTimeout)Fail(MoveReason.AnimationStalled);
                return;
            }
            if(route.Guided && length<.68f)
            {
                if(!route.NextSegment(Accuracy)){Fail(MoveReason.NoCompletePath);return;}
                length=Navigation.Remaining;
                previousDistance=length;
                progress=0;
            }
            if(tracking && !route.Guided)
            {
                Pace(Navigation.LimitAhead(PlannedPace));
                return;
            }
            if(length<3.6f)running=false;
            else if(length>10 && Navigation.CornerDistance>7)running=true;
            float desired=Navigation.LimitAhead(running?profile.run:profile.walk);
            if(route.Guided)desired=CornerLimit(desired,90,length);
            float phaseNow=playback.Phase;
            var medium=profile.Find("Walk01_StopMedium");
            if(!route.Guided && ((length<=medium.displacement.z+.025f && length>medium.displacement.z-.06f && Mathf.Abs(phaseNow-.5f)<.17f)
                || length<=profile.Find("Walk01_StopShort").displacement.z+.025f))
            {Brake(length);return;}
            Pace(desired);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [NonSerialized] public float testPace;
        // Only the isolated input harness has a moving steering point. Normal
        // To requests (including click-to-walk) always keep their original goal.
        MoveHandle reviewHandle;

        internal StartReply StartReview(Vector3 destination, Action<MoveResult> onEnded)
        {
            if (gate != null) return new StartReply(StartStatus.Invalid);
            var reply = TryStart(MoveRequest.To(destination), onEnded);
            if (reply.Status == StartStatus.Accepted) reviewHandle = reply.Handle;
            return reply;
        }

        internal bool SteerReview(MoveHandle handle, Vector3 destination)
        {
            if (handle == null || handle != active || handle != reviewHandle || gate != null ||
                Ending || settling || phase == MovePhase.Braking || !Navigation.CanReach(destination, Accuracy))
                return false;
            return route.SetRoute(destination, Accuracy);
        }
#if UNITY_EDITOR
        public void UseTestProfile()
        {
            profile=motor.Profile;
            playback=new NpcMotionPlayback(animator, profile);
        }
#endif
#endif
        void Update()
        {
            playback?.UpdateLead(Time.deltaTime, active != null && !cancel);
            if(active==null)return;
            if(Locked && (!Navigation || !motor || !animator || Time.deltaTime<=0 ||
               !CrossingGate.Window(Navigation.Remaining,true)))
            { Interlock();return; }
            if(Time.deltaTime<=0)return;
            var ticket=active;
            // A long evaluation can skip the brake-entry window while moving.
            bool finalStep=(phase==MovePhase.Moving || phase==MovePhase.Braking) && !Locked;
            if(!Navigation.Ready || (finalStep ? !Navigation.CheckFinalSegment() : Navigation.InvalidPath))
            {
                if(Locked)Interlock();else Fail(MoveReason.NoCompletePath);
                return;
            }
            float dt=Time.deltaTime;
            age+=dt;
            speed=motor?motor.AppliedSpeed:0;
            if(!motor || !motor.isActiveAndEnabled || !animator || !animator.isActiveAndEnabled || animator.speed<=0 ||
               Time.frameCount-motor.LastFrame>2)
            {
                stalled+=dt;
                if(stalled>.4f){if(Locked)Interlock();else Fail(MoveReason.AnimationStalled);}
                return;
            }
            stalled=0;
            if(Following && FollowFrame(dt))return;
            if(settling)
            {
                if(speed<.05f && playback.Resting)
                    rest+=dt;
                else rest=0;
                if(rest>=.15f)
                {
                    if(cancel)Finish(MoveOutcome.Cancelled);
                    else if(pending!=MoveReason.None)Fail(pending);
                    else if(Following && (follow.Yielding || follow.Facing || route.Stage==Transit.None))Hold();
                    else if(!OnGoal)Fail(MoveReason.AlignmentFailed);
                    else if(route.Stage==Transit.Approach)
                    {
                        settling=false;
                        float turnToExit=route.ExitAngle;
                        if(Mathf.Abs(turnToExit)>=18)Turn(turnToExit,false);
                        else{route.WaitAtLine();Enter(MovePhase.WaitingForCrossing);}
                    }
                    else if(AngleError>AngleLimit){settling=false;Plan();}
                    else Finish(MoveOutcome.Succeeded);
                }
                else if(age>1.5f)Fail(MoveReason.AnimationStalled);
                return;
            }
            if(Walking && phase!=MovePhase.Braking)
            {
                progress+=dt;
                bool movingGoal = tracking;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                movingGoal |= active == reviewHandle;
#endif
                if(movingGoal?Distance(travelOrigin,transform.position)>.08f:previousDistance-Navigation.Remaining>.04f)
                {
                    travelOrigin=transform.position;
                    previousDistance=Navigation.Remaining;
                    progress=0;
                }
                if(progress>3f){Fail(MoveReason.Blocked);return;}
                // Keep the original path and timeout while a physical obstacle
                // prevents another step. Railway holds and exits have their own rules.
                if(phase==MovePhase.Moving && route.Stage!=Transit.Exit && !cancel &&
                   (blockedPose || (progress>.22f && speed<.05f && Navigation.CornerDistance>.14f)))
                {
                    var direction=Navigation.Steering;
                    if(direction.sqrMagnitude>.01f &&
                       !Navigation.ClearCorridor(transform.position,transform.position+direction*.12f))
                    {
                        if(!blockedPose)
                        {
                            blockedPose=true;
                            Navigation.SetSpeed(0);
                            playback.Idle();
                        }
                        return;
                    }
                    if(blockedPose){playback.Clear();Enter(MovePhase.Planning);}
                }
                if(blockedPose && cancel){Settle();return;}
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(testPace>0)
            {
                if(cancel || OnGoal){Finish(cancel?MoveOutcome.Cancelled:MoveOutcome.Succeeded);return;}
                if(phase==MovePhase.Planning)Forward(0,false);
                Pace(testPace);
            }
            else
#endif
            if(phase==MovePhase.Holding && cancel)Finish(MoveOutcome.Cancelled);
            else if (route.Stage == Transit.Wait || route.Stage == Transit.Exit) UpdateCrossing(dt);
            else if (Turning) UpdateTurn();
            else if(phase==MovePhase.Planning)Plan();
            else if(Walking)UpdateTravel();
            if(ticket!=active)return;
            plannedId=ticket.RequestId;
            planFrame=Time.frameCount;
        }
    }
}
