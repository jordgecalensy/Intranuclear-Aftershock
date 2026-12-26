using System;
using System.Collections.Generic;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class MeleeAttackModuleConfig : EnemyModuleConfig
    {
        [Min(0f)] public float Damage = 15f;
        [Min(0f)] public float AttackRangeMin = 1.5f;
        [Min(0f)] public float AttackRangeMax = 1.9f;
        [Min(0f)] public float AttackDelay = 0f;
        [Min(0f)] public float AttackCooldown = 1f;

        [Header("Melee Step & Recoil")]
        [Min(0f)] public float MeleeRecoilDuration = 0.15f;
        [Min(0f)] public float MeleeStepDistance = 0f;
        [Min(0f)] public float MeleeStepSpeed = 1.6f;
        [Min(0f)] public float MeleeStepStoppingDistance = 1.05f;

        [Tooltip("Если выключено, слепой враг может бить в ближнем бою по активному звуку.")]
        public bool RequireVision = true;

        public override int InstallOrder => 40;
        public override string DisplayName => "Melee Attack";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            MeleeHitbox hitbox = context.Owner.GetComponentInChildren<MeleeHitbox>(true);
            if (hitbox == null)
                Debug.LogError("MeleeAttackModule requires a MeleeHitbox on the enemy weapon.", context.Owner);

            var combatRuntime = new MeleeCombatRuntime(Damage);
            context.RegisterService(combatRuntime);

            if (hitbox != null)
            {
                hitbox.ConfigureOwner(
                    context.Transform,
                    () => context.Owner != null && context.Owner.isActiveAndEnabled,
                    () => combatRuntime.BaseDamage);
            }

            var settings = new MeleeAttackSettings(
                AttackRangeMin,
                AttackRangeMax,
                AttackDelay,
                AttackCooldown,
                MeleeRecoilDuration,
                MeleeStepDistance,
                MeleeStepSpeed,
                MeleeStepStoppingDistance,
                RequireVision);

            var meleeState = new MeleeAttackState(
                context.Sensors,
                context.TargetTracker,
                context.Transform,
                context.Movement,
                context.EnemyAnimator,
                settings,
                hitbox,
                combatRuntime);

            graph.RegisterSlot(EnemyStateSlot.PrimaryAttack, meleeState, markEngaged: true);

            if (graph.TryGetSlot(EnemyStateSlot.Chase, out BehaviorState chaseRaw) &&
                chaseRaw is ChasingState chasingState)
            {
                chasingState.ConfigureAttackRange(AttackRangeMin, useMeleeRange: true);
                graph.AddTransition(
                    chasingState,
                    meleeState,
                    () => hitbox != null && hitbox.isActiveAndEnabled && chasingState.PlayerInAttackRange(),
                    priority: 5);
                graph.AddTransition(meleeState, chasingState, meleeState.PlayerOutOfAttackRange, priority: 0);
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (AttackRangeMax < AttackRangeMin)
                issues.Add($"{DisplayName}: AttackRangeMax ({AttackRangeMax}) should be >= AttackRangeMin ({AttackRangeMin}).");

            if (prefabRoot != null && prefabRoot.GetComponentInChildren<MeleeHitbox>(true) == null)
                issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a MeleeHitbox component.");
        }
    }
}
