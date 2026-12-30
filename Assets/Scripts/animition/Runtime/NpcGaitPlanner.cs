using UnityEngine;

namespace Sakuramachi.Town
{
    public static class NpcGaitPlanner
    {
        public static Vector3 Flat(Vector3 v) => new Vector3(v.x,0,v.z);
        public static float Distance(Vector3 a,Vector3 b) => Flat(a-b).magnitude;
        public static float Heading(Vector3 v) => Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg;
        public static float Weight(float speed) => Mathf.InverseLerp(1.25f,3.15f,speed);

        public static bool Passed(float previous,float current,float phase)
        {
            return current>=previous && Mathf.FloorToInt(current-phase)>Mathf.FloorToInt(previous-phase);
        }

        public static int Support(NpcMotionProfile.Take take,float phase)
        {
            int n=take.contact.Length-1;
            return take.contact[Mathf.FloorToInt(Mathf.Repeat(phase,1)*n)];
        }

        public static float CornerLimit(float speed,float degrees,float remaining)
        {
            if (degrees<10) return speed;
            float tangent=Mathf.Tan(.5f*Mathf.Min(degrees,170)*Mathf.Deg2Rad);
            float cornerSpeed=Mathf.Clamp(2.6f*.55f/tangent,.48f,speed);
            return Mathf.Min(speed,Mathf.Sqrt(cornerSpeed*cornerSpeed+5f*Mathf.Max(0,remaining-.55f)));
        }

        // Pick a compatible support phase, then crop only propulsive travel.
        internal static NpcMotionProfile.Take Stop(NpcMotionProfile profile, bool fast,
            float distance, float phase, bool freeStop, out float offset)
        {
            string prefix = fast ? "Run02" : "Walk01";
            var medium = profile.Find(prefix + "_StopMedium");
            var take = (!freeStop || fast) && distance >= medium.displacement.z - .06f && Mathf.Abs(phase - .5f) < .19f
                ? medium : profile.Find(prefix + "_StopShort");
            offset = 0;
            if (freeStop) return take;
            float available = 0;
            int i = take.forward.Length - 1;
            while (i > 0 && available < distance)
            {
                available += Mathf.Max(0, take.forward[i] - take.forward[i - 1]);
                i--;
            }
            offset = take.length * i / (take.forward.Length - 1);
            return take;
        }

        internal static float StopBlend(float phase, float offset, float cycle, float remainingTime)
        {
            float gap = Mathf.Abs(Mathf.DeltaAngle(phase * 360f, offset / cycle * 360f)) / 360f;
            float swing = Mathf.InverseLerp(.08f, .24f, gap);
            return Mathf.Min(Mathf.Lerp(.115f, .32f, swing), Mathf.Max(.115f, remainingTime * .5f));
        }

        // Once a walking goal has been released, the old waypoint no longer
        // determines the cut. Match the foot carrying the load during the fade.
        // Walk01_StopShort starts on the left and finishes over the right.
        internal static float WalkStopEntry(NpcMotionProfile.Take walk, NpcMotionProfile.Take stop,
            float phase, float rate, float blend)
        {
            float horizon = blend * rate / walk.length;
            int now = Support(walk, phase);
            int takeover = Support(walk, phase + horizon);
            if (now != 2 || takeover != 2) return 0;

            // The usable right support begins after the first left stance.
            // Preserve its existing crop limit so the stop retains its landing.
            int start = System.Array.IndexOf(stop.contact, 2);
            if (start < 0) return 0;
            float first = (float)start / (stop.contact.Length - 1);
            return stop.length * Mathf.Clamp(phase - .15f, first, .43f);
        }

        internal static float Stride(float stride, float dt, float distance, float predicted)
        {
            float error = distance - stride - predicted;
            float max = Mathf.Min(.15f * dt, .1f * stride);
            return stride + Mathf.Clamp(error * stride / Mathf.Max(.03f, predicted + stride), -max, max);
        }

        public static float AdvanceTurn(NpcMotionProfile.Take take,float seconds,float requested,ref float consumed)
        {
            float next=Mathf.Max(consumed,take.Sample(take.turn,seconds));
            float change=requested*(next-consumed);
            consumed=next;
            return change;
        }
    }
}
