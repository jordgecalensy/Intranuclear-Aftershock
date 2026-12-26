using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Failsafe.Enemies.Modular;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using UnityEditor;
using UnityEngine;

namespace Failsafe.Enemies.Editor
{
    /// <summary>
    /// Lossless converter from legacy Enemy_ScriptableObject (+ prefab balance overrides)
    /// into a modular EnemyArchetypeConfig asset.
    /// </summary>
    public static class EnemyLegacyConfigConverter
    {
        public static EnemyArchetypeConfig PopulateFromLegacy(
            EnemyArchetypeConfig target,
            Enemy_ScriptableObject legacy,
            GameObject prefab = null)
        {
            target.ConfigureCore(
                legacy.PersistenceArchetypeId,
                legacy.enemyName,
                legacy.enemyHealth,
                legacy.accelaration,
                legacy.angelarSpeed,
                legacy.DummyPrefab);

            var modules = new List<EnemyModuleConfig>();

            modules.Add(new AwarenessModuleConfig
            {
                FillSpeed = legacy.FillSpeed,
                DecaySpeed = legacy.DecaySpeed,
                DecayDelay = legacy.DecayDelay,
                AlertThreshold = legacy.AlertThreshold,
                ChaseThreshold = legacy.ChaseThreshold,
                ChaseExitThreshold = legacy.ChaseExitThreshold
            });

            bool hasVision = prefab == null || prefab.GetComponent<VisualSensor>() != null;
            if (hasVision)
            {
                modules.Add(new VisionSensorModuleConfig
                {
                    OriginDistanceSight = legacy.OriginDistanceSight,
                    OriginAngleView = legacy.OrginAngleViev,
                    VisualFocusTime = legacy.VisualFocusTime,
                    AlertDistanceSight = legacy.AlertDistanceSight,
                    AlertAngleView = legacy.AlertAngleViev,
                    AlertVisualFocusTime = legacy.AlertVisualFocusTime
                });
            }

            bool hasHearing = prefab == null || prefab.GetComponent<NoiseSensor>() != null;
            if (hasHearing)
            {
                modules.Add(new HearingSensorModuleConfig
                {
                    OriginDistanceHearing = legacy.OriginDistanceHearing,
                    MinSoundStrength = legacy.MinSoundStr,
                    MaxSoundStrength = legacy.MaxSoundStr,
                    HearFocusTime = legacy.HearFocusTime,
                    AlertDistanceHearing = legacy.AlertDistanceHearing,
                    AlertMinSoundStrength = legacy.AlertMinSoundStr,
                    AlertHearFocusTime = legacy.AlertHearFocusTime
                });
            }

            modules.Add(new PatrolSearchModuleConfig
            {
                PatrolSpeed = legacy.PatrolingSpeed,
                PatrolWaitTime = legacy.PatrollingWaitTime,
                CheckRadius = legacy.CheckRadius,
                CheckDuration = legacy.CheckDuration,
                CheckInterval = legacy.CheckInterval,
                AlertDuration = 1.5f,
                SearchingSpeed = legacy.SearchingSpeed,
                SearchingDuration = legacy.SearchingDuration,
                SearchRadius = legacy.SearchRadius,
                OffsetSearchingPoint = legacy.offsetSearchingPoint,
                ChangePointInterval = legacy.changePointInterval
            });

            modules.Add(new ChaseModuleConfig
            {
                ChaseSpeed = legacy.ChaseSpeed,
                RequireVisionToAttack = true
            });

            if (legacy.attackType == Enemy_ScriptableObject.AttackType.Melee)
            {
                modules.Add(new MeleeAttackModuleConfig
                {
                    Damage = legacy.Damage,
                    AttackRangeMin = legacy.AttackRangeMin,
                    AttackRangeMax = legacy.AttackRangeMax,
                    AttackDelay = legacy.AttackDelay,
                    AttackCooldown = legacy.AttackCooldown,
                    MeleeRecoilDuration = legacy.MeleeRecoilDuration,
                    MeleeStepDistance = legacy.MeleeStepDistance,
                    MeleeStepSpeed = legacy.MeleeStepSpeed,
                    MeleeStepStoppingDistance = legacy.MeleeStepStoppingDistance,
                    RequireVision = true
                });
            }
            else
            {
                modules.Add(new RangedAttackModuleConfig
                {
                    AttackMode = legacy.attackType == Enemy_ScriptableObject.AttackType.LaserBeam
                        ? RangedAttackMode.LaserBeam
                        : RangedAttackMode.Projectile,
                    Damage = legacy.Damage,
                    AttackRangeMin = legacy.AttackRangeMin,
                    AttackRangeMax = legacy.AttackRangeMax,
                    AttackDuration = legacy.AttackDuration,
                    AttackDelay = legacy.AttackDelay,
                    AttackCooldown = legacy.AttackCooldown,
                    RequireVision = true,
                    LaserVfxPrefab = legacy._laserVfxPrefab,
                    LaserProjectilePrefab = legacy._laserProjectilePrefab
                });
            }

            if (legacy.EnableCharge)
            {
                modules.Add(new ChargeModuleConfig
                {
                    EnableCharge = true,
                    ChargeMinRange = legacy.ChargeMinRange,
                    ChargeMaxRange = legacy.ChargeMaxRange,
                    ChargePrepareDuration = legacy.ChargePrepareDuration,
                    ChargeSpeed = legacy.ChargeSpeed,
                    ChargeTurnSpeed = legacy.ChargeTurnSpeed,
                    ChargeDistance = legacy.ChargeDistance,
                    ChargeRecoveryDuration = legacy.ChargeRecoveryDuration,
                    ChargeCooldown = legacy.ChargeCooldown,
                    ChargeWallStunDuration = legacy.ChargeWallStunDuration,
                    ChargeHitEffects = legacy.ChargeHitEffects,
                    ChargeObstacleLayers = legacy.ChargeObstacleLayers,
                    ChargeTargetLayers = legacy.ChargeTargetLayers,
                    ChargePushableLayers = legacy.ChargePushableLayers,
                    ChargePushMaxMass = legacy.ChargePushMaxMass,
                    ChargePushMaxSize = legacy.ChargePushMaxSize,
                    ChargePushSpeed = legacy.ChargePushSpeed,
                    RequireVision = true
                });
            }

            if (prefab != null)
            {
                BorzoiGrenadeLauncher launcher = prefab.GetComponent<BorzoiGrenadeLauncher>();
                if (launcher != null)
                {
                    modules.Add(new GrenadeLauncherModuleConfig
                    {
                        GrenadesPerBelt = GetPrivateField<int>(launcher, "_grenadesPerBelt"),
                        FlashGrenadesPerBelt = GetPrivateField<int>(launcher, "_flashGrenadesPerBelt"),
                        MinRange = GetPrivateField<float>(launcher, "_minRange"),
                        MaxRange = GetPrivateField<float>(launcher, "_maxRange"),
                        ThrowCooldown = GetPrivateField<float>(launcher, "_throwCooldown"),
                        FlightTime = GetPrivateField<float>(launcher, "_flightTime"),
                        EnableRetreat = true,
                        RetreatSpeed = GetPrivateField<float>(launcher, "_retreatSpeed"),
                        DefensiveMeleeEffects = GetPrivateField<EffectBundle>(launcher, "_defensiveMeleeEffects"),
                        SpentMeleeDamageMultiplier = GetPrivateField<float>(launcher, "_spentMeleeDamageMultiplier"),
                        SpentMeleeCooldownMultiplier = GetPrivateField<float>(launcher, "_spentMeleeCooldownMultiplier")
                    });
                }

                Enemy enemyComp = prefab.GetComponent<Enemy>();
                if (enemyComp != null)
                {
                    WeakPoint stunWeakPoint = GetPrivateField<WeakPoint>(enemyComp, "_stunWeakPoint");
                    if (stunWeakPoint != null)
                    {
                        modules.Add(new WeakPointStunModuleConfig
                        {
                            StunDuration = GetPrivateField<float>(enemyComp, "_weakPointStunDuration"),
                            MoveSpeedReductionPercent = GetPrivateField<float>(enemyComp, "_weakPointMoveSpeedReductionPercent")
                        });
                    }
                }

                bool hasPhysicsStunComponent = prefab.GetComponent<EnemyPhysicsStunComponent>() != null;
                bool hasNonZeroPhysicsStun = legacy.MinStunTime > 0 || legacy.MaxStunTime > 0 || legacy.StunMultiplier > 0f;
                if (hasPhysicsStunComponent && hasNonZeroPhysicsStun)
                {
                    modules.Add(new PhysicsStunModuleConfig
                    {
                        MinStunTime = legacy.MinStunTime,
                        MaxStunTime = legacy.MaxStunTime,
                        StunMultiplier = legacy.StunMultiplier
                    });
                }
            }
            else if (legacy.MinStunTime > 0 || legacy.MaxStunTime > 0 || legacy.StunMultiplier > 0f)
            {
                modules.Add(new PhysicsStunModuleConfig
                {
                    MinStunTime = legacy.MinStunTime,
                    MaxStunTime = legacy.MaxStunTime,
                    StunMultiplier = legacy.StunMultiplier
                });
            }

            target.SetModules(modules);
            return target;
        }

