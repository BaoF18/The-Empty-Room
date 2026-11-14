using UnityEditor;
using UnityEngine;

namespace TER.EnemyAI
{
    public static class StorySpawnPointMenu
    {
        [MenuItem("GameObject/The Empty Room/Story Spawn Point", false, 10)]
        static void CreateSpawnPoint()
        {
            var pointObject = new GameObject("StorySpawnPoint");
            Undo.RegisterCreatedObjectUndo(pointObject, "Create Story Spawn Point");
            pointObject.AddComponent<StorySpawnPoint>();

            if (Selection.activeTransform != null)
                Undo.SetTransformParent(pointObject.transform, Selection.activeTransform, "Create Story Spawn Point");

            Selection.activeGameObject = pointObject;
        }
    }
}
