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

        public override int InstallOrder => 30;
        public override string DisplayName => "Chase";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            var chasingState = new ChasingState(
                context.Transform,
                context.NavMeshActions,
                context.Memory,
                context.TargetTracker,
                ChaseSpeed,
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

            if (context.TryGetService(out AwarenessMeter meter))
            {
                if (!graph.TryGetSlot(EnemyStateSlot.Search, out BehaviorState fallback))
                    fallback = graph.RequireSlot(EnemyStateSlot.Default, DisplayName);
                graph.AddTransition(chasingState, fallback, meter.IsPlayerLost, priority: 20);
            }
        }
    }
}
