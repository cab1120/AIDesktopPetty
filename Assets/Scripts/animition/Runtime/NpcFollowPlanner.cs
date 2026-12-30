using UnityEngine;
using static Sakuramachi.Town.NpcGaitPlanner;

namespace Sakuramachi.Town
{
    // A follow decision does not own the request, set a path or play an animation.
    internal enum FollowAction { Continue, Wait, Yield, Face, Interrupt, Plan, Redirect, NoPath, Lost }

    internal sealed class NpcFollowPlanner
    {
        readonly Transform actor;
        readonly INpcPathQuery paths;
        Transform target;
        INpcFollowSource source;
        INpcCrossing gate;

        internal NpcFollowPlanner(Transform actor, INpcPathQuery paths)
        {
            this.actor = actor;
            this.paths = paths;
        }

        internal void Begin(Transform player, INpcFollowSource feed, INpcCrossing crossing)
        {
            target = player;
            source = feed;
            gate = crossing;
            RendezvousExtra = 0;
            repath = 0;
            ResetTrail();
            Hold();
        }

        internal void End()
        {
            target = null;
            source = null;
            gate = null;
            PlannedPace = SideOffset = RendezvousExtra = 0;
            FollowAim = default;
        }

        internal bool Tracking => intent == Intent.Track;
        internal bool Yielding => intent == Intent.Yield;
        internal float FaceAngle { get; private set; }
        internal bool Facing { get; private set; }

        internal void Hold()
        {
            intent = Intent.Hold;
            Facing = false;
            PlannedPace = lookAge = 0;
        }

        internal void Yield()
        {
            intent = Intent.Yield;
            lookAge = 0;
        }

        enum Intent { Hold, Track, Meet, Yield }
        public float SideOffset {get;private set;}
        public float PlannedPace {get;private set;}
        public float RendezvousExtra {get;private set;}
        public Vector3 FollowAim {get;private set;}
        Intent intent;
        readonly Vector3[] trail=new Vector3[128];
        readonly RaycastHit[] sight=new RaycastHit[32];
        int head,historyCount,history;
        float lookAge,sideTime,slowTime,repath,changeTime,viewSign;
        Vector3 last,velocity,forward,anchor,face;
        bool Paused => source!=null && source.Player==target && source.InFlight;
        int Version => source!=null && source.Player==target ? source.HistoryVersion:0;
        bool Lost => !target || !target.gameObject.activeInHierarchy;

        void ResetTrail()
        {
            last=target.position;
            history=Version;
            historyCount=1;head=0;
            trail[head]=last;
            forward=Flat(target.forward).normalized;
            if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
            velocity=Vector3.zero;
            lookAge=sideTime=changeTime=0;
            slowTime=1;
            SideOffset=0;
        }

        void SamplePlayer(float dt)
        {
            var p=target.position;
            var delta=Flat(p-last);
            velocity=Vector3.Lerp(velocity,delta/dt,1-Mathf.Exp(-dt/.08f));
            last=p;
            slowTime=delta.magnitude/dt<.15f?slowTime+dt:0;
            if(Distance(p,trail[head])<.04f)return;
            if(velocity.magnitude>.45f)
            {
                float dot=Vector3.Dot(velocity.normalized,forward);
                changeTime=dot<.65f?changeTime+Distance(p,trail[head])/velocity.magnitude:0;
                if(dot>=.65f || changeTime>.35f)forward=velocity.normalized;
            }
            head=(head+1)%trail.Length;
            trail[head]=p;
            historyCount=Mathf.Min(historyCount+1,trail.Length);
        }

        Vector3 Behind(float metres,out Vector3 tangent)
        {
            Vector3 b=last;
            tangent=forward;
            for(int i=0;i<historyCount;i++)
            {
                var a=trail[(head-i+trail.Length)%trail.Length];
                float length=Distance(a,b);
                if(length>=metres)
                {
                    Vector3 dir=Flat(b-a).normalized;
                    if(Vector3.Dot(dir,forward)>-.1f)tangent=dir;
                    return Vector3.Lerp(b,a,metres/length);
                }
                metres-=length;
                b=a;
            }
            return b-forward*metres;
        }

