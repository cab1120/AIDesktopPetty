using UnityEngine;

namespace AIDesktopPetty.Art.Character1682
{
    [DisallowMultipleComponent]
    public sealed class StationFaceDirection : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private SkinnedMeshRenderer faceRenderer;
        [SerializeField] private int faceMaterialIndex;
        [SerializeField] private Vector3 forwardInHead;
        [SerializeField] private Vector3 upInHead;

        private static readonly int ForwardProperty = Shader.PropertyToID("_StationHeadForwardWS");
        private static readonly int UpProperty = Shader.PropertyToID("_StationHeadUpWS");
        private MaterialPropertyBlock properties;

#if UNITY_EDITOR
        public void Configure(Transform headBone, SkinnedMeshRenderer renderer, int materialIndex,
            Vector3 forward, Vector3 up)
        {
            head = headBone;
            faceRenderer = renderer;
            faceMaterialIndex = materialIndex;
            forwardInHead = head.InverseTransformDirection(forward).normalized;
            upInHead = head.InverseTransformDirection(up).normalized;
        }
#endif

        private void LateUpdate()
        {
            if (!head || !faceRenderer)
                return;

            if (properties == null)
                properties = new MaterialPropertyBlock();
            faceRenderer.GetPropertyBlock(properties, faceMaterialIndex);
            var forward = head.TransformDirection(forwardInHead);
            var up = head.TransformDirection(upInHead);
            properties.SetVector(ForwardProperty, new Vector4(forward.x, forward.y, forward.z, 1));
            properties.SetVector(UpProperty, new Vector4(up.x, up.y, up.z, 1));
            faceRenderer.SetPropertyBlock(properties, faceMaterialIndex);
        }
    }
}
