using UnityEngine;
using System.Collections;

/// <summary>
/// Triggers the opening cinematic sequence. Traps the player in the starting room,
/// plays the rules audio, pauses the countdown timer, and unlocks the game only after completion.
/// </summary>
public class RuleTrigger : MonoBehaviour
{
    public AudioClip ruleAudio;
    private bool hasTriggered = false;
    private GameLiveOrDieManager gameManager;

    private void Awake()
    {
        // Dynamically locate the GameManager in the scene
        gameManager = Object.FindFirstObjectByType<GameLiveOrDieManager>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!hasTriggered && other.CompareTag("Player"))
        {
            hasTriggered = true;
            Debug.Log("<color=cyan>INTRO: Playing rules audio and locking doors...</color>");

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
                AudioSource.PlayClipAtPoint(ruleAudio, transform.position);
                audioLength = ruleAudio.length; // Extract exact duration of the audio clip
            }

            // TODO: Bật đèn chớp nháy ở đây nếu cần

            // Start the waiting sequence based on audio duration
            StartCoroutine(WaitIntroRoutine(audioLength));
        }
    }

    private IEnumerator WaitIntroRoutine(float waitTime)
    {
        // Wait precisely until the audio finishes playing
        yield return new WaitForSeconds(waitTime);

        if (gameManager != null)
        {
            // Unlock the doors and start the survival countdown
            gameManager.StartGameAfterIntro();
        }

        // Destroy the trigger object to free up memory since it's a one-time event
        Destroy(gameObject);
    }
}