using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class ChargeModuleConfig : EnemyModuleConfig
    {
        public bool EnableCharge = true;
        [Min(0f)] public float ChargeMinRange = 4f;
        [Min(0f)] public float ChargeMaxRange = 10f;
        [Min(0f)] public float ChargePrepareDuration = 0.7f;
        [Min(0.01f)] public float ChargeSpeed = 10f;
        [Min(0f)] public float ChargeTurnSpeed = 60f;
        [Min(0.01f)] public float ChargeDistance = 12f;
        [Min(0f)] public float ChargeRecoveryDuration = 0.8f;
        [Min(0f)] public float ChargeCooldown = 8f;
        [Min(0.01f)] public float ChargeWallStunDuration = 1.5f;
        public EffectBundle ChargeHitEffects;

        [Header("Charge Collision")]
        public LayerMask ChargeObstacleLayers;
        public LayerMask ChargeTargetLayers;
        public LayerMask ChargePushableLayers;
        [Min(0f)] public float ChargePushMaxMass = 5f;
        [Min(0f)] public float ChargePushMaxSize = 1.2f;
        [Min(0f)] public float ChargePushSpeed = 5f;
        public bool RequireVision = true;

        public override int InstallOrder => 50;
        public override string DisplayName => "Melee Charge";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            if (!EnableCharge)
                return;

            CapsuleCollider body = context.Owner.GetComponent<CapsuleCollider>();
            if (body == null)
            {
                Debug.LogError("ChargeModule requires a CapsuleCollider on the enemy root.", context.Owner);
                return;
            }

            var settings = new ChargeSettings(
                EnableCharge,
                ChargeMinRange,
                ChargeMaxRange,
                ChargePrepareDuration,
                ChargeSpeed,
                ChargeTurnSpeed,
                ChargeDistance,
                ChargeRecoveryDuration,
                ChargeCooldown,
                ChargeWallStunDuration,
                ChargeHitEffects,
                ChargeObstacleLayers,
                ChargeTargetLayers,
                ChargePushableLayers,
                ChargePushMaxMass,
                ChargePushMaxSize,
                ChargePushSpeed,
                RequireVision);

            var chargeState = new MeleeChargeState(
                context.Owner,
                context.TargetTracker,
                context.Movement,
                context.EnemyAnimator,
                settings,
                body,
                context.Memory);

            graph.RegisterState(chargeState, markEngaged: true);

            if (context.TryGetService(out AwarenessMeter meter))
            {
                Func<bool> openingCharge = () => meter.IsChasing() && chargeState.CanStartOnFirstSight();
                graph.AddTransition(EnemyStateSlot.Default, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.Patrol, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.InvestigateIntel, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.Check, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.Search, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.Alert, chargeState, openingCharge, priority: 25);
                graph.AddTransition(EnemyStateSlot.Chase, chargeState, openingCharge, priority: 25);
            }

            if (graph.TryGetSlot(EnemyStateSlot.Chase, out BehaviorState chaseState))
            {
                graph.AddTransition(chaseState, chargeState, chargeState.CanStart, priority: 25);
                graph.AddTransition(chargeState, chaseState, () => chargeState.IsFinished, priority: 0);
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (!EnableCharge)
                return;

            if (ChargeMaxRange < ChargeMinRange)
                issues.Add($"{DisplayName}: ChargeMaxRange ({ChargeMaxRange}) should be >= ChargeMinRange ({ChargeMinRange}).");

            if (!archetype.HasModule<ChaseModuleConfig>())
                issues.Add($"{DisplayName}: Requires ChaseModuleConfig.");

            if (prefabRoot != null && prefabRoot.GetComponent<CapsuleCollider>() == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a CapsuleCollider on the root.");
        }
    }
}