        bool Sees(Vector3 from,Vector3 player)
        {
            Vector3 eye=from+Vector3.up*1.39f;
            var ray=player+Vector3.up*1.22f-eye;
            int n=Physics.RaycastNonAlloc(eye,ray.normalized,sight,ray.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(n==sight.Length)return false;
            for(int i=0;i<n;i++)
            {
                var hit=sight[i].transform;
                if(!hit.IsChildOf(actor) && !hit.IsChildOf(target))return false;
            }
            return true;
        }

        bool Hazard(Vector3 p) => gate!=null && gate.IsHazard(p);
        bool Opposite(Vector3 p) => gate!=null && gate.Split(actor.position,p,out _,out _);

        bool Meet()
        {
            Vector3 f=source!=null && source.Player==target ?
                Flat(source.ViewForward):Flat(target.forward);
            if(f.sqrMagnitude<.01f)f=Flat(target.forward);
            f.Normalize();
            Vector3 toward=Flat(actor.position-last).normalized;
            Vector3 best=default,nearest=default;
            float cost=float.PositiveInfinity,baseline=float.PositiveInfinity;
            bool Eligible(Vector3 dir,out Vector3 p,out float l)
            {
                return paths.Candidate(last+dir*1.6f,last,out p,out l) &&
                    !Hazard(p) && Opposite(p)==Opposite(last) && Sees(p,last);
            }
            for(int i=-1;i<12;i++)
            {
                Vector3 dir=i<0?toward:Quaternion.AngleAxis(i*30,Vector3.up)*f;
                if(!Eligible(dir,out var p,out float l) || l>=baseline)continue;
                baseline=l;nearest=p;
            }
            if(float.IsInfinity(baseline))return false;
            for(int i=-1;i<=1;i+=2)
            {
                Vector3 dir=Quaternion.AngleAxis(i*25,Vector3.up)*f;
                if(!Eligible(dir,out var p,out float l) || l>baseline+1.5f || l>=cost)continue;
                best=p;cost=l;
            }
            if(float.IsInfinity(cost)){best=nearest;cost=baseline;}
            RendezvousExtra=Mathf.Max(0,cost-baseline);
            anchor=last;FollowAim=best;
            intent=Intent.Meet;
            return true;
        }

        bool Track(float elapsed, float speed)
        {
            float speedAlong=Mathf.Max(0,Vector3.Dot(velocity,forward));
            float margin=Mathf.Lerp(1.4f,2.18f,Mathf.InverseLerp(1.4f,3.2f,speedAlong));
            var trailPoint=Behind(margin,out var direction);
            Vector3 right=Vector3.Cross(Vector3.up,direction);
            var lateral=trailPoint+right*.75f;
            // A side lane that ends before the next two footfalls is already too
            // short. Check from our own longitudinal position as well as the slot
            // so that a runner cannot swing into the entrance or exit kerb.
            float preview=Mathf.Clamp(Mathf.Max(speedAlong,speed)*1.10f,1.55f,3.8f);
            Vector3 behindSlot=lateral-direction*Mathf.Clamp(Vector3.Dot(lateral-actor.position,direction),0,3);
            bool space=!Hazard(lateral) && paths.ClearCorridor(trailPoint,lateral) &&
                paths.ClearCorridor(behindSlot,lateral+direction*preview);
            sideTime=space?sideTime+elapsed:0;
            SideOffset=space && sideTime>=.45f?Mathf.MoveTowards(SideOffset,.75f,elapsed*1.05f):0;
            if(SideOffset==0)
            {
                margin+=.30f;
                trailPoint=Behind(margin,out direction);
            }
            var wanted=trailPoint+right*SideOffset;
            // Keep the steering point ahead of the desired formation. Only a
            // co-linear stretch has a meaningful longitudinal speed error.
            float d=Distance(actor.position,last);
            float error=Vector3.Dot(Flat(wanted-actor.position),direction);
            bool straight=!Opposite(last) && d<8 && !Hazard(wanted) &&
                paths.ClearCorridor(actor.position,wanted);
            float cap=d>4?3.93f:3.2f;
            PlannedPace=straight?Mathf.Clamp(speedAlong+.7f*error,.48f,cap):
                Mathf.Clamp(speedAlong+(d>4?.73f:0),1.2f,cap);
            var look=Behind(Mathf.Max(.83f,margin-.95f),out _)+right*SideOffset;
            if(!Hazard(look) && paths.ClearCorridor(wanted,look))wanted=look;
            if(Hazard(wanted) || !paths.Candidate(wanted,last,out var ground,out _))
            {
                wanted=Behind(margin,out _);
                if(Hazard(wanted) || !paths.Candidate(wanted,last,out ground,out _))return false;
            }
            FollowAim=ground;
            repath=0;
            return true;
        }

        void Observe(float dt,Vector3 to)
        {
            if(to.magnitude<.35f || velocity.magnitude>1.8f || !Sees(actor.position,last))
            {lookAge=0;return;}
            float gap=Vector3.SignedAngle(actor.forward,to,Vector3.up);
            if(Mathf.Abs(gap)<45f){lookAge=0;return;}
            if(Mathf.Sign(gap)!=viewSign && Mathf.Abs(gap)<165)lookAge=0;
            viewSign=Mathf.Sign(gap);
            lookAge+=dt;
            if(lookAge<.30f)return;
            Facing=true;
            face=to.normalized;
            FaceAngle=gap;
        }

        // Ask for a route only when the slot changes enough. On an approach,
        // keep the verified wait line while the target remains across the rail.
        FollowAction TrackChange(Vector3 destination, Transit transit)
        {
            if (Tracking && (Distance(FollowAim, destination) < .09f ||
                (transit == Transit.Approach && Opposite(FollowAim))))
                return FollowAction.Continue;
            intent = Intent.Track;
            return FollowAction.Redirect;
        }

        internal FollowAction Evaluate(float dt, float speed, MovePhase phase, bool settling,
            bool locked, bool ending, Transit transit, bool guided, Vector3 destination)
        {
            if (Lost) return FollowAction.Lost;
            bool reset = Version != history || Distance(target.position, last) > Mathf.Max(1, dt * 6);
            if (reset) ResetTrail();
            else if (!Paused) SamplePlayer(dt);
            if (locked || ending) return FollowAction.Continue;
            if (Paused || reset)
                return phase == MovePhase.Holding ? FollowAction.Wait : FollowAction.Yield;
            if (settling || Yielding) return FollowAction.Continue;

            var to = Flat(last - actor.position);
            float d = to.magnitude;
            float toward = Vector3.Dot(velocity, to.normalized);
            float time = Mathf.Clamp(-Vector3.Dot(to, velocity) / Mathf.Max(.01f, velocity.sqrMagnitude), 0, 1.1f);
            bool approach = toward < -.38f && (to + velocity * time).magnitude < 1.5f;
            if (phase == MovePhase.Turning && Facing)
            {
                bool interrupt = approach || !Sees(actor.position, last) || Vector3.Angle(face, to) > 45f;
                return interrupt ? FollowAction.Interrupt : FollowAction.Continue;
            }
            if (phase == MovePhase.Holding)
            {
                if (approach || Hazard(last)) { lookAge = 0; return FollowAction.Wait; }
                if (d <= 2.5f)
                {
                    Observe(dt, to);
                    return Facing ? FollowAction.Face : FollowAction.Wait;
                }
                lookAge = 0;
                if (slowTime > .16f ? !Meet() : !Track(.1f, speed))
                    return d < 3 ? FollowAction.Wait : FollowAction.NoPath;
                if (intent != Intent.Meet) intent = Intent.Track;
                return FollowAction.Plan;
            }
            if (approach || (d <= 2.5f && (Opposite(last) || !Sees(actor.position, last))) ||
                (transit != Transit.None && !Opposite(last)) ||
                (intent == Intent.Meet && Distance(anchor, last) > .32f))
                return FollowAction.Yield;
            if (!Tracking || phase == MovePhase.Braking) return FollowAction.Continue;
            if (slowTime > .16f || d < 1.05f)
            {
                if (d <= 2.5f || transit == Transit.Exit || Hazard(last)) return FollowAction.Yield;
                if (transit == Transit.None) return Meet() ? FollowAction.Redirect : FollowAction.NoPath;
                intent = Intent.Meet;
                anchor = last;
                return FollowAction.Continue;
            }
            repath += dt;
            if (repath >= .11f && transit != Transit.Wait && transit != Transit.Exit && !Hazard(last) && !guided)
            {
                if (!Track(repath, speed)) return d <= 2.5f ? FollowAction.Yield : FollowAction.NoPath;
                return TrackChange(destination, transit);
            }
            return FollowAction.Continue;
        }
    }
}
