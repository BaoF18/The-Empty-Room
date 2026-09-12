using UnityEngine;

public class MainMenuUI : MonoBehaviour
{
    [SerializeField] private string firstLevelName = "Level_01";

    public void OnClickPlayButton()
    {
        // Gọi thẳng SceneManager trung tâm
        GameSceneManager.Instance.LoadScene(firstLevelName);
    }
}