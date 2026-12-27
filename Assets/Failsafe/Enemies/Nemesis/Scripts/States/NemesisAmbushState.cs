using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Hunt/Ambush entry state: Nemesis materializes in front of the player, decloaking in parallel
    /// with Nemesis_Transform_ToCombat (blades deploy, chassis unfolds).
    /// </summary>
    public sealed class NemesisAmbushState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private float _elapsed;

        public bool IsFinished { get; private set; }

        public NemesisAmbushState(NemesisStateContext ctx)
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
            _ctx.HeadLook?.SetPeekLean(0f);

            Transform eyeTarget = _ctx.Gaze != null && _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform
                : _ctx.Gaze?.PlayerTransform;
            _ctx.HeadLook?.SetLookTarget(eyeTarget, 0.85f);

            if (_ctx.Cloak != null)
            {
                // If entering from Recon cloak (~0.84) or fresh spawn (1.0), rapidly decloak to full solid armor
                if (_ctx.Cloak.CloakAmount < 0.05f && !_ctx.Cloak.IsCloakSuppressedByEmp)
                    _ctx.Cloak.SetCloakImmediate(1f);
                _ctx.Cloak.FadeCloakTo(0f, _ctx.Config.AmbushUncloakDuration);
            }

            if (_ctx.Animator != null)
            {
                _ctx.Animator.TransformFinished += OnTransformFinished;
                _ctx.Animator.PlayTransformToCombat(_ctx.Config.AmbushTransformSpeed);
            }
        }

        public override void Update()
        {
            _elapsed += _ctx.DeltaTime;

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player != null)
                _ctx.Movement?.LookAt(player.position);

            float speed = Mathf.Max(0.1f, _ctx.Config.AmbushTransformSpeed);
            float expectedDuration = (NemesisAnimator.TransformToCombatDuration / speed) + 0.05f;
            if (!IsFinished && _elapsed >= expectedDuration)
                IsFinished = true;
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
                _ctx.Animator.TransformFinished -= OnTransformFinished;
            base.Exit();
        }

        private void OnTransformFinished() => IsFinished = true;
    }
}
