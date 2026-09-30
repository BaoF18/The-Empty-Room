using TER.Interaction;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class SceneTransitionPoint : MonoBehaviour, IInteractable
{
    [SerializeField] private string targetSceneName;
    [SerializeField] private string prompt = "Nhấn E — Đi tiếp";

    private bool isTransitioning;

    public string Prompt
    {
        get
        {
            if (isTransitioning)
                return string.Empty;

            return string.IsNullOrEmpty(prompt) ? "Nhấn E — Đi tiếp" : prompt;
        }
    }

    public bool CanInteract(InteractionContext context)
    {
        return !isTransitioning && !string.IsNullOrEmpty(targetSceneName);
    }

    public void Interact(InteractionContext context)
    {
        if (!CanInteract(context))
            return;

        if (GameSceneManager.Instance == null)
        {
            Debug.LogError("Không tìm thấy GameSceneManager trong Scene!");
            return;
        }

        isTransitioning = true;
        GameSceneManager.Instance.LoadScene(targetSceneName);
    }
}
