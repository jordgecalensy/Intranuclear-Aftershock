using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class PhysicsStunModuleConfig : EnemyModuleConfig
    {
        [Min(0)] public int MinStunTime = 500;
        [Min(0)] public int MaxStunTime = 1000;
        [Min(0f)] public float StunMultiplier = 3.5f;

        public override int InstallOrder => 60;
        public override string DisplayName => "Physics Impact Stun";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            EnemyPhysicsStunComponent stunComponent = context.Owner.GetComponent<EnemyPhysicsStunComponent>();
            if (stunComponent != null)
                stunComponent.Configure(MinStunTime, MaxStunTime, StunMultiplier);
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (MaxStunTime < MinStunTime)
                issues.Add($"{DisplayName}: MaxStunTime ({MaxStunTime}) should be >= MinStunTime ({MinStunTime}).");

            if (prefabRoot != null && prefabRoot.GetComponent<EnemyPhysicsStunComponent>() == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' has no EnemyPhysicsStunComponent.");
        }
    }
}
