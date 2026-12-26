using Failsafe.Scripts.EffectSystem;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Provoked recon flash escape:
    /// Nemesis realizes the player is staring straight at her -> abruptly DROPS optical stealth (cloak -> 0 in 0.12s!),
    /// plays accelerated Flash_Charge (default 2.1x ≈ 1.15s) + Flash_Fire (1.4x, detonation at f08 ≈ 0.17s),
    /// blinds the player with ScreenFlashEffect, increments ProvocationCount, and vanishes back into 1.0 cloak.
    /// </summary>
    public sealed class NemesisFlashEscapeState : BehaviorState
    {
        public enum Phase
        {
            Charging,
            Firing,
            Completed
        }

        private readonly NemesisStateContext _ctx;
        private Phase _phase;
        private float _phaseElapsed;
        private bool _detonated;
        private float _chargeSpeed;
        private float _fireSpeed;

        public Phase CurrentPhase => _phase;
        public bool IsAborted { get; private set; }
        public bool IsCompleted => _phase == Phase.Completed;
        public bool HasDetonated => _detonated;

        public NemesisFlashEscapeState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _phase = Phase.Charging;
            _phaseElapsed = 0f;
            _detonated = false;
            IsAborted = false;
            _chargeSpeed = Mathf.Max(0.5f, _ctx.Config.FlashChargeAnimSpeed);
            _fireSpeed = Mathf.Max(0.5f, _ctx.Config.FlashFireAnimSpeed);

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();
            _ctx.HeadLook?.SetPeekLean(0f);

            // Snap out of optical camo right before flashing so the player sees Nemesis materialize in full armor!
            _ctx.Cloak?.FadeCloakTo(0f, 0.12f);
            _ctx.Cloak?.SetFlashLightCharge(0.15f);

            if (_ctx.Animator != null)
            {
                _ctx.Animator.FlashChargeFinished += OnFlashChargeFinished;
                _ctx.Animator.FlashFireDetonated += OnFlashFireDetonated;
                _ctx.Animator.FlashFireFinished += OnFlashFireFinished;
                _ctx.Animator.PlayFlashCharge(_chargeSpeed);
            }
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            _phaseElapsed += dt;

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                _ctx.Movement?.LookAt(player.position);

            if (_phase == Phase.Charging)
            {
                if (_ctx.Cloak != null && _ctx.Cloak.IsCloakSuppressedByEmp)
                {
                    IsAborted = true;
                    return;
                }

                if (_ctx.Config.AbortFlashChargeOnLookAway &&
                    _ctx.Gaze != null &&
                    !_ctx.Gaze.IsPlayerInCloseProximity &&
                    !_ctx.Gaze.IsPlayerStaring &&
                    !_ctx.Gaze.IsPlayerNoticing)
                {
                    IsAborted = true;
                    return;
                }

                float scaledChargeDuration = NemesisAnimator.FlashChargeDuration / _chargeSpeed;
                float chargeNorm = Mathf.Clamp01(_phaseElapsed / Mathf.Max(0.1f, scaledChargeDuration));
                _ctx.Cloak?.SetFlashLightCharge(chargeNorm);

                if (_phaseElapsed >= scaledChargeDuration)
                    BeginFiringPhase();
            }
            else if (_phase == Phase.Firing)
            {
                // Fallback for f08 scaled by FlashFireAnimSpeed
                float scaledDetonateTime = (8f / 30f) / _fireSpeed;
                if (!_detonated && _phaseElapsed >= scaledDetonateTime)
                    DetonateFlash();

                float scaledFireDuration = (NemesisAnimator.FlashFireDuration / _fireSpeed) + 0.05f;
                if (_phaseElapsed >= scaledFireDuration)
                    FinishFiringPhase();
            }
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
            {
                _ctx.Animator.FlashChargeFinished -= OnFlashChargeFinished;
                _ctx.Animator.FlashFireDetonated -= OnFlashFireDetonated;
                _ctx.Animator.FlashFireFinished -= OnFlashFireFinished;
            }

            _ctx.Cloak?.SetFlashLightCharge(0f);
            base.Exit();
        }

        private void OnFlashChargeFinished()
        {
            if (_phase == Phase.Charging && !IsAborted)
                BeginFiringPhase();
        }

        private void BeginFiringPhase()
        {
            _phase = Phase.Firing;
            _phaseElapsed = 0f;
            _ctx.Animator?.PlayFlashFire(_fireSpeed);
        }

        private void OnFlashFireDetonated()
        {
            if (_phase == Phase.Firing)
                DetonateFlash();
        }

        private void DetonateFlash()
        {
            if (_detonated)
                return;

            _detonated = true;
            _ctx.Cloak?.PulseFlashPeak();

            Vector3 origin = _ctx.Agent.ChestEmitterPosition;
            FlashbangUtility.TryFlashPlayerCamera(
                origin,
                _ctx.Config.FlashBlindRadius,
                _ctx.Config.FlashBlindDuration,
                _ctx.Config.FlashRequireLineOfSight,
                _ctx.Config.ObstructionMask,
                _ctx.Transform,
                _ctx.Config.CloseProximityFlashDistance);

            _ctx.Agent.NotifyProvocationTriggered();
            _ctx.Cloak?.FadeCloakTo(1f, 0.3f);
        }

        private void OnFlashFireFinished()
        {
            if (_phase == Phase.Firing)
                FinishFiringPhase();
        }

        private void FinishFiringPhase()
        {
            if (!_detonated)
                DetonateFlash();

            _ctx.Cloak?.SetFlashLightCharge(0f);
            _phase = Phase.Completed;
        }
    }
}
