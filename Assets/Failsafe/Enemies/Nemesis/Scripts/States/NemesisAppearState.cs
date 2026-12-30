using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Recon entry state: Nemesis materializes from full invisibility (1.0) into Predator-style
    /// translucent optical stealth (Config.StalkCloakAmount ~0.84) while aiming her camera-head at the player.
    /// </summary>
    public sealed class NemesisAppearState : BehaviorState
    {
        private const float AppearAnimSpeed = 1.5f;

        private readonly NemesisStateContext _ctx;
        private float _elapsed;

        public bool IsFinished { get; private set; }

        public NemesisAppearState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            IsFinished = false;

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();

            if (_ctx.Cloak != null)
            {
                if (!_ctx.Cloak.IsCloakSuppressedByEmp)
                    _ctx.Cloak.SetCloakImmediate(1f);
                // Stay in translucent optical cloak during Recon — never fully decloak until provoked!
                _ctx.Cloak.FadeCloakTo(_ctx.Config.StalkCloakAmount, 0.55f);
            }

            Transform eyeTarget = _ctx.Gaze != null && _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform
                : _ctx.Gaze?.PlayerTransform;
            _ctx.HeadLook?.SetLookTarget(eyeTarget, 1f);
            _ctx.HeadLook?.SetPeekLean(0f);

            if (_ctx.Animator != null)
            {
                _ctx.Animator.StealthExitFinished += OnStealthExitFinished;
                _ctx.Animator.PlayStealthExit(AppearAnimSpeed);
            }
        }

        public override void Update()
        {
            _elapsed += _ctx.DeltaTime;

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                _ctx.Movement?.LookAt(player.position);

            float expectedDuration = (NemesisAnimator.StealthExitDuration / AppearAnimSpeed) + 0.05f;
            if (!IsFinished && _elapsed >= expectedDuration)
                IsFinished = true;
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
                _ctx.Animator.StealthExitFinished -= OnStealthExitFinished;
            base.Exit();
        }

        private void OnStealthExitFinished() => IsFinished = true;
    }
}
