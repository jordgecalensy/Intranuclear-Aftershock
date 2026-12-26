using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Failsafe.Enemies.Editor;
using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Tests
{
    [TestFixture]
    public sealed class EnemyModularArchitectureTests
    {
        private const string MastiffPrefabPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff.prefab";
        private const string MastiffArchetypePath = "Assets/Failsafe/Enemies/Mastiff/Mastiff_Archetype.asset";
        private const string BorzoiPrefabPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi.prefab";
        private const string BorzoiArchetypePath = "Assets/Failsafe/Enemies/Borzoi/Borzoi_Archetype.asset";
        private const string WalkerPrefabPath = "Assets/Failsafe/Enemies/Walker_Patrol_Bot_1/Walker_Patrol_Bot_1 1 (1).prefab";
        private const string WalkerArchetypePath = "Assets/Failsafe/Enemies/Parameters/Walker_Archetype.asset";
        private const string SpiderPrefabPath = "Assets/Failsafe/Enemies/Spider_Enemy/Spider_enemy.prefab";
        private const string SpiderArchetypePath = "Assets/Failsafe/Enemies/Parameters/Spider_Archetype.asset";

        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        [TestCase(MastiffPrefabPath, MastiffArchetypePath)]
        [TestCase(BorzoiPrefabPath, BorzoiArchetypePath)]
        [TestCase(WalkerPrefabPath, WalkerArchetypePath)]
        [TestCase(SpiderPrefabPath, SpiderArchetypePath)]
        public void CoreEnemyPrefab_HasExactLosslessModularArchetypeAndPassesValidation(string prefabPath, string archetypePath)
        {
            GameObject prefab = LoadAsset<GameObject>(prefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();
            EnemyArchetypeConfig archetype = LoadAsset<EnemyArchetypeConfig>(archetypePath);

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.EnemyConfig, Is.Not.Null, "Legacy config should remain assigned as rollback safety.");
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(archetype));
            Assert.That(enemy.ArchetypeMetadata, Is.SameAs(archetype));

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues, Is.Empty, $"Validation failed for {prefabPath}: {string.Join("; ", issues)}");

            AssertLosslessParity(enemy.EnemyConfig, prefab, archetype);
        }

        [Test]
        public void Mastiff_ModularGraph_MatchesLegacyTransitionPrioritiesAndMeleeDamage()
        {
            GameObject prefab = LoadAsset<GameObject>(MastiffPrefabPath);
            GameObject instance = Track(UnityEngine.Object.Instantiate(prefab));
            Enemy enemy = instance.GetComponent<Enemy>();
            EnemyArchetypeConfig archetype = enemy.ArchetypeConfig;

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out EnemyContext ctx);
            try
            {
                Assert.That(ctx.TryGetService(out MeleeCombatRuntime meleeRuntime), Is.True);
                Assert.That(meleeRuntime.BaseDamage, Is.EqualTo(15f));
                Assert.That(ctx.TryGetService(out AwarenessMeter _), Is.True);

                BehaviorStateMachine fsm = built.StateMachine;
                var patrol = fsm.GetState<PatrolState>();
                var chase = fsm.GetState<ChasingState>();
                var melee = fsm.GetState<MeleeAttackState>();
                var charge = fsm.GetState<MeleeChargeState>();
                var alert = fsm.GetState<AlertState>();
                var search = fsm.GetState<SearchingState>();

                Assert.That(patrol, Is.Not.Null);
                Assert.That(chase, Is.Not.Null);
                Assert.That(melee, Is.Not.Null);
                Assert.That(charge, Is.Not.Null);
                Assert.That(alert, Is.Not.Null);
                Assert.That(search, Is.Not.Null);

                // Verify exact priority ordering on Patrol: Charge > Alert > Check
                List<BehaviorState> patrolNext = patrol.NextStates().ToList();
                Assert.That(patrolNext.IndexOf(charge), Is.LessThan(patrolNext.IndexOf(alert)));

                // Verify exact priority ordering on Chase: Charge > Search > Melee
                List<BehaviorState> chaseNext = chase.NextStates().ToList();
                Assert.That(chaseNext.IndexOf(charge), Is.LessThan(chaseNext.IndexOf(search)));
                Assert.That(chaseNext.IndexOf(search), Is.LessThan(chaseNext.IndexOf(melee)));

                // Verify engagement markers
                Assert.That(built.IsEngaged(patrol), Is.False);
                Assert.That(built.IsEngaged(chase), Is.True);
                Assert.That(built.IsEngaged(charge), Is.True);
                Assert.That(built.IsEngaged(melee), Is.True);
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void Borzoi_ModularGraph_DecouplesMeleeFromBorzoiAndPreservesExactPriorities()
        {
            GameObject prefab = LoadAsset<GameObject>(BorzoiPrefabPath);
            GameObject instance = Track(UnityEngine.Object.Instantiate(prefab));
            Enemy enemy = instance.GetComponent<Enemy>();
            EnemyArchetypeConfig archetype = enemy.ArchetypeConfig;
            BorzoiGrenadeLauncher launcher = instance.GetComponent<BorzoiGrenadeLauncher>();

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out EnemyContext ctx);
            try
            {
                BehaviorStateMachine fsm = built.StateMachine;
                var chase = fsm.GetState<ChasingState>();
                var search = fsm.GetState<SearchingState>();
                var grenade = fsm.GetState<BorzoiGrenadeAttackState>();
                var melee = fsm.GetState<MeleeAttackState>();
                var retreat = fsm.GetState<BorzoiRetreatState>();

                Assert.That(chase, Is.Not.Null);
                Assert.That(search, Is.Not.Null);
                Assert.That(grenade, Is.Not.Null);
                Assert.That(melee, Is.Not.Null);
                Assert.That(retreat, Is.Not.Null);

                // MeleeAttackState must have ZERO direct Borzoi references in modular mode.
                Assert.That(GetField<BorzoiGrenadeLauncher>(melee, "_grenadeLauncher"), Is.Null);
                Assert.That(GetField<BorzoiRetreatState>(melee, "_retreatState"), Is.Null);

                // Exact Chase priority order: Search(20) > Grenade(10) > Melee(5) > Retreat(0)
                List<BehaviorState> chaseNext = chase.NextStates().ToList();
                Assert.That(chaseNext.IndexOf(search), Is.LessThan(chaseNext.IndexOf(grenade)));
                Assert.That(chaseNext.IndexOf(grenade), Is.LessThan(chaseNext.IndexOf(melee)));
                Assert.That(chaseNext.IndexOf(melee), Is.LessThan(chaseNext.IndexOf(retreat)));

                // Exact Melee priority order: Retreat(5) > Chase(0)
                List<BehaviorState> meleeNext = melee.NextStates().ToList();
                Assert.That(meleeNext.IndexOf(retreat), Is.LessThan(meleeNext.IndexOf(chase)));

                // Exact Retreat priority order: Grenade(5) > Chase(0)
                List<BehaviorState> retreatNext = retreat.NextStates().ToList();
                Assert.That(retreatNext.IndexOf(grenade), Is.LessThan(retreatNext.IndexOf(chase)));

                // Verify MeleeCombatRuntime reflects Borzoi launcher depletion dynamically
                Assert.That(ctx.TryGetService(out MeleeCombatRuntime runtime), Is.True);
                Assert.That(runtime.BaseDamage, Is.EqualTo(25f));
                Assert.That(runtime.GetEffectiveDamageMultiplier(), Is.EqualTo(1f));
                Assert.That(runtime.GetEffectiveCooldownMultiplier(), Is.EqualTo(1f));

                SetField(launcher, "_remainingGrenades", 0);
                SetField(launcher, "_hasReloaded", true);
                Assert.That(runtime.GetEffectiveDamageMultiplier(), Is.EqualTo(1.6f).Within(0.0001f));
                Assert.That(runtime.GetEffectiveCooldownMultiplier(), Is.EqualTo(0.65f).Within(0.0001f));
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void BlindHearingOnlyEnemy_ValidatesCleanlyAndEntersAttackRangeBySoundAlone()
        {
            GameObject host = Track(new GameObject("BlindEnemyHost"));
            host.transform.position = Vector3.zero;
            host.AddComponent<NavMeshAgent>();
            host.AddComponent<Animator>();
            host.AddComponent<EnemyAnimator>();
            NoiseSensor noise = host.AddComponent<NoiseSensor>();
            var fakeHearing = host.AddComponent<TestAudioSensor>();
            GameObject weapon = Track(new GameObject("Weapon"));
            weapon.transform.SetParent(host.transform, false);
            weapon.AddComponent<CapsuleCollider>();
            weapon.AddComponent<MeleeHitbox>();
            Enemy enemy = host.AddComponent<Enemy>();

            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("blind_stalker", "Blind Stalker", 120f, 120f, 120, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig { FillSpeed = 80f, DecaySpeed = 10f, AlertThreshold = 20f, ChaseThreshold = 100f, ChaseExitThreshold = 30f },
                new HearingSensorModuleConfig { OriginDistanceHearing = 12f, AlertDistanceHearing = 24f, MinSoundStrength = 0.4f, MaxSoundStrength = 10f, AlertMinSoundStrength = 0.1f, HearFocusTime = 0.5f, AlertHearFocusTime = 0.1f },
                new PatrolSearchModuleConfig { PatrolSpeed = 3f },
                new ChaseModuleConfig { ChaseSpeed = 5f, RequireVisionToAttack = false },
                new MeleeAttackModuleConfig { Damage = 30f, AttackRangeMin = 2.0f, AttackRangeMax = 2.5f, RequireVision = false }
            });

            SetField(enemy, "_archetypeConfig", archetype);

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues, Is.Empty, string.Join("; ", issues));

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out EnemyContext ctx);
            try
            {
                // Verify hearing sensor got exact calm params and alert switch works without VisualSensor.
                Assert.That(GetBaseField<float>(noise, "Distance"), Is.EqualTo(12f));
                AwarenessMeter meter = ctx.GetService<AwarenessMeter>();
                meter.ApplyAlertSensorParams();
                Assert.That(GetBaseField<float>(noise, "Distance"), Is.EqualTo(24f));

                // Verify blind ChasingState detects target in attack range from non-visual sensor alone.
                fakeHearing.SetSignal(0.9f, new Vector3(0f, 0f, 1.5f));
                var chase = built.StateMachine.GetState<ChasingState>();
                chase.Enter();
                chase.Update();

                Assert.That(chase.PlayerInAttackRange(), Is.True);
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void DeafVisionOnlyEnemy_ValidatesCleanlyAndConfiguresVisionOnly()
        {
            GameObject host = Track(new GameObject("DeafEnemyHost"));
            host.AddComponent<NavMeshAgent>();
            host.AddComponent<Animator>();
            host.AddComponent<EnemyAnimator>();
            host.AddComponent<WeaponController>();
            VisualSensor vision = host.AddComponent<VisualSensor>();
            Enemy enemy = host.AddComponent<Enemy>();

            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("deaf_sentry", "Deaf Sentry", 90f, 120f, 120, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig(),
                new VisionSensorModuleConfig { OriginDistanceSight = 18f, AlertDistanceSight = 32f, OriginAngleView = 40f, AlertAngleView = 70f, VisualFocusTime = 1.5f, AlertVisualFocusTime = 0.2f },
                new PatrolSearchModuleConfig(),
                new ChaseModuleConfig { ChaseSpeed = 4f, RequireVisionToAttack = true },
                new RangedAttackModuleConfig { Damage = 12f, AttackRangeMin = 10f, AttackRangeMax = 16f, RequireVision = true }
            });

            SetField(enemy, "_archetypeConfig", archetype);

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues, Is.Empty, string.Join("; ", issues));

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out EnemyContext ctx);
            try
            {
                Assert.That(GetBaseField<float>(vision, "Distance"), Is.EqualTo(18f));
                Assert.That(GetField<float>(vision, "_viewAngle"), Is.EqualTo(40f));

                ctx.GetService<AwarenessMeter>().ApplyAlertSensorParams();
                Assert.That(GetBaseField<float>(vision, "Distance"), Is.EqualTo(32f));
                Assert.That(GetField<float>(vision, "_viewAngle"), Is.EqualTo(70f));
                Assert.That(built.StateMachine.GetState<AttackState>(), Is.Not.Null);
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void ArchetypeModules_InstallDeterministicallyRegardlessOfInspectorOrder()
        {
            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("reversed", "Reversed", 100f, 120f, 120, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new ChargeModuleConfig(),
                new MeleeAttackModuleConfig(),
                new ChaseModuleConfig(),
                new PatrolSearchModuleConfig(),
                new HearingSensorModuleConfig(),
                new VisionSensorModuleConfig(),
                new AwarenessModuleConfig()
            });

            List<EnemyModuleConfig> ordered = archetype.GetOrderedModules();
            Assert.That(ordered[0], Is.TypeOf<AwarenessModuleConfig>());
            Assert.That(ordered[1], Is.TypeOf<HearingSensorModuleConfig>());
            Assert.That(ordered[2], Is.TypeOf<VisionSensorModuleConfig>());
            Assert.That(ordered[3], Is.TypeOf<PatrolSearchModuleConfig>());
            Assert.That(ordered[4], Is.TypeOf<ChaseModuleConfig>());
            Assert.That(ordered[5], Is.TypeOf<MeleeAttackModuleConfig>());
            Assert.That(ordered[6], Is.TypeOf<ChargeModuleConfig>());
        }

        [Test]
        public void Validator_FlagsMissingPrefabComponentsAndVisionDependencyMismatch()
        {
            GameObject host = Track(new GameObject("MisconfiguredEnemy"));
            Enemy enemy = host.AddComponent<Enemy>();

            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("bad_enemy", "Bad", 100f, 120f, 120, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig(),
                new HearingSensorModuleConfig(),
                new ChaseModuleConfig { RequireVisionToAttack = true },
                new MeleeAttackModuleConfig(),
                new ChargeModuleConfig()
            });
            SetField(enemy, "_archetypeConfig", archetype);

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues.Any(i => i.Contains("NoiseSensor")), Is.True);
            Assert.That(issues.Any(i => i.Contains("RequireVisionToAttack")), Is.True);
            Assert.That(issues.Any(i => i.Contains("MeleeHitbox")), Is.True);
            Assert.That(issues.Any(i => i.Contains("CapsuleCollider")), Is.True);
        }

        private static void AssertLosslessParity(
            Enemy_ScriptableObject legacy,
            GameObject prefab,
            EnemyArchetypeConfig archetype)
        {
            Assert.That(archetype.PersistenceArchetypeId, Is.EqualTo(legacy.PersistenceArchetypeId));
            Assert.That(archetype.EnemyName, Is.EqualTo(legacy.enemyName));
            Assert.That(archetype.MaxHealth, Is.EqualTo(legacy.enemyHealth));
            Assert.That(archetype.Acceleration, Is.EqualTo(legacy.accelaration));
            Assert.That(archetype.AngularSpeed, Is.EqualTo(legacy.angelarSpeed));
            Assert.That(archetype.DummyPrefab == legacy.DummyPrefab, Is.True);

            var awareness = archetype.GetModule<AwarenessModuleConfig>();
            Assert.That(awareness, Is.Not.Null);
            Assert.That(awareness.FillSpeed, Is.EqualTo(legacy.FillSpeed));
            Assert.That(awareness.DecaySpeed, Is.EqualTo(legacy.DecaySpeed));
            Assert.That(awareness.DecayDelay, Is.EqualTo(legacy.DecayDelay));
            Assert.That(awareness.AlertThreshold, Is.EqualTo(legacy.AlertThreshold));
            Assert.That(awareness.ChaseThreshold, Is.EqualTo(legacy.ChaseThreshold));
            Assert.That(awareness.ChaseExitThreshold, Is.EqualTo(legacy.ChaseExitThreshold));

            var vision = archetype.GetModule<VisionSensorModuleConfig>();
            Assert.That(vision, Is.Not.Null);
            Assert.That(vision.OriginDistanceSight, Is.EqualTo(legacy.OriginDistanceSight));
            Assert.That(vision.AlertDistanceSight, Is.EqualTo(legacy.AlertDistanceSight));
            Assert.That(vision.OriginAngleView, Is.EqualTo(legacy.OrginAngleViev));
            Assert.That(vision.AlertAngleView, Is.EqualTo(legacy.AlertAngleViev));
            Assert.That(vision.VisualFocusTime, Is.EqualTo(legacy.VisualFocusTime));
            Assert.That(vision.AlertVisualFocusTime, Is.EqualTo(legacy.AlertVisualFocusTime));

            var hearing = archetype.GetModule<HearingSensorModuleConfig>();
            Assert.That(hearing, Is.Not.Null);
            Assert.That(hearing.OriginDistanceHearing, Is.EqualTo(legacy.OriginDistanceHearing));
            Assert.That(hearing.AlertDistanceHearing, Is.EqualTo(legacy.AlertDistanceHearing));
            Assert.That(hearing.MinSoundStrength, Is.EqualTo(legacy.MinSoundStr));
            Assert.That(hearing.MaxSoundStrength, Is.EqualTo(legacy.MaxSoundStr));
            Assert.That(hearing.AlertMinSoundStrength, Is.EqualTo(legacy.AlertMinSoundStr));
            Assert.That(hearing.HearFocusTime, Is.EqualTo(legacy.HearFocusTime));
            Assert.That(hearing.AlertHearFocusTime, Is.EqualTo(legacy.AlertHearFocusTime));

            var patrol = archetype.GetModule<PatrolSearchModuleConfig>();
            Assert.That(patrol, Is.Not.Null);
            Assert.That(patrol.PatrolSpeed, Is.EqualTo(legacy.PatrolingSpeed));
            Assert.That(patrol.PatrolWaitTime, Is.EqualTo(legacy.PatrollingWaitTime));
            Assert.That(patrol.CheckRadius, Is.EqualTo(legacy.CheckRadius));
            Assert.That(patrol.CheckDuration, Is.EqualTo(legacy.CheckDuration));
            Assert.That(patrol.CheckInterval, Is.EqualTo(legacy.CheckInterval));
            Assert.That(patrol.SearchingSpeed, Is.EqualTo(legacy.SearchingSpeed));
            Assert.That(patrol.SearchingDuration, Is.EqualTo(legacy.SearchingDuration));
            Assert.That(patrol.SearchRadius, Is.EqualTo(legacy.SearchRadius));
            Assert.That(patrol.OffsetSearchingPoint, Is.EqualTo(legacy.offsetSearchingPoint));
            Assert.That(patrol.ChangePointInterval, Is.EqualTo(legacy.changePointInterval));

            var chase = archetype.GetModule<ChaseModuleConfig>();
            Assert.That(chase, Is.Not.Null);
            Assert.That(chase.ChaseSpeed, Is.EqualTo(legacy.ChaseSpeed));

            if (legacy.attackType == Enemy_ScriptableObject.AttackType.Melee)
            {
                var melee = archetype.GetModule<MeleeAttackModuleConfig>();
                Assert.That(melee, Is.Not.Null);
                Assert.That(archetype.GetModule<RangedAttackModuleConfig>(), Is.Null);
                Assert.That(melee.Damage, Is.EqualTo(legacy.Damage));
                Assert.That(melee.AttackRangeMin, Is.EqualTo(legacy.AttackRangeMin));
                Assert.That(melee.AttackRangeMax, Is.EqualTo(legacy.AttackRangeMax));
                Assert.That(melee.AttackDelay, Is.EqualTo(legacy.AttackDelay));
                Assert.That(melee.AttackCooldown, Is.EqualTo(legacy.AttackCooldown));
                Assert.That(melee.MeleeRecoilDuration, Is.EqualTo(legacy.MeleeRecoilDuration));
                Assert.That(melee.MeleeStepDistance, Is.EqualTo(legacy.MeleeStepDistance));
                Assert.That(melee.MeleeStepSpeed, Is.EqualTo(legacy.MeleeStepSpeed));
                Assert.That(melee.MeleeStepStoppingDistance, Is.EqualTo(legacy.MeleeStepStoppingDistance));
            }
            else
            {
                var ranged = archetype.GetModule<RangedAttackModuleConfig>();
                Assert.That(ranged, Is.Not.Null);
                Assert.That(archetype.GetModule<MeleeAttackModuleConfig>(), Is.Null);
                Assert.That(ranged.Damage, Is.EqualTo(legacy.Damage));
                Assert.That(ranged.AttackRangeMin, Is.EqualTo(legacy.AttackRangeMin));
                Assert.That(ranged.AttackRangeMax, Is.EqualTo(legacy.AttackRangeMax));
                Assert.That(ranged.AttackDuration, Is.EqualTo(legacy.AttackDuration));
                Assert.That(ranged.AttackDelay, Is.EqualTo(legacy.AttackDelay));
                Assert.That(ranged.AttackCooldown, Is.EqualTo(legacy.AttackCooldown));
                Assert.That(ranged.LaserVfxPrefab == legacy._laserVfxPrefab, Is.True);
                Assert.That(ranged.LaserProjectilePrefab == legacy._laserProjectilePrefab, Is.True);
            }

            if (legacy.EnableCharge)
            {
                var charge = archetype.GetModule<ChargeModuleConfig>();
                Assert.That(charge, Is.Not.Null);
                Assert.That(charge.ChargeMinRange, Is.EqualTo(legacy.ChargeMinRange));
                Assert.That(charge.ChargeMaxRange, Is.EqualTo(legacy.ChargeMaxRange));
                Assert.That(charge.ChargePrepareDuration, Is.EqualTo(legacy.ChargePrepareDuration));
                Assert.That(charge.ChargeSpeed, Is.EqualTo(legacy.ChargeSpeed));
                Assert.That(charge.ChargeTurnSpeed, Is.EqualTo(legacy.ChargeTurnSpeed));
                Assert.That(charge.ChargeDistance, Is.EqualTo(legacy.ChargeDistance));
                Assert.That(charge.ChargeRecoveryDuration, Is.EqualTo(legacy.ChargeRecoveryDuration));
                Assert.That(charge.ChargeCooldown, Is.EqualTo(legacy.ChargeCooldown));
                Assert.That(charge.ChargeWallStunDuration, Is.EqualTo(legacy.ChargeWallStunDuration));
                Assert.That(charge.ChargeHitEffects == legacy.ChargeHitEffects, Is.True);
                Assert.That(charge.ChargeObstacleLayers.value, Is.EqualTo(legacy.ChargeObstacleLayers.value));
                Assert.That(charge.ChargeTargetLayers.value, Is.EqualTo(legacy.ChargeTargetLayers.value));
                Assert.That(charge.ChargePushableLayers.value, Is.EqualTo(legacy.ChargePushableLayers.value));
                Assert.That(charge.ChargePushMaxMass, Is.EqualTo(legacy.ChargePushMaxMass));
                Assert.That(charge.ChargePushMaxSize, Is.EqualTo(legacy.ChargePushMaxSize));
                Assert.That(charge.ChargePushSpeed, Is.EqualTo(legacy.ChargePushSpeed));
            }
            else
            {
                Assert.That(archetype.GetModule<ChargeModuleConfig>(), Is.Null);
            }

            BorzoiGrenadeLauncher launcher = prefab.GetComponent<BorzoiGrenadeLauncher>();
            if (launcher != null)
            {
                var grenade = archetype.GetModule<GrenadeLauncherModuleConfig>();
                Assert.That(grenade, Is.Not.Null);
                Assert.That(grenade.GrenadesPerBelt, Is.EqualTo(GetField<int>(launcher, "_grenadesPerBelt")));
                Assert.That(grenade.FlashGrenadesPerBelt, Is.EqualTo(GetField<int>(launcher, "_flashGrenadesPerBelt")));
                Assert.That(grenade.MinRange, Is.EqualTo(GetField<float>(launcher, "_minRange")));
                Assert.That(grenade.MaxRange, Is.EqualTo(GetField<float>(launcher, "_maxRange")));
                Assert.That(grenade.ThrowCooldown, Is.EqualTo(GetField<float>(launcher, "_throwCooldown")));
                Assert.That(grenade.FlightTime, Is.EqualTo(GetField<float>(launcher, "_flightTime")));
                Assert.That(grenade.RetreatSpeed, Is.EqualTo(GetField<float>(launcher, "_retreatSpeed")));
                Assert.That(grenade.DefensiveMeleeEffects == GetField<EffectBundle>(launcher, "_defensiveMeleeEffects"), Is.True);
                Assert.That(grenade.SpentMeleeDamageMultiplier, Is.EqualTo(GetField<float>(launcher, "_spentMeleeDamageMultiplier")));
                Assert.That(grenade.SpentMeleeCooldownMultiplier, Is.EqualTo(GetField<float>(launcher, "_spentMeleeCooldownMultiplier")));
            }
            else
            {
                Assert.That(archetype.GetModule<GrenadeLauncherModuleConfig>(), Is.Null);
            }

            Enemy prefabEnemy = prefab.GetComponent<Enemy>();
            if (GetField<WeakPoint>(prefabEnemy, "_stunWeakPoint") != null)
            {
                var wp = archetype.GetModule<WeakPointStunModuleConfig>();
                Assert.That(wp, Is.Not.Null);
                Assert.That(wp.StunDuration, Is.EqualTo(GetField<float>(prefabEnemy, "_weakPointStunDuration")));
                Assert.That(wp.MoveSpeedReductionPercent, Is.EqualTo(GetField<float>(prefabEnemy, "_weakPointMoveSpeedReductionPercent")));
            }
            else
            {
                Assert.That(archetype.GetModule<WeakPointStunModuleConfig>(), Is.Null);
            }

            bool hasPhysicsStun = legacy.MinStunTime > 0 || legacy.MaxStunTime > 0 || legacy.StunMultiplier > 0f;
            if (hasPhysicsStun)
            {
                var phys = archetype.GetModule<PhysicsStunModuleConfig>();
                Assert.That(phys, Is.Not.Null);
                Assert.That(phys.MinStunTime, Is.EqualTo(legacy.MinStunTime));
                Assert.That(phys.MaxStunTime, Is.EqualTo(legacy.MaxStunTime));
                Assert.That(phys.StunMultiplier, Is.EqualTo(legacy.StunMultiplier));
            }
            else
            {
                Assert.That(archetype.GetModule<PhysicsStunModuleConfig>(), Is.Null);
            }
        }

        private static EnemyBuiltGraph BuildModularGraphForTest(
            Enemy enemy,
            EnemyArchetypeConfig archetype,
            out EnemyContext context)
        {
            Animator animator = enemy.GetComponent<Animator>();
            EnemyAnimator enemyAnimator = enemy.GetComponent<EnemyAnimator>();
            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            Rigidbody rb = enemy.GetComponent<Rigidbody>();
            WeaponController weapon = enemy.GetComponent<WeaponController>();
            EnemyLinkTraverser linkTraverser = enemy.GetComponent<EnemyLinkTraverser>();
            EnemyAudioManagerBase audio = enemy.GetComponent<EnemyAudioManagerBase>();
            Sensor[] sensors = enemy.GetComponents<Sensor>();

            var movement = new EnemyMovement(enemy.transform, agent, rb, enemy, enemy.UseRootMotion, linkTraverser);
            var navActions = new EnemyNavMeshActions(agent, enemy.transform, movement, linkTraverser);
            var movePatterns = new EnemyMovePatterns(agent);
            var roomData = new EnemyGetData(enemy.transform);
            var memory = new EnemyMemory();
            var tracker = new TargetTracker(sensors, enemy.transform, memory);

            context = new EnemyContext(
                enemy,
                animator,
                enemyAnimator,
                agent,
                rb,
                weapon,
                movement,
                navActions,
                movePatterns,
                roomData,
                memory,
                tracker,
                linkTraverser,
                audio,
                sensors,
                null,
                enemy.StunWeakPoint,
                enemy.Health,
                archetype);

            var graph = new EnemyGraphBuilder();
            graph.RegisterForcedState(new DisabledState(animator, movement));
            graph.RegisterForcedState(new StunnedState(enemyAnimator, movement, enemy.transform));
            graph.RegisterForcedState(new EnemyDeathState(enemyAnimator, movement, animator, archetype));

            foreach (EnemyModuleConfig module in archetype.GetOrderedModules())
                module.Install(graph, context);

            return graph.Build();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static T LoadAsset<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, $"Expected asset at '{path}'.");
            return asset;
        }

        private static T GetField<T>(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, $"Field '{name}' not found on {target.GetType().Name}.");
            return (T)field.GetValue(target);
        }

        private static T GetBaseField<T>(object target, string name)
        {
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field != null)
                    return (T)field.GetValue(target);
                type = type.BaseType;
            }

            Assert.Fail($"Field '{name}' not found in hierarchy of {target.GetType().Name}.");
            return default;
        }

        private static void SetField<T>(object target, string name, T value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, $"Field '{name}' not found on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private sealed class TestAudioSensor : Sensor
        {
            private bool _active;
            private float _strength;
            private Vector3 _position;

            public override Vector3? SignalSourcePosition => _active ? _position : (Vector3?)null;
            public override bool SignalInAttackRay(Vector3 targetPosition) => false;
            protected override float SignalInFieldOfView() => _active ? _strength : 0f;

            public void SetSignal(float strength, Vector3 position)
            {
                _active = strength > 0f;
                _strength = strength;
                _position = position;
                FocusingTime = 0f;
                FocusingProgress = 1f;
                typeof(Sensor)
                    .GetField("_signalStrength", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(this, _active ? _strength : 0f);
            }
        }
    }
}
