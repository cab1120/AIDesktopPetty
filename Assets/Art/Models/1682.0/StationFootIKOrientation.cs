using UnityEngine;

namespace AIDesktopPetty.Art.Character1682
{
    [DefaultExecutionOrder(150)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class StationFootIKOrientation : MonoBehaviour
    {
        private static readonly int Idle = Animator.StringToHash("Base Layer.Locomotion");
        private static readonly int Stretch = Animator.StringToHash("Base Layer.Stretch");
        private Animator animator;
        private Transform leftFoot;
        private Transform rightFoot;
        private Quaternion leftPlanted;
        private Quaternion rightPlanted;
        private bool hasStandingPose;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (!animator.isHuman)
                return;
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        private void LateUpdate()
        {
            if (!leftFoot || !rightFoot || !animator.isInitialized)
                return;
            int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            bool transition = animator.IsInTransition(0);
            int next = transition ? animator.GetNextAnimatorStateInfo(0).fullPathHash : 0;
            if (state == Idle && !transition)
            {
                leftPlanted = leftFoot.rotation;
                rightPlanted = rightFoot.rotation;
                hasStandingPose = true;
                return;
            }
            if (!hasStandingPose || (state != Stretch && next != Stretch))
                return;

            // The existing choreography solves world position. Use the captured bone
            // orientation on this Avatar because its foot axes differ from the old model.
            float weight = transition && state == Stretch && next != Stretch
                ? 1 - Mathf.SmoothStep(0, 1, animator.GetAnimatorTransitionInfo(0).normalizedTime)
                : 1;
            leftFoot.rotation = Quaternion.Slerp(leftFoot.rotation, leftPlanted, weight);
            rightFoot.rotation = Quaternion.Slerp(rightFoot.rotation, rightPlanted, weight);
        }
    }
}