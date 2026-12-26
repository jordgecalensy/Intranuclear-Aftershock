using System.Collections.Generic;
using Failsafe.Enemies.Modular;
using UnityEditor;
using UnityEngine;

namespace Failsafe.Enemies.Editor
{
    /// <summary>
    /// Standalone Editor validator verifying Enemy prefab <-> EnemyArchetypeConfig compatibility.
    /// </summary>
    public static class EnemyArchetypeValidator
    {
        public static List<string> ValidateEnemyObject(Enemy enemy)
        {
            var issues = new List<string>();
            if (enemy == null)
            {
                issues.Add("Enemy component is null.");
                return issues;
            }

            EnemyArchetypeConfig archetype = enemy.ArchetypeConfig;
            if (archetype == null)
            {
                if (enemy.EnemyConfig == null)
                    issues.Add($"Enemy '{enemy.name}' has neither ArchetypeConfig nor legacy EnemyConfig assigned.");
                return issues;
            }

            issues.AddRange(archetype.ValidateAll(enemy.gameObject));

            // Extra prefab hygiene checks: warn if a sensor component sits on the prefab without its module.
            if (enemy.GetComponent<VisualSensor>() != null && !archetype.HasModule<VisionSensorModuleConfig>())
                issues.Add($"Prefab '{enemy.name}' has a VisualSensor component, but VisionSensorModuleConfig is not added.");

            if (enemy.GetComponent<NoiseSensor>() != null && !archetype.HasModule<HearingSensorModuleConfig>())
                issues.Add($"Prefab '{enemy.name}' has a NoiseSensor component, but HearingSensorModuleConfig is not added.");

            return issues;
        }

        [MenuItem("Failsafe/Enemies/Validate All Modular Enemy Prefabs")]
        public static void ValidateAllEnemyPrefabs()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Failsafe/Enemies" });
            int checkedCount = 0;
            int issueCount = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                    continue;

                Enemy enemy = prefab.GetComponent<Enemy>();
                if (enemy == null || enemy.ArchetypeConfig == null)
                    continue;

                checkedCount++;
                List<string> issues = ValidateEnemyObject(enemy);
                foreach (string issue in issues)
                {
                    issueCount++;
                    Debug.LogWarning($"[EnemyArchetypeValidator] {path}: {issue}", prefab);
                }
            }

            Debug.Log($"[EnemyArchetypeValidator] Checked {checkedCount} modular enemy prefab(s); found {issueCount} issue(s).");
        }
    }

    [CustomEditor(typeof(Enemy))]
    public sealed class EnemyInspectorValidatorView : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var enemy = (Enemy)target;
            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            if (issues.Count > 0)
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox("Archetype Validation:\n- " + string.Join("\n- ", issues), MessageType.Warning);
            }
        }
    }
}
