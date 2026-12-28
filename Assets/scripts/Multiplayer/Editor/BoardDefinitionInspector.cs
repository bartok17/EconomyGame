using System.Collections.Generic;
using EconomyGame.Board;
using UnityEditor;
using UnityEngine;

namespace EconomyGame.Multiplayer.Editor
{
    [CustomEditor(typeof(BoardDefinition))]
    public sealed class BoardDefinitionInspector : UnityEditor.Editor
    {
        private readonly Dictionary<int, bool> expanded = new Dictionary<int, bool>();
        private SerializedProperty templateProperty;
        private SerializedProperty spacesProperty;
        private bool expandAllDescriptions;

        private void OnEnable()
        {
            templateProperty = serializedObject.FindProperty("template");
            spacesProperty = serializedObject.FindProperty("spaces");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            if (templateProperty != null)
            {
                EditorGUILayout.PropertyField(templateProperty);
            }

            int spaceCount = spacesProperty != null ? spacesProperty.arraySize : 0;
            int describedCount = CountDescribedSpaces(spaceCount);

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                $"{spaceCount} spaces · {describedCount}/{spaceCount} descriptions set",
                describedCount == spaceCount && spaceCount > 0 ? MessageType.Info : MessageType.Warning);

            if (GUILayout.Button(expandAllDescriptions ? "Collapse all descriptions" : "Expand all descriptions"))
            {
                expandAllDescriptions = !expandAllDescriptions;
                expanded.Clear();
            }

            if (spacesProperty != null)
            {
                for (int i = 0; i < spacesProperty.arraySize; i++)
                {
                    DrawSpace(spacesProperty.GetArrayElementAtIndex(i), i);
                }
            }

            serializedObject.ApplyModifiedProperties();
        }

        private int CountDescribedSpaces(int spaceCount)
        {
            int described = 0;

            for (int i = 0; i < spaceCount; i++)
            {
                SerializedProperty description = spacesProperty
                    .GetArrayElementAtIndex(i)
                    .FindPropertyRelative("description");

                if (description != null && !string.IsNullOrWhiteSpace(description.stringValue))
                {
                    described++;
                }
            }

            return described;
        }

        private void DrawSpace(SerializedProperty space, int index)
        {
            SerializedProperty nameProperty = space.FindPropertyRelative("displayName");
            SerializedProperty typeProperty = space.FindPropertyRelative("type");
            SerializedProperty descriptionProperty = space.FindPropertyRelative("description");

            string displayName = nameProperty != null ? nameProperty.stringValue : string.Empty;
            string typeName = typeProperty != null && typeProperty.enumDisplayNames != null
                ? typeProperty.enumDisplayNames[typeProperty.enumValueIndex]
                : string.Empty;
            bool hasDescription = descriptionProperty != null && !string.IsNullOrWhiteSpace(descriptionProperty.stringValue);

            string label = $"#{index:00} · {displayName} ({typeName})";
            label += hasDescription ? "  ✓" : "  — no description";

            bool isExpanded = expandAllDescriptions || (expanded.TryGetValue(index, out bool open) && open);
            bool newExpanded = EditorGUILayout.Foldout(isExpanded, label, true);

            if (!expandAllDescriptions)
            {
                expanded[index] = newExpanded;
            }

            if (!newExpanded)
            {
                return;
            }

            EditorGUI.indentLevel++;

            if (descriptionProperty != null)
            {
                EditorGUILayout.PropertyField(
                    descriptionProperty,
                    new GUIContent("Description"),
                    true,
                    GUILayout.MinHeight(60f));
            }

            DrawRelative(space, "displayName");
            DrawRelative(space, "type");
            DrawRelative(space, "price");
            DrawRelative(space, "baseRent");
            DrawRelative(space, "houseCost");
            DrawRelative(space, "rentTable");
            DrawRelative(space, "colorGroup");
            DrawRelative(space, "iconKey");
            DrawRelative(space, "accentOverride");
            DrawRelative(space, "useAccentOverride");
            DrawRelative(space, "prefabOverride");

            EditorGUI.indentLevel--;
            EditorGUILayout.Space(4f);
        }

        private static void DrawRelative(SerializedProperty parent, string propertyName)
        {
            SerializedProperty property = parent.FindPropertyRelative(propertyName);

            if (property != null)
            {
                EditorGUILayout.PropertyField(property);
            }
        }
    }
}
