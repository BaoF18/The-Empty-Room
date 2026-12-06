using UnityEditor;

[CustomEditor(typeof(ObjectiveDefinition))]
public sealed class ObjectiveDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        Draw("m_Script");
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Identity", EditorStyles.boldLabel);
        Draw("id");
        Draw("title");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Condition", EditorStyles.boldLabel);
        Draw("conditionType");

        // Use intValue because ObjectiveConditionType has non-contiguous serialized values (0, 4, 5).
        ObjectiveConditionType condition =
            (ObjectiveConditionType)serializedObject
                .FindProperty("conditionType").intValue;

        if (condition == ObjectiveConditionType.InventoryContains)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Inventory Requirement", EditorStyles.boldLabel);
            Draw("requiredItemId");
        }
        else if (condition == ObjectiveConditionType.FlagSet)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Flag Requirement (checks existing + newly set flags)", EditorStyles.boldLabel);
            Draw("completionSignals");
            Draw("completionMatchMode");
        }
        else
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Completion (Signals / Flags)", EditorStyles.boldLabel);
            Draw("completionSignals");
            Draw("completionMatchMode");
        }

        serializedObject.ApplyModifiedProperties();
    }

    private void Draw(string propertyName)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null)
            return;

        using (new EditorGUI.DisabledScope(propertyName == "m_Script"))
            EditorGUILayout.PropertyField(property, true);
    }
}
