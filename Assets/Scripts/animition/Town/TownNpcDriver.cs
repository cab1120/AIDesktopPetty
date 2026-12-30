using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Playables;
using AIDesktopPetty.Art.Scenes;

namespace Sakuramachi.Town
{
    // Only this adapter knows about the town. The station's actor pipeline is separate.
    [DefaultExecutionOrder(-320),DisallowMultipleComponent]
    public sealed class TownNpcDriver : MonoBehaviour, INpcCrossing, INpcFollowSource
    {
        public TownWalker walker;
        public PlayableDirector clock;
        public SakuramachiSceneLoop railway;
        public NavMeshData ground;
        public NpcLocomotion actor;
        public Transform home,near,far;
        NavMeshDataInstance surface;
        public INpcLocomotion Motion => actor;
        public Transform Player => walker?walker.transform:null;
        public bool InFlight => walker && walker.InFlight;
        public int HistoryVersion => walker?walker.HistoryVersion:-1;
        public Vector3 ViewForward => walker && walker.view?walker.view.transform.forward:Vector3.zero;


#if UNITY_EDITOR
        MoveHandle preview;
        void Preview(MoveRequest movement)
        {
            if(!Application.isPlaying || !isActiveAndEnabled || !actor)return;
            var reply=Motion.TryStart(movement,result=>
            {
                if(preview==result.Handle)preview=null;
                Debug.Log($"D14 preview {result.RequestId} {result.Outcome} {result.Reason} yaw error {result.AngleError:F2}",this);
            });
            if(reply.Status==StartStatus.Accepted)preview=reply.Handle;
            else Debug.Log($"D14 preview {reply.Status}",this);
        }
        [ContextMenu("D14/Go to near sign")]
        void Near() => Preview(MoveRequest.To(near.position,near.eulerAngles.y));
        [ContextMenu("D14/Go to bus stop")]
        void Far() => Preview(MoveRequest.To(far.position,far.eulerAngles.y));
        [ContextMenu("D14/Go home")]
        void Home() => Preview(MoveRequest.To(home.position,home.eulerAngles.y));
        [ContextMenu("D14/Follow Walker")]
        void Follow() => Preview(MoveRequest.Follow(Player));
        [ContextMenu("D14/Cancel preview")]
        void CancelPreview()
        {
            if(preview!=null && actor)Motion.Cancel(preview);
        }
#endif

        public Transform southWait,northWait,southEnter,northEnter;
        double lastClock,previousDelta,stableSeconds,clockSkew;
        const double FrameErrorLimit=.010, RelativeErrorLimit=.125, DriftLimit=.020;
        const double StableFrameLimit=.10, EntryWarmup=.50;
        bool continuous;
        Bounds trainEnvelope;
        bool hasTrainBounds;
        public double Seconds => clock ? clock.time%SakuramachiSceneLoop.CycleSeconds : -1;

        int clockFrame;
        public static bool ClockStep(double before,double now,double elapsed)
        {
            double skew=0;
            return ClockStep(before,now,elapsed,ref skew);
        }

        // Compare two clocks for the same frame, including the normal 180 -> 0 wrap.
        // Signed drift cancels timing jitter but exposes a sustained small rate error.
        public static bool ClockStep(double before,double now,double elapsed,ref double skew)
        {
            double passed=now-before;
            if(passed< -90)passed+=SakuramachiSceneLoop.CycleSeconds;
            double residual=passed-elapsed;
            double limit=System.Math.Min(FrameErrorLimit,elapsed*RelativeErrorLimit);
            bool valid=elapsed>0 && elapsed<SakuramachiSceneLoop.CycleSeconds && passed>0 &&
                       System.Math.Abs(residual)<=limit && System.Math.Abs(skew+residual)<=DriftLimit;
            skew=valid?skew+residual:0;
            return valid;
        }
        internal static double StableWindow(double previous,double delta,bool matched)
        {
            if(!matched || !(delta>0 && delta<=StableFrameLimit))return 0;
            return System.Math.Min(EntryWarmup,previous+delta);
        }
        public static bool EnoughTime(double time,float metres,bool entered)
        {
            return time>=25 && SakuramachiSceneLoop.CycleSeconds-time>=metres/.85f+(entered?.8f:2.5f);
        }
        void Update()
        {
            if(!clock)return;
            // Director evaluates after Update. These two samples bracket the
            // previous frame, even if this frame takes much longer to render.
            double now=Seconds;
            if(clockFrame!=Time.frameCount-1)previousDelta=0;
            continuous=ClockStep(lastClock,now,previousDelta,ref clockSkew);
            stableSeconds=StableWindow(stableSeconds,previousDelta,continuous &&
                clock.state==PlayState.Playing && Mathf.Approximately(Time.timeScale,1f));
            lastClock=now;
            previousDelta=Time.unscaledDeltaTime;
            clockFrame=Time.frameCount;
        }

