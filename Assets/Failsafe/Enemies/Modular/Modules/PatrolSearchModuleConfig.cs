using System;
using System.Collections.Generic;
using Failsafe.Enemies.Sensors;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class PatrolSearchModuleConfig : EnemyModuleConfig
    {
        [Header("Patrolling")]
        [Min(0f)] public float PatrolSpeed = 4f;
        [Min(0f)] public float PatrolWaitTime = 2f;

        [Header("Check (Investigate)")]
        [Min(0f)] public float CheckRadius = 5f;
        [Min(0f)] public float CheckDuration = 10f;
        [Min(0f)] public float CheckInterval = 2f;

        [Header("Alert")]
        [Min(0f)] public float AlertDuration = 1.5f;

        [Header("Searching")]
        [Min(0f)] public float SearchingSpeed = 3f;
        [Min(0f)] public float SearchingDuration = 2f;
        [Min(0f)] public float SearchRadius = 5f;
        [Min(0f)] public float OffsetSearchingPoint = 10f;
        [Min(0f)] public float ChangePointInterval = 1f;

        public override int InstallOrder => 20;
        public override string DisplayName => "Patrol, Check & Search";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            var defaultState = new DefaultState(context.Sensors, context.Transform, context.Movement);
            var patrolState = new PatrolState(
                context.Sensors,
                context.Transform,
                context.MovePatterns,
                context.Movement,
                context.RoomData,
                context.NavMeshAgent,
                PatrolSpeed,
                PatrolWaitTime,
                context.ManualPatrolPoints,
                context.LinkTraverser);

            var checkState = new CheckState(
                context.Sensors,
                context.Transform,
                context.MovePatterns,
                context.Movement,
                PatrolSpeed,
                CheckRadius,
                CheckDuration,
                CheckInterval,
                context.AudioManager);

            var alertState = new AlertState(
                context.Movement,
                context.EnemyAnimator,
                context.Sensors,
                context.AudioManager,
                AlertDuration);

            var searchingState = new SearchingState(
                context.Sensors,
                context.Transform,
                context.MovePatterns,
                context.Movement,
                context.Memory,
                context.NavMeshAgent,
                SearchingSpeed,
                SearchingDuration,
                SearchRadius,
                ChangePointInterval,
                PatrolWaitTime);

            graph.SetInitialState(defaultState);
            graph.RegisterSlot(EnemyStateSlot.Default, defaultState, markEngaged: false);
            graph.RegisterSlot(EnemyStateSlot.Patrol, patrolState, markEngaged: false);
            graph.RegisterSlot(EnemyStateSlot.Check, checkState, markEngaged: true);
            graph.RegisterSlot(EnemyStateSlot.Alert, alertState, markEngaged: true);
            graph.RegisterSlot(EnemyStateSlot.Search, searchingState, markEngaged: true);

            graph.AddTransition(defaultState, patrolState, defaultState.IsPatroling, priority: 0);
            graph.AddTransition(checkState, patrolState, checkState.CheckEnd, priority: 0);
            graph.AddTransition(searchingState, patrolState, searchingState.SearchingEnd, priority: 0);

            if (context.TryGetService(out AwarenessMeter meter))
            {
                graph.AddTransition(defaultState, alertState, meter.IsChasing, priority: 10);
                graph.AddTransition(patrolState, alertState, meter.IsChasing, priority: 10);
                graph.AddTransition(checkState, alertState, meter.IsChasing, priority: 10);
                graph.AddTransition(searchingState, alertState, meter.IsChasing, priority: 10);
                graph.AddTransition(patrolState, checkState, meter.IsAlerted, priority: 0);
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (PatrolSpeed <= 0f)
                issues.Add($"{DisplayName}: PatrolSpeed should be > 0.");
        }
    }
}
