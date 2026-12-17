#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TER.UI.Effects
{
    /// <summary>
    /// Custom Inspector for UIButtonEffects providing a "+ Add Effect" dropdown
    /// that discovers all concrete UIButtonEffectBase subclasses automatically.
    /// Wrapped in UNITY_EDITOR so it can live alongside runtime scripts without breaking builds.
    /// </summary>
    [CustomEditor(typeof(UIButtonEffects))]
    public class UIButtonEffectsEditor : Editor
    {
        private SerializedProperty _useUnscaledTimeProp;
        private SerializedProperty _respectInteractableProp;
        private SerializedProperty _effectsProp;

        private void OnEnable()
        {
            _useUnscaledTimeProp = serializedObject.FindProperty("useUnscaledTime");
            _respectInteractableProp = serializedObject.FindProperty("respectInteractable");
            _effectsProp = serializedObject.FindProperty("effects");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("General", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_useUnscaledTimeProp);
            EditorGUILayout.PropertyField(_respectInteractableProp);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField($"Effects ({_effectsProp.arraySize})", EditorStyles.boldLabel);

            int removeIndex = -1;

            for (int i = 0; i < _effectsProp.arraySize; i++)
            {
                SerializedProperty elementProp = _effectsProp.GetArrayElementAtIndex(i);
                UIButtonEffectBase instance = elementProp.managedReferenceValue as UIButtonEffectBase;
                string label = instance != null ? instance.DisplayName : "Missing Effect (Null)";

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();

                elementProp.isExpanded = EditorGUILayout.Foldout(elementProp.isExpanded, label, true, EditorStyles.foldoutHeader);

                if (GUILayout.Button("Remove", GUILayout.Width(64f)))
                {
                    removeIndex = i;
                }

                EditorGUILayout.EndHorizontal();

                if (elementProp.isExpanded && instance != null)
                {
                    EditorGUI.indentLevel++;
                    DrawChildProperties(elementProp);
                    EditorGUI.indentLevel--;
                }

                EditorGUILayout.EndVertical();
            }

            if (removeIndex >= 0)
            {
                _effectsProp.DeleteArrayElementAtIndex(removeIndex);
            }

            EditorGUILayout.Space(6f);

            if (GUILayout.Button("+ Add Effect", GUILayout.Height(28f)))
            {
                ShowAddEffectMenu();
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawChildProperties(SerializedProperty parentProp)
        {
            SerializedProperty iterator = parentProp.Copy();
            SerializedProperty endProp = iterator.GetEndProperty();

            if (!iterator.NextVisible(true))
            {
                return;
            }

            while (!SerializedProperty.EqualContents(iterator, endProp))
            {
                EditorGUILayout.PropertyField(iterator, true);
                if (!iterator.NextVisible(false))
                {
                    break;
                }
            }
        }

        private void ShowAddEffectMenu()
        {
            GenericMenu menu = new GenericMenu();
            List<Type> effectTypes = new List<Type>();

            foreach (Type type in TypeCache.GetTypesDerivedFrom<UIButtonEffectBase>())
            {
                if (type.IsAbstract || type.IsGenericType || !type.IsClass)
                {
                    continue;
                }

                effectTypes.Add(type);
            }

            effectTypes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));

            if (effectTypes.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No UIButtonEffectBase subclasses found"));
            }
            else
            {
                foreach (Type type in effectTypes)
                {
                    string displayName = ObjectNames.NicifyVariableName(type.Name);
                    menu.AddItem(new GUIContent(displayName), false, () => AddEffectInstance(type));
                }
            }

            menu.ShowAsContext();
        }

        private void AddEffectInstance(Type effectType)
        {
            serializedObject.Update();

            UIButtonEffectBase newEffect = (UIButtonEffectBase)Activator.CreateInstance(effectType);
            int index = _effectsProp.arraySize;
            _effectsProp.InsertArrayElementAtIndex(index);

            SerializedProperty newElement = _effectsProp.GetArrayElementAtIndex(index);
            newElement.managedReferenceValue = newEffect;
            newElement.isExpanded = true;

            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif

