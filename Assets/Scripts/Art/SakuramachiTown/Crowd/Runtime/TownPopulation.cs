using UnityEngine;

namespace Sakuramachi.Crowd
{
    [DisallowMultipleComponent]
    public sealed class TownPopulation : MonoBehaviour
    {
        public Transform visitor;
        [Tooltip("Read-only proximity sources. No navigation or collision components required.")]
        public Component[] neighbours;
        public TownResident[] residents;

        void Start()
        {
            foreach (var resident in residents) resident.Prepare();
        }

        static float Distance(Vector3 origin,Transform other)
        {
            if (!other || !other.gameObject.activeInHierarchy) return float.PositiveInfinity;
            Vector3 delta = other.position - origin;
            if (Mathf.Abs(delta.y)>1.3f) return float.PositiveInfinity;
            return delta.x*delta.x + delta.z*delta.z;
        }

        void LateUpdate()
        {
            var dt = Time.deltaTime;
            foreach (var resident in residents)
                if (resident.isActiveAndEnabled) resident.Advance(dt,visitor);

            // Compare positions from the same tick. Visibility cannot affect route time.
            foreach (var walker in residents)
            {
                if (!walker.isActiveAndEnabled || !walker.Walks) continue;
                var origin = walker.transform.position;
                float closest = Distance(origin,visitor);
                foreach (var source in neighbours)
                    if (source) closest = Mathf.Min(closest, Distance(origin,source.transform));
                foreach (var other in residents)
                    if (other != walker && other.isActiveAndEnabled && other.RouteAlpha > 0)
                        closest = Mathf.Min(closest,Distance(origin,other.transform));
                walker.Show(Mathf.Sqrt(closest),dt);
            }
        }
    }
}
