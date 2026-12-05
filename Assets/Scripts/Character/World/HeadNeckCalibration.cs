using UnityEngine;

namespace AIDesktopPetty.Character.World
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public sealed class HeadNeckCalibration : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private HeadNeckCalibrationProfile profile;

        private Avatar boundAvatar;
        private BoneOffset neck;
        private BoneOffset head;

        private void Reset()
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        private void Update()
        {
            // Remove last frame's offsets even when the Animator skips evaluation due to culling.
            RestorePose();
        }

        private void LateUpdate()
        {
            if (profile == null || !profile.ApplyCalibration || animator == null ||
                !animator.isActiveAndEnabled || !animator.isInitialized || !animator.isHuman)
                return;

            if (boundAvatar != animator.avatar)
            {
                neck = new BoneOffset(animator.GetBoneTransform(HumanBodyBones.Neck));
                head = new BoneOffset(animator.GetBoneTransform(HumanBodyBones.Head));
                boundAvatar = animator.avatar;
            }

            Quaternion modelRotation = animator.transform.rotation;
            neck.Apply(profile.NeckDegrees, modelRotation);
            head.Apply(profile.HeadDegrees, modelRotation);
        }

        private void OnDisable()
        {
            RestorePose();
            boundAvatar = null;
        }

        private void RestorePose()
        {
            head.Restore();
            neck.Restore();
        }

        private struct BoneOffset
        {
            private readonly Transform bone;
            private Quaternion sourceRotation;
            private Quaternion appliedRotation;
            private bool applied;

            internal BoneOffset(Transform bone) : this()
            {
                this.bone = bone;
            }

            internal void Apply(Vector3 degrees, Quaternion modelRotation)
            {
                if (bone == null || bone.parent == null || degrees == Vector3.zero)
                    return;

                // Convert the model axes to the joint's parent space after any neck correction.
                Quaternion basis = Quaternion.Inverse(bone.parent.rotation) * modelRotation;
                Quaternion offset = basis * Quaternion.Euler(degrees) * Quaternion.Inverse(basis);
                sourceRotation = bone.localRotation;
                bone.localRotation = offset * sourceRotation;
                appliedRotation = bone.localRotation;
                applied = true;
            }

            internal void Restore()
            {
                if (applied && bone != null && bone.localRotation.Equals(appliedRotation))
                    bone.localRotation = sourceRotation;

                applied = false;
            }
        }
    }
}
