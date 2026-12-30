using UnityEngine;
using static Sakuramachi.Town.NpcGaitPlanner;

namespace Sakuramachi.Town
{
    // Valid only during this frame's Animator evaluation. No target or request API.
    internal readonly struct MotionStep
    {
        internal readonly NpcMotionPlayback Playback;
        internal readonly NpcNavigation Navigation;
        internal readonly NpcRoute Route;
        internal readonly bool Turning, Braking, FreeStop, Ending;
        internal readonly float Age;

        internal MotionStep(NpcMotionPlayback playback, NpcNavigation navigation, NpcRoute route,
            bool turning, bool braking, bool freeStop, bool ending, float age)
        {
            Playback = playback;
            Navigation = navigation;
            Route = route;
            Turning = turning;
            Braking = braking;
            FreeStop = freeStop;
            Ending = ending;
            Age = age;
        }
    }

    [DisallowMultipleComponent,RequireComponent(typeof(Animator))]
    public sealed class NpcRootMotion : MonoBehaviour
    {
        public NpcLocomotion Owner;
        public NpcMotionProfile Profile;
        public Vector3 RawDelta {get;private set;}
        public Vector3 AppliedDelta {get;private set;}
        public Vector3 Correction {get;private set;}
        public int LastFrame {get;private set;}
        public float AppliedSpeed {get;private set;}
        public Animator Animator {get;private set;}

        void Awake() => Animator=GetComponent<Animator>();


        struct FootPlant
        {
            public Pose? anchor;
            public Pose last;
            public float engagement, release;
        }
        FootPlant left, rightFoot;
        void OnDisable() => left = rightFoot = default;

        void PlaceFoot(AvatarIKGoal foot, ref FootPlant plant, bool supporting, float lift, float roll = 0)
        {
            // Blend the actual IK solve as a foot enters/leaves control. Even a
            // matching contact direction can have a different retargeted ankle.
            bool active = supporting || lift > 0;
            float fade = active ? .095f : Profile.blendSeconds;
            plant.engagement = Mathf.MoveTowards(plant.engagement, active ? 1 : 0, Time.deltaTime / fade);
            if (plant.engagement <= 0) { plant = default; return; }
            float influence = Mathf.SmoothStep(0, 1, plant.engagement);
            Vector3 point = Animator.GetIKPosition(foot);
            if (supporting)
            {
                if (!plant.anchor.HasValue)
                {
                    // A level shoe has its IK handle one sole height above the floor.
                    // Retain toe-out but do not freeze a raised heel as the support.
                    var heading = Flat(Animator.GetIKRotation(foot) * Vector3.forward);
                    if (heading.sqrMagnitude < .001f) return;
                    plant.anchor = new Pose(point, Quaternion.LookRotation(heading));
                }
                Vector3 offset = Flat(plant.anchor.Value.position - point);
                if (offset.sqrMagnitude > .35f * .35f) { plant = default; return; }
                point += Vector3.ClampMagnitude(offset, .20f);
                float height = foot == AvatarIKGoal.LeftFoot ? Animator.leftFeetBottomHeight : Animator.rightFeetBottomHeight;
                point.y = Owner.transform.position.y + height;
                Quaternion rotation = plant.anchor.Value.rotation;
                if (roll > 0)
                {
                    // Rotate about the ball of the shoe, not the ankle. Releasing
                    // the position weight here would drag the toes backwards.
                    float pitch = Mathf.Max(0, Mathf.DeltaAngle(0, Animator.GetIKRotation(foot).eulerAngles.x));
                    Vector3 toe = new Vector3(0, -height, height * 1.33f);
                    Quaternion turn = Quaternion.AngleAxis(roll * pitch, Vector3.right);
                    point += rotation * (toe - turn * toe);
                    rotation *= turn;
                }
                plant.last = new Pose(point, rotation);
                plant.release = 1;
                Animator.SetIKRotationWeight(foot, influence);
                Animator.SetIKRotation(foot, rotation);
            }
            else if (plant.release > 0)
            {
                // Let the toe leave its last support point before handing the
                // ankle back to the clip. Release on the same clock as the pose.
                plant.anchor = null;
                plant.release = Mathf.MoveTowards(plant.release, 0, Time.deltaTime / Profile.blendSeconds);
                float weight = Mathf.SmoothStep(0, 1, plant.release);
                point += Vector3.ClampMagnitude(plant.last.position - point, .20f) * weight;
                Animator.SetIKRotationWeight(foot, Mathf.Min(influence, weight));
                Animator.SetIKRotation(foot, plant.last.rotation);
            }
            Animator.SetIKPositionWeight(foot, influence);
            Animator.SetIKPosition(foot, point + Vector3.up * lift);
        }

