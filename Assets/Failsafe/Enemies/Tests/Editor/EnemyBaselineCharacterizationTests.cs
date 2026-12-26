using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Failsafe.Enemies.Tests
{
    /// <summary>
    /// Characterization tests locking down exact serialized parameters of all 4 existing enemies
    /// (Walker, Spider, Mastiff, Borzoi) and core FSM / awareness / melee / grenade rules
    /// prior to modular AI refactoring.
    /// </summary>
    [TestFixture]
    public sealed class EnemyBaselineCharacterizationTests
    {
        private const string WalkerConfigPath = "Assets/Failsafe/Enemies/Parameters/Walker.asset";
        private const string WalkerPrefabPath = "Assets/Failsafe/Enemies/Walker_Patrol_Bot_1/Walker_Patrol_Bot_1 1 (1).prefab";
        private const string SpiderConfigPath = "Assets/Failsafe/Enemies/Parameters/Spider.asset";
        private const string SpiderPrefabPath = "Assets/Failsafe/Enemies/Spider_Enemy/Spider_enemy.prefab";
        private const string MastiffConfigPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff.asset";
        private const string MastiffPrefabPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff.prefab";
        private const string BorzoiConfigPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi.asset";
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
            Enemy_ScriptableObject config = LoadAsset<Enemy_ScriptableObject>(WalkerConfigPath);
            GameObject prefab = LoadAsset<GameObject>(WalkerPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.EnemyConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.True);
            Assert.That(prefab.GetComponent<VisualSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NoiseSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyLinkTraverser>(), Is.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("walker"));
            Assert.That(config.enemyName, Is.EqualTo("Walker"));
            Assert.That(config.accelaration, Is.EqualTo(120f));
            Assert.That(config.angelarSpeed, Is.EqualTo(120));

            Assert.That(config.OriginDistanceSight, Is.EqualTo(20f));
            Assert.That(config.AlertDistanceSight, Is.EqualTo(30f));
            Assert.That(config.OrginAngleViev, Is.EqualTo(45f));
            Assert.That(config.AlertAngleViev, Is.EqualTo(65f));
            Assert.That(config.VisualFocusTime, Is.EqualTo(3f));
            Assert.That(config.AlertVisualFocusTime, Is.EqualTo(0.2f).Within(0.0001f));

            Assert.That(config.OriginDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.AlertDistanceHearing, Is.EqualTo(20f));
            Assert.That(config.MinSoundStr, Is.EqualTo(1f));
            Assert.That(config.MaxSoundStr, Is.EqualTo(10f));
            Assert.That(config.AlertMinSoundStr, Is.EqualTo(2f));
            Assert.That(config.HearFocusTime, Is.EqualTo(0.5f));
            Assert.That(config.AlertHearFocusTime, Is.EqualTo(0.2f).Within(0.0001f));

            Assert.That(config.FillSpeed, Is.EqualTo(80f));
            Assert.That(config.DecaySpeed, Is.EqualTo(10f));
            Assert.That(config.DecayDelay, Is.EqualTo(2f));
            Assert.That(config.AlertThreshold, Is.EqualTo(10f));
            Assert.That(config.ChaseThreshold, Is.EqualTo(100f));
            Assert.That(config.ChaseExitThreshold, Is.EqualTo(30f));

            Assert.That(config.CheckRadius, Is.EqualTo(5f));
            Assert.That(config.CheckDuration, Is.EqualTo(10f));
            Assert.That(config.CheckInterval, Is.EqualTo(2f));

            Assert.That(config.ChaseSpeed, Is.EqualTo(6f));
            Assert.That(config.PatrolingSpeed, Is.EqualTo(4f));
            Assert.That(config.PatrollingWaitTime, Is.EqualTo(2f));
            Assert.That(config.SearchingSpeed, Is.EqualTo(3f));
            Assert.That(config.SearchingDuration, Is.EqualTo(15f));
            Assert.That(config.SearchRadius, Is.EqualTo(5f));
            Assert.That(config.offsetSearchingPoint, Is.EqualTo(10f));
            Assert.That(config.changePointInterval, Is.EqualTo(5f));

            Assert.That(config.enemyHealth, Is.EqualTo(125f));
            Assert.That(config.MinStunTime, Is.EqualTo(500));
            Assert.That(config.MaxStunTime, Is.EqualTo(1000));
            Assert.That(config.StunMultiplier, Is.EqualTo(3.5f));

            Assert.That(config.attackType, Is.EqualTo(Enemy_ScriptableObject.AttackType.LaserBeam));
            Assert.That(config.Damage, Is.EqualTo(4f));
            Assert.That(config.AttackRangeMin, Is.EqualTo(8f));
            Assert.That(config.AttackRangeMax, Is.EqualTo(15f));
            Assert.That(config.AttackDuration, Is.EqualTo(4f));
            Assert.That(config.AttackDelay, Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(config.AttackCooldown, Is.EqualTo(1f));
            Assert.That(config.EnableCharge, Is.False);
            Assert.That(config._laserVfxPrefab, Is.Not.Null);
            Assert.That(config.DummyPrefab, Is.Not.Null);
        }

        [Test]
        public void Spider_AssetAndPrefab_PreserveExactBaselineValues()
        {
            Enemy_ScriptableObject config = LoadAsset<Enemy_ScriptableObject>(SpiderConfigPath);
            GameObject prefab = LoadAsset<GameObject>(SpiderPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.EnemyConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(prefab.GetComponent<VisualSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NoiseSensor>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<EnemyLinkTraverser>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("spider"));
            Assert.That(config.enemyName, Is.EqualTo("Spider"));
            Assert.That(config.enemyHealth, Is.EqualTo(50f));
            Assert.That(config.MinStunTime, Is.EqualTo(400));
            Assert.That(config.MaxStunTime, Is.EqualTo(1500));
            Assert.That(config.StunMultiplier, Is.EqualTo(5f));

            Assert.That(config.SearchRadius, Is.EqualTo(9.03f).Within(0.001f));
            Assert.That(config.SearchingDuration, Is.EqualTo(15f));
            Assert.That(config.changePointInterval, Is.EqualTo(5f));

            Assert.That(config.attackType, Is.EqualTo(Enemy_ScriptableObject.AttackType.Projectile));
            Assert.That(config.Damage, Is.EqualTo(45f));
            Assert.That(config.AttackRangeMin, Is.EqualTo(18f));
            Assert.That(config.AttackRangeMax, Is.EqualTo(25f));
            Assert.That(config.AttackDuration, Is.EqualTo(5f));
            Assert.That(config.AttackDelay, Is.EqualTo(3f));
            Assert.That(config.AttackCooldown, Is.EqualTo(2.2f).Within(0.0001f));
            Assert.That(config.EnableCharge, Is.False);
            Assert.That(config._laserProjectilePrefab, Is.Not.Null);
            Assert.That(config.DummyPrefab, Is.Not.Null);
        }

        [Test]
        public void Mastiff_AssetAndPrefab_PreserveExactBaselineValues()
        {
            Enemy_ScriptableObject config = LoadAsset<Enemy_ScriptableObject>(MastiffConfigPath);
            GameObject prefab = LoadAsset<GameObject>(MastiffPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.EnemyConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(GetField<WeakPoint>(enemy, "_stunWeakPoint"), Is.Not.Null);
            Assert.That(GetField<float>(enemy, "_weakPointStunDuration"), Is.EqualTo(2f));
            Assert.That(GetField<float>(enemy, "_weakPointMoveSpeedReductionPercent"), Is.EqualTo(25f));
            Assert.That(prefab.GetComponentInChildren<MeleeHitbox>(true), Is.Not.Null);
            Assert.That(prefab.GetComponent<CapsuleCollider>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BorzoiGrenadeLauncher>(), Is.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("mastiff"));
            Assert.That(config.enemyName, Is.EqualTo("Mastiff"));
            Assert.That(config.OriginDistanceSight, Is.EqualTo(15f));
            Assert.That(config.AlertDistanceSight, Is.EqualTo(25f));
            Assert.That(config.OrginAngleViev, Is.EqualTo(35f));
            Assert.That(config.AlertAngleViev, Is.EqualTo(45f));
            Assert.That(config.VisualFocusTime, Is.EqualTo(1f));
            Assert.That(config.AlertVisualFocusTime, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(config.OriginDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.AlertDistanceHearing, Is.EqualTo(20f));
            Assert.That(config.MinSoundStr, Is.EqualTo(0.5f));
            Assert.That(config.AlertMinSoundStr, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(config.AlertThreshold, Is.EqualTo(30f));

            Assert.That(config.enemyHealth, Is.EqualTo(180f));
            Assert.That(config.ChaseSpeed, Is.EqualTo(6f));
            Assert.That(config.PatrolingSpeed, Is.EqualTo(4f));
            Assert.That(config.SearchingDuration, Is.EqualTo(2f));
            Assert.That(config.changePointInterval, Is.EqualTo(1f));

            Assert.That(config.attackType, Is.EqualTo(Enemy_ScriptableObject.AttackType.Melee));
            Assert.That(config.Damage, Is.EqualTo(15f));
            Assert.That(config.AttackRangeMin, Is.EqualTo(1.5f));
            Assert.That(config.AttackRangeMax, Is.EqualTo(1.9f).Within(0.0001f));
            Assert.That(config.AttackDelay, Is.EqualTo(0f));
            Assert.That(config.AttackCooldown, Is.EqualTo(1f));
            Assert.That(config.MeleeRecoilDuration, Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(config.MeleeStepDistance, Is.EqualTo(2.5f));
            Assert.That(config.MeleeStepSpeed, Is.EqualTo(2.5f));
            Assert.That(config.MeleeStepStoppingDistance, Is.EqualTo(1.05f).Within(0.0001f));

            Assert.That(config.EnableCharge, Is.True);
            Assert.That(config.ChargeMinRange, Is.EqualTo(4f));
            Assert.That(config.ChargeMaxRange, Is.EqualTo(10f));
            Assert.That(config.ChargePrepareDuration, Is.EqualTo(0.7f).Within(0.0001f));
            Assert.That(config.ChargeSpeed, Is.EqualTo(10f));
            Assert.That(config.ChargeTurnSpeed, Is.EqualTo(60f));
            Assert.That(config.ChargeDistance, Is.EqualTo(12f));
            Assert.That(config.ChargeRecoveryDuration, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(config.ChargeCooldown, Is.EqualTo(8f));
            Assert.That(config.ChargeWallStunDuration, Is.EqualTo(1.5f));
            Assert.That(config.ChargeHitEffects, Is.Not.Null);
            Assert.That(config.ChargeObstacleLayers.value, Is.EqualTo(4353));
            Assert.That(config.ChargeTargetLayers.value, Is.EqualTo(64));
            Assert.That(config.ChargePushableLayers.value, Is.EqualTo(1574913));
            Assert.That(config.ChargePushMaxMass, Is.EqualTo(5f));
            Assert.That(config.ChargePushMaxSize, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.ChargePushSpeed, Is.EqualTo(5f));
        }

        [Test]
        public void Borzoi_AssetAndPrefab_PreserveExactBaselineValues()
        {
            Enemy_ScriptableObject config = LoadAsset<Enemy_ScriptableObject>(BorzoiConfigPath);
            GameObject prefab = LoadAsset<GameObject>(BorzoiPrefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();
            BorzoiGrenadeLauncher launcher = prefab.GetComponent<BorzoiGrenadeLauncher>();

            Assert.That(enemy, Is.Not.Null);
            Assert.That(launcher, Is.Not.Null);
            Assert.That(enemy.EnemyConfig, Is.SameAs(config));
            Assert.That(GetField<bool>(enemy, "useRootMotion"), Is.False);
            Assert.That(prefab.GetComponentInChildren<MeleeHitbox>(true), Is.Not.Null);

            Assert.That(config.PersistenceArchetypeId, Is.EqualTo("borzoi"));
            Assert.That(config.enemyName, Is.EqualTo("Borzoi"));
            Assert.That(config.OriginDistanceSight, Is.EqualTo(20f));
            Assert.That(config.AlertDistanceSight, Is.EqualTo(30f));
            Assert.That(config.OrginAngleViev, Is.EqualTo(45f));
            Assert.That(config.AlertAngleViev, Is.EqualTo(65f));
            Assert.That(config.OriginDistanceHearing, Is.EqualTo(8f));
            Assert.That(config.AlertDistanceHearing, Is.EqualTo(10f));
            Assert.That(config.MinSoundStr, Is.EqualTo(1.5f));
            Assert.That(config.AlertMinSoundStr, Is.EqualTo(1.25f));
            Assert.That(config.DecaySpeed, Is.EqualTo(25f));
            Assert.That(config.DecayDelay, Is.EqualTo(0.75f));
            Assert.That(config.ChaseSpeed, Is.EqualTo(4f));
            Assert.That(config.PatrolingSpeed, Is.EqualTo(2f));
            Assert.That(config.enemyHealth, Is.EqualTo(180f));

            Assert.That(config.attackType, Is.EqualTo(Enemy_ScriptableObject.AttackType.Melee));
            Assert.That(config.Damage, Is.EqualTo(25f));
            Assert.That(config.AttackRangeMin, Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(config.AttackRangeMax, Is.EqualTo(2.2f).Within(0.0001f));
            Assert.That(config.AttackDelay, Is.EqualTo(0.25f));
            Assert.That(config.AttackCooldown, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.MeleeStepDistance, Is.EqualTo(0.5f));
            Assert.That(config.MeleeStepSpeed, Is.EqualTo(2f));
            Assert.That(config.MeleeStepStoppingDistance, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(config.EnableCharge, Is.False);

            Assert.That(GetField<int>(launcher, "_grenadesPerBelt"), Is.EqualTo(3));
            Assert.That(GetField<int>(launcher, "_flashGrenadesPerBelt"), Is.EqualTo(1));
            Assert.That(GetField<float>(launcher, "_minRange"), Is.EqualTo(8f));
            Assert.That(GetField<float>(launcher, "_maxRange"), Is.EqualTo(13f));
            Assert.That(GetField<float>(launcher, "_throwCooldown"), Is.EqualTo(1.4f).Within(0.0001f));
            Assert.That(GetField<float>(launcher, "_flightTime"), Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(GetField<float>(launcher, "_retreatSpeed"), Is.EqualTo(3.5f));
            Assert.That(GetField<float>(launcher, "_spentMeleeDamageMultiplier"), Is.EqualTo(1.6f).Within(0.0001f));
            Assert.That(GetField<float>(launcher, "_spentMeleeCooldownMultiplier"), Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(GetField<EffectBundle>(launcher, "_defensiveMeleeEffects"), Is.Not.Null);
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
                Track(ScriptableObject.CreateInstance<Enemy_ScriptableObject>()));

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
            Enemy_ScriptableObject config = Track(ScriptableObject.CreateInstance<Enemy_ScriptableObject>());
            config.OriginDistanceSight = 14f;
            config.AlertDistanceSight = 26f;
            config.OrginAngleViev = 30f;
            config.AlertAngleViev = 60f;
            config.VisualFocusTime = 2f;
            config.AlertVisualFocusTime = 0.25f;
            config.OriginDistanceHearing = 7f;
            config.AlertDistanceHearing = 18f;
            config.MinSoundStr = 1.2f;
            config.MaxSoundStr = 9f;
            config.AlertMinSoundStr = 0.3f;
            config.HearFocusTime = 0.8f;
            config.AlertHearFocusTime = 0.15f;

            // Vision-only enemy
            GameObject visionOnly = Track(new GameObject("VisionOnly"));
            VisualSensor visual = visionOnly.AddComponent<VisualSensor>();
            var visionMeter = new AwarenessMeter(new Sensor[] { visual }, config);
            visionMeter.Initialize();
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
            NoiseSensor noise = hearingOnly.AddComponent<NoiseSensor>();
            var hearingMeter = new AwarenessMeter(new Sensor[] { noise }, config);
            hearingMeter.Initialize();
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
            SetField(launcher, "_grenadesPerBelt", 3);
            SetField(launcher, "_spentMeleeDamageMultiplier", 1.6f);
            SetField(launcher, "_spentMeleeCooldownMultiplier", 0.65f);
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
