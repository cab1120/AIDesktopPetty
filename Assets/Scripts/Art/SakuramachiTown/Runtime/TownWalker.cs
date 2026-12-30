using UnityEngine;

namespace Sakuramachi.Town
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class TownWalker : MonoBehaviour
    {
        public Camera view;
        public Transform spawn;
        public float speed = 1.2f, fastSpeed = 3.2f, sensitivity = 2;
        CharacterController body;
        float pitch, vertical;
        bool started, relock;
        int lastInputFrame = -1, releasedFrame = -1;
        public bool InFlight { get; private set; }
        public bool Simulating { get; private set; }
        public int HistoryVersion { get; private set; }
        internal bool BlockLiveInput => Simulating || releasedFrame == Time.frameCount;
        void Awake() { body = GetComponent<CharacterController>(); }
        void Start() { ReturnHome(); Lock(true); started = true; }
        void OnEnable() { if(started && relock) Lock(true); }
        void Lock(bool locked) {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
        void OnDisable() {
            relock = Cursor.lockState == CursorLockMode.Locked;
            EndSimulation();
            if(InFlight && body && view && spawn) ReturnHome();
            Lock(false);
        }
        // The caller owns the input stream until EndSimulation (also in its finally).
        public bool BeginSimulation() {
            if(!started || !isActiveAndEnabled || Simulating || InFlight || !body.enabled) return false;
            Simulating = true;
            HistoryVersion++;
            return true;
        }
        public void EndSimulation() {
            if(!Simulating) return;
            Simulating = false;
            releasedFrame = Time.frameCount;
            HistoryVersion++;
        }
        public void ReturnHome() {
            InFlight = false;
            body.enabled = false;
            transform.SetPositionAndRotation(spawn.position,spawn.rotation);
            pitch = vertical = 0;
            view.transform.localRotation = Quaternion.identity;
            body.enabled = true;
            HistoryVersion++;
            releasedFrame = Time.frameCount;
        }
        public void FreeCamera(bool active) {
            if (!active) { ReturnHome(); return; }
            if (InFlight) return;
            InFlight = true;
            body.enabled = false;
            HistoryVersion++;
        }
        public void Frame(Transform point) {
            if(!InFlight || !point) return;
            transform.SetPositionAndRotation(point.position-Vector3.up*view.transform.localPosition.y,Quaternion.Euler(0,point.eulerAngles.y,0));
            pitch=Mathf.DeltaAngle(0,point.eulerAngles.x);
            view.transform.localRotation=Quaternion.Euler(pitch,0,0);
        }
        void Update() {
            if (BlockLiveInput) return;
            if (Input.GetKeyDown(KeyCode.Escape)) Lock(false);
            if (Input.GetMouseButtonDown(0)) Lock(true);
            if (Input.GetKeyDown(KeyCode.R)) { ReturnHome(); return; }
            if (Cursor.lockState != CursorLockMode.Locked) return;
            transform.Rotate(0,Input.GetAxisRaw("Mouse X")*sensitivity,0);
            pitch = Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*sensitivity,-87,87);
            view.transform.localRotation = Quaternion.Euler(pitch,0,0);
            if (InFlight) return;
            var input = new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical"));
            if (input.sqrMagnitude > 0) lastInputFrame = Time.frameCount;
            Walk(input,Input.GetKey(KeyCode.LeftShift),Time.deltaTime);
        }
        public void Walk(Vector2 input,bool fast,float dt) {
            if (!isActiveAndEnabled || InFlight || !body.enabled || dt <= 0) return;
            // Batch shop/path probes also use Walk, stepping several times synchronously.
            if (Simulating) {
                if (lastInputFrame == Time.frameCount) return;
                lastInputFrame = Time.frameCount;
            }
            Vector3 planar = transform.TransformDirection(Vector3.ClampMagnitude(new Vector3(input.x,0,input.y),1));
            vertical = body.isGrounded ? -2 : Mathf.Max(-30,vertical-22*dt);
            body.Move((planar*(fast?fastSpeed:speed)+Vector3.up*vertical)*dt);
            if(transform.position.y < -10) ReturnHome();
        }
    }
}
