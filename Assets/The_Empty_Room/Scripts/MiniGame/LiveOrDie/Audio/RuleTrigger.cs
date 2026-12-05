using UnityEngine;
using System.Collections;

/// <summary>
/// Triggers the opening cinematic sequence. Traps the player in the starting room,
/// plays the rules audio, pauses the countdown timer, and unlocks the game only after completion.
/// </summary>
public class RuleTrigger : MonoBehaviour
{
    public AudioClip ruleAudio;
    public AudioSource audioSource; // Thêm biến AudioSource để cấu hình theo ý bạn
    private bool hasTriggered = false;
    private GameLiveOrDieManager gameManager;

    private void Awake()
    {
        // Dynamically locate the GameManager in the scene
        gameManager = Object.FindFirstObjectByType<GameLiveOrDieManager>();

        // auto assign AudioSource 
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        AudioManager.RegisterManagedSource(audioSource, AudioType.Voice);

        if (GameLiveOrDieManager.ShouldSkipRuleIntroOnRespawn)
        {
            hasTriggered = true;
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (GameLiveOrDieManager.ShouldSkipRuleIntroOnRespawn)
        {
            hasTriggered = true;
            Destroy(gameObject);
            return;
        }

        if (!hasTriggered && other.CompareTag("Player"))
        {
            if (gameManager != null && gameManager.isGameActive)
            {
                hasTriggered = true;
                Destroy(gameObject);
                return;
            }

            hasTriggered = true;
            Debug.Log("<color=cyan>INTRO: Playing rules audio and locking doors...</color>");
            if (gameManager != null && gameManager.audioRuleIntro != null)
            {
                ruleAudio = gameManager.audioRuleIntro;
            }
            if (gameManager != null)
            {
                // Lock all doors in the starting room to prevent early escape
                gameManager.SetCurrentRoomDoorsLocked(true);
                // Ensure the 30-second timer is paused
                gameManager.isGameActive = false;
            }

            float audioLength = 0f;
            if (ruleAudio != null)
            {
                if (audioSource != null)
                {
                    audioSource.clip = ruleAudio;
                    audioSource.Play();
                    audioLength = ruleAudio.length; // Extract exact duration of the audio clip
                }
                else if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlaySFX_2D(ruleAudio, 1f, AudioType.Voice);
                    audioLength = ruleAudio.length;
                }
                else
                {
                    TER.EnemyAI.Base.EnemyBase.PlayClipAtPoint3D(ruleAudio, transform.position, 1f, 3f, 24f, AudioType.Voice);
                    audioLength = ruleAudio.length;
                }
            }


            // Start the waiting sequence based on audio duration
            StartCoroutine(WaitIntroRoutine(audioLength));
        }
    }

    private IEnumerator WaitIntroRoutine(float waitTime)
    {
        // Wait precisely until the audio finishes playing
        yield return new WaitForSeconds(waitTime);

        if (gameManager != null && !gameManager.isGameActive)
        {
            // Unlock the doors and start the survival countdown
            gameManager.StartGameAfterIntro();
        }

        // Destroy the trigger object to free up memory since it's a one-time event
        Destroy(gameObject);
    }
}