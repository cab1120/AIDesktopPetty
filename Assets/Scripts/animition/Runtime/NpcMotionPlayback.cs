using UnityEngine;
using static Sakuramachi.Town.NpcGaitPlanner;
using Take = Sakuramachi.Town.NpcMotionProfile.Take;

namespace Sakuramachi.Town
{
    // Owns Animator state and clip progress. All times passed to fixed fades are seconds.
    internal sealed class NpcMotionPlayback
    {
        readonly Animator animator;
        readonly NpcMotionProfile profile;
        Take turn, step;
        float turnAngle, consumed, phaseOffset, lead, stepRate;
        bool shortEntry, freeWalk;
        float firstLanding, secondLift, secondLanding;
        float coastSpeed = -1;
        internal bool SwingRight { get; private set; }
        internal bool Starting => step != null;
        internal static bool RestPose(AnimatorStateInfo state) =>
            state.IsName("Base Layer.Breathing") || state.IsName("Base Layer.Idle");

        // Let movement settle on its original clock. The upper body continues
        // releasing into the breath after the feet have stopped.
        internal bool Resting
        {
            get
            {
                var current = animator.GetCurrentAnimatorStateInfo(0);
                if (!animator.IsInTransition(0)) return RestPose(current);
                if (!RestPose(animator.GetNextAnimatorStateInfo(0))) return false;
                var transition = animator.GetAnimatorTransitionInfo(0);
                return RestPose(current) || transition.normalizedTime * transition.duration >= profile.blendSeconds;
            }
        }
        internal float Phase => Mathf.Repeat(TargetState().normalizedTime, 1);
        internal float StepTimeout => (step.length - phaseOffset) / stepRate + .65f;
        internal float StartTimeout => step.length / stepRate + .55f;
        internal float TurnTimeout => turn.length + .45f;

        internal NpcMotionPlayback(Animator animator, NpcMotionProfile profile)
        {
            this.animator = animator;
            this.profile = profile;
        }

