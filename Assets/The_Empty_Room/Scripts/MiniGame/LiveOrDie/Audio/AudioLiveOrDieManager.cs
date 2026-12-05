using UnityEngine;
using System.Collections;

[RequireComponent(typeof(AudioSource))]
public class AudioLiveOrDieManager : MonoBehaviour
{
    private AudioSource audioSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        AudioManager.RegisterManagedSource(audioSource, AudioType.Voice);
    }

    // Hàm phát âm thanh ghép câu: Câu cơ bản + Số đếm
    public void PlayCompoundAudio(AudioClip baseClip, AudioClip numberClip)
    {
        StartCoroutine(PlaySequenceRoutine(baseClip, numberClip));
    }

    private IEnumerator PlaySequenceRoutine(AudioClip baseClip, AudioClip numberClip)
    {
        if (baseClip != null)
        {
            audioSource.PlayOneShot(baseClip);
            yield return new WaitForSeconds(baseClip.length);
        }

        if (numberClip != null)
        {
            audioSource.PlayOneShot(numberClip);
        }
    }
}