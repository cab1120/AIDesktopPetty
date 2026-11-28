using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class VendingFeedback : MonoBehaviour
{
    [SerializeField] private AudioSource audioSource;

    [Range(0f, 1f)]
    [SerializeField] private float soundVolume = 0.8f;

    [SerializeField] private WorldToastPresenter toast;

    public void PlaySuccess(AudioClip clip, string message)
    {
        if (audioSource == null || toast == null)
            throw new InvalidOperationException("饮料机缺少 AudioSource 或 Toast");

        if (clip == null || string.IsNullOrWhiteSpace(message))
            throw new InvalidOperationException("活动内容包缺少饮料机反馈");

        audioSource.PlayOneShot(clip, soundVolume);
        toast.Show(message);
    }

    internal void StopSuccess()
    {
        if (audioSource != null)
            audioSource.Stop();
        if (toast != null)
            toast.HideImmediately();
    }
}