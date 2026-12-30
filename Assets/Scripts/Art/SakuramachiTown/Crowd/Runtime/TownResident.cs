using UnityEngine;

namespace Sakuramachi.Crowd
{
    // The anchor owns translation. The child Animator only owns the Humanoid pose.
    [DisallowMultipleComponent]
    public sealed class TownResident : MonoBehaviour
    {
        public int number;
        public string identity, activity;
        public Animator body;
        [Range(0f,1f)] public float phase;
        public bool welcomes;
        [Min(.1f)] public float reach = 3.1f;
        public Vector3 localDestination;
        [Min(0)] public float speed;
        [Min(.01f)] public float fadeSeconds = 1.15f;
        [Min(.1f)] public float interval = 3f;

        public bool Walks => speed > 0;
        public bool Inside { get; private set; }
        public int Visits { get; private set; }
        public float Elapsed { get; private set; }
        public float Duration { get; private set; }
        public float Visibility { get; private set; } = 1;
        public float RouteAlpha { get; private set; } = 1;
        public Vector3 StartPoint { get; private set; }

        static readonly int Greeting = Animator.StringToHash("Base Layer.Greeting");
        static readonly int Alpha = Shader.PropertyToID("_Visibility");
        float overlap = 1;
        Renderer[] parts;
        MaterialPropertyBlock block;

        internal void Prepare()
        {
            body.Play(0,0,phase);
            if (!Walks) return;
            StartPoint = transform.localPosition;
            Duration = Vector3.Distance(StartPoint, localDestination) / speed;
            Elapsed = Duration * phase;
            parts = body.GetComponentsInChildren<Renderer>(true);
            block = new MaterialPropertyBlock();
        }

        internal void Advance(float dt, Transform visitor)
        {
            if (Walks)
            {
                Elapsed = Mathf.Repeat(Elapsed + dt, Duration + interval);
                float progress = Mathf.Clamp01(Elapsed/Duration);
                transform.localPosition = Vector3.Lerp(StartPoint,localDestination,progress);
                float edge = Mathf.Min(Elapsed,Duration-Elapsed);
                RouteAlpha = Mathf.SmoothStep(0,1,edge / Mathf.Min(fadeSeconds, Duration*.5f));
            }
            if (!welcomes || !visitor) return;
            Vector3 delta = visitor.position - transform.position;
            bool level = Mathf.Abs(delta.y) < 1.15f;
            delta.y = 0;
            // Latch the entire visit, including a turn or a small step back at the counter.
            if (Inside)
            {
                if (!level || delta.sqrMagnitude > (reach+.45f)*(reach+.45f)) Inside = false;
            }
            else if (level && delta.sqrMagnitude <= reach*reach && Vector3.Dot(delta,transform.forward) > .58f*delta.magnitude)
            {
                Inside = true;
                Visits++;
                body.CrossFadeInFixedTime(Greeting,.22f,0,0);
            }
        }

        internal void Show(float nearest,float dt)
        {
            float target = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.28f, .94f, nearest));
            overlap = Mathf.MoveTowards(overlap,target,dt*(target < overlap ? 8f : 4f));
            float next = Mathf.Min(RouteAlpha,overlap);
            if (next == Visibility) return;
            Visibility = next;
            block.SetFloat(Alpha,Visibility);
            foreach (var part in parts)
                part.SetPropertyBlock(Visibility == 1 ? null : block);
        }
    }
}
