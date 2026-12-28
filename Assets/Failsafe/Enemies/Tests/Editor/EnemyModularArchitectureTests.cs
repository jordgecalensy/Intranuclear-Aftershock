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
using UnityEditor.Animations;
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
            EnemyIntelRelay.ClearForTests();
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
        public void CoreEnemyPrefab_HasExpectedArchetypeAndPassesValidation(string prefabPath, string archetypePath)
        {
            GameObject prefab = LoadAsset<GameObject>(prefabPath);
            Enemy enemy = prefab.GetComponent<Enemy>();
            EnemyArchetypeConfig archetype = LoadAsset<EnemyArchetypeConfig>(archetypePath);

            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.ArchetypeConfig, Is.SameAs(archetype));
            Assert.That(enemy.ArchetypeMetadata, Is.SameAs(archetype));

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues, Is.Empty, $"Validation failed for {prefabPath}: {string.Join("; ", issues)}");
        }

        [Test]
        public void Mastiff_ModularGraph_PreservesTransitionPrioritiesAndMeleeDamage()
        {
            GameObject prefab = LoadAsset<GameObject>(MastiffPrefabPath);
            GameObject instance = Track(UnityEngine.Object.Instantiate(prefab));
            Enemy enemy = instance.GetComponent<Enemy>();
            EnemyArchetypeConfig archetype = enemy.ArchetypeConfig;

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out EnemyContext ctx);
            try
            {
                Assert.That(ctx.TryGetService(out MeleeCombatRuntime meleeRuntime), Is.True);
                Assert.That(meleeRuntime.BaseDamage, Is.EqualTo(archetype.GetModule<MeleeAttackModuleConfig>().Damage));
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
                Assert.That(melee.GetType().GetField("_grenadeLauncher", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
                Assert.That(melee.GetType().GetField("_retreatState", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);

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
                Assert.That(runtime.BaseDamage, Is.EqualTo(archetype.GetModule<MeleeAttackModuleConfig>().Damage));
                Assert.That(runtime.GetEffectiveDamageMultiplier(), Is.EqualTo(1f));
                Assert.That(runtime.GetEffectiveCooldownMultiplier(), Is.EqualTo(1f));

                SetField(launcher, "_remainingGrenades", 0);
                SetField(launcher, "_hasReloaded", true);
                Assert.That(runtime.GetEffectiveDamageMultiplier(), Is.EqualTo(1.6f).Within(0.0001f));
                Assert.That(runtime.GetEffectiveCooldownMultiplier(), Is.EqualTo(0.65f).Within(0.0001f));

                // Depleted melee cadence: Attack -> Attack -> SpinAttack -> Attack (never stuck spamming SpinAttack).
                Assert.That(launcher.ShouldUseSpinAttack, Is.False);
                runtime.NotifySwingCompleted();
                Assert.That(launcher.ShouldUseSpinAttack, Is.False);
                runtime.NotifySwingCompleted();
                Assert.That(launcher.ShouldUseSpinAttack, Is.True);
                runtime.NotifySwingCompleted();
                Assert.That(launcher.ShouldUseSpinAttack, Is.False);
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
            archetype.ConfigureCore("blind_stalker", "Blind Stalker", 120f, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig { FillSpeed = 80f, DecaySpeed = 10f, AlertThreshold = 20f, ChaseThreshold = 100f, ChaseExitThreshold = 30f },
                new HearingSensorModuleConfig { OriginDistanceHearing = 12f, AlertDistanceHearing = 24f, MinSoundStrength = 0.4f, MaxSoundStrength = 10f, AlertMinSoundStrength = 0.1f, HearFocusTime = 0.5f, AlertHearFocusTime = 0.1f },
                new PatrolSearchModuleConfig { PatrolSpeed = 3f },
                new ChaseModuleConfig { ChaseSpeed = 5f },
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
            archetype.ConfigureCore("deaf_sentry", "Deaf Sentry", 90f, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig(),
                new VisionSensorModuleConfig { OriginDistanceSight = 18f, AlertDistanceSight = 32f, OriginAngleView = 40f, AlertAngleView = 70f, VisualFocusTime = 1.5f, AlertVisualFocusTime = 0.2f },
                new PatrolSearchModuleConfig(),
                new ChaseModuleConfig { ChaseSpeed = 4f },
                new RangedAttackModuleConfig { AttackRangeMin = 10f, AttackRangeMax = 16f, RequireVision = true }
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
            archetype.ConfigureCore("reversed", "Reversed", 100f, null);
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
        public void ChaseWithoutPatrol_HasEntryAndReturnAndIgnoresUnconfiguredSensor()
        {
            GameObject host = Track(new GameObject("HearingOnly"));
            host.AddComponent<NavMeshAgent>();
            var enemy = host.AddComponent<Enemy>();
            var visual = host.AddComponent<VisualSensor>();
            var noise = host.AddComponent<NoiseSensor>();
            var archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("guard", "Guard", 100f, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new ChaseModuleConfig(), new AwarenessModuleConfig(), new HearingSensorModuleConfig()
            });

            var graph = BuildModularGraphForTest(enemy, archetype, out var context);
            using (context)
            {
                Assert.That(visual.enabled, Is.False);
                Assert.That(context.Sensors, Is.EquivalentTo(new Sensor[] { noise }));
                var idle = graph.StateMachine.GetState<DefaultState>();
                var chase = graph.StateMachine.GetState<ChasingState>();
                Assert.That(idle.NextStates(), Does.Contain(chase));
                Assert.That(chase.NextStates(), Does.Contain(idle));
            }
        }

        [Test]
        public void Validator_RejectsAttackWithoutChase()
        {
            var archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("guard", "Guard", 100f, null);
            archetype.SetModules(new List<EnemyModuleConfig> { new PatrolSearchModuleConfig(), new RangedAttackModuleConfig() });
            Assert.That(archetype.ValidateAll().Any(issue => issue.Contains("ChaseModuleConfig")), Is.True);
        }

        [Test]
        public void Validator_FlagsMissingPrefabComponentsAndVisionDependencyMismatch()
        {
            GameObject host = Track(new GameObject("MisconfiguredEnemy"));
            Enemy enemy = host.AddComponent<Enemy>();

            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore("bad_enemy", "Bad", 100f, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig(),
                new HearingSensorModuleConfig(),
                new ChaseModuleConfig(),
                new MeleeAttackModuleConfig(),
                new ChargeModuleConfig()
            });
            SetField(enemy, "_archetypeConfig", archetype);

            List<string> issues = EnemyArchetypeValidator.ValidateEnemyObject(enemy);
            Assert.That(issues.Any(i => i.Contains("NoiseSensor")), Is.True);
            Assert.That(issues.Any(i => i.Contains("RequireVision")), Is.True);
            Assert.That(issues.Any(i => i.Contains("MeleeHitbox")), Is.True);
            Assert.That(issues.Any(i => i.Contains("CapsuleCollider")), Is.True);
        }

        [Test]
        public void Mastiff_WeakPointBreakWhileInStasis_StillAppliesPermanentSpeedReduction()
        {
            Enemy enemy = CreateInitializedMastiffForStunTests(out EnemyContext ctx);
            try
            {
                Assert.That(enemy.Movement.SpeedMultiplier, Is.EqualTo(1f));

                enemy.SetStasisLock(true);
                Assert.That(enemy.CurrentState, Is.InstanceOf<DisabledState>());

                enemy.TriggerWeakPointStun(2f, 25f);

                Assert.That(enemy.CurrentState, Is.InstanceOf<DisabledState>());
                Assert.That(enemy.Movement.SpeedMultiplier, Is.EqualTo(0.75f).Within(0.001f));
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void Mastiff_WeakPointStunInterruptedByStasis_PreservesSpeedReductionWithoutLeakingCallback()
        {
            Enemy enemy = CreateInitializedMastiffForStunTests(out EnemyContext ctx);
            try
            {
                enemy.TriggerWeakPointStun(2f, 25f);
                Assert.That(enemy.CurrentState, Is.InstanceOf<StunnedState>());
                Assert.That(enemy.Movement.SpeedMultiplier, Is.EqualTo(1f));

                // Stasis interrupts the weak-point stun mid-way; the -25% debuff must not be lost.
                enemy.SetStasisLock(true);
                Assert.That(enemy.CurrentState, Is.InstanceOf<DisabledState>());
                Assert.That(enemy.Movement.SpeedMultiplier, Is.EqualTo(0.75f).Within(0.001f));

                // Release Stasis and let DisabledState exit back to initial state.
                enemy.SetStasisLock(false);
                enemy.DebugStateMachine.Update();
                Assert.That(enemy.CurrentState, Is.Not.InstanceOf<DisabledState>());

                // Reset speed to verify an unrelated EMP stun does NOT re-trigger stale weak-point callbacks.
                enemy.Movement.SpeedMultiplier = 1f;
                enemy.OnEmpHit(Vector3.forward, 0.5f);
                Assert.That(enemy.CurrentState, Is.InstanceOf<StunnedState>());
                var stunned = (StunnedState)enemy.CurrentState;
                SetField(stunned, "_stunProgress", 1f);
                enemy.DebugStateMachine.Update();

                Assert.That(enemy.CurrentState, Is.Not.InstanceOf<StunnedState>());
                Assert.That(enemy.Movement.SpeedMultiplier, Is.EqualTo(1f).Within(0.001f));
            }
            finally
            {
                ctx.Dispose();
            }
        }

        [Test]
        public void Borzoi_AnimatorController_SplitsUpperBodyLayerWithMaskAndPreservesLocomotion()
        {
            AnimatorController controller = LoadAsset<AnimatorController>(BorzoiUpperBodyRigBuilder.BorzoiControllerPath);
            AvatarMask mask = LoadAsset<AvatarMask>(BorzoiUpperBodyRigBuilder.BorzoiMaskPath);

            Assert.That(controller.layers.Length, Is.EqualTo(2));
            Assert.That(controller.layers[0].name, Is.EqualTo("Base Layer"));
            Assert.That(controller.layers[1].name, Is.EqualTo("Melee"));
            Assert.That(controller.layers[1].avatarMask, Is.SameAs(mask));
            Assert.That(controller.layers[1].blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
            Assert.That(controller.layers[1].defaultWeight, Is.EqualTo(0f));

            // Base Layer must stay on Locomotion (no Idle -> CombatIdle freeze) and retain backpedal clips.
            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            AnimatorState idle = baseSm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Idle");
            Assert.That(idle, Is.Not.Null);
            Assert.That(idle.motion, Is.InstanceOf<BlendTree>());
            Assert.That(idle.transitions.Any(t => t.destinationState != null && t.destinationState.name == "CombatIdle"), Is.False);
            var blendTree = (BlendTree)idle.motion;
            Assert.That(blendTree.children.Any(c => c.threshold <= -4f), Is.True);
            Assert.That(blendTree.children.Any(c => c.threshold >= 4f), Is.True);

            // Melee (UpperBody) Layer must hold all throw, reload, and melee states with valid clips.
            AnimatorStateMachine meleeSm = controller.layers[1].stateMachine;
            string[] expectedUpperStates =
            {
                "CombatIdle", "Attack", "AttackRecoil", "SpinAttack",
                "SpinAttackRecoil", "Throw", "Reload", "ReloadEnd"
            };
            foreach (string stateName in expectedUpperStates)
            {
                AnimatorState st = meleeSm.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
                Assert.That(st, Is.Not.Null, $"Expected upper-body state '{stateName}' on Melee layer.");
                Assert.That(st.motion, Is.Not.Null, $"Upper-body state '{stateName}' is missing its animation clip.");
                Assert.That(st.writeDefaultValues, Is.False);
            }

            // Mask must isolate upper body (joint9_M+) while leaving pelvis/legs controlled by Base Layer.
            var maskWeights = new Dictionary<string, bool>();
            for (int i = 0; i < mask.transformCount; i++)
                maskWeights[mask.GetTransformPath(i)] = mask.GetTransformActive(i);

            Assert.That(maskWeights["model:DeformationSystem"], Is.False);
            Assert.That(maskWeights["model:DeformationSystem/model:Root_M"], Is.False);
            Assert.That(maskWeights["model:DeformationSystem/model:Root_M/model:joint2_L"], Is.False);
            Assert.That(maskWeights["model:DeformationSystem/model:Root_M/model:joint2_R"], Is.False);
            Assert.That(maskWeights["EyePosition"], Is.False);

            Assert.That(maskWeights["model:DeformationSystem/model:Root_M/model:joint9_M"], Is.True);
            Assert.That(maskWeights["model:DeformationSystem/model:Root_M/model:joint9_M/model:joint10_M"], Is.True);
            Assert.That(maskWeights.Any(kv => kv.Key.EndsWith("/GrenadeLaunchPoint") && kv.Value), Is.True);
            Assert.That(maskWeights.Any(kv => kv.Key.EndsWith("/GrenadeBeltWeakPoint") && kv.Value), Is.True);
            Assert.That(maskWeights.Any(kv => kv.Key.EndsWith("/MeleeHitbox") && kv.Value), Is.True);
        }

        [Test]
        public void Borzoi_GrenadeAttackState_SupportsUpperBodyLayerBackpedalingWithoutInterruptingThrow()
        {
            GameObject prefab = LoadAsset<GameObject>(BorzoiPrefabPath);
            GameObject instance = Track(UnityEngine.Object.Instantiate(prefab));
            Enemy enemy = instance.GetComponent<Enemy>();
            BorzoiGrenadeLauncher launcher = instance.GetComponent<BorzoiGrenadeLauncher>();

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, enemy.ArchetypeConfig, out EnemyContext ctx);
            try
            {
                var grenadeState = built.StateMachine.GetState<BorzoiGrenadeAttackState>();
                Assert.That(grenadeState, Is.Not.Null);
                Assert.That(grenadeState, Is.InstanceOf<IEnemyLocomotionOverride>());
                Assert.That(GetField<int>(grenadeState, "_actionLayerIndex"), Is.EqualTo(1));
                Assert.That(GetField<bool>(grenadeState, "_enableKiteRetreat"), Is.True);

                // Baseline range semantics stay intact while kiting and committed-throw grace work cleanly.
                Vector3 closeTarget = instance.transform.position + Vector3.forward * 6f;
                Vector3 edgeTarget = instance.transform.position + Vector3.forward * 14.5f;
                Vector3 farTarget = instance.transform.position + Vector3.forward * 20f;
                Assert.That(launcher.IsInRange(closeTarget), Is.False);
                Assert.That(launcher.IsWithinMaxRange(closeTarget), Is.True);
                Assert.That(launcher.IsWithinMaxRange(edgeTarget), Is.False);
                Assert.That(launcher.IsWithinMaxRange(edgeTarget, 2.5f), Is.True);
                Assert.That(launcher.IsWithinMaxRange(farTarget, 4.5f), Is.False);

                // Mid-throw and mid-reload must never be interrupted by CanLeave().
                Type phaseEnum = typeof(BorzoiGrenadeAttackState).GetNestedType("Phase", BindingFlags.NonPublic);
                Assert.That(phaseEnum, Is.Not.Null);
                SetField(grenadeState, "_phase", Enum.Parse(phaseEnum, "Throwing"));
                Assert.That(grenadeState.CanLeave(), Is.False);

                SetField(grenadeState, "_phase", Enum.Parse(phaseEnum, "Reloading"));
                Assert.That(grenadeState.CanLeave(), Is.False);

                // Outer-edge hysteresis: stepping from 13m to 14.5m stays in GrenadeAttackState without twitching!
                SetField(grenadeState, "_phase", Enum.Parse(phaseEnum, "Ready"));
                SetField(grenadeState, "_hasTargetPosition", true);
                SetField(grenadeState, "_lastKnownTarget", edgeTarget);
                SetField(grenadeState, "_sightDeadline", Time.time + 5f);
                Assert.That(grenadeState.CanLeave(), Is.False);

                // A failed trajectory must yield to chase even inside the normal throw band.
                SetField(grenadeState, "_lastKnownTarget", instance.transform.position + Vector3.forward * launcher.PreferredRange);
                SetField(grenadeState, "_throwBlocked", true);
                Assert.That(grenadeState.CanLeave(), Is.True);
                SetField(grenadeState, "_phase", Enum.Parse(phaseEnum, "Throwing"));
                Assert.That(grenadeState.CanLeave(), Is.False, "Finish the throw animation before leaving.");
                SetField(grenadeState, "_phase", Enum.Parse(phaseEnum, "Ready"));
                SetField(grenadeState, "_throwBlocked", false);

                // Leaving past MaxRange + OuterLeaveHysteresis (15.5m) exits back to Chase.
                SetField(grenadeState, "_lastKnownTarget", farTarget);
                Assert.That(grenadeState.CanLeave(), Is.True);

                // Verify locomotion override for both Backpedaling (reverse legs) and Advancing (forward legs).
                Type moveModeEnum = typeof(BorzoiGrenadeAttackState).GetNestedType("MoveMode", BindingFlags.NonPublic);
                Assert.That(moveModeEnum, Is.Not.Null);
                SetField(grenadeState, "_moveMode", Enum.Parse(moveModeEnum, "Backpedaling"));
                Assert.That(grenadeState.SuppressStandardLocomotion, Is.True);
                Assert.That(grenadeState.IsRetreatingAnimation, Is.True);

                SetField(grenadeState, "_moveMode", Enum.Parse(moveModeEnum, "Advancing"));
                Assert.That(grenadeState.SuppressStandardLocomotion, Is.True);
                Assert.That(grenadeState.IsRetreatingAnimation, Is.False);
            }
            finally
            {
                ctx.Dispose();
            }
        }

        private Enemy CreateInitializedMastiffForStunTests(out EnemyContext ctx)
        {
            GameObject prefab = LoadAsset<GameObject>(MastiffPrefabPath);
            GameObject instance = Track(UnityEngine.Object.Instantiate(prefab));
            Enemy enemy = instance.GetComponent<Enemy>();

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, enemy.ArchetypeConfig, out ctx);
            SetField(enemy, "_context", ctx);
            SetField(enemy, "_builtGraph", built);
            SetField(enemy, "_stateMachine", built.StateMachine);
            SetField(enemy, "_enemyMovement", ctx.Movement);
            if (ctx.TryGetService(out AwarenessMeter meter))
                SetField(enemy, "_awarenessMeter", meter);
            return enemy;
        }

        [Test]
        public void EnemyIntelRelay_DispatchesToNearestFreeRobotWithoutRaisingAlertnessOrEngagement()
        {
            EnemyIntelRelay.ClearForTests();
            Enemy busyClose = CreateInitializedMastiffForStunTests(out EnemyContext busyCtx);
            Enemy freeNear = CreateInitializedMastiffForStunTests(out EnemyContext nearCtx);
            Enemy freeFar = CreateInitializedMastiffForStunTests(out EnemyContext farCtx);

            try
            {
                Vector3 playerPos = new Vector3(10f, 0f, 0f);
                busyClose.transform.position = new Vector3(12f, 0f, 0f); // 2m away, but busy in Stasis
                freeNear.transform.position = new Vector3(15f, 0f, 0f);  // 5m away, calm
                freeFar.transform.position = new Vector3(30f, 0f, 0f);   // 20m away, calm

                // Move free robots into PatrolState and put busyClose into DisabledState (Stasis).
                busyClose.SetStasisLock(true);
                freeNear.DebugStateMachine.Update();
                freeFar.DebugStateMachine.Update();
                Assert.That(freeNear.CurrentState, Is.InstanceOf<PatrolState>());
                Assert.That(freeFar.CurrentState, Is.InstanceOf<PatrolState>());

                EnemyIntelRelay.Register(busyClose);
                EnemyIntelRelay.Register(freeNear);
                EnemyIntelRelay.Register(freeFar);

                var notified = new List<IEnemyIntelReceiver>();
                int count = EnemyIntelRelay.DispatchPlayerPosition(
                    playerPos,
                    maxRange: 45f,
                    maxRecipients: 1,
                    requireNavMeshPath: false,
                    notifiedRecipients: notified);

                Assert.That(count, Is.EqualTo(1));
                Assert.That(notified[0], Is.SameAs(freeNear));

                // Next FSM tick transitions nearest calm robot to InvestigateIntelState with ZERO alarm / engagement.
                freeNear.DebugStateMachine.Update();
                freeFar.DebugStateMachine.Update();

                Assert.That(freeNear.CurrentState, Is.InstanceOf<InvestigateIntelState>());
                var intelState = (InvestigateIntelState)freeNear.CurrentState;
                Assert.That(intelState.TargetPoint, Is.EqualTo(playerPos));
                Assert.That(freeNear.DebugAlertness, Is.EqualTo(0f));
                Assert.That(freeNear.IsEngagedWithPlayer, Is.False);
                Assert.That(freeFar.CurrentState, Is.InstanceOf<PatrolState>());

                // Fresh coordinate ping updates the active InvestigateIntelState cleanly without raising alertness.
                Vector3 updatedPos = new Vector3(14f, 0f, 6f);
                int secondCount = EnemyIntelRelay.DispatchPlayerPosition(
                    updatedPos,
                    maxRange: 45f,
                    maxRecipients: 1,
                    requireNavMeshPath: false);
                Assert.That(secondCount, Is.EqualTo(1));
                Assert.That(intelState.TargetPoint, Is.EqualTo(updatedPos));
                Assert.That(freeNear.DebugAlertness, Is.EqualTo(0f));
                Assert.That(freeNear.IsEngagedWithPlayer, Is.False);

                // Only when the robot actually spots the player (Awareness -> 100) does Alert/Engagement trigger.
                freeNear.DebugAwarenessMeter.DebugSetAlertness(100f);
                freeNear.DebugStateMachine.Update();
                Assert.That(freeNear.CurrentState, Is.InstanceOf<AlertState>());
                Assert.That(freeNear.IsEngagedWithPlayer, Is.True);
            }
            finally
            {
                busyCtx.Dispose();
                nearCtx.Dispose();
                farCtx.Dispose();
            }
        }

        [Test]
        public void EnemyIntelRelay_WorksForDeafVisionOnlyRobotAndRespectsAcceptIntelOrdersToggle()
        {
            EnemyIntelRelay.ClearForTests();

            // Verify all 4 core archetypes have AcceptIntelOrders enabled by default.
            foreach (string path in new[] { MastiffArchetypePath, BorzoiArchetypePath, WalkerArchetypePath, SpiderArchetypePath })
            {
                EnemyArchetypeConfig cfg = LoadAsset<EnemyArchetypeConfig>(path);
                Assert.That(cfg.GetModule<PatrolSearchModuleConfig>().AcceptIntelOrders, Is.True, $"Expected AcceptIntelOrders=true on {path}");
            }

            // Build a deaf vision-only enemy (NO NoiseSensor) with AcceptIntelOrders = true.
            Enemy deafAccepting = CreateVisionOnlyEnemyForIntelTest(acceptIntel: true, out EnemyContext deafCtx);
            // Build an enemy with AcceptIntelOrders = false.
            Enemy optOutEnemy = CreateVisionOnlyEnemyForIntelTest(acceptIntel: false, out EnemyContext optOutCtx);

            try
            {
                deafAccepting.transform.position = new Vector3(5f, 0f, 0f);
                optOutEnemy.transform.position = new Vector3(1f, 0f, 0f); // Closer, but opted out!

                deafAccepting.DebugStateMachine.Update();
                optOutEnemy.DebugStateMachine.Update();

                EnemyIntelRelay.Register(deafAccepting);
                EnemyIntelRelay.Register(optOutEnemy);

                Assert.That(optOutEnemy.CanAcceptIntelOrder, Is.False);
                Assert.That(optOutEnemy.DebugStateMachine.GetState<InvestigateIntelState>(), Is.Null);
                Assert.That(deafAccepting.CanAcceptIntelOrder, Is.True);

                Vector3 targetPos = Vector3.zero;
                int count = EnemyIntelRelay.DispatchPlayerPosition(targetPos, maxRange: 30f, maxRecipients: 2, requireNavMeshPath: false);

                Assert.That(count, Is.EqualTo(1));
                deafAccepting.DebugStateMachine.Update();
                Assert.That(deafAccepting.CurrentState, Is.InstanceOf<InvestigateIntelState>());
                Assert.That(deafAccepting.DebugAlertness, Is.EqualTo(0f));
                Assert.That(deafAccepting.IsEngagedWithPlayer, Is.False);
            }
            finally
            {
                deafCtx.Dispose();
                optOutCtx.Dispose();
            }
        }

        private Enemy CreateVisionOnlyEnemyForIntelTest(bool acceptIntel, out EnemyContext ctx)
        {
            GameObject host = Track(new GameObject(acceptIntel ? "DeafIntelAccepting" : "IntelOptOut"));
            host.AddComponent<NavMeshAgent>();
            host.AddComponent<Animator>();
            host.AddComponent<EnemyAnimator>();
            host.AddComponent<VisualSensor>();
            host.AddComponent<WeaponController>();
            Enemy enemy = host.AddComponent<Enemy>();

            EnemyArchetypeConfig archetype = Track(ScriptableObject.CreateInstance<EnemyArchetypeConfig>());
            archetype.ConfigureCore(acceptIntel ? "deaf_intel" : "opt_out", "TestBot", 100f, null);
            archetype.SetModules(new List<EnemyModuleConfig>
            {
                new AwarenessModuleConfig(),
                new VisionSensorModuleConfig(),
                new PatrolSearchModuleConfig { AcceptIntelOrders = acceptIntel },
                new ChaseModuleConfig(),
                new RangedAttackModuleConfig()
            });
            SetField(enemy, "_archetypeConfig", archetype);

            EnemyBuiltGraph built = BuildModularGraphForTest(enemy, archetype, out ctx);
            SetField(enemy, "_context", ctx);
            SetField(enemy, "_builtGraph", built);
            SetField(enemy, "_stateMachine", built.StateMachine);
            SetField(enemy, "_enemyMovement", ctx.Movement);
            if (ctx.TryGetService(out AwarenessMeter meter))
                SetField(enemy, "_awarenessMeter", meter);
            return enemy;
        }

        internal static EnemyBuiltGraph BuildModularGraphForTest(
            Enemy enemy,
            EnemyArchetypeConfig archetype,
            out EnemyContext context)
        {
            Animator animator = enemy.GetComponent<Animator>();
            EnemyAnimator enemyAnimator = enemy.GetComponent<EnemyAnimator>();
            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            Rigidbody rb = enemy.GetComponent<Rigidbody>();
            EnemyLinkTraverser linkTraverser = enemy.GetComponent<EnemyLinkTraverser>();
            EnemyAudioManagerBase audio = enemy.GetComponent<EnemyAudioManagerBase>();
            Sensor[] sensors = EnemyContext.GetConfiguredSensors(enemy, archetype);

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
                archetype);

            return EnemyGraphBuilder.BuildFor(context);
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
