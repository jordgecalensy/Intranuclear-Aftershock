using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Single modular ScriptableObject per enemy archetype.
    /// Contains minimal shared Core metadata plus only the [SerializeReference] behavior modules
    /// actually used by this enemy.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyArchetype", menuName = "ScriptableObjects/Enemy Archetype (Modular)", order = 2)]
    public sealed class EnemyArchetypeConfig : ScriptableObject, IEnemyArchetypeMetadata
    {
        [Header("Core Identity & Persistence")]
        [SerializeField]
        [Tooltip("Stable ID of this enemy archetype used by run saves, for example: mastiff.")]
        private string _persistenceArchetypeId;

        [SerializeField] private string _enemyName;

        [Header("Core Stats")]
        [SerializeField, Min(1f)] private float _maxHealth = 100f;

        [Header("Death")]
        [SerializeField] private GameObject _dummyPrefab;

        [Header("Behavior Modules")]
        [SerializeReference] private List<EnemyModuleConfig> _modules = new List<EnemyModuleConfig>();

        public string PersistenceArchetypeId => _persistenceArchetypeId;
        public string EnemyName => _enemyName;
        public float MaxHealth => _maxHealth;
        public GameObject DummyPrefab => _dummyPrefab;
        public string ConfigName => name;
        public IReadOnlyList<EnemyModuleConfig> Modules => _modules;

        public T GetModule<T>() where T : EnemyModuleConfig
        {
            if (_modules == null) return null;
            for (int i = 0; i < _modules.Count; i++)
            {
                if (_modules[i] is T typed)
                    return typed;
            }

            return null;
        }

        public bool HasModule<T>() where T : EnemyModuleConfig => GetModule<T>() != null;

        public void ConfigureCore(
            string persistenceArchetypeId,
            string enemyName,
            float maxHealth,
            GameObject dummyPrefab)
        {
            _persistenceArchetypeId = persistenceArchetypeId;
            _enemyName = enemyName;
            _maxHealth = maxHealth;
            _dummyPrefab = dummyPrefab;
        }

        public void SetModules(List<EnemyModuleConfig> modules)
        {
            _modules = modules ?? new List<EnemyModuleConfig>();
        }

        public List<EnemyModuleConfig> GetOrderedModules()
        {
            var ordered = new List<EnemyModuleConfig>();
            if (_modules == null)
                return ordered;

            for (int i = 0; i < _modules.Count; i++)
            {
                if (_modules[i] != null)
                    ordered.Add(_modules[i]);
            }

            // Insertion sort preserves exact Inspector order for equal InstallOrder values.
            for (int i = 1; i < ordered.Count; i++)
            {
                EnemyModuleConfig current = ordered[i];
                int j = i - 1;
                while (j >= 0 && ordered[j].InstallOrder > current.InstallOrder)
                {
                    ordered[j + 1] = ordered[j];
                    j--;
                }

                ordered[j + 1] = current;
            }

            return ordered;
        }

        public List<string> ValidateAll(GameObject prefabRoot = null)
        {
            var issues = new List<string>();

            if (string.IsNullOrWhiteSpace(_persistenceArchetypeId))
                issues.Add("Core: PersistenceArchetypeId is empty.");

            if (_maxHealth <= 0f)
                issues.Add("Core: MaxHealth must be greater than 0.");

            var seenTypes = new HashSet<Type>();
            if (_modules == null || _modules.Count == 0)
            {
                issues.Add("Modules: No behavior modules configured.");
                return issues;
            }

            for (int i = 0; i < _modules.Count; i++)
            {
                EnemyModuleConfig module = _modules[i];
                if (module == null)
                {
                    issues.Add($"Modules[{i}]: Null module slot.");
                    continue;
                }

                if (!seenTypes.Add(module.GetType()))
                    issues.Add($"Modules: Duplicate module '{module.DisplayName}'.");

                module.Validate(this, prefabRoot, issues);
            }

            bool chase = HasModule<ChaseModuleConfig>();
            bool patrol = HasModule<PatrolSearchModuleConfig>();
            bool grenades = HasModule<GrenadeLauncherModuleConfig>();
            var melee = GetModule<MeleeAttackModuleConfig>();
            var ranged = GetModule<RangedAttackModuleConfig>();
            var charge = GetModule<ChargeModuleConfig>();
            if (!patrol && !chase)
                issues.Add("Modules: Add PatrolSearch or Chase to leave the default state.");
            if (!chase && (melee != null || ranged != null || grenades))
                issues.Add("Attacks require ChaseModuleConfig.");
            if (chase && !HasModule<AwarenessModuleConfig>())
                issues.Add("Chase requires AwarenessModuleConfig.");
            if (patrol && HasModule<AwarenessModuleConfig>() && !chase)
                issues.Add("Patrol alert requires ChaseModuleConfig to leave the alert state.");
            if (!HasModule<VisionSensorModuleConfig>() && (grenades || melee?.RequireVision == true ||
                ranged?.RequireVision == true || (charge != null && charge.EnableCharge && charge.RequireVision)))
                issues.Add("Attacks with RequireVision and grenade launchers require VisionSensorModuleConfig.");
            return issues;
        }
    }
}
