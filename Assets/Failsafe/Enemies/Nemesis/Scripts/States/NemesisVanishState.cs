namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Finalizes a Recon or Hunt visit: fades optical camo to full invisibility and returns
    /// control to NemesisDirector (keeping Nemesis pooled for the next encounter).
    /// </summary>
    public sealed class NemesisVanishState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private float _elapsed;
        private bool _notified;

        public NemesisVanishState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _elapsed = 0f;
            _notified = false;

            _ctx.Movement?.Stop();
            _ctx.EndAllMeleeSwings();
            _ctx.Cloak?.SetFlashLightCharge(0f);
            _ctx.Cloak?.FadeCloakTo(1f, 0.35f);
        }

        public override void Update()
        {
            _elapsed += _ctx.DeltaTime;
            bool fullyCloaked = _ctx.Cloak != null && _ctx.Cloak.IsFullyCloaked;
            if (!_notified && (fullyCloaked || _elapsed >= 0.45f))
            {
                _notified = true;
                _ctx.Agent.CompleteCurrentVisit();
            }
        }
    }
}
