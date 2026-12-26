using System.Collections.Generic;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Hunt combat melee state with UpperBody / LowerBody animation split:
    /// - UpperBody masked layer plays Nemesis_Attack_Impale or Nemesis_Attack_SlashCombo (torso + 4 blade arms).
    /// - Base Layer keeps driving legs (Nemesis_Run_Chase / Nemesis_Idle_Combat) while Nemesis continues
    ///   pursuing the player at AttackMoveSpeedMultiplier * HuntChaseSpeed so the player cannot trivially walk out of swings!
    /// </summary>
    public sealed class NemesisCombatAttackState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private readonly HashSet<object> _windowHitTargets = new HashSet<object>();
        private bool _isSlashCombo;
        private float _elapsed;
        private float _cooldownElapsed;
        private float _repathCooldown;
        private float _attackSpeed;
        private bool _attackFinished;

        public bool IsSlashCombo => _isSlashCombo;
        public bool IsAttackAnimationFinished => _attackFinished;
        public bool IsDone => _attackFinished && _cooldownElapsed >= _ctx.Config.AttackCooldown;
        public bool IsPursuingDuringAttack { get; private set; }

        public NemesisCombatAttackState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _cooldownElapsed = 0f;
            _repathCooldown = 0f;
            _attackFinished = false;
            IsPursuingDuringAttack = false;
            _attackSpeed = Mathf.Max(0.5f, _ctx.Config.AttackAnimSpeed);

            _ctx.EndAllMeleeSwings();
            _ctx.HeadLook?.SetPeekLean(0f);

            Transform eyeTarget = _ctx.Gaze != null && _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform
                : _ctx.Gaze?.PlayerTransform;
            _ctx.HeadLook?.SetLookTarget(eyeTarget, 0.35f);

            float dist = _ctx.Agent.GetHorizontalDistanceToPlayer();
            _isSlashCombo = dist <= _ctx.Config.SlashComboRange;

            if (_ctx.Animator != null)
            {
                _ctx.Animator.MeleeHitWindowOpened += OnMeleeHitWindowOpened;
                _ctx.Animator.MeleeHitWindowClosed += OnMeleeHitWindowClosed;
                _ctx.Animator.MeleeAttackFinished += OnMeleeAttackFinished;

                if (_isSlashCombo)
                    _ctx.Animator.PlayUpperBodyAttackSlashCombo(_attackSpeed);
                else
                    _ctx.Animator.PlayUpperBodyAttackImpale(_attackSpeed);
            }
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            _ctx.Agent.TickHuntTimer(dt);

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            UpdatePursuitLocomotion(player, dt);

            if (!_attackFinished)
            {
                _elapsed += dt;
                float clipDuration = _isSlashCombo
                    ? NemesisAnimator.AttackSlashComboDuration
                    : NemesisAnimator.AttackImpaleDuration;
                float expectedDuration = (clipDuration / _attackSpeed) + 0.05f;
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
                _ctx.Animator.StopUpperBodyAction(immediate: false);
            }

            _ctx.EndAllMeleeSwings();
            IsPursuingDuringAttack = false;
            base.Exit();
        }

        private void UpdatePursuitLocomotion(Transform player, float dt)
        {
            if (player == null || _ctx.Agent.IsHuntExpired)
            {
                IsPursuingDuringAttack = false;
                _ctx.Movement?.Stop();
                _ctx.Animator?.PlayIdleCombat();
                return;
            }

            float dist = _ctx.Agent.GetHorizontalDistanceToPlayer();
            float stopDist = Mathf.Max(0.5f, _ctx.Config.AttackStopDistance);
            float moveSpeed = _attackFinished
                ? _ctx.Config.HuntChaseSpeed
                : _ctx.Config.HuntChaseSpeed * Mathf.Clamp(_ctx.Config.AttackMoveSpeedMultiplier, 0.2f, 1.2f);

            if (dist > stopDist)
            {
                IsPursuingDuringAttack = true;
                _repathCooldown -= dt;
                if (_repathCooldown <= 0f)
                {
                    _ctx.Movement?.MoveTo(player.position, moveSpeed);
                    _repathCooldown = 0.08f;
                }

                // Keep facing tightly toward player even while closing the final 1-2m so blades stay aligned
                _ctx.Movement?.LookAt(player.position);

                float currentSpeed = _ctx.Movement != null && _ctx.Movement.CurrentSpeed > 0.25f
                    ? _ctx.Movement.CurrentSpeed
                    : moveSpeed;
                _ctx.Animator?.PlayRunChase(currentSpeed, _ctx.Config.RunChaseBaseSpeed);
            }
            else
            {
                IsPursuingDuringAttack = false;
                _ctx.Movement?.Stop();
                _ctx.Movement?.LookAt(player.position);
                _ctx.Animator?.PlayIdleCombat();
            }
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
            _ctx.Animator?.StopUpperBodyAction(immediate: false);
        }
    }
}
