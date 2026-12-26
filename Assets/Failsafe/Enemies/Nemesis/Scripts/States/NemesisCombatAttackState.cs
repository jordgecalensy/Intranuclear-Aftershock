using System.Collections.Generic;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Hunt combat melee state with UpperBody / LowerBody animation split:
    /// - UpperBody masked layer plays Nemesis_Attack_Impale or Nemesis_Attack_SlashCombo (torso + 4 blade arms).
    /// - Base Layer keeps driving legs (Nemesis_Run_Chase / Nemesis_Idle_Combat) while Nemesis continues
    ///   pursuing the player at AttackMoveSpeedMultiplier * HuntChaseSpeed so the player cannot trivially walk out of swings.
    /// - Combines blade-mounted MeleeHitbox capsules with a line-of-sight-verified forward strike sweep sharing the exact
    ///   same per-window hit deduplication set, so both Impale thrusts and diagonal X-slashes (SlashCombo) reliably connect
    ///   at comfortable non-clipping distance without ever double-hitting or hitting through walls.
    /// </summary>
    public sealed class NemesisCombatAttackState : BehaviorState
    {
        private const float ImpaleArcHalfAngleDeg = 42f;
        private const float SlashArcHalfAngleDeg = 70f;
        private const float MaxStrikeVerticalDelta = 2.2f;

        private readonly NemesisStateContext _ctx;
        private readonly HashSet<object> _windowHitTargets = new HashSet<object>();
        private bool _isSlashCombo;
        private float _elapsed;
        private float _cooldownElapsed;
        private float _repathCooldown;
        private float _attackSpeed;
        private bool _attackFinished;
        private bool _isHitWindowOpen;
        private EffectApplicationServiceResolver _effectResolver;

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
            _isHitWindowOpen = false;
            IsPursuingDuringAttack = false;
            _attackSpeed = Mathf.Max(0.5f, _ctx.Config.AttackAnimSpeed);

            if (_effectResolver == null && _ctx.Agent != null)
                _effectResolver = new EffectApplicationServiceResolver(_ctx.Agent.gameObject, null);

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

            if (_isHitWindowOpen && player != null)
                TryApplyForwardStrikeHit(player);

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

            _isHitWindowOpen = false;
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
            float baseStop = Mathf.Max(0.8f, _ctx.Config.AttackStopDistance);
            float stopDist = _isSlashCombo ? baseStop : baseStop + 0.25f;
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
            _isHitWindowOpen = true;
            float damage = _isSlashCombo ? _ctx.Config.SlashComboHitDamage : _ctx.Config.ImpaleDamage;
            EffectBundle effects = _isSlashCombo ? _ctx.Config.SlashHitEffects : _ctx.Config.ImpaleHitEffects;

            // Shared per-window hit set prevents multiple blade capsules + forward strike sweep from double-hitting
            // in a single swing, while clearing on each window open lets SlashCombo's 2nd swipe land cleanly.
            _windowHitTargets.Clear();

            for (int i = 0; i < _ctx.Hitboxes.Length; i++)
            {
                MeleeHitbox hitbox = _ctx.Hitboxes[i];
                if (hitbox == null)
                    continue;

                hitbox.BeginSwingWithDamage(damage, effects, _windowHitTargets);
                hitbox.OpenWindow();
            }

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                TryApplyForwardStrikeHit(player);
        }

        private void OnMeleeHitWindowClosed()
        {
            _isHitWindowOpen = false;
            for (int i = 0; i < _ctx.Hitboxes.Length; i++)
                _ctx.Hitboxes[i]?.CloseWindow();
        }

        private void OnMeleeAttackFinished() => CompleteAttackAnimation();

        private void CompleteAttackAnimation()
        {
            if (_attackFinished)
                return;

            _attackFinished = true;
            _isHitWindowOpen = false;
            _ctx.EndAllMeleeSwings();
            _ctx.Animator?.StopUpperBodyAction(immediate: false);
        }

        private void TryApplyForwardStrikeHit(Transform player)
        {
            if (player == null || _ctx.Agent.IsBurnedOut)
                return;

            Vector3 toPlayer = player.position - _ctx.Transform.position;
            if (Mathf.Abs(toPlayer.y) > MaxStrikeVerticalDelta)
                return;

            Vector3 flatToPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float dist = flatToPlayer.magnitude;
            float maxReach = _isSlashCombo ? _ctx.Config.SlashHitReach : _ctx.Config.ImpaleHitReach;
            if (dist > maxReach)
                return;

            if (dist > 0.05f)
            {
                float halfArc = _isSlashCombo ? SlashArcHalfAngleDeg : ImpaleArcHalfAngleDeg;
                float angle = Vector3.Angle(_ctx.Transform.forward, flatToPlayer / dist);
                if (angle > halfArc)
                    return;
            }

            Vector3 fromChest = _ctx.Transform.position + Vector3.up * 1.35f;
            Vector3 toChest = player.position + Vector3.up * 1.15f;
            if (!HasClearStrikeLine(fromChest, toChest, player))
                return;

            Collider hitCollider = ResolvePlayerDamageCollider(player, out DamageTarget target);
            if (hitCollider == null || !target.IsValid)
                return;

            if (!_windowHitTargets.Add(target.Identity))
                return;

            float damageAmount = _isSlashCombo ? _ctx.Config.SlashComboHitDamage : _ctx.Config.ImpaleDamage;
            EffectBundle effects = _isSlashCombo ? _ctx.Config.SlashHitEffects : _ctx.Config.ImpaleHitEffects;
            Vector3 direction = _ctx.Transform.forward;
            Vector3 hitPoint = hitCollider.ClosestPoint(fromChest);

            var damage = new DamageInfo(
                damageAmount,
                DamageType.Physical,
                DamageApplicationKind.Contact,
                _ctx.Agent.gameObject,
                hitPoint,
                direction);
            DamageResistanceUtility.ApplyDamage(target, damage);

            if (effects != null && _effectResolver != null)
            {
                _effectResolver.TryResolve(Time.unscaledTime, false);
                if (_effectResolver.Service != null)
                {
                    var context = new EffectContext(_ctx.Agent.gameObject, hitCollider, hitPoint, -direction, direction);
                    _effectResolver.Service.Apply(effects, context);
                }
            }
        }

        private bool HasClearStrikeLine(Vector3 from, Vector3 to, Transform playerRoot)
        {
            int mask = _ctx.Config.ObstructionMask.value;
            if (mask == 0)
                return true;

            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.02f)
                return true;

            RaycastHit[] hits = Physics.RaycastAll(from, delta / dist, dist, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                if (hitTransform == null)
                    continue;
                if (hitTransform.IsChildOf(_ctx.Transform) || hitTransform.IsChildOf(playerRoot))
                    continue;

                return false;
            }

            return true;
        }

        private static Collider ResolvePlayerDamageCollider(Transform playerRoot, out DamageTarget resolvedTarget)
        {
            resolvedTarget = default;
            if (playerRoot == null)
                return null;

            Collider[] colliders = playerRoot.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || col.isTrigger || !col.enabled)
                    continue;

                if (DamageTargetResolver.TryResolve(col, out DamageTarget target) && target.IsValid)
                {
                    resolvedTarget = target;
                    return col;
                }
            }

            return null;
        }
    }
}
