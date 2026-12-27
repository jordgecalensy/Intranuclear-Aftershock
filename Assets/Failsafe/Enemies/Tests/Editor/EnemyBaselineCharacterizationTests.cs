using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Failsafe.Enemies.Sensors;
using Failsafe.Enemies.Modular;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Failsafe.Enemies.Tests
{
    /// <summary>
    /// Characterization tests locking down exact serialized parameters of all 4 existing enemies
    /// (Walker, Spider, Mastiff, Borzoi) and core FSM / awareness / melee / grenade rules.
    /// </summary>
    [TestFixture]
    public sealed class EnemyBaselineCharacterizationTests
    {
        private const string WalkerConfigPath = "Assets/Failsafe/Enemies/Parameters/Walker_Archetype.asset";
        private const string WalkerPrefabPath = "Assets/Failsafe/Enemies/Walker_Patrol_Bot_1/Walker_Patrol_Bot_1 1 (1).prefab";
        private const string SpiderConfigPath = "Assets/Failsafe/Enemies/Parameters/Spider_Archetype.asset";
        private const string SpiderPrefabPath = "Assets/Failsafe/Enemies/Spider_Enemy/Spider_enemy.prefab";
        private const string MastiffConfigPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff_Archetype.asset";
        private const string MastiffPrefabPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff.prefab";
        private const string BorzoiConfigPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi_Archetype.asset";
        private const string BorzoiPrefabPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi.prefab";

        private readonly List<UnityEngine.Object> _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }

            _createdObjects.Clear();
        }

        [Test]
        public void Walker_AssetAndPrefab_PreserveExactBaselineValues()
        {
            EnemyArchetypeConfig config = LoadAsset<EnemyArchetypeConfig>(WalkerConfigPath);
            GameObject prefab = LoadAsset<GameObject>(WalkerPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.True);
            Assert.That(prefab.GetComponent<VisualSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NoiseSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyLinkTraverser>(), Is.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("walker"));
            Assert.That(config.EnemyName, Is.EqualTo("Walker"));
            Assert.That(prefab.GetComponent<UnityEngine.AI.NavMeshAgent>().acceleration, Is.EqualTo(8f));
            Assert.That(prefab.GetComponent<UnityEngine.AI.NavMeshAgent>().angularSpeed, Is.EqualTo(120));

            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginDistanceSight, Is.EqualTo(20f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertDistanceSight, Is.EqualTo(30f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginAngleView, Is.EqualTo(45f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertAngleView, Is.EqualTo(65f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().VisualFocusTime, Is.EqualTo(3f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertVisualFocusTime, Is.EqualTo(0.2f).Within(0.0001f));

            Assert.That(config.GetModule<HearingSensorModuleConfig>().OriginDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertDistanceHearing, Is.EqualTo(20f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().MinSoundStrength, Is.EqualTo(1f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().MaxSoundStrength, Is.EqualTo(10f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertMinSoundStrength, Is.EqualTo(2f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().HearFocusTime, Is.EqualTo(0.5f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertHearFocusTime, Is.EqualTo(0.2f).Within(0.0001f));

            Assert.That(config.GetModule<AwarenessModuleConfig>().FillSpeed, Is.EqualTo(80f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().DecaySpeed, Is.EqualTo(10f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().DecayDelay, Is.EqualTo(2f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().AlertThreshold, Is.EqualTo(10f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().ChaseThreshold, Is.EqualTo(100f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().ChaseExitThreshold, Is.EqualTo(30f));

            Assert.That(config.GetModule<PatrolSearchModuleConfig>().CheckRadius, Is.EqualTo(5f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().CheckDuration, Is.EqualTo(10f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().CheckInterval, Is.EqualTo(2f));

            Assert.That(config.GetModule<ChaseModuleConfig>().ChaseSpeed, Is.EqualTo(6f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().PatrolSpeed, Is.EqualTo(4f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().PatrolWaitTime, Is.EqualTo(2f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchingSpeed, Is.EqualTo(3f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchingDuration, Is.EqualTo(15f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchRadius, Is.EqualTo(5f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().ChangePointInterval, Is.EqualTo(5f));

            Assert.That(config.MaxHealth, Is.EqualTo(125f));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().MinStunTime, Is.EqualTo(500));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().MaxStunTime, Is.EqualTo(1000));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().StunMultiplier, Is.EqualTo(3.5f));

            Assert.That(prefab.GetComponent<WeaponController>().weaponStrategy, Is.InstanceOf<Failsafe.Enemies.Projectiles.LaserBeamStrategy>());
            Assert.That(prefab.GetComponent<WeaponController>().weaponStrategy.stats.damage, Is.EqualTo(10f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackRangeMin, Is.EqualTo(8f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackRangeMax, Is.EqualTo(15f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackDuration, Is.EqualTo(4f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackDelay, Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackCooldown, Is.EqualTo(1f));
            Assert.That(config.HasModule<ChargeModuleConfig>(), Is.False);
            Assert.That(config.DummyPrefab, Is.Not.Null);
        }

        [Test]
        public void Spider_AssetAndPrefab_PreserveExactBaselineValues()
        {
            EnemyArchetypeConfig config = LoadAsset<EnemyArchetypeConfig>(SpiderConfigPath);
            GameObject prefab = LoadAsset<GameObject>(SpiderPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(prefab.GetComponent<VisualSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NoiseSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyLinkTraverser>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("spider"));
            Assert.That(config.EnemyName, Is.EqualTo("Spider"));
            Assert.That(config.MaxHealth, Is.EqualTo(50f));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().MinStunTime, Is.EqualTo(400));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().MaxStunTime, Is.EqualTo(1500));
            Assert.That(config.GetModule<PhysicsStunModuleConfig>().StunMultiplier, Is.EqualTo(5f));

            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchRadius, Is.EqualTo(9.03f).Within(0.001f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchingDuration, Is.EqualTo(15f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().ChangePointInterval, Is.EqualTo(5f));

            Assert.That(prefab.GetComponent<WeaponController>().weaponStrategy, Is.InstanceOf<ProjectileStrategy>());
            Assert.That(prefab.GetComponent<WeaponController>().weaponStrategy.stats.damage, Is.EqualTo(10f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackRangeMin, Is.EqualTo(18f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackRangeMax, Is.EqualTo(25f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackDuration, Is.EqualTo(5f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackDelay, Is.EqualTo(3f));
            Assert.That(config.GetModule<RangedAttackModuleConfig>().AttackCooldown, Is.EqualTo(2.2f).Within(0.0001f));
            Assert.That(config.HasModule<ChargeModuleConfig>(), Is.False);
            Assert.That(config.DummyPrefab, Is.Not.Null);
        }

        [Test]
        public void Mastiff_AssetAndPrefab_PreserveExactBaselineValues()
        {
            EnemyArchetypeConfig config = LoadAsset<EnemyArchetypeConfig>(MastiffConfigPath);
            GameObject prefab = LoadAsset<GameObject>(MastiffPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(GetField<WeakPoint>(enemy, "_stunWeakPoint"), Is.Not.Null);
            Assert.That(config.GetModule<WeakPointStunModuleConfig>().StunDuration, Is.EqualTo(2f));
            Assert.That(config.GetModule<WeakPointStunModuleConfig>().MoveSpeedReductionPercent, Is.EqualTo(25f));
            Assert.That(prefab.GetComponentInChildren<MeleeHitbox>(true), Is.Not.Null);
            Assert.That(prefab.GetComponent<CapsuleCollider>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("mastiff"));
            Assert.That(config.EnemyName, Is.EqualTo("Mastiff"));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginDistanceSight, Is.EqualTo(15f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertDistanceSight, Is.EqualTo(25f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginAngleView, Is.EqualTo(35f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertAngleView, Is.EqualTo(45f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().VisualFocusTime, Is.EqualTo(1f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertVisualFocusTime, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().OriginDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertDistanceHearing, Is.EqualTo(20f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().MinSoundStrength, Is.EqualTo(0.5f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertMinSoundStrength, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().AlertThreshold, Is.EqualTo(30f));

            Assert.That(config.MaxHealth, Is.EqualTo(180f));
            Assert.That(config.GetModule<ChaseModuleConfig>().ChaseSpeed, Is.EqualTo(6f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().PatrolSpeed, Is.EqualTo(4f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().SearchingDuration, Is.EqualTo(2f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().ChangePointInterval, Is.EqualTo(1f));

            Assert.That(config.HasModule<MeleeAttackModuleConfig>(), Is.True);
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().Damage, Is.EqualTo(15f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackRangeMin, Is.EqualTo(1.5f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackRangeMax, Is.EqualTo(1.9f).Within(0.0001f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackDelay, Is.EqualTo(0f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackCooldown, Is.EqualTo(1f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeRecoilDuration, Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepDistance, Is.EqualTo(2.5f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepSpeed, Is.EqualTo(2.5f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepStoppingDistance, Is.EqualTo(1.05f).Within(0.0001f));

            Assert.That(config.GetModule<ChargeModuleConfig>().EnableCharge, Is.True);
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeMinRange, Is.EqualTo(4f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeMaxRange, Is.EqualTo(10f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargePrepareDuration, Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeSpeed, Is.EqualTo(10f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeTurnSpeed, Is.EqualTo(60f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeDistance, Is.EqualTo(12f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeRecoveryDuration, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeCooldown, Is.EqualTo(8f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeWallStunDuration, Is.EqualTo(1.5f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeHitEffects, Is.Not.Null);
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeObstacleLayers.value, Is.EqualTo(4353));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargeTargetLayers.value, Is.EqualTo(64));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargePushableLayers.value, Is.EqualTo(1574913));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargePushMaxMass, Is.EqualTo(5f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargePushMaxSize, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.GetModule<ChargeModuleConfig>().ChargePushSpeed, Is.EqualTo(5f));
        }

        [Test]
        public void Borzoi_AssetAndPrefab_PreserveExactBaselineValues()
        {
            EnemyArchetypeConfig config = LoadAsset<EnemyArchetypeConfig>(BorzoiConfigPath);
            GameObject prefab = LoadAsset<GameObject>(BorzoiPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();
            BorzoiGrenadeLauncher launcher = prefab.GetComponent<BorzoiGrenadeLauncher>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(launcher, Is.Not.Null);
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(prefab.GetComponentInChildren<MeleeHitbox>(true), Is.Not.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("borzoi"));
            Assert.That(config.EnemyName, Is.EqualTo("Borzoi"));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginDistanceSight, Is.EqualTo(20f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertDistanceSight, Is.EqualTo(30f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().OriginAngleView, Is.EqualTo(45f));
            Assert.That(config.GetModule<VisionSensorModuleConfig>().AlertAngleView, Is.EqualTo(65f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().OriginDistanceHearing, Is.EqualTo(8f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().MinSoundStrength, Is.EqualTo(1.5f));
            Assert.That(config.GetModule<HearingSensorModuleConfig>().AlertMinSoundStrength, Is.EqualTo(1.25f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().DecaySpeed, Is.EqualTo(25f));
            Assert.That(config.GetModule<AwarenessModuleConfig>().DecayDelay, Is.EqualTo(0.75f));
            Assert.That(config.GetModule<ChaseModuleConfig>().ChaseSpeed, Is.EqualTo(4f));
            Assert.That(config.GetModule<PatrolSearchModuleConfig>().PatrolSpeed, Is.EqualTo(2f));
            Assert.That(config.MaxHealth, Is.EqualTo(180f));

            Assert.That(config.HasModule<MeleeAttackModuleConfig>(), Is.True);
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().Damage, Is.EqualTo(25f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackRangeMin, Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackRangeMax, Is.EqualTo(2.2f).Within(0.0001f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackDelay, Is.EqualTo(0.25f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().AttackCooldown, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepDistance, Is.EqualTo(0.5f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepSpeed, Is.EqualTo(2f));
            Assert.That(config.GetModule<MeleeAttackModuleConfig>().MeleeStepStoppingDistance, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.HasModule<ChargeModuleConfig>(), Is.False);

            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().GrenadesPerBelt, Is.EqualTo(3));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().FlashGrenadesPerBelt, Is.EqualTo(1));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().MinRange, Is.EqualTo(8f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().MaxRange, Is.EqualTo(13f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().ThrowCooldown, Is.EqualTo(1.4f).Within(0.0001f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().FlightTime, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().RetreatSpeed, Is.EqualTo(3.5f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().SpentMeleeDamageMultiplier, Is.EqualTo(1.6f).Within(0.0001f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().SpentMeleeCooldownMultiplier, Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(config.GetModule<GrenadeLauncherModuleConfig>().DefensiveMeleeEffects, Is.Not.Null);
        }

        [Test]
        public void BehaviorStateMachine_PreservesInsertionOrderForMatchingTransitions()
        {
            var start = new StubState();
            var first = new StubState();
            var second = new StubState();

            start.AddTransition(first, () => true);
            start.AddTransition(second, () => true);

            var fsm = new BehaviorStateMachine(start);
            fsm.Update();

            Assert.That(fsm.CurrentState, Is.SameAs(first));
        }

        [Test]
        public void BehaviorStateMachine_ForcedStateReturnsToPreviousStateAfterCompletion()
        {
            var initial = new StubState();
            var forced = new StubForcedState();

            var fsm = new BehaviorStateMachine(initial, new List<BehaviorForcedState> { forced });

            fsm.ForseChangeState<StubForcedState>(1.5f);
            Assert.That(fsm.CurrentState, Is.SameAs(forced));
            Assert.That(forced.CapturedDuration, Is.EqualTo(1.5f));
            Assert.That(initial.ExitCount, Is.EqualTo(1));

            forced.ShouldReturn = true;
            fsm.Update();

            Assert.That(fsm.CurrentState, Is.SameAs(initial));
            Assert.That(initial.EnterCount, Is.EqualTo(2));
            Assert.That(forced.ExitCount, Is.EqualTo(1));
        }

        [Test]
        public void BehaviorStateMachine_EnemyDeathStateBlocksFurtherForcedChanges()
        {
            var initial = new StubState();
            var death = new StubEnemyDeathGuardState();
            var stun = new StubForcedState();

            var go = Track(new GameObject("DeathGuardHost"));
            var animator = go.AddComponent<Animator>();
            var enemyDeath = new EnemyDeathState(
                go.AddComponent<EnemyAnimator>(),
                null,
                animator,
                Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>()));

            // Prevent EnemyDeathState.Enter from calling _movement.Stop() on null by switching directly
            // only for the terminal check, or test via reflection-initialized current state.
            var fsm = new BehaviorStateMachine(initial, new List<BehaviorForcedState> { enemyDeath, stun });
            SetField(fsm, "_currentState", enemyDeath);

            fsm.ForseChangeState<StubForcedState>(2f);

            Assert.That(fsm.CurrentState, Is.SameAs(enemyDeath));
            Assert.That(stun.EnterCount, Is.EqualTo(0));
            Assert.That(death, Is.Not.Null);
        }

        [Test]
        public void AwarenessMeter_AppliesCalmAndAlertParametersToIndependentSensors()
        {
            var vision = new VisionSensorModuleConfig();
            var hearing = new HearingSensorModuleConfig();
            vision.OriginDistanceSight = 14f;
            vision.AlertDistanceSight = 26f;
            vision.OriginAngleView = 30f;
            vision.AlertAngleView = 60f;
            vision.VisualFocusTime = 2f;
            vision.AlertVisualFocusTime = 0.25f;
            hearing.OriginDistanceHearing = 7f;
            hearing.AlertDistanceHearing = 18f;
            hearing.MinSoundStrength = 1.2f;
            hearing.MaxSoundStrength = 9f;
            hearing.AlertMinSoundStrength = 0.3f;
            hearing.HearFocusTime = 0.8f;
            hearing.AlertHearFocusTime = 0.15f;

            // Vision-only enemy
            GameObject visionOnly = Track(new GameObject("VisionOnly"));
            visionOnly.AddComponent<UnityEngine.AI.NavMeshAgent>();
            var visual = visionOnly.AddComponent<VisualSensor>();
            var visionConfig = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            visionConfig.SetModules(new List<EnemyModuleConfig> { new AwarenessModuleConfig(), vision, new ChaseModuleConfig() });
            EnemyModularArchitectureTests.BuildModularGraphForTest(visionOnly.AddComponent<Enemy>(), visionConfig, out var visionContext);
            using var visionLifetime = visionContext;
            var visionMeter = visionContext.GetService<AwarenessMeter>();
            visionMeter.ApplyCalmSensorParams();
            Assert.That(GetBaseField<float>(visual, "Distance"), Is.EqualTo(14f));
            Assert.That(GetField<float>(visual, "_viewAngle"), Is.EqualTo(30f));
            Assert.That(GetBaseField<float>(visual, "FocusingTime"), Is.EqualTo(2f));

            visionMeter.ApplyAlertSensorParams();
            Assert.That(GetBaseField<float>(visual, "Distance"), Is.EqualTo(26f));
            Assert.That(GetField<float>(visual, "_viewAngle"), Is.EqualTo(60f));
            Assert.That(GetBaseField<float>(visual, "FocusingTime"), Is.EqualTo(0.25f));

            // Hearing-only enemy
            GameObject hearingOnly = Track(new GameObject("HearingOnly"));
            hearingOnly.AddComponent<UnityEngine.AI.NavMeshAgent>();
            NoiseSensor noise = hearingOnly.AddComponent<NoiseSensor>();
            var hearingConfig = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            hearingConfig.SetModules(new List<EnemyModuleConfig> { new AwarenessModuleConfig(), hearing, new ChaseModuleConfig() });
            EnemyModularArchitectureTests.BuildModularGraphForTest(hearingOnly.AddComponent<Enemy>(), hearingConfig, out var hearingContext);
            using var hearingLifetime = hearingContext;
            var hearingMeter = hearingContext.GetService<AwarenessMeter>();
            hearingMeter.ApplyCalmSensorParams();
            Assert.That(GetBaseField<float>(noise, "Distance"), Is.EqualTo(7f));
            Assert.That(GetField<float>(noise, "_minSoundStrength"), Is.EqualTo(1.2f));
            Assert.That(GetField<float>(noise, "_maxSoundStrength"), Is.EqualTo(9f));
            Assert.That(GetBaseField<float>(noise, "FocusingTime"), Is.EqualTo(0.8f));

            hearingMeter.ApplyAlertSensorParams();
            Assert.That(GetBaseField<float>(noise, "Distance"), Is.EqualTo(18f));
            Assert.That(GetField<float>(noise, "_minSoundStrength"), Is.EqualTo(0.3f));
            Assert.That(GetField<float>(noise, "FocusingTime"), Is.EqualTo(0.15f));
        }

        [Test]
        public void BorzoiGrenadeLauncher_ReloadAndDepletionTransitionsPreserveModifiers()
        {
            GameObject host = Track(new GameObject("BorzoiLauncherHost"));
            BorzoiGrenadeLauncher launcher = host.AddComponent<BorzoiGrenadeLauncher>();
            launcher.ApplyBalanceSettings(LoadAsset<EnemyArchetypeConfig>(BorzoiConfigPath).GetModule<GrenadeLauncherModuleConfig>());
            SetField(launcher, "_remainingGrenades", 0);
            SetField(launcher, "_hasReloaded", false);

            Assert.That(launcher.NeedsReload, Is.True);
            Assert.That(launcher.IsDepleted, Is.False);
            Assert.That(launcher.MeleeDamageMultiplier, Is.EqualTo(1f));
            Assert.That(launcher.MeleeCooldownMultiplier, Is.EqualTo(1f));

            launcher.CompleteReload();

            Assert.That(launcher.NeedsReload, Is.False);
            Assert.That(launcher.IsDepleted, Is.False);
            Assert.That(GetField<int>(launcher, "_remainingGrenades"), Is.EqualTo(3));

            SetField(launcher, "_remainingGrenades", 0);

            Assert.That(launcher.NeedsReload, Is.False);
            Assert.That(launcher.IsDepleted, Is.True);
            Assert.That(launcher.MeleeDamageMultiplier, Is.EqualTo(1.6f).Within(0.0001f));
            Assert.That(launcher.MeleeCooldownMultiplier, Is.EqualTo(0.65f).Within(0.0001f));
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _createdObjects.Add(obj);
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

        [Test]
        public void ForcedState_RefreshAndInterruption_ResumeOriginalStateOnce()
        {
            var initial = new StubState();
            var timed = new TimedInterruption();
            var high = new PriorityInterruption();
            var fsm = new BehaviorStateMachine(initial, new List<BehaviorForcedState> { timed, high });
            fsm.ForseChangeState<TimedInterruption>(3f);
            timed.Elapsed = 2f;
            fsm.ForseChangeState<TimedInterruption>(4f);
            fsm.ForseChangeState<TimedInterruption>(0.1f);
            Assert.That(timed.Deadline, Is.EqualTo(6f));
            Assert.That(timed.EnterCount, Is.EqualTo(1));
            fsm.ForseChangeState<PriorityInterruption>(1f);
            fsm.ForseChangeState<TimedInterruption>(3f);
            Assert.That(fsm.CurrentState, Is.SameAs(high));
            fsm.Update();
            Assert.That(fsm.CurrentState, Is.SameAs(initial));
            Assert.That(initial.EnterCount, Is.EqualTo(2));
        }

        [Test]
        public void StateMachine_ResetAndReuse_ClearOldCacheAndExitOnce()
        {
            var initial = new StubState();
            var next = new StubState();
            var fsm = new BehaviorStateMachine(initial);
            fsm.Reset();
            fsm.Reset();
            fsm.Update();
            Assert.That(fsm.CurrentState, Is.Null);
            Assert.That(initial.ExitCount, Is.EqualTo(1));
            fsm.SetInitState(next);
            Assert.That(fsm.States, Is.EquivalentTo(new BehaviorState[] { next }));
        }

        private sealed class TimedInterruption : BehaviorForcedState
        {
            public float Elapsed;
            public float? Deadline => StateDuration;
            public int EnterCount { get; private set; }
            public override int Priority => 40;
            public override void Enter() => EnterCount++;
            public override void RefreshDuration(float? duration) => ExtendUntil(Elapsed, duration);
        }

        private sealed class PriorityInterruption : BehaviorForcedState
        {
            public override int Priority => 60;
            public override Transition DecideTransition() => new Transition(this, PreviousState, () => true);
        }

        private sealed class StubState : BehaviorState
        {
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }

            public override void Enter()
            {
                base.Enter();
                EnterCount++;
            }

            public override void Exit()
            {
                base.Exit();
                ExitCount++;
            }
        }

        private sealed class StubForcedState : BehaviorForcedState
        {
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }
            public float? CapturedDuration { get; private set; }
            public bool ShouldReturn { get; set; }

            public override void Enter(BehaviorState previousState, float? stateDuration)
            {
                CapturedDuration = stateDuration;
                base.Enter(previousState, stateDuration);
            }

            public override void Enter()
            {
                base.Enter();
                EnterCount++;
            }

            public override void Exit()
            {
                base.Exit();
                ExitCount++;
            }

            public override Transition DecideTransition()
            {
                return ShouldReturn ? new Transition(this, PreviousState, () => true) : null;
            }
        }

        private sealed class StubEnemyDeathGuardState : BehaviorForcedState
        {
        }
    }
}
