using UnityEngine;
using UnityEngine.AI;
using System.Collections;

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

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();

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

        // Only command the agent if it's fully active and grounded on the NavMesh
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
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

        // 1. Safely halt pathfinding to lock the monster in place
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }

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

        // 5. Deactivate the Canvas overlay
        if (cachedKillJumpscareUI != null)
        {
            cachedKillJumpscareUI.SetActive(false);
        }

        // Optional TODO: Trigger player death logic, respawn, or scene reload here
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
