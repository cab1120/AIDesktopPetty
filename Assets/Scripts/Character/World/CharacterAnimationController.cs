using UnityEngine;

public sealed class CharacterAnimationController : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private CharacterNavigator navigator;

    [Header("动画参数")]
    [SerializeField] private float speedDampTime = 0.12f;
    
    private bool isWalking;

    [SerializeField]
    private float startWalkThreshold = 0.25f;

    [SerializeField]
    private float stopWalkThreshold = 0.08f;

    [SerializeField]
    private float transitionDampTime = 0.08f;

    private static readonly int SpeedId =
        Animator.StringToHash("Speed");


    private void Update()
    {
        if (animator == null ||
            animator.runtimeAnimatorController == null)
            return;

        float normalizedSpeed = navigator != null
            ? navigator.NormalizedSpeed
            : 0f;

        // 起步阈值较高，避免低速抖动
        if (!isWalking &&
            normalizedSpeed >= startWalkThreshold)
        {
            isWalking = true;
        }

        // 停止阈值较低，避免反复切换
        else if (isWalking &&
                 normalizedSpeed <= stopWalkThreshold)
        {
            isWalking = false;
        }

        // Walk 始终使用完整权重，短时间混合过渡
        animator.SetFloat(
            SpeedId,
            isWalking ? 1f : 0f,
            transitionDampTime,
            Time.deltaTime);
    }


    public void ResetAnimation()
    {
        isWalking = false;
        if (animator != null &&
            animator.runtimeAnimatorController != null)
        {
            animator.SetFloat(SpeedId, 0f);
        }
    }

    private void OnDisable()
    {
        ResetAnimation();
    }
}