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
        Draw("description");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Rules", EditorStyles.boldLabel);
        Draw("isOptional");
        Draw("conditionType");

        ObjectiveConditionType condition =
            (ObjectiveConditionType)serializedObject
                .FindProperty("conditionType").enumValueIndex;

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

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Failure (optional)", EditorStyles.boldLabel);
        Draw("failSignals");
        Draw("failMatchMode");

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
