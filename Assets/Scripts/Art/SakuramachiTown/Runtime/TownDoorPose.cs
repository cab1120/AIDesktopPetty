using UnityEngine;
using UnityEngine.Playables;

namespace Sakuramachi.Town
{
    // The existing director owns time. This component never writes the train or gate transform.
    [DefaultExecutionOrder(200)]
    public sealed class TownDoorPose : MonoBehaviour
    {
        public PlayableDirector director;
        public Transform[] leaves;
        public Vector3[] closed, opened;
        public float Amount { get; private set; }
        public static float Opening(double time) {
            float t=(float)((time%180+180)%180);
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(20.5f,22,t))*
                  (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(32,34,t)));
        }
        void OnEnable() { director.stopped+=ResetDoors; Evaluate(0); }
        void ResetDoors(PlayableDirector _) { Evaluate(0); }
        void LateUpdate() { Evaluate(director.time); }
        void OnDisable() { if(director)director.stopped-=ResetDoors; Evaluate(0); }
        public void Evaluate(double t) {
            Amount=Opening(t);
            for(int i=0;i<leaves.Length;i++) if(leaves[i]) leaves[i].localPosition=Vector3.Lerp(closed[i],opened[i],Amount);
        }
    }
}