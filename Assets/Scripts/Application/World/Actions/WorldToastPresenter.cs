
using System.Collections;
using TMPro;
using UnityEngine;

public sealed class WorldToastPresenter : MonoBehaviour
{
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text messageText;

    [Header("显示时间")]
    [SerializeField] private float fadeSeconds = 0.2f;
    [SerializeField] private float staySeconds = 1.8f;

    private Coroutine activeRoutine;

    private void Awake()
    {
        HideImmediately();
    }

    public void Show(string message)
    {
        if (!isActiveAndEnabled ||
            group == null ||
            messageText == null ||
            string.IsNullOrWhiteSpace(message))
            return;

        // 当前规则：新提示替换旧提示。
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        messageText.text = message;
        group.alpha = 0f;

        activeRoutine = StartCoroutine(ShowRoutine());
    }

    private IEnumerator ShowRoutine()
    {
        yield return Fade(0f, 1f, fadeSeconds);

        yield return new WaitForSecondsRealtime(
            Mathf.Max(0f, staySeconds));

        yield return Fade(1f, 0f, fadeSeconds);

        activeRoutine = null;
    }

    private IEnumerator Fade(
        float from,
        float to,
        float duration)
    {
        float elapsed = 0f;
        duration = Mathf.Max(0.01f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float t = Mathf.Clamp01(
                elapsed / duration);

            group.alpha = Mathf.Lerp(
                from, to, t);

            yield return null;
        }

        group.alpha = to;
    }

    public void HideImmediately()
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        if (group != null)
            group.alpha = 0f;
    }

    private void OnDisable()
    {
        HideImmediately();
    }
}
