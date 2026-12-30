using UnityEngine;

namespace Sakuramachi.Crowd.Editor
{
    public static class TownCrowdLayout
    {
        // Height samples use the town's LOD0 walking surfaces. Seat is relative to that plane.
        public static Vector3 Place(Transform root, Vector2 start, Vector2 end, float floor, float yaw)
        {
            var delta = end - start;
            if (delta.sqrMagnitude > 0f)
                yaw = Mathf.Atan2(delta.x,delta.y) * Mathf.Rad2Deg;
            root.SetPositionAndRotation(new Vector3(start.x,floor,start.y),Quaternion.Euler(0,yaw,0));
            return new Vector3(end.x,floor,end.y);
        }
    }
}
