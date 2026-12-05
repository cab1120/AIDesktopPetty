using UnityEngine;

namespace AIDesktopPetty.Art.Character1682
{
    public sealed class Character1682Playback : MonoBehaviour
    {
        public static readonly string[] States = { "Idea2.0", "GetRed", "GetWhite", "Stretch", "Sit" };

        public static string ControllerStateName(string clipName) => clipName.Replace('.', '_');

        public static int ControllerStateHash(string clipName) =>
            Animator.StringToHash("Base Layer." + ControllerStateName(clipName));

        [SerializeField] private Animator animator;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform followRoot;
        private Vector3 cameraStart;
        private Vector3 rootStart;
        private int activeState;

        public Animator Animator => animator;
        public Camera ViewCamera => viewCamera;

        public void Configure(Animator character, Camera camera, Transform root)
        {
            animator = character;
            viewCamera = camera;
            followRoot = root;
        }

        private void Start()
        {
            cameraStart = viewCamera.transform.position;
            rootStart = followRoot.position;
            Play(0);
        }

        public void Play(int index)
        {
            if (index < 0 || index >= States.Length)
                return;
            activeState = index;
            animator.Play(ControllerStateHash(States[index]), 0, 0f);
        }

        private void Update()
        {
            int action = -1;
            if (Input.GetKeyDown(KeyCode.Alpha0)) action = 0;
            if (Input.GetKeyDown(KeyCode.Alpha1)) action = 1;
            if (Input.GetKeyDown(KeyCode.Alpha2)) action = 2;
            if (Input.GetKeyDown(KeyCode.Alpha3)) action = 3;
            if (Input.GetKeyDown(KeyCode.Alpha4)) action = 4;
            if (action >= 0)
                Play(action);

            if (activeState > 0)
            {
                var state = animator.GetCurrentAnimatorStateInfo(0);
                if (state.fullPathHash == ControllerStateHash(States[activeState]) && state.normalizedTime >= 1f)
                    Play(0);
            }
        }

        private void LateUpdate()
        {
            Vector3 displacement = followRoot.position - rootStart;
            displacement.y = 0;
            viewCamera.transform.position = cameraStart + displacement;
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(14, 14, 500, 54));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < States.Length; i++)
                if (GUILayout.Button(i + "  " + States[i]))
                    Play(i);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}


