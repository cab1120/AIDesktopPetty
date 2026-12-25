using UnityEngine;

namespace Sakuramachi.Town
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class TownWalker : MonoBehaviour
    {
        public Camera view;
        public Transform spawn;
        public float speed = 3.8f, sensitivity = 2;
        CharacterController body;
        float pitch, vertical;
        public bool InFlight { get; private set; }
        void Awake() { body = GetComponent<CharacterController>(); }
        void Start() { ReturnHome(); Lock(true); }
        void Lock(bool locked) {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
        void OnDisable() { Lock(false); }
        public void ReturnHome() {
            InFlight = false;
            body.enabled = false;
            transform.SetPositionAndRotation(spawn.position,spawn.rotation);
            pitch = vertical = 0;
            view.transform.localRotation = Quaternion.identity;
            body.enabled = true;
        }
        public void FreeCamera(bool active) {
            if (!active) { ReturnHome(); return; }
            InFlight = true;
            body.enabled = false;
        }
        public void Frame(Transform point) {
            transform.SetPositionAndRotation(point.position-Vector3.up*view.transform.localPosition.y,Quaternion.Euler(0,point.eulerAngles.y,0));
            pitch=Mathf.DeltaAngle(0,point.eulerAngles.x);
            view.transform.localRotation=Quaternion.Euler(pitch,0,0);
        }
        void Update() {
            if (Input.GetKeyDown(KeyCode.Escape)) Lock(false);
            if (Input.GetMouseButtonDown(0)) Lock(true);
            if (Input.GetKeyDown(KeyCode.R)) ReturnHome();
            if (Cursor.lockState != CursorLockMode.Locked) return;
            transform.Rotate(0,Input.GetAxisRaw("Mouse X")*sensitivity,0);
            pitch = Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*sensitivity,-87,87);
            view.transform.localRotation = Quaternion.Euler(pitch,0,0);
            if (InFlight) return;
            Walk(new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical")),Input.GetKey(KeyCode.LeftShift),Time.deltaTime);
        }
        public void Walk(Vector2 input,bool fast,float dt) {
            if (!body.enabled) return;
            Vector3 planar = transform.TransformDirection(Vector3.ClampMagnitude(new Vector3(input.x,0,input.y),1));
            vertical = body.isGrounded ? -2 : Mathf.Max(-30,vertical-22*dt);
            body.Move((planar*speed*(fast?1.75f:1f)+Vector3.up*vertical)*dt);
            if(transform.position.y < -10) ReturnHome();
        }
    }
}