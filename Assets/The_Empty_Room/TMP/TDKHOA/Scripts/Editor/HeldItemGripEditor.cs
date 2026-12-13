#if UNITY_EDITOR
using TER.Items;
using UnityEditor;
using UnityEngine;

namespace TER.TDKHOA.Items.EditorTools
{
    [CustomEditor(typeof(HeldItemController))]
    public class HeldItemGripEditor : UnityEditor.Editor
    {
        private string statusMessage;
        private MessageType statusType = MessageType.Info;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            HeldItemController controller = (HeldItemController)target;
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Procedural Grip & Finger Tools", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "Enter Play Mode and equip an item to visually adjust its grip in Scene View and save RightHandGrip / LeftHandGrip directly to its Prefab.",
                    MessageType.Info);
                return;
            }

            if (!controller.IsHolding || controller.HeldObject == null)
            {
                EditorGUILayout.HelpBox("Equip an item in Play Mode to use live grip tools.", MessageType.Info);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Select Held Object"))
            {
                Selection.activeGameObject = controller.HeldObject;
                EditorGUIUtility.PingObject(controller.HeldObject);
            }

            if (GUILayout.Button("Re-Wrap Fingers"))
            {
                FirstPersonArmRig rig = controller.GetComponent<FirstPersonArmRig>();
                if (rig != null)
                {
                    rig.RequestFingerRewrap();
                    SetStatus("Re-wrapped fingers onto the current item surface.", MessageType.Info);
                }
            }
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Save Current Grip To Prefab", GUILayout.Height(28f)))
            {
                SaveCurrentGripToPrefab(controller);
            }

            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }
        }

        private void SaveCurrentGripToPrefab(HeldItemController controller)
        {
            string itemId = controller.DisplayedItemId;
            GameObject heldObj = controller.HeldObject;
            Transform holdPoint = controller.HoldPoint;

            if (string.IsNullOrEmpty(itemId) || heldObj == null || holdPoint == null)
            {
                SetStatus("No active held item or hold point found.", MessageType.Warning);
                return;
            }

            GameObject sourcePrefab = FindSourcePrefab(controller, itemId);
            if (sourcePrefab == null)
            {
                SetStatus($"Could not find a source Prefab asset for item ID '{itemId}'. Ensure it is registered on ItemDropController or exists as a Prefab with ItemPickup.", MessageType.Error);
                return;
            }

            string prefabPath = AssetDatabase.GetAssetPath(sourcePrefab);
            if (string.IsNullOrEmpty(prefabPath))
            {
                SetStatus($"Found object '{sourcePrefab.name}' for '{itemId}', but it is not a saved Prefab asset.", MessageType.Error);
                return;
            }

            // Inverse of HeldItemController.AlignGrip: place RightHandGrip in heldObj local space at holdPoint's pose.
            Vector3 rightGripLocalPos = heldObj.transform.InverseTransformPoint(holdPoint.position);
            Quaternion rightGripLocalRot = Quaternion.Inverse(heldObj.transform.rotation) * holdPoint.rotation;

            bool saveLeftGrip = false;
            Vector3 leftGripLocalPos = Vector3.zero;
            Quaternion leftGripLocalRot = Quaternion.identity;
            Transform activeLeftGrip = controller.LeftGripTarget;
            if (activeLeftGrip != null && activeLeftGrip.gameObject.activeInHierarchy)
            {
                saveLeftGrip = true;
                leftGripLocalPos = heldObj.transform.InverseTransformPoint(activeLeftGrip.position);
                leftGripLocalRot = Quaternion.Inverse(heldObj.transform.rotation) * activeLeftGrip.rotation;
            }

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform rightGrip = FindChildRecursive(prefabRoot.transform, "RightHandGrip");
                if (rightGrip == null)
                {
                    GameObject gripObj = new GameObject("RightHandGrip");
                    rightGrip = gripObj.transform;
                    rightGrip.SetParent(prefabRoot.transform, false);
                }

                rightGrip.localPosition = rightGripLocalPos;
                rightGrip.localRotation = rightGripLocalRot;
                rightGrip.localScale = Vector3.one;

                if (saveLeftGrip)
                {
                    Transform leftGrip = FindChildRecursive(prefabRoot.transform, "LeftHandGrip");
                    if (leftGrip == null)
                    {
                        GameObject leftObj = new GameObject("LeftHandGrip");
                        leftGrip = leftObj.transform;
                        leftGrip.SetParent(prefabRoot.transform, false);
                    }

                    leftGrip.localPosition = leftGripLocalPos;
                    leftGrip.localRotation = leftGripLocalRot;
                    leftGrip.localScale = Vector3.one;
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
                EditorGUIUtility.PingObject(sourcePrefab);
                SetStatus(
                    saveLeftGrip
                        ? $"Saved RightHandGrip & LeftHandGrip to '{prefabPath}'."
                        : $"Saved RightHandGrip to '{prefabPath}'.",
                    MessageType.Info);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static GameObject FindSourcePrefab(HeldItemController controller, string itemId)
        {
            GameObject canonical = controller.GetCanonicalSourcePrefab(itemId);
            if (canonical != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(canonical)))
                return canonical;

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab");
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                    continue;

                ItemPickup pickup = prefab.GetComponentInChildren<ItemPickup>(true);
                if (pickup != null && pickup.Item != null && pickup.Item.Id == itemId)
                    return prefab;
            }

            return null;
        }

        private static Transform FindChildRecursive(Transform root, string childName)
        {
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == childName)
                    return children[i];
            }

            return null;
        }

        private void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
            Repaint();
        }
    }
}
#endif
