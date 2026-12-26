using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class ChaseModuleConfig : EnemyModuleConfig
    {
        [Min(0f)] public float ChaseSpeed = 6f;

        [Tooltip("Если выключено, враг может входить в радиус атаки по любому активному сенсору (например, слепой враг только по слуху).")]
        public bool RequireVisionToAttack = true;

        public override int InstallOrder => 30;
        public override string DisplayName => "Chase";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            var chasingState = new ChasingState(
                context.Sensors,
                context.Transform,
                context.NavMeshActions,
                context.Memory,
                context.TargetTracker,
                ChaseSpeed,
                attackRangeMin: 1.5f,
                useMeleeRange: false,
                RequireVisionToAttack,
                context.EnemyAnimator,
                context.AudioManager,
                context.LinkTraverser);

            graph.RegisterSlot(EnemyStateSlot.Chase, chasingState, markEngaged: true);

            if (graph.TryGetSlot(EnemyStateSlot.Alert, out BehaviorState alertRaw) &&
                alertRaw is AlertState alertState)
            {
                graph.AddTransition(alertState, chasingState, alertState.IsAnimationFinished, priority: 0);
            }
            else if (graph.TryGetSlot(EnemyStateSlot.Default, out BehaviorState defaultState) &&
                     context.TryGetService(out AwarenessMeter directMeter))
            {
                graph.AddTransition(defaultState, chasingState, directMeter.IsChasing, priority: 10);
            }

            if (context.TryGetService(out AwarenessMeter meter) &&
                graph.TryGetSlot(EnemyStateSlot.Search, out BehaviorState searchState))
            {
                graph.AddTransition(chasingState, searchState, meter.IsPlayerLost, priority: 20);
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (RequireVisionToAttack && !archetype.HasModule<VisionSensorModuleConfig>())
            {
                issues.Add(
                    $"{DisplayName}: RequireVisionToAttack is enabled, but VisionSensorModuleConfig is missing. " +
                    "Disable RequireVisionToAttack for hearing-only enemies.");
            }
        }
    }
}