        internal void UpdateLead(float dt, bool active)
        {
            if (!animator || animator.layerCount <= 1) return;
            lead -= dt;
            float target = lead > 0 && active ? .24f : 0;
            animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), target, dt * 1.7f));
        }

        // Return the supporting shoes and clearance for the other shoe from
        // the same clip clock. The contact table is measured on this avatar.
        internal int Contact(float age, bool braking, out bool right, out float lift, out float toeRoll)
        {
            right = SwingRight;
            toeRoll = 0;
            lift = 0;
            if (!freeWalk || !braking)
            {
                if (shortEntry && age < .25f && (braking || step == null && turn == null))
                    lift = .062f * Mathf.Sin(Mathf.PI * age / .25f);
                return 0;
            }

            float t = TargetState().normalizedTime;
            if (t >= secondLanding) return 3;
            if (t >= secondLift)
            {
                right = false;
                float u = Mathf.InverseLerp(secondLift, secondLanding, t);
                lift = .035f * Mathf.Sin(Mathf.PI * u);
                return 2;
            }
            // Let the heel roll out before the toe leaves the ground. A hard
            // switch here would release the old ankle anchor in one frame.
            toeRoll = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(firstLanding * .64f, secondLift, t));
            if (t >= firstLanding) return 3;
            right = true;
            // Unity starts the destination clock at zero on the first blended
            // frame even though the outgoing pose has already moved this tick.
            float progress = Mathf.Clamp01(t / firstLanding);
            float elapsed = Mathf.Clamp01((age + Time.deltaTime) * stepRate / (step.length * firstLanding));
            progress = Mathf.Lerp(elapsed, progress, progress);
            lift = .068f * Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(Mathf.PI * progress)));
            return 1;
        }

        internal void Clear()
        {
            turn = step = null;
            shortEntry = freeWalk = false;
            coastSpeed = -1;
        }

        internal void Idle()
        {
            Clear();
            if (RestPose(TargetState())) return;
            animator.CrossFadeInFixedTime("Base Layer.Breathing", .42f, 0, 0);
        }

        internal bool StepDone(bool braking)
        {
            var state = TargetState();
            return Is(state, step) && state.normalizedTime >= (braking ? .97f : 1f - .10f * stepRate / step.length);
        }

        internal bool TurnDone(bool interrupt, out bool stopped)
        {
            var state = TargetState();
            int sample = Mathf.Clamp(Mathf.RoundToInt(state.normalizedTime * (turn.contact.Length - 1)), 0, turn.contact.Length - 1);
            stopped = interrupt && Is(state, turn) && !animator.IsInTransition(0) && turn.contact[sample] == 3;
            return stopped || Is(state, turn) && state.normalizedTime > .93f && consumed >= .999f;
        }

        internal float TurnIncrement()
        {
            if(turn==null)return 0;
            var state=TargetState();
            return state.shortNameHash==Animator.StringToHash(turn.name)
                ? AdvanceTurn(turn,state.normalizedTime*turn.length,turnAngle,ref consumed):0;
        }

        AnimatorStateInfo TargetState() => animator.IsInTransition(0)?animator.GetNextAnimatorStateInfo(0):animator.GetCurrentAnimatorStateInfo(0);
        static bool Is(AnimatorStateInfo info,Take take) => take!=null && info.shortNameHash==Animator.StringToHash(take.name);

        internal void Turn(float angle)
        {
            turnAngle=angle;
            if(animator.layerCount>1)
            {
                animator.Play(angle<0?"TurnLead.LookLeft":"TurnLead.LookRight",1,0);
                lead=.22f;
            }
            string side=angle<0?"Left":"Right";
            turn=profile.Find("Turn"+side+(Mathf.Abs(angle)>134?"_180":"_90"));
            consumed=0;step=null;
            animator.SetFloat("TurnRate",1.1f);
            animator.CrossFadeInFixedTime("Base Layer."+turn.name,.12f,0,0);
        }

        internal void StartStep(Take start, bool running)
        {
            step = start;
            stepRate = running ? .86f : 1.08f;
            animator.SetFloat("StepRate", stepRate);
            animator.CrossFadeInFixedTime("Base Layer." + step.name, .26f, 0, 0);
        }

        internal float LoopEntry(bool running) =>
            -.10f * stepRate / (running ? .733f : 1.333f) - (running ? profile.runOffset : 0);

        internal void Forward(float phase, bool fast, bool canLift)
        {
            shortEntry = step == null && !fast && canLift;
            SwingRight = Mathf.Repeat(.256f - phase, 1) < .5f;
            step = turn = null;
            float g=fast?1:0;
            animator.SetFloat("Gait",g);
            animator.SetFloat("GaitRate",(fast?profile.run:profile.walk)/profile.NaturalSpeed(g));
            // A normalized fade inherits the long Idle cycle, swallowing
            // most of the first step. Fixed fades use seconds for both arguments.
            float period=profile.Find(fast?"Run02":"Walk01").length/animator.GetFloat("GaitRate");
            animator.CrossFadeInFixedTime("Base Layer.Forward",shortEntry?.21f:profile.blendSeconds,0,
                Mathf.Repeat(phase,1)*period);
        }

        internal bool Brake(float distance, bool cancel, bool freeStop, bool fromRest, float entrySpeed)
        {
            bool fast = animator.GetFloat("Gait") > .55f && (cancel || distance > .78f);
            var info = TargetState();
            bool forward = info.shortNameHash == Animator.StringToHash("Forward");
            float phaseNow = forward ? Mathf.Repeat(info.normalizedTime + (fast ? profile.runOffset : 0), 1) : 0;
            step = Stop(profile, fast, distance, phaseNow, freeStop, out phaseOffset);
            coastSpeed = entrySpeed >= 0 && forward && !fast ? Mathf.Min(entrySpeed, profile.walk) : -1;
            freeWalk = freeStop && forward && !fast;
            shortEntry = fromRest;
            var walk = profile.Find("Walk01");
            if (freeWalk)
            {
                float fade = StopBlend(phaseNow, 0, walk.length, step.length / 1.06f);
                phaseOffset = WalkStopEntry(walk, step, phaseNow, animator.GetFloat("GaitRate"), fade);
                var contacts = step.contact;
                int rightOnly = System.Array.IndexOf(contacts, 2);
                float samples = contacts.Length - 1;
                firstLanding = System.Array.IndexOf(contacts, 3, 1) / samples;
                secondLift = rightOnly / samples;
                secondLanding = System.Array.IndexOf(contacts, 3, Mathf.Max(0, rightOnly)) / samples;
                freeWalk = firstLanding > 0 && firstLanding < secondLift && secondLift < secondLanding;
            }
            bool swingThrough = freeWalk && phaseOffset == 0 && coastSpeed < 0;
            SwingRight = swingThrough || step.Sample(step.right, phaseOffset + .18f) < step.Sample(step.left, phaseOffset + .18f);
            const float swingTempo = .72f;
            stepRate = fast ? .88f : swingThrough ? 1.06f * swingTempo : 1.06f;
            animator.SetFloat("StepRate", stepRate);
            float blend = shortEntry ? .20f : fast && freeStop ? .22f : .115f;
            if (coastSpeed >= 0) blend = .16f;
            else if (!fast && step == profile.Find("Walk01_StopShort") && forward)
                blend = StopBlend(phaseNow, phaseOffset, walk.length, (step.length - phaseOffset) / stepRate);
            if (swingThrough)
            {
                animator.SetFloat("GaitRate", animator.GetFloat("GaitRate") * swingTempo);
                blend /= swingTempo;
            }
            animator.CrossFadeInFixedTime("Base Layer." + step.name, blend, 0, phaseOffset);
            return fast;
        }

        internal float LimitStop(float stride, float dt)
        {
            if (coastSpeed < 0 || step == null) return stride;
            // During the fade the two root curves can briefly exceed both clips.
            // Never add travel or accumulate unpaid distance after a free stop.
            var state = TargetState();
            float t = Mathf.InverseLerp(phaseOffset, step.length * .87f, state.normalizedTime * step.length);
            float limit = coastSpeed * (1 - Mathf.SmoothStep(0, 1, t));
            return Mathf.Min(stride, limit * dt);
        }

        internal float CorrectStride(float stride, float dt, float distance)
        {
            if (coastSpeed >= 0 || step == null || stride <= 0) return stride;
            var info = TargetState();
            if (!Is(info, step)) return stride;
            float sec = info.normalizedTime * step.length;
            float remaining = Mathf.Max(0, step.displacement.z - step.Sample(step.forward, sec));
            return Stride(stride, dt, distance, remaining);
        }

        internal float Pace(float desired, bool tracking, float dt)
        {
            float gait=Mathf.MoveTowards(animator.GetFloat("Gait"),Weight(desired),dt/.3f);
            animator.SetFloat("Gait",gait);
            float pace=Mathf.Min(desired+1.9f*gait,Mathf.Lerp(profile.walk,Mathf.Max(desired,profile.run),gait));
            if(tracking)pace=Mathf.Min(pace,desired);
            animator.SetFloat("GaitRate",Mathf.Clamp(pace/profile.NaturalSpeed(gait),.55f,1.35f));
            return pace;
        }
    }
}
