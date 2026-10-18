using TER.TDKHOA.NPC;
using UnityEditor;

[CustomEditor(typeof(NPCConversationDefinition))]
public sealed class NPCConversationDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty property = serializedObject.GetIterator();
        bool enterChildren = true;
        bool showCompletionSignal = serializedObject
            .FindProperty("useCompletionSignal").boolValue;

        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (property.propertyPath == "completionSignalId" &&
                !showCompletionSignal)
                continue;

            using (new EditorGUI.DisabledScope(property.propertyPath == "m_Script"))
                EditorGUILayout.PropertyField(property, true);

            if (property.propertyPath == "useCompletionSignal")
                showCompletionSignal = property.boolValue;
        }

        serializedObject.ApplyModifiedProperties();
    }
}
