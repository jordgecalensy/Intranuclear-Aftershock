namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Temporary immobilization forced state (Stasis / StunEffect via IDisableableAgent).
    /// Pauses NemesisAnimator & locomotion, then resumes PreviousState when duration expires or stasis clears.
    /// </summary>
    public sealed class NemesisDisabledState : BehaviorForcedState
    {
        private readonly NemesisStateContext _ctx;
        private float _elapsed;
        private bool _manualReleaseRequested;

        public NemesisDisabledState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public void ReleaseManualDisable()
        {
            _manualReleaseRequested = true;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _manualReleaseRequested = false;

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();
            _ctx.HeadLook?.ClearLookAndLean();
            _ctx.Animator?.SetPaused(true);
        }

        public override void Update()
        {
            _elapsed += _ctx.DeltaTime;
        }

        public override Transition DecideTransition()
        {
            if (PreviousState == null)
                return null;

            bool timedDone = StateDuration.HasValue && _elapsed >= StateDuration.Value;
            if (timedDone || _manualReleaseRequested)
                return new Transition(this, PreviousState, () => true);

            return null;
        }

        public override void Exit()
        {
            _ctx.Animator?.SetPaused(false);
            base.Exit();
        }
    }
}
