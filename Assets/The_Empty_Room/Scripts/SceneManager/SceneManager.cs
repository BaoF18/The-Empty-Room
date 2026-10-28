using System.Collections;
using TER.Player.Core;
using TER.RunEnd;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameSceneManager : MonoBehaviour
{
    public static GameSceneManager Instance { get; private set; }

    [SerializeField] private CanvasGroup fadeCanvasGroup; // Để làm hiệu ứng Fade In/Out màn hình
    [SerializeField] private float fadeDuration = 1.0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Hàm dùng chung cho bất kỳ đâu muốn chuyển Scene bằng tên
    public void LoadScene(string sceneName)
    {
        StartCoroutine(LoadSceneRoutine(sceneName));
    }

    private IEnumerator LoadSceneRoutine(string sceneName)
    {
        yield return StartCoroutine(Fade(1f));

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            player.transform.SetParent(null);
            DontDestroyOnLoad(player);
        }

        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(sceneName);
        while (!asyncLoad.isDone)
            yield return null;

        SettleLoadedPlayer(player);

        yield return StartCoroutine(Fade(0f));
    }

    public static void SettleLoadedPlayer(GameObject player = null)
    {
        if (player == null)
            player = GameObject.FindGameObjectWithTag("Player");

        PlacePlayer(player);
        RunRestart.Finish();
    }

    private IEnumerator Fade(float targetAlpha)
    {
        if (fadeCanvasGroup == null) yield break;

        float startAlpha = fadeCanvasGroup.alpha;
        float time = 0;

        while (time < fadeDuration)
        {
            time += Time.deltaTime;
            fadeCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, time / fadeDuration);
            yield return null;
        }
        fadeCanvasGroup.alpha = targetAlpha;
    }

    private static void PlacePlayer(GameObject player)
    {
        if (player == null)
            return;

        DestroyDuplicatePlayers(player);

        GameObject spawn = GameObject.Find("PlayerSpawn");
        if (spawn == null)
        {
            if (RunRestart.RequiresSpawn)
                Debug.LogWarning("Cần một object tên PlayerSpawn nằm ngoài vùng thua để retry không gắn lại cờ.");
            return;
        }

        CharacterController body = player.GetComponent<CharacterController>();
        bool reactivateBody = body != null && body.enabled && !RunRestart.IsPending;
        if (body != null)
            body.enabled = false;

        player.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);

        if (reactivateBody)
            body.enabled = true;
    }

    private static void DestroyDuplicatePlayers(GameObject kept)
    {
        GameObject[] activePlayers = GameObject.FindGameObjectsWithTag("Player");
        for (int i = 0; i < activePlayers.Length; i++)
            DestroyIfDuplicate(activePlayers[i], kept);

        PlayerMovementController[] bodies = Object.FindObjectsByType<PlayerMovementController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i] != null)
                DestroyIfDuplicate(bodies[i].gameObject, kept);
        }
    }

    private static void DestroyIfDuplicate(GameObject candidate, GameObject kept)
    {
        if (candidate == null || candidate == kept)
            return;

        NetworkObject networkObject = candidate.GetComponent<NetworkObject>();
        if (networkObject != null && networkObject.IsSpawned)
            return;

        Object.Destroy(candidate);
    }
}