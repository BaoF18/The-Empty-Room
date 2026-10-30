using UnityEngine;

public class SceneLoader : MonoBehaviour
{
    public void LoadSceneByName(string sceneName)
    {
        if (!string.IsNullOrEmpty(sceneName))
        {
            GameSceneManager.Load(sceneName);
        }
        else
        {
            Debug.LogWarning("Scene name cant't be empty!");
        }
    }
}