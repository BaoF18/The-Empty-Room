using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using System.Collections;
using TER.Player.Core;
using TER.RunEnd;

/// <summary>
/// Controls the physical manifestation of the monster when it enters the player's room.
/// Handles high-speed NavMesh chasing and triggers an instant kill jumpscare upon contact.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class MonsterNavMeshAI : MonoBehaviour
{
    [Header("Chase Settings")]
    public float jumpscareDistance = 2f;
    private NavMeshAgent agent;
    private Transform playerTransform;
    private bool hasCaughtPlayer = false;

    [Header("Kill Jumpscare (Instant)")]
    [Tooltip("Keep this AudioSource 2D (Spatial Blend = 0) for Jumpscare")]
    public AudioSource audioSource;
    public AudioClip[] attackJumpscareClips;
    [Range(1, 5)] public int jumpscareVolumeBoost = 2;

    // Cached reference to the player's jumpscare UI canvas
    private GameObject cachedKillJumpscareUI;
    private bool isLockingPlayer = false;

    private void OnDisable()
    {
        if (isLockingPlayer)
        {
            isLockingPlayer = false;
            PlayerInteractionLock.SetBusy(false);
            PlayerCameraController.LookLocked = false;
        }
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        AudioManager.RegisterManagedSource(audioSource, AudioType.SFX);

        AudioSource[] allMonsterSources = GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < allMonsterSources.Length; i++)
        {
            AudioSource src = allMonsterSources[i];
            if (src != null && !AudioManager.IsManagedSource(src))
                AudioManager.RegisterManagedSource(src, AudioType.SFX);
        }

        // HYPER-SPEED TUNING: Eliminate inertia and wide turns for instant snapping
        agent.acceleration = 9999f;
        agent.angularSpeed = 9999f;
        agent.autoBraking = true;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            playerTransform = player.transform;
            LocateJumpscareUI();
        }
    }

    /// <summary>
    /// Scans the player's hierarchy to locate the designated Jumpscare Screen UI.
    /// This mirrors the exact logic used in the Shadow Diver architecture.
    /// </summary>
    private void LocateJumpscareUI()
    {
        if (playerTransform == null || cachedKillJumpscareUI != null) return;

        Transform[] allChildren = playerTransform.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in allChildren)
        {
            if (child.name == "KillJumpscare_Screen")
            {
                cachedKillJumpscareUI = child.gameObject;
                break;
            }
        }
    }

    private void Update()
    {
        if (hasCaughtPlayer || playerTransform == null) return;

        // Freeze chase while the player is reading the in-world Rule inspect UI.
        if (PlayerInteractionLock.IsBusy && !isLockingPlayer)
        {
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isStopped)
                agent.isStopped = true;
            return;
        }

        // Only command the agent if it's fully active and grounded on the NavMesh
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            if (agent.isStopped)
                agent.isStopped = false;
            agent.SetDestination(playerTransform.position);
        }

        // Execute instant kill sequence if distance closes
        if (Vector3.Distance(transform.position, playerTransform.position) <= jumpscareDistance)
        {
            StartCoroutine(ExecuteJumpscareRoutine());
        }
    }

    /// <summary>
    /// Executes the jumpscare cinematic sequence.
    /// Halts navigation, triggers stacked audio, activates the UI, waits, and then cleans up.
    /// </summary>
    private IEnumerator ExecuteJumpscareRoutine()
    {
        hasCaughtPlayer = true;
        GameLiveOrDieManager.MarkSkipRuleIntroOnNextLoad();
        FindFirstObjectByType<GameLiveOrDieManager>()?.StopLingeringOst();

        // 1. Safely halt pathfinding and lock player controls during the jumpscare
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        isLockingPlayer = true;
        PlayerInteractionLock.SetBusy(true);
        PlayerCameraController.LookLocked = true;

        // 2. Trigger stacked audio to force a louder jumpscare (Shadow Diver Logic)
        if (audioSource != null && attackJumpscareClips != null && attackJumpscareClips.Length > 0)
        {
            AudioClip scareClip = attackJumpscareClips[Random.Range(0, attackJumpscareClips.Length)];
            if (scareClip != null)
            {
                for (int i = 0; i < jumpscareVolumeBoost; i++)
                {
                    audioSource.PlayOneShot(scareClip, 1f);
                }
            }
        }
        else
        {
            Debug.LogWarning("<color=yellow>JUMPSCARE AUDIO MISSING: Please assign audio clips in the Inspector!</color>");
        }

        // 3. Activate the Jumpscare Canvas overlay
        if (cachedKillJumpscareUI != null)
        {
            cachedKillJumpscareUI.SetActive(true);
        }

        Debug.Log("<color=red>GAME OVER: Monster executed instant kill!</color>");

        // 4. Wait for the jumpscare duration (matching Shadow Diver's 2-second rule)
        yield return new WaitForSeconds(2f);

        // 5. Deactivate the Canvas overlay and release locks before restarting
        if (cachedKillJumpscareUI != null)
        {
            cachedKillJumpscareUI.SetActive(false);
        }

        isLockingPlayer = false;
        PlayerInteractionLock.SetBusy(false);
        PlayerCameraController.LookLocked = false;

        // 6. Trigger Game Over UI if present, otherwise reload the minigame scene cleanly
        if (RunSession.Instance != null)
        {
            RunSession.Instance.RequestEnd("You were caught in the maze.");
            yield break;
        }

        string activeScene = SceneManager.GetActiveScene().name;
        if (GameSceneManager.Instance != null)
        {
            GameSceneManager.Load(activeScene);
        }
        else
        {
            SceneManager.LoadScene(activeScene);
        }
    }


    /// <summary>
    /// Halts navigation immediately, triggers stacked audio for impact, 
    /// and activates the player's Jumpscare UI canvas.
    /// </summary>
    private void ExecuteJumpscare()
    {
        hasCaughtPlayer = true;

        // Safely halt pathfinding to lock the monster in place
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

        // Trigger stacked audio to force a louder jumpscare (Shadow Diver Logic)
        if (audioSource != null && attackJumpscareClips != null && attackJumpscareClips.Length > 0)
        {
            AudioClip scareClip = attackJumpscareClips[Random.Range(0, attackJumpscareClips.Length)];
            for (int i = 0; i < jumpscareVolumeBoost; i++)
            {
                audioSource.PlayOneShot(scareClip, 1f);
            }
        }

        // Activate the Jumpscare Canvas overlay
        if (cachedKillJumpscareUI != null)
        {
            cachedKillJumpscareUI.SetActive(true);
        }

        Debug.Log("<color=red>GAME OVER: Monster executed instant kill!</color>");
    }
}
