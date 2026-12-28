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
                issues.Add($"Enemy '{enemy.name}' has no archetype assigned.");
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
                if (enemy == null)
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
            if (enemy.ArchetypeConfig != null && GUILayout.Button("Open behavior and balance settings"))
                Selection.activeObject = enemy.ArchetypeConfig;

            if (enemy.ArchetypeConfig != null && enemy.ArchetypeConfig.HasModule<RangedAttackModuleConfig>())
            {
                var weapon = enemy.GetComponent<WeaponController>();
                if (weapon != null && weapon.weaponStrategy != null && GUILayout.Button("Open ranged weapon settings"))
                    Selection.activeObject = weapon.weaponStrategy;
            }

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            if (issues.Count > 0)
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox("Archetype Validation:\n- " + string.Join("\n- ", issues), MessageType.Warning);
            }
        }
    }

    // Standalone sensors still use the component values. Enemy modules overwrite them on startup.
    [CustomEditor(typeof(Sensor), true)]
    public sealed class EnemySensorInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var sensor = (Sensor)target;
            var enemy = sensor.GetComponent<Enemy>();
            if (enemy == null || enemy.ArchetypeConfig == null ||
                !(sensor is VisualSensor || sensor is NoiseSensor))
            {
                DrawDefaultInspector();
                return;
            }

            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "FocusingTime", "Distance",
                "_viewAngle", "_minSoundStrength", "_maxSoundStrength");
            serializedObject.ApplyModifiedProperties();
            if (GUILayout.Button("Open sensor settings in archetype"))
                Selection.activeObject = enemy.ArchetypeConfig;
        }
    }
}