        void OnAnimatorIK(int layer)
        {
            if (layer != 0) return;
            if (!Owner || !Owner.isActiveAndEnabled) { left = rightFoot = default; return; }
            bool right = false;
            float lift = 0, toeRoll = 0;
            int contact = 0;
            if (Owner.TryGetStep(out var plan))
                contact = plan.Playback.Contact(plan.Age, plan.Braking, out right, out lift, out toeRoll);
            else if (NpcMotionPlayback.RestPose(Animator.IsInTransition(0)
                         ? Animator.GetNextAnimatorStateInfo(0) : Animator.GetCurrentAnimatorStateInfo(0)))
                contact = 3;
            PlaceFoot(AvatarIKGoal.RightFoot, ref rightFoot, (contact & 2) != 0, right ? lift : 0);
            PlaceFoot(AvatarIKGoal.LeftFoot, ref left, (contact & 1) != 0, right ? 0 : lift, toeRoll);
        }

        void OnAnimatorMove()
        {
            LastFrame=Time.frameCount;
            AppliedSpeed=0;
            RawDelta=Animator.deltaPosition;
            Correction=AppliedDelta=Vector3.zero;
            if(!Owner || !Owner.isActiveAndEnabled || Time.deltaTime<=0 || !Owner.TryGetStep(out var plan))return;
            var root=Owner.transform;
            var nav=plan.Navigation;
            float dt=Time.deltaTime;
            Vector3 step=Vector3.zero;
            float yaw=0;
            if(plan.Turning)
                yaw=plan.Playback.TurnIncrement();
            else
            {
                if(plan.Braking && nav.ReachedStopPlane)return;
                Vector3 aim=nav.Steering;
                if(aim.sqrMagnitude<.0001f)return;
                float error=Vector3.SignedAngle(root.forward,aim,Vector3.up);
                yaw=Mathf.Clamp(error,-160f*dt,160f*dt);
                // deltaPosition is a world-space displacement for this evaluation, including the blend.
                var advance=Quaternion.AngleAxis(yaw,Vector3.up)*root.forward;
                float stride=Mathf.Max(0,Vector3.Dot(Flat(RawDelta),root.forward));
                if(plan.Braking)stride=plan.Playback.LimitStop(stride,dt);
                else if(plan.Route.Stage==Transit.Exit && Animator.IsInTransition(0))
                    stride=Mathf.Min(stride,Profile.walk*dt);
                float adjusted = plan.Braking && !plan.FreeStop ?
                    plan.Playback.CorrectStride(stride, dt, nav.Remaining) : stride;
                step=advance*stride;
                float max=Mathf.Min(.15f*dt,stride*.10f);
                Correction=Vector3.ClampMagnitude(aim*adjusted-step,max);
                step+=Correction;
                step=nav.Constrain(step);
            }
            if(!Owner.CommitAllowed || !nav.Ready || !plan.Route.Permit(root.position+step, plan.Ending))return;
            root.SetPositionAndRotation(root.position+step,Quaternion.AngleAxis(yaw,Vector3.up)*root.rotation);
            AppliedDelta=step;
            AppliedSpeed=Flat(step).magnitude/dt;
            nav.Sync();
            plan.Route.NotifyCommit();
        }
    }
}
