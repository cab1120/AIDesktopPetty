using System;
using UnityEngine;

public sealed class CharacterFacade : MonoBehaviour
{
    [SerializeField] private CharacterNavigator navigator;
    [SerializeField] private CharacterAnimationController animationController;
    [SerializeField] private CharacterLookController lookController;

    public bool IsReady =>
        navigator != null && navigator.IsReady;

    public bool TryActivate(out string error, Transform startPoint = null)
    {
        if (navigator == null)
        {
            error = "CharacterNavigator 未配置";
            return false;
        }

        if (!navigator.TryInitialize(out error, startPoint))
            return false;

        if (lookController == null ||
            !lookController.TryActivate(out error))
        {
            navigator.Deactivate();
            return false;
        }

        animationController?.ResetAnimation();

        return true;
    }

    public void MoveTo(
        Transform target,
        float timeoutSeconds,
        Action<CharacterMoveStatus> completed)
    {
        if (!IsReady)
        {
            completed?.Invoke(CharacterMoveStatus.Unreachable);
            return;
        }

        navigator.MoveTo(target, timeoutSeconds, completed);
    }

    public void CancelCurrent()
    {
        navigator?.Cancel();
        animationController?.ResetAnimation();
    }

    public void Deactivate()
    {
        lookController?.Deactivate();
        navigator?.Deactivate();
        animationController?.ResetAnimation();
    }
}
