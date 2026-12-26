using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Stealth withdrawal once the player spots Nemesis's optical silhouette.
    /// - Stays cloaked (~0.84 -> 1.0) while watching the player's gaze.
    /// - If the player looks away -> finishes Nemesis_Stealth_Enter and vanishes completely (no provocation).
    /// - If the player holds gaze >= GazeSecondsBeforeFlashCharge (~1.1s) -> Nemesis realizes she is spotted:
    ///   drops cloak and rapidly flashes (1st/2nd time) or immediately transforms into Hunt (3rd time).
    /// </summary>
    public sealed class NemesisEvadeStealthState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private float _elapsed;
        private float _clipElapsed;
        private bool _stealthAnimStarted;
        private bool _cloakFadeStarted;
        private bool _stealthAnimFinished;

        public bool ReadyToVanish { get; private set; }
        public bool ShouldTriggerFlash { get; private set; }

        public NemesisEvadeStealthState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _clipElapsed = 0f;
            _stealthAnimStarted = false;
            _cloakFadeStarted = false;
            _stealthAnimFinished = false;
            ReadyToVanish = false;
            ShouldTriggerFlash = false;

            _ctx.Movement?.Stop();
            _ctx.Animator?.PlayIdleRecon();

            // Stay cloaked in optical camo while preparing to slip away (unless EMP suppressed)
            if (_ctx.Cloak != null && !_ctx.Cloak.IsCloakSuppressedByEmp)
                _ctx.Cloak.FadeCloakTo(_ctx.Config.StalkCloakAmount, 0.25f);

            Transform eyeTarget = _ctx.Gaze != null && _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform
                : _ctx.Gaze?.PlayerTransform;
            _ctx.HeadLook?.SetLookTarget(eyeTarget, 1f);

            if (_ctx.Animator != null)
            {
                _ctx.Animator.StealthCloakStarted += OnStealthCloakStarted;
                _ctx.Animator.StealthEnterFinished += OnStealthEnterFinished;
            }
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            bool empSuppressed = _ctx.Cloak != null && _ctx.Cloak.IsCloakSuppressedByEmp;

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                _ctx.Movement?.LookAt(player.position);

            bool closeThreat = _ctx.Gaze != null && _ctx.Gaze.IsPlayerInCloseProximity;
            if (!empSuppressed &&
                _ctx.Gaze != null &&
                (closeThreat || _ctx.Gaze.SustainedGazeSeconds >= _ctx.Config.GazeSecondsBeforeFlashCharge))
            {
                ShouldTriggerFlash = true;
                return;
            }

            if (empSuppressed)
            {
                _cloakFadeStarted = false;
                return;
            }

            _elapsed += dt;

            float totalDuration = Mathf.Max(NemesisAnimator.StealthEnterDuration, _ctx.Config.EvadeStealthDuration);
            float clipStartTime = Mathf.Max(0f, totalDuration - NemesisAnimator.StealthEnterDuration);

            if (!_stealthAnimStarted && _elapsed >= clipStartTime)
            {
                _stealthAnimStarted = true;
                _clipElapsed = 0f;
                _ctx.Animator?.PlayStealthEnter();
            }

            if (_stealthAnimStarted)
            {
                _clipElapsed += dt;

                // Fallback for f54 (1.80s @ 30fps) if running headless without Animator playback
                if (!_cloakFadeStarted && _clipElapsed >= 54f / 30f)
                    StartCloakFade();

                if (!_stealthAnimFinished && _clipElapsed >= NemesisAnimator.StealthEnterDuration + 0.05f)
                    _stealthAnimFinished = true;
            }

            if (_elapsed >= totalDuration && _stealthAnimFinished)
                ReadyToVanish = true;
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
            {
                _ctx.Animator.StealthCloakStarted -= OnStealthCloakStarted;
                _ctx.Animator.StealthEnterFinished -= OnStealthEnterFinished;
            }
            base.Exit();
        }

        private void OnStealthCloakStarted() => StartCloakFade();

        private void StartCloakFade()
        {
            if (_cloakFadeStarted)
                return;

            _cloakFadeStarted = true;
            _ctx.Cloak?.FadeCloakTo(1f, 0.65f);
        }

        private void OnStealthEnterFinished() => _stealthAnimFinished = true;
    }
}
