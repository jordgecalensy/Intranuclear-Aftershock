namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Permanent counterplay terminal state triggered by an external flashbang detonation
    /// (e.g. Borzoi flashbang or player flashbang via IFlashbangTarget).
    /// Plays Nemesis_Stun_FlashBurnout (blades stow at f18, collapse) and retires Nemesis for the rest of the run.
    /// </summary>
    public sealed class NemesisFlashBurnoutState : BehaviorForcedState
    {
        private readonly NemesisStateContext _ctx;
        private float _elapsed;
        private float _postElapsed;
        private bool _animFinished;
        private bool _finalized;

        public override bool IsTerminal => true;
        public bool IsFinalized => _finalized;

        public NemesisFlashBurnoutState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _postElapsed = 0f;
            _animFinished = false;
            _finalized = false;

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();
            _ctx.HeadLook?.ClearLookAndLean();
            _ctx.Cloak?.ResetVisuals();

            if (_ctx.Animator != null)
            {
                _ctx.Animator.BurnoutFinished += OnBurnoutFinished;
                _ctx.Animator.PlayStunFlashBurnout();
            }
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            if (!_animFinished)
            {
                _elapsed += dt;
                if (_elapsed >= NemesisAnimator.StunFlashBurnoutDuration + 0.05f)
                    _animFinished = true;
                return;
            }

            _postElapsed += dt;
            if (!_finalized && _postElapsed >= _ctx.Config.BurnoutDespawnDelay)
            {
                _finalized = true;
                _ctx.Agent.CompletePermanentBurnout();
            }
        }

        public override void Exit()
        {
            if (_ctx.Animator != null)
                _ctx.Animator.BurnoutFinished -= OnBurnoutFinished;
            base.Exit();
        }

        private void OnBurnoutFinished() => _animFinished = true;
    }
}
