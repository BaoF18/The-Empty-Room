#if UNITY_EDITOR
using System;
using System.IO;
using TER.Combat;
using TER.MiniGame.Casino;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TER.Editor
{
    public static class SetupCasinoInNetScenes
    {
        private const string SlotMachinePrefabPath = "Assets/The_Empty_Room/Prefabs/LV29/Interior/Casino/SlotMachine.prefab";
        private const string CanvasCasinoPrefabPath = "Assets/The_Empty_Room/Prefabs/LV29/Interior/Casino/CanvasCasino.prefab";

        private static readonly string[] TargetScenes = new string[]
        {
            "Assets/The_Empty_Room/TMP/NHQ/Scenes/Level_0_Net.unity",
            "Assets/The_Empty_Room/TMP/NHQ/Scenes/Level_29_Net.unity"
        };

        [MenuItem("Tools/TER/Setup Casino in Net Scenes")]
        public static void Execute()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.LogWarning("[SetupCasino] Hủy bỏ vì người dùng không lưu scene hiện tại.");
                return;
            }

            GameObject slotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlotMachinePrefabPath);
            GameObject canvasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanvasCasinoPrefabPath);

            if (slotPrefab == null)
            {
                Debug.LogError($"[SetupCasino] Không tìm thấy Prefab SlotMachine tại: {SlotMachinePrefabPath}");
                return;
            }

            if (canvasPrefab == null)
            {
                Debug.LogError($"[SetupCasino] Không tìm thấy Prefab CanvasCasino tại: {CanvasCasinoPrefabPath}");
                return;
            }

            foreach (string scenePath in TargetScenes)
            {
                if (!File.Exists(scenePath))
                {
                    Debug.LogWarning($"[SetupCasino] Scene không tồn tại: {scenePath}");
                    continue;
                }

                Debug.Log($"[SetupCasino] Đang thiết lập Casino cho Scene: {scenePath}");
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

                SetupSceneCasino(slotPrefab, canvasPrefab);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"<color=green>[SetupCasino] Thiết lập thành công và đã lưu: {scenePath}</color>");
            }

            AssetDatabase.SaveAssets();
            Debug.Log("<color=green>=== [SetupCasino] HOÀN TẤT THIẾT LẬP CASINO CHO TẤT CẢ SCENE MULTIPLAYER ===</color>");
        }

        private static void SetupSceneCasino(GameObject slotPrefab, GameObject canvasPrefab)
        {
            // 1. Kiểm tra hoặc Instantiate SlotMachine
            CasinoMachineInteractable interactable = UnityEngine.Object.FindAnyObjectByType<CasinoMachineInteractable>(FindObjectsInactive.Include);
            GameObject slotInstance = null;
            Vector3 targetPos = new Vector3(1.15f, 1.6f, 6.5f);
            Quaternion targetRot = Quaternion.Euler(0f, 90f, 0f);

            if (interactable != null)
            {
                slotInstance = interactable.gameObject;
                slotInstance.transform.position = targetPos;
                slotInstance.transform.rotation = targetRot;
                Debug.Log($"[SetupCasino] Đã cập nhật vị trí SlotMachine sát tường: {slotInstance.transform.position}");
            }
            else
            {
                slotInstance = (GameObject)PrefabUtility.InstantiatePrefab(slotPrefab);
                // Đặt máy sát tường căn cứ Safe Zone (1.15, 1.6, 6.5)
                slotInstance.transform.position = targetPos;
                slotInstance.transform.rotation = targetRot;
                slotInstance.name = "SlotMachine";
                interactable = slotInstance.GetComponentInChildren<CasinoMachineInteractable>(true);
                Debug.Log($"[SetupCasino] Đã tạo SlotMachine sát tường tại {slotInstance.transform.position}");
            }

            // 2. Kiểm tra hoặc Instantiate CanvasCasino
            CasinoGame casinoGame = UnityEngine.Object.FindAnyObjectByType<CasinoGame>(FindObjectsInactive.Include);
            GameObject canvasInstance = null;

            if (casinoGame != null)
            {
                canvasInstance = casinoGame.gameObject;
                Debug.Log($"[SetupCasino] Đã có CanvasCasino trong scene: {canvasInstance.name}");
            }
            else
            {
                canvasInstance = (GameObject)PrefabUtility.InstantiatePrefab(canvasPrefab);
                canvasInstance.name = "CanvasCasino";
                casinoGame = canvasInstance.GetComponentInChildren<CasinoGame>(true);
                // CanvasCasino mặc định nên tắt trong scene để khi bấm E vào máy mới mở lên
                canvasInstance.SetActive(false);
                Debug.Log($"[SetupCasino] Đã tạo CanvasCasino (SetActive = false)");
            }

            // 3. Liên kết các tham chiếu giữa SlotMachine và CanvasCasino
            if (interactable != null && canvasInstance != null)
            {
                SerializedObject soInteractable = new SerializedObject(interactable);
                SerializedProperty propCanvasRoot = soInteractable.FindProperty("casinoCanvasRoot");
                SerializedProperty propCasinoGame = soInteractable.FindProperty("casinoGame");

                if (propCanvasRoot != null) propCanvasRoot.objectReferenceValue = canvasInstance;
                if (propCasinoGame != null && casinoGame != null) propCasinoGame.objectReferenceValue = casinoGame;
                soInteractable.ApplyModifiedProperties();
            }

            if (casinoGame != null && slotInstance != null)
            {
                CasinoRewardDropper dropper = slotInstance.GetComponentInChildren<CasinoRewardDropper>(true);
                if (dropper != null)
                {
                    SerializedObject soCasinoGame = new SerializedObject(casinoGame);
                    SerializedProperty propDropper = soCasinoGame.FindProperty("rewardDropper");
                    if (propDropper != null)
                    {
                        propDropper.objectReferenceValue = dropper;
                        soCasinoGame.ApplyModifiedProperties();
                    }
                }
            }
        }
    }
}
#endif
