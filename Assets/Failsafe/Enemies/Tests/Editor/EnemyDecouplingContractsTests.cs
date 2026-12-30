using System;
using System.Collections.Generic;
using System.Reflection;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.EffectSystem;
using Failsafe.Scripts.EffectSystem.Targets;
using Failsafe.Scripts.SaveSystem;
using NUnit.Framework;
using UnityEngine;

namespace Failsafe.Enemies.Tests
{
    [TestFixture]
    public sealed class EnemyDecouplingContractsTests
    {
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

        [Test]
        public void BehaviorState_PriorityOrdersHigherFirstAndPreservesStableOrderForEqualPriorities()
        {
            var start = new SimpleState();
            var lowFirst = new SimpleState();
            var lowSecond = new SimpleState();
            var highFirst = new SimpleState();
            var highSecond = new SimpleState();

            bool allowHighFirst = false;
            bool allowHighSecond = false;
            bool allowLowFirst = true;
            bool allowLowSecond = true;

            start.AddTransition(lowFirst, () => allowLowFirst, priority: 0);
            start.AddTransition(highFirst, () => allowHighFirst, priority: 10);
            start.AddTransition(highSecond, () => allowHighSecond, priority: 10);
            start.AddTransition(lowSecond, () => allowLowSecond, priority: 0);

            // Both low-priority transitions match -> lowFirst wins (insertion order preserved).
            Assert.That(start.DecideTransition()?.Next, Is.SameAs(lowFirst));

            // High-priority transitions beat already-added low-priority transitions.
            allowHighSecond = true;
            Assert.That(start.DecideTransition()?.Next, Is.SameAs(highSecond));

            // Equal high-priority transitions preserve insertion order (highFirst before highSecond).
            allowHighFirst = true;
            Assert.That(start.DecideTransition()?.Next, Is.SameAs(highFirst));

            // Turning off lowFirst falls through to lowSecond when high transitions are false.
            allowHighFirst = false;
            allowHighSecond = false;
            allowLowFirst = false;
            Assert.That(start.DecideTransition()?.Next, Is.SameAs(lowSecond));
        }

        [Test]
        public void BehaviorStateMachine_CustomTerminalStateBlocksForcedTransitions()
        {
            var idle = new SimpleState();
            var terminal = new CustomTerminalForcedState();
            var otherForced = new CountingForcedState();

            var fsm = new BehaviorStateMachine(idle, new List<BehaviorForcedState> { terminal, otherForced });
            fsm.ForseChangeState<CustomTerminalForcedState>();
            Assert.That(fsm.CurrentState, Is.SameAs(terminal));

            fsm.ForseChangeState<CountingForcedState>(3f);
            Assert.That(fsm.CurrentState, Is.SameAs(terminal));
            Assert.That(otherForced.EnterCount, Is.EqualTo(0));
        }

        [Test]
        public void MeleeHitbox_WorksWithoutEnemyParentWhenConfiguredWithExplicitOwnerAndDamage()
        {
            GameObject agentRoot = Track(new GameObject("StandaloneAgent"));
            GameObject bladeObj = Track(new GameObject("Blade"));
            bladeObj.transform.SetParent(agentRoot.transform);
            bladeObj.AddComponent<CapsuleCollider>();
            MeleeHitbox hitbox = bladeObj.AddComponent<MeleeHitbox>();

            bool ownerActive = true;
            hitbox.ConfigureOwner(agentRoot.transform, () => ownerActive, () => 42f);

            hitbox.BeginSwingWithDamage(77f);
            hitbox.OpenWindow();

            Assert.That(InvokePrivate<float>(hitbox, "ResolveSwingDamage"), Is.EqualTo(77f));
            Assert.That(GetPrivateProperty<bool>(hitbox, "CanHit"), Is.True);

            ownerActive = false;
            Assert.That(GetPrivateProperty<bool>(hitbox, "CanHit"), Is.False);

            ownerActive = true;
            hitbox.BeginSwing(damageMultiplier: 1.5f);
            hitbox.OpenWindow();
            Assert.That(InvokePrivate<float>(hitbox, "ResolveSwingDamage"), Is.EqualTo(63f).Within(0.001f));
        }

        [Test]
        public void Stasisable_NotifiesDisableableAgentAndStasisResponderWithoutEnemyComponent()
        {
            GameObject host = Track(new GameObject("CustomStasisAgent"));
            var agent = host.AddComponent<DummyDisableableStasisAgent>();
            var stasisable = host.AddComponent<Stasisable>();

            stasisable.ApplyStasis(3.5f, restoreVelocityOnExit: false, source: null);

            Assert.That(agent.DisableCount, Is.EqualTo(1));
            Assert.That(agent.LastDisableDuration, Is.EqualTo(3.5f));
            Assert.That(agent.StasisStartCount, Is.EqualTo(1));
            Assert.That(agent.StasisEndCount, Is.EqualTo(0));

            stasisable.ClearStasis(restoreVelocityOnExit: false, source: null);

            Assert.That(agent.StasisEndCount, Is.EqualTo(1));
        }

