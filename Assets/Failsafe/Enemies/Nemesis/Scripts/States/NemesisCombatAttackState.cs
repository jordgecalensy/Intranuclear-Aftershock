using System.Collections.Generic;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Hunt combat melee state supporting both Nemesis_Attack_Impale (longer lunge, 1 heavy hit)
    /// and Nemesis_Attack_SlashCombo (close twin-blade double slash, 2 distinct hit windows).
    /// </summary>
    public sealed class NemesisCombatAttackState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private readonly HashSet<object> _windowHitTargets = new HashSet<object>();
        private bool _isSlashCombo;
        private float _elapsed;
        private float _cooldownElapsed;
        private bool _attackFinished;

        public bool IsSlashCombo => _isSlashCombo;
        public bool IsAttackAnimationFinished => _attackFinished;
        public bool IsDone => _attackFinished && _cooldownElapsed >= _ctx.Config.AttackCooldown;

        public NemesisCombatAttackState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _cooldownElapsed = 0f;
            _attackFinished = false;

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();

            float dist = _ctx.Agent.GetHorizontalDistanceToPlayer();
            _isSlashCombo = dist <= _ctx.Config.SlashComboRange;

            if (_ctx.Animator != null)
            {
                _ctx.Animator.MeleeHitWindowOpened += OnMeleeHitWindowOpened;
                _ctx.Animator.MeleeHitWindowClosed += OnMeleeHitWindowClosed;
                _ctx.Animator.MeleeAttackFinished += OnMeleeAttackFinished;

                if (_isSlashCombo)
                    _ctx.Animator.PlayAttackSlashCombo();
                else
                    _ctx.Animator.PlayAttackImpale();
            }
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            _ctx.Agent.TickHuntTimer(dt);

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                _ctx.Movement?.LookAt(player.position);

            if (!_attackFinished)
            {
                _elapsed += dt;
                float expectedDuration = (_isSlashCombo
                    ? NemesisAnimator.AttackSlashComboDuration
                    : NemesisAnimator.AttackImpaleDuration) + 0.05f;
                if (_elapsed >= expectedDuration)
                    CompleteAttackAnimation();
            }
            else
            {
                _cooldownElapsed += dt;
            }
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
            {
                _ctx.Animator.MeleeHitWindowOpened -= OnMeleeHitWindowOpened;
                _ctx.Animator.MeleeHitWindowClosed -= OnMeleeHitWindowClosed;
                _ctx.Animator.MeleeAttackFinished -= OnMeleeAttackFinished;
            }

            _ctx.EndAllMeleeSwings();
            base.Exit();
        }

        private void OnMeleeHitWindowOpened()
        {
            float damage = _isSlashCombo ? _ctx.Config.SlashComboHitDamage : _ctx.Config.ImpaleDamage;
            EffectBundle effects = _isSlashCombo ? _ctx.Config.SlashHitEffects : _ctx.Config.ImpaleHitEffects;

            // Shared per-window hit set prevents multiple blade capsules from double-hitting in a single swing,
            // while clearing on each window open lets SlashCombo's 2nd swipe land cleanly.
            _windowHitTargets.Clear();

            for (int i = 0; i < _ctx.Hitboxes.Length; i++)
            {
                MeleeHitbox hitbox = _ctx.Hitboxes[i];
                if (hitbox == null)
                    continue;

                hitbox.BeginSwingWithDamage(damage, effects, _windowHitTargets);
                hitbox.OpenWindow();
            }
        }

        private void OnMeleeHitWindowClosed()
        {
            for (int i = 0; i < _ctx.Hitboxes.Length; i++)
                _ctx.Hitboxes[i]?.CloseWindow();
        }

        private void OnMeleeAttackFinished() => CompleteAttackAnimation();

        private void CompleteAttackAnimation()
        {
            if (_attackFinished)
                return;

            _attackFinished = true;
            _ctx.EndAllMeleeSwings();
            _ctx.Animator?.PlayIdleCombat();
        }
    }
}
