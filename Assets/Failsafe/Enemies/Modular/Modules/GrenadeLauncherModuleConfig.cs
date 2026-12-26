using System;
using System.Collections.Generic;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Modular
{
    [Serializable]
    public sealed class GrenadeLauncherModuleConfig : EnemyModuleConfig
    {
        [Header("Belt & Throw Balance")]
        [Min(1)] public int GrenadesPerBelt = 3;
        [Min(0)] public int FlashGrenadesPerBelt = 1;
        [Min(0f)] public float MinRange = 8f;
        [Min(0f)] public float MaxRange = 13f;
        [Min(0f)] public float ThrowCooldown = 1.4f;
        [Min(0.1f)] public float FlightTime = 0.85f;

        [Header("Tactical Retreat")]
        public bool EnableRetreat = true;
        [Min(0.1f)] public float RetreatSpeed = 3.5f;

        [Header("Melee Synergy (With / Without Grenades)")]
        public EffectBundle DefensiveMeleeEffects;
        [Min(1f)] public float SpentMeleeDamageMultiplier = 1.6f;
        [Range(0.1f, 1f)] public float SpentMeleeCooldownMultiplier = 0.65f;

        public override int InstallOrder => 50;
        public override string DisplayName => "Grenade Launcher & Retreat";

        public override void Install(EnemyGraphBuilder graph, EnemyContext context)
        {
            BorzoiGrenadeLauncher launcher = context.Owner.GetComponent<BorzoiGrenadeLauncher>();
            if (launcher == null)
            {
                Debug.LogError("GrenadeLauncherModule requires a BorzoiGrenadeLauncher component.", context.Owner);
                return;
            }

            launcher.ApplyBalanceSettings(
                GrenadesPerBelt,
                FlashGrenadesPerBelt,
                MinRange,
                MaxRange,
                ThrowCooldown,
                FlightTime,
                RetreatSpeed,
                DefensiveMeleeEffects,
                SpentMeleeDamageMultiplier,
                SpentMeleeCooldownMultiplier);

            VisualSensor vision = context.Owner.GetComponent<VisualSensor>();
            var grenadeState = new BorzoiGrenadeAttackState(
                launcher,
                vision,
                context.Movement,
                context.EnemyAnimator,
                context.Animator);

            graph.RegisterState(grenadeState, markEngaged: true);

            BorzoiRetreatState retreatState = null;
            if (EnableRetreat)
            {
                float meleeRange = 1.8f;
                if (context.Owner.ArchetypeConfig != null)
                {
                    MeleeAttackModuleConfig meleeCfg = context.Owner.ArchetypeConfig.GetModule<MeleeAttackModuleConfig>();
                    if (meleeCfg != null)
                        meleeRange = meleeCfg.AttackRangeMin;
                }

                retreatState = new BorzoiRetreatState(
                    launcher,
                    vision,
                    context.Movement,
                    context.NavMeshAgent,
                    context.Memory,
                    meleeRange);

                graph.RegisterState(retreatState, markEngaged: true);
            }

            if (context.TryGetService(out MeleeCombatRuntime meleeRuntime))
            {
                meleeRuntime.AddDamageMultiplier(() => launcher.MeleeDamageMultiplier);
                meleeRuntime.AddCooldownMultiplier(() => launcher.MeleeCooldownMultiplier);
                meleeRuntime.AddExtraEffectsProvider(() => launcher.DefensiveMeleeEffects);
                if (retreatState != null)
                {
                    meleeRuntime.AddFastWindupPredicate(() => retreatState.HasRetreatedSinceLastAttack);
                    meleeRuntime.SwingCompleted += retreatState.AllowRetreat;
                }
            }

            if (graph.TryGetSlot(EnemyStateSlot.Chase, out BehaviorState chaseState))
            {
                graph.AddTransition(chaseState, grenadeState, grenadeState.CanEnter, priority: 10);
                graph.AddTransition(grenadeState, chaseState, grenadeState.CanLeave, priority: 0);

                if (retreatState != null)
                {
                    graph.AddTransition(chaseState, retreatState, retreatState.CanEnter, priority: 0);
                    graph.AddTransition(retreatState, grenadeState, () => retreatState.IsFinished && grenadeState.CanEnter(), priority: 5);
                    graph.AddTransition(retreatState, chaseState, () => retreatState.IsFinished, priority: 0);
                }
            }

            if (retreatState != null)
            {
                grenadeState.GrenadeThrown += retreatState.AllowRetreat;

                if (graph.TryGetSlot(EnemyStateSlot.Search, out BehaviorState searchState))
                    searchState.OnEnter += retreatState.AllowRetreat;

                if (graph.TryGetSlot(EnemyStateSlot.PrimaryAttack, out BehaviorState primaryAttack) &&
                    primaryAttack is MeleeAttackState meleeState)
                {
                    graph.AddTransition(meleeState, retreatState, () => meleeState.CanRetreat && retreatState.CanEnter(), priority: 5);
                }
            }
        }

        public override void Validate(EnemyArchetypeConfig archetype, GameObject prefabRoot, List<string> issues)
        {
            if (MaxRange < MinRange)
                issues.Add($"{DisplayName}: MaxRange ({MaxRange}) should be >= MinRange ({MinRange}).");

            if (prefabRoot != null)
            {
                if (prefabRoot.GetComponent<BorzoiGrenadeLauncher>() == null)
                    issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' is missing a BorzoiGrenadeLauncher component.");
                if (prefabRoot.GetComponent<VisualSensor>() == null)
                    issues.Add($"{DisplayName}: Prefab '{prefabRoot.name}' requires a VisualSensor component.");
            }
        }
    }
}