        [MenuItem("Failsafe/Enemies/Convert 4 Core Enemies To Modular Archetypes")]
        public static void ConvertCoreEnemies()
        {
            // Order follows staged migration verification: Mastiff -> Borzoi -> Walker -> Spider.
            ConvertSinglePrefab(
                "Assets/Failsafe/Enemies/Mastiff/Mastiff.prefab",
                "Assets/Failsafe/Enemies/Mastiff/Mastiff_Archetype.asset");
            ConvertSinglePrefab(
                "Assets/Failsafe/Enemies/Borzoi/Borzoi.prefab",
                "Assets/Failsafe/Enemies/Borzoi/Borzoi_Archetype.asset");
            ConvertSinglePrefab(
                "Assets/Failsafe/Enemies/Walker_Patrol_Bot_1/Walker_Patrol_Bot_1 1 (1).prefab",
                "Assets/Failsafe/Enemies/Parameters/Walker_Archetype.asset");
            ConvertSinglePrefab(
                "Assets/Failsafe/Enemies/Spider_Enemy/Spider_enemy.prefab",
                "Assets/Failsafe/Enemies/Parameters/Spider_Archetype.asset");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EnemyArchetypeValidator.ValidateAllEnemyPrefabs();
        }

        public static EnemyArchetypeConfig ConvertSinglePrefab(string prefabPath, string outputAssetPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[EnemyLegacyConfigConverter] Prefab not found: '{prefabPath}'.");
                return null;
            }

