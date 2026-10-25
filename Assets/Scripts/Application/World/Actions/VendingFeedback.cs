using UnityEngine;

[DisallowMultipleComponent]
public sealed class VendingFeedback : MonoBehaviour
{
    [Header("声音")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip successSound;

    [Range(0f, 1f)]
    [SerializeField] private float soundVolume = 0.8f;

    [Header("右上角提示")]
    [SerializeField] private WorldToastPresenter toast;

    [SerializeField, TextArea(1, 3)]
    private string successMessage =
        "叮！饮料已经准备好了。";

    public void PlaySuccess()
    {
        if (audioSource != null &&
            successSound != null)
        {
            audioSource.PlayOneShot(
                successSound, soundVolume);
        }

        if (toast != null)
            toast.Show(successMessage);
    }
}