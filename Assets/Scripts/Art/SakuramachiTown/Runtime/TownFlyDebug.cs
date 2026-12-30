using UnityEngine;

namespace Sakuramachi.Town
{
    // Remove this one component to ship a walking-only scene.
    [RequireComponent(typeof(TownWalker))]
    public sealed class TownFlyDebug : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        TownWalker walker;
        public Transform[] views;
        int index=-1;
        void Awake() { walker=GetComponent<TownWalker>(); }
        void Update() {
            if(!walker.isActiveAndEnabled || walker.BlockLiveInput || Input.GetKeyDown(KeyCode.R))return;
            if(Input.GetKeyDown(KeyCode.F)) { walker.FreeCamera(!walker.InFlight); return; }
            if(Input.GetKeyDown(KeyCode.F4) && views!=null && views.Length>0) {
                walker.FreeCamera(true);
                var point=views[++index%views.Length];
                walker.Frame(point);
                return;
            }
            if(!walker.InFlight || Cursor.lockState!=CursorLockMode.Locked)return;
            Vector3 move=walker.view.transform.TransformDirection(Input.GetAxisRaw("Horizontal"),0,Input.GetAxisRaw("Vertical"));
            move.y+=(Input.GetKey(KeyCode.E)?1:0)-(Input.GetKey(KeyCode.Q)?1:0);
            transform.position+=Vector3.ClampMagnitude(move,1)*(Input.GetKey(KeyCode.LeftShift)?29:7)*Time.unscaledDeltaTime;
        }
        void OnDisable() { if(walker && walker.InFlight) walker.ReturnHome(); }
#endif
    }
}
