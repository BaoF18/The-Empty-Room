using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TER.TDKHOA.Multiplayer
{
    public static class SceneNavigation
    {
        private const string HomeScene = "Home";
        private const string LobbyScene = "Multiplayer";
        private const string GameScene = "TestMaze";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            GameObject runner = new GameObject("TDKHOA Scene Navigation");
            Object.DontDestroyOnLoad(runner);
            runner.AddComponent<NavigationRunner>();
        }

        private sealed class NavigationRunner : MonoBehaviour
        {
            private void OnEnable()
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                StartCoroutine(Configure(SceneManager.GetActiveScene()));
            }

            private void OnDisable()
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded;
            }

            private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
            {
                StartCoroutine(Configure(scene));
            }

            private static IEnumerator Configure(Scene scene)
            {
                yield return null;

                if (scene.name == HomeScene)
                {
                    Button button = FindButton(scene, "MultiplayerBtn");
                    if (button != null)
                    {
                        button.onClick.RemoveAllListeners();
                        button.onClick.AddListener(() => SceneManager.LoadScene(LobbyScene));
                    }
                }
                else if (scene.name == LobbyScene)
                {
                    TER.Networking.UI.LobbyUIManager lobbyUi =
                        Object.FindFirstObjectByType<TER.Networking.UI.LobbyUIManager>();
                    if (lobbyUi != null && lobbyUi.startGameBtn != null)
                    {
                        lobbyUi.startGameBtn.onClick.RemoveAllListeners();
                        lobbyUi.startGameBtn.onClick.AddListener(() =>
                        {
                            if (PhotonNetwork.IsMasterClient)
                                PhotonNetwork.LoadLevel(GameScene);
                        });
                    }
                }
            }

            private static Button FindButton(Scene scene, string objectName)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Button button in root.GetComponentsInChildren<Button>(true))
                        if (button.name == objectName)
                            return button;
                return null;
            }
        }
    }
}
