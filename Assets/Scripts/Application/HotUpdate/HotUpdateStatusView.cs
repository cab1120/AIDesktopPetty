using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class HotUpdateStatusView : MonoBehaviour
{
    [SerializeField] private LuaRuntimeService runtime;
    [SerializeField] private TMP_Text statusLabel;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button builtinButton;

    private void OnEnable()
    {
        if (runtime != null)
            runtime.StateChanged += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        if (runtime != null)
            runtime.StateChanged -= Refresh;
    }

    private void Refresh()
    {
        if (runtime == null)
            return;

        statusLabel.text = $"{runtime.Phase} · {runtime.StatusText}";
        retryButton.gameObject.SetActive(runtime.CanRetryRemote);
        builtinButton.gameObject.SetActive(runtime.CanUseBuiltin);
    }
}