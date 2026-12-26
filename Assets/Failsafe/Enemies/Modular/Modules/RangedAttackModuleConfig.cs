using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace Failsafe.Enemies.Modular
{
    public enum RangedAttackMode
    {
        LaserBeam,
        Projectile
    }

    [Serializable]
    public sealed class RangedAttackModuleConfig : EnemyModuleConfig
    {
        public RangedAttackMode AttackMode = RangedAttackMode.LaserBeam;
        [Min(0f)] public float Damage = 10f;
        [Min(0f)] public float AttackRangeMin = 10f;
        [Min(0f)] public float AttackRangeMax = 15f;
        [Min(0f)] public float AttackDuration = 5f;
        [Min(0f)] public float AttackDelay = 1f;
        [Min(0f)] public float AttackCooldown = 4f;

        [Tooltip("Обычно для стрельбы требуется прямое зрение; для особых врагов можно отключить.")]
        public bool RequireVision = true;

        [Header("Optional VFX / Projectile References")]
        public VisualEffect LaserVfxPrefab;
        public GameObject LaserProjectilePrefab;

        public override int InstallOrder => 40;
        public override string DisplayName => "Ranged Attack";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            var settings = new RangedAttackSettings(
                AttackRangeMax,
                AttackDelay,
                AttackDuration,
                AttackCooldown,
                RequireVision);

            var rangedState = new AttackState(
                context.Sensors,
                context.TargetTracker,
                context.Transform,
                context.Movement,
                context.EnemyAnimator,
                settings);

            graph.RegisterSlot(EnemyStateSlot.PrimaryAttack, rangedState, markEngaged: true);

            if (graph.TryGetSlot(EnemyStateSlot.Chase, out BehaviorState chaseRaw) &&
                chaseRaw is ChasingState chasingState)
            {
                chasingState.ConfigureAttackRange(AttackRangeMin, useMeleeRange: false);
                graph.AddTransition(chasingState, rangedState, chasingState.PlayerInAttackRange, priority: 5);
                graph.AddTransition(rangedState, chasingState, rangedState.PlayerOutOfAttackRange, priority: 0);
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (AttackRangeMax < AttackRangeMin)
                issues.Add($"{DisplayName}: AttackRangeMax ({AttackRangeMax}) should be >= AttackRangeMin ({AttackRangeMin}).");

            if (archetype.HasModule<MeleeAttackModuleConfig>())
                issues.Add($"{DisplayName}: Both RangedAttack and MeleeAttack modules are present on the same archetype.");

            if (prefabRoot != null && prefabRoot.GetComponent<WeaponController>() == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a WeaponController component.");
        }
    }
}