            Enemy enemy = prefab.GetComponent<Enemy>();
            if (enemy == null || enemy.EnemyConfig == null)
            {
                Debug.LogError($"[EnemyLegacyConfigConverter] Prefab '{prefabPath}' is missing Enemy or legacy EnemyConfig.");
                return null;
            }

            EnemyArchetypeConfig archetype = AssetDatabase.LoadAssetAtPath<EnemyArchetypeConfig>(outputAssetPath);
            if (archetype == null)
            {
                string directory = Path.GetDirectoryName(outputAssetPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                archetype = ScriptableObject.CreateInstance<EnemyArchetypeConfig>();
                AssetDatabase.CreateAsset(archetype, outputAssetPath);
            }

            PopulateFromLegacy(archetype, enemy.EnemyConfig, prefab);
            EditorUtility.SetDirty(archetype);

            using (var scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
            {
                Enemy prefabEnemy = scope.prefabContentsRoot.GetComponent<Enemy>();
                var so = new SerializedObject(prefabEnemy);
                so.FindProperty("_archetypeConfig").objectReferenceValue = archetype;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Debug.Log($"[EnemyLegacyConfigConverter] Converted '{prefabPath}' -> '{outputAssetPath}' ({archetype.Modules.Count} modules).");
            return archetype;
        }

        private static T GetPrivateField<T>(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return field != null ? (T)field.GetValue(target) : default;
        }
    }
}
