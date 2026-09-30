using UnityEngine;
using UnityEngine.Playables;

public class CutsceneFinish : MonoBehaviour
{
    [SerializeField] private PlayableDirector director;
    [SerializeField] private GameObject[] enableOnFinish;
    [SerializeField] private GameObject[] disableOnFinish;
    [SerializeField] private string sceneToLoad;

    private void Awake()
    {
        if (director == null)
            director = GetComponent<PlayableDirector>();
    }

    private void OnEnable()
    {
        if (director != null)
            director.stopped += OnStopped;
    }

    private void OnDisable()
    {
        if (director != null)
            director.stopped -= OnStopped;
    }

    private void OnStopped(PlayableDirector _)
    {
        SetActive(enableOnFinish, true);
        SetActive(disableOnFinish, false);

        if (string.IsNullOrEmpty(sceneToLoad))
            return;

        if (GameSceneManager.Instance == null)
        {
            Debug.LogError("Không tìm thấy GameSceneManager trong Scene!");
            return;
        }

        GameSceneManager.Instance.LoadScene(sceneToLoad);
    }

    private static void SetActive(GameObject[] targets, bool active)
    {
        if (targets == null)
            return;

        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] != null)
                targets[i].SetActive(active);
        }
    }
}