        void MeasureTrain()
        {
            hasTrainBounds=false;
            var train=railway.train;
            foreach(var r in train.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b=r.localBounds;
                var m=railway.railwayFrame.worldToLocalMatrix*r.transform.localToWorldMatrix;
                for(int i=0;i<8;i++)
                {
                    var corner=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?1:-1,(i&2)==0?1:-1,(i&4)==0?1:-1));
                    var p=m.MultiplyPoint3x4(corner)-railway.railwayFrame.InverseTransformPoint(train.position);
                    if(!hasTrainBounds){trainEnvelope=new Bounds(p,Vector3.zero);hasTrainBounds=true;}
                    else trainEnvelope.Encapsulate(p);
                }
            }
        }

        public bool IsHazard(Vector3 point)
        {
            return point.z>=southEnter.position.z && point.z<=northEnter.position.z;
        }

        public bool Split(Vector3 from,Vector3 destination,out Vector3 wait,out Vector3 exit)
        {
            bool northbound=from.z<southEnter.position.z;
            wait=(northbound?southWait:northWait).position;
            exit=(northbound?northWait:southWait).position;
            return northbound?destination.z>northEnter.position.z:destination.z<southEnter.position.z;
        }

        // The shortest path hugs the inner retaining wall of the ramp. These
        // two guide points leave room for a walking-speed arc on the flat landing.
        public bool Landing(Vector3 from,Vector3 to,int index,out Vector3 point)
        {
            point=default;
            // Keep the bus-stop approach clear of the convex kerb at the shop corner.
            if(index==0 && from.z>northEnter.position.z && to.z>northEnter.position.z &&
               ((from.z<1 && to.z>17 && to.x> -13) || (to.z<1 && from.z>17 && from.x> -13)))
            {
                point=new Vector3(-15.05f,.08f,18.23f);
                return true;
            }
            if(index>1 || from.z>southEnter.position.z || to.z>southEnter.position.z)return false;
            bool towardsPlatform=to.y>.8f && from.y<.35f;
            bool fromPlatform=from.y>.8f && to.y<.35f;
            if(!towardsPlatform && !fromPlatform)return false;
            bool bottom=(index==0)==towardsPlatform;
            point=bottom?new Vector3(-24.82f,.08f,-9.1f):new Vector3(-24.82f,.08f,-12.05f);
            return true;
        }

        public bool Cleared(Vector3 p,Vector3 exit)
        {
            return exit.z>northEnter.position.z?p.z>northEnter.position.z:p.z<southEnter.position.z;
        }

        public bool Window(float metres,bool entered)
        {
            if(!isActiveAndEnabled || !clock || !railway || !railway.enabled || !hasTrainBounds ||
               clock.state!=PlayState.Playing || clock.timeUpdateMode!=DirectorUpdateMode.UnscaledGameTime ||
               !continuous || !Mathf.Approximately(Time.timeScale,1f))return false;
            double time=Seconds;
            // OnAnimatorMove can see the current Director tick. Revalidate
            // that tick against this frame without advancing the stored sample.
            double dt=Time.unscaledDeltaTime;
            if(clockFrame!=Time.frameCount || !(dt>0) || dt>=SakuramachiSceneLoop.CycleSeconds)return false;
            if(!entered && (stableSeconds<EntryWarmup || dt>StableFrameLimit))return false;
            bool evaluated=time!=lastClock;
            double previewSkew=clockSkew;
            if(evaluated && !ClockStep(lastClock,time,dt,ref previewSkew))return false;
            // Update may run before the Director tick. Reserve its pending time, never
            // predict that a closed gate will open. Never carry a crossing into a new cycle.
            double latest=evaluated?time:time+dt;
            if(time<25 || (entered && time<lastClock) || !EnoughTime(latest,metres,entered))return false;
            // After the station stop the train only travels in +X. Reject a deck
            // still covered by any part of its carriages, including the tail.
            if(time<SakuramachiSceneLoop.HiddenTime)
            {
                var origin=railway.railwayFrame;
                float tail=origin.InverseTransformPoint(railway.train.position).x+trainEnvelope.min.x;
                float deck=origin.InverseTransformPoint(southWait.position).x;
                if(tail<deck+1.75f+.3f)return false;
            }
            foreach(var gate in railway.gates)
                if(!gate.hinge || Quaternion.Angle(gate.hinge.localRotation,Quaternion.Euler(gate.raisedEuler))>.5f)return false;
            return true;
        }

        void OnEnable()
        {
            if(!ground || !actor || !walker || !clock || !railway || !home || !near || !far ||
               !southWait || !northWait || !southEnter || !northEnter)
            {
                Debug.LogError("D14 town bindings incomplete",this);
                enabled=false;
                return;
            }
            continuous=false;lastClock=previousDelta=stableSeconds=clockSkew=0;clockFrame=-1;
            MeasureTrain();
            actor.CrossingGate=this;
            actor.FollowSource=this;
            surface=NavMesh.AddNavMeshData(ground);
            if(!surface.valid){enabled=false;return;}
            var agent=actor.GetComponent<NavMeshAgent>();
            agent.updatePosition=agent.updateRotation=agent.updateUpAxis=false;
            agent.autoTraverseOffMeshLink=false;
            agent.enabled=true;
            actor.enabled=true;
        }

        void OnDisable()
        {
            if(actor)
            {
                actor.enabled=false;
                actor.GetComponent<NavMeshAgent>().enabled=false;
            }
            if(surface.valid)surface.Remove();
        }
    }
}
