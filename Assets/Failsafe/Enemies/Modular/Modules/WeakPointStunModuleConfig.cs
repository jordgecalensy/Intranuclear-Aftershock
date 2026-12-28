using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class WeakPointStunModuleConfig : EnemyModuleConfig
    {
        [Min(0.01f)] public float StunDuration = 2f;
        [Range(0f, 100f)] public float MoveSpeedReductionPercent = 25f;

        public override int InstallOrder => 60;
        public override string DisplayName => "Weak Point Stun";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            if (context.StunWeakPoint == null)
                return;

            void HandleThresholdReached()
            {
                context.Owner.TriggerWeakPointStun(StunDuration, MoveSpeedReductionPercent);
            }

            context.StunWeakPoint.ThresholdReached += HandleThresholdReached;
            context.RegisterCleanup(() =>
            {
                if (context.StunWeakPoint != null)
                    context.StunWeakPoint.ThresholdReached -= HandleThresholdReached;
            });
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (prefabRoot == null)
                return;

            Enemy enemy = prefabRoot.GetComponent<Enemy>();
            if (enemy != null && enemy.StunWeakPoint == null)
                issues.Add($"{DisplayName}: Enemy._stunWeakPoint is not assigned on prefab '{prefabRoot.name}'.");
        }
    }
}