        [Test]
        public void FlashbangUtility_NotifiesFlashTargetsOnceWithinRadiusAndIgnoresOutOfRange()
        {
            GameObject nearHost = Track(new GameObject("NearFlashTarget"));
            nearHost.transform.position = new Vector3(100f, 0f, 0f);
            var nearTarget = nearHost.AddComponent<DummyFlashTarget>();
            nearHost.AddComponent<BoxCollider>();
            GameObject nearChild = Track(new GameObject("NearChildCollider"));
            nearChild.transform.SetParent(nearHost.transform, false);
            nearChild.AddComponent<SphereCollider>();

            GameObject farHost = Track(new GameObject("FarFlashTarget"));
            farHost.transform.position = new Vector3(130f, 0f, 0f);
            var farTarget = farHost.AddComponent<DummyFlashTarget>();
            farHost.AddComponent<BoxCollider>();

            Physics.SyncTransforms();

            int count = FlashbangUtility.NotifyFlashTargets(new Vector3(102f, 0f, 0f), radius: 5f, duration: 2.5f);

            Assert.That(count, Is.EqualTo(1));
            Assert.That(nearTarget.HitCount, Is.EqualTo(1));
            Assert.That(nearTarget.LastDuration, Is.EqualTo(2.5f));
            Assert.That(farTarget.HitCount, Is.EqualTo(0));
        }

        [Test]
        public void CombatThreatRegistry_ReportsActiveThreatAndCleansUpOnDispose()
        {
            var registry = new CombatThreatRegistry();
            var source = new DummyThreatSource { Active = false, Reason = "Nemesis hunt" };

            IDisposable reg = registry.Register(source);
            Assert.That(registry.HasActiveThreat(out _), Is.False);

            source.Active = true;
            Assert.That(registry.HasActiveThreat(out string reason), Is.True);
            Assert.That(reason, Is.EqualTo("Nemesis hunt"));

            reg.Dispose();
            Assert.That(registry.Count, Is.EqualTo(0));
            Assert.That(registry.HasActiveThreat(out _), Is.False);
        }

        [Test]
        public void TargetTracker_SupportsHearingOnlyAndVisionRequiredModes()
        {
            GameObject host = Track(new GameObject("BlindTrackerHost"));
            host.transform.position = Vector3.zero;
            var fakeHearing = host.AddComponent<FakeNonVisualSensor>();
            fakeHearing.SetMockSignal(0.8f, new Vector3(0f, 0f, 4f));

            var memory = new EnemyMemory();
            var tracker = new TargetTracker(new Sensor[] { fakeHearing }, host.transform, memory);
            tracker.Refresh();

            Assert.That(tracker.HasVisualTarget, Is.False);
            Assert.That(tracker.HasAnyTarget, Is.True);
            Assert.That(tracker.DistanceToNavigationTarget, Is.EqualTo(4f).Within(0.001f));
            Assert.That(memory.HasLastKnownPosition, Is.True);
            Assert.That(memory.LastKnownPlayerPosition, Is.EqualTo(new Vector3(0f, 0f, 4f)));

            Assert.That(tracker.TryGetAttackTarget(requireVision: true, out _, out _, out _), Is.False);
            Assert.That(tracker.TryGetAttackTarget(requireVision: false, out Vector3 navPos, out Vector3 aimPos, out _), Is.True);
            Assert.That(navPos, Is.EqualTo(new Vector3(0f, 0f, 4f)));
            Assert.That(aimPos, Is.EqualTo(new Vector3(0f, 0f, 4f)));
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static T InvokePrivate<T>(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"Method '{methodName}' not found.");
            return (T)method.Invoke(target, null);
        }

        private static T GetPrivateProperty<T>(object target, string propertyName)
        {
            PropertyInfo prop = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(prop, Is.Not.Null, $"Property '{propertyName}' not found.");
            return (T)prop.GetValue(target);
        }

        private sealed class SimpleState : BehaviorState { }

        private sealed class CustomTerminalForcedState : BehaviorForcedState
        {
            public override bool IsTerminal => true;
        }

        private sealed class CountingForcedState : BehaviorForcedState
        {
            public int EnterCount { get; private set; }
            public override void Enter()
            {
                base.Enter();
                EnterCount++;
            }
        }

        private sealed class DummyDisableableStasisAgent : MonoBehaviour, IDisableableAgent, IStasisResponder
        {
            public int DisableCount { get; private set; }
            public float? LastDisableDuration { get; private set; }
            public int StasisStartCount { get; private set; }
            public int StasisEndCount { get; private set; }

            public void DisableAgent(float? duration = null)
            {
                DisableCount++;
                LastDisableDuration = duration;
            }

            public void OnStasisStart() => StasisStartCount++;
            public void OnStasisEnd() => StasisEndCount++;
        }

        private sealed class DummyFlashTarget : MonoBehaviour, IFlashbangTarget
        {
            public int HitCount { get; private set; }
            public float LastDuration { get; private set; }

            public void OnFlashbangDetonated(Vector3 origin, float radius, float duration)
            {
                HitCount++;
                LastDuration = duration;
            }
        }

        private sealed class DummyThreatSource : ICombatThreatSource
        {
            public bool Active;
            public string Reason;

            public bool IsThreatActive(out string reason)
            {
                reason = Active ? Reason : null;
                return Active;
            }
        }

        private sealed class FakeNonVisualSensor : Sensor
        {
            private bool _mockActivated;
            private float _mockStrength;
            private Vector3 _mockPosition;

            public override Vector3? SignalSourcePosition => _mockActivated ? _mockPosition : (Vector3?)null;
            public override bool SignalInAttackRay(Vector3 targetPosition) => false;
            protected override float SignalInFieldOfView() => _mockActivated ? _mockStrength : 0f;

            public void SetMockSignal(float strength, Vector3 position)
            {
                _mockActivated = strength > 0f;
                _mockStrength = strength;
                _mockPosition = position;
                FocusingTime = 0f;
                FocusingProgress = 1f;
                typeof(Sensor)
                    .GetField("_signalStrength", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.SetValue(this, _mockActivated ? _mockStrength : 0f);
            }
        }
    }
}
