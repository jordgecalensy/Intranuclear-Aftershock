using System;
using System.Collections.Generic;
using System.Linq;
using Failsafe.Enemies.Modular;
using UnityEditor;
using UnityEngine;

namespace Failsafe.Enemies.Editor
{
    [CustomEditor(typeof(EnemyArchetypeConfig))]
    public sealed class EnemyArchetypeConfigEditor : UnityEditor.Editor
    {
        private SerializedProperty _persistenceId;
        private SerializedProperty _enemyName;
        private SerializedProperty _maxHealth;
        private SerializedProperty _acceleration;
        private SerializedProperty _angularSpeed;
        private SerializedProperty _dummyPrefab;
        private SerializedProperty _modules;

        private void OnEnable()
        {
            _persistenceId = serializedObject.FindProperty("_persistenceArchetypeId");
            _enemyName = serializedObject.FindProperty("_enemyName");
            _maxHealth = serializedObject.FindProperty("_maxHealth");
            _acceleration = serializedObject.FindProperty("_acceleration");
            _angularSpeed = serializedObject.FindProperty("_angularSpeed");
            _dummyPrefab = serializedObject.FindProperty("_dummyPrefab");
            _modules = serializedObject.FindProperty("_modules");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("Core Identity & Stats", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(_persistenceId);
                EditorGUILayout.PropertyField(_enemyName);
                EditorGUILayout.PropertyField(_maxHealth);
                EditorGUILayout.PropertyField(_acceleration);
                EditorGUILayout.PropertyField(_angularSpeed);
                EditorGUILayout.PropertyField(_dummyPrefab);
            }

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Behavior Modules ({_modules.arraySize})", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("+ Add Module", GUILayout.Width(120f)))
                    ShowAddModuleMenu();
            }

            DrawModulesList();

            serializedObject.ApplyModifiedProperties();

            DrawValidationSummary((EnemyArchetypeConfig)target);
        }

        private void DrawModulesList()
        {
            if (_modules.arraySize == 0)
            {
                EditorGUILayout.HelpBox("No modules added yet. Click '+ Add Module' to compose this enemy.", MessageType.Info);
                return;
            }

            int removeIndex = -1;
            int moveFrom = -1;
            int moveTo = -1;

            for (int i = 0; i < _modules.arraySize; i++)
            {
                SerializedProperty element = _modules.GetArrayElementAtIndex(i);
                EnemyModuleConfig moduleObj = element.managedReferenceValue as EnemyModuleConfig;
                string title = moduleObj != null
                    ? $"{moduleObj.DisplayName}  (order {moduleObj.InstallOrder})"
                    : $"<Missing Module #{i}>";

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        element.isExpanded = EditorGUILayout.Foldout(element.isExpanded, title, true, EditorStyles.foldoutHeader);
                        GUILayout.FlexibleSpace();

                        using (new EditorGUI.DisabledScope(i == 0))
                        {
                            if (GUILayout.Button("▲", GUILayout.Width(24f)))
                            {
                                moveFrom = i;
                                moveTo = i - 1;
                            }
                        }

                        using (new EditorGUI.DisabledScope(i == _modules.arraySize - 1))
                        {
                            if (GUILayout.Button("▼", GUILayout.Width(24f)))
                            {
                                moveFrom = i;
                                moveTo = i + 1;
                            }
                        }

                        if (GUILayout.Button("×", GUILayout.Width(24f)))
                            removeIndex = i;
                    }

                    if (element.isExpanded && moduleObj != null)
                    {
                        EditorGUI.indentLevel++;
                        SerializedProperty iterator = element.Copy();
                        SerializedProperty endProperty = element.GetEndProperty();
                        if (iterator.NextVisible(true))
                        {
                            while (!SerializedProperty.EqualContents(iterator, endProperty))
                            {
                                EditorGUILayout.PropertyField(iterator, true);
                                if (!iterator.NextVisible(false))
                                    break;
                            }
                        }
                        EditorGUI.indentLevel--;
                    }
                }
            }

            if (moveFrom >= 0 && moveTo >= 0)
                _modules.MoveArrayElement(moveFrom, moveTo);

            if (removeIndex >= 0)
                _modules.DeleteArrayElementAtIndex(removeIndex);
        }

        private void ShowAddModuleMenu()
        {
            var config = (EnemyArchetypeConfig)target;
            var existingTypes = new HashSet<Type>(
                config.Modules.Where(m => m != null).Select(m => m.GetType()));

            List<Type> moduleTypes = TypeCache.GetTypesDerivedFrom<EnemyModuleConfig>()
                .Where(t => !t.IsAbstract && !t.IsGenericType && t.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(t => ((EnemyModuleConfig)Activator.CreateInstance(t)).InstallOrder)
                .ThenBy(t => t.Name)
                .ToList();

            var menu = new GenericMenu();
            foreach (Type type in moduleTypes)
            {
                var sample = (EnemyModuleConfig)Activator.CreateInstance(type);
                string label = sample.DisplayName;
                if (existingTypes.Contains(type))
                {
                    menu.AddDisabledItem(new GUIContent($"{label} (already added)"));
                }
                else
                {
                    menu.AddItem(new GUIContent(label), false, () => AddModule(type));
                }
            }

            menu.ShowAsContext();
        }

        private void AddModule(Type moduleType)
        {
            serializedObject.Update();
            int index = _modules.arraySize;
            _modules.InsertArrayElementAtIndex(index);
            SerializedProperty element = _modules.GetArrayElementAtIndex(index);
            element.managedReferenceValue = Activator.CreateInstance(moduleType);
            element.isExpanded = true;
            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
        }

        private static void DrawValidationSummary(EnemyArchetypeConfig config)
        {
            List<string> issues = config.ValidateAll();
            if (issues.Count == 0)
                return;

            EditorGUILayout.Space(6f);
            EditorGUILayout.HelpBox(string.Join("\n", issues), MessageType.Warning);
        }
    }
}
