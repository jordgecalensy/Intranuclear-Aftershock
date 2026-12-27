using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Lethal hunt chase (~30s total hunt window managed by NemesisAgent).
    /// Moves at HuntChaseSpeed (default 5.2 m/s) scaled dynamically on Nemesis_Run_Chase (3.16 m/s base).
    /// </summary>
    public sealed class NemesisChaseState : BehaviorState
    {
        private readonly NemesisStateContext _ctx;
        private float _repathCooldown;

        public NemesisChaseState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            _repathCooldown = 0f;
            _ctx.Cloak?.FadeCloakTo(0f, 0.2f);
            _ctx.Animator?.PlayRunChase(_ctx.Config.HuntChaseSpeed, _ctx.Config.RunChaseBaseSpeed);
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            _ctx.Agent.TickHuntTimer(dt);
            if (_ctx.Agent.IsHuntExpired)
            {
                _ctx.Movement?.Stop();
                return;
            }

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player == null)
            {
                _ctx.Movement?.Stop();
                _ctx.Animator?.PlayIdleCombat();
                return;
            }

            float dist = _ctx.Agent.GetHorizontalDistanceToPlayer();
            float stopDist = Mathf.Max(0.8f, _ctx.Config.AttackStopDistance);
            if (dist <= stopDist && _ctx.Agent.IsPlayerWithinAttackRange())
            {
                _ctx.Movement?.Stop();
                _ctx.Movement?.LookAt(player.position);
                _ctx.Animator?.PlayIdleCombat();
                return;
            }

            _repathCooldown -= dt;
            if (_repathCooldown <= 0f)
            {
                _ctx.Movement?.MoveTo(player.position, _ctx.Config.HuntChaseSpeed);
                _repathCooldown = 0.12f;
            }

            float animSpeed = _ctx.Movement != null && _ctx.Movement.CurrentSpeed > 0.25f
                ? _ctx.Movement.CurrentSpeed
                : _ctx.Config.HuntChaseSpeed;
            _ctx.Animator?.PlayRunChase(animSpeed, _ctx.Config.RunChaseBaseSpeed);
        }

        public override void Exit()
        {
            // Keep running momentum alive when transitioning seamlessly into NemesisCombatAttackState
            // (Vanish, Disabled, and FlashBurnout each call Movement.Stop() on Enter).
            base.Exit();
        }
    }
}
