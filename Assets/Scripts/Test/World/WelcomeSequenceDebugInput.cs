using UnityEngine;

public sealed class WelcomeSequenceDebugInput : MonoBehaviour
{
    [SerializeField]
    private WelcomeSequenceController welcome;

    private void OnEnable()
    {
        if (welcome != null)
            welcome.Finished += OnFinished;
    }

    private void OnDisable()
    {
        if (welcome != null)
            welcome.Finished -= OnFinished;
    }

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (welcome == null)
            return;

        if (Input.GetKeyDown(KeyCode.Keypad0))
        {
            if (!welcome.TryPlay(out string error))
                Debug.LogWarning("[Welcome] " + error);
        }

        if (Input.GetKeyDown(KeyCode.Escape) &&
            welcome.IsActive)
        {
            welcome.Skip();
        }
#endif
    }

    private void OnFinished(WelcomeEndReason reason)
    {
        Debug.Log("[Welcome] 结束原因：" + reason);
    }
}