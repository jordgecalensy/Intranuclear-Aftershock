using Failsafe.Enemies.Modular;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Always-cloaked Cover-Peek Stalker state:
    /// - Actively searches nearby pillars, walls, and corners via NemesisCoverPeekSolver.
    /// - Keeps her body partially concealed behind cover while leaning her camera-head around the corner
    ///   with a verified unobstructed line of sight to the player (never staring into a wall).
    /// - Stays in translucent Predator stealth (~0.84) while peeking and deepens to near-invisible (~0.97)
    ///   when rapidly relocating off-screen to the next corner.
    /// </summary>
    public sealed class NemesisStalkState : BehaviorState
    {
        public enum StalkSubMode
        {
            Relocating,
            Peeking
        }

        private readonly NemesisStateContext _ctx;
        private float _visitDuration;
        private float _elapsed;
        private float _intelElapsed;
        private float _nextIntelPingAt;
        private float _repathCooldown;
        private float _coverRetry;
        private UnityEngine.AI.NavMeshPath _coverPath;
        private float _peekTimer;
        private float _sightCheckTimer;
        private float _relocateStuckTimer;

        private CoverPeekSpot _currentSpot;
        private Vector3? _previousSpotPos;
        private StalkSubMode _subMode;

        public bool IsVisitExpired { get; private set; }
        public int IntelPingsEmitted { get; private set; }
        public int LastIntelRecipientsCount { get; private set; }
        public StalkSubMode SubMode => _subMode;
        public bool IsPeekingFromCover => _subMode == StalkSubMode.Peeking && _currentSpot.IsValid && _currentSpot.IsBehindCover;
        public bool HasClearHeadSight { get; private set; }
        public float ActivePeekLeanSide => _subMode == StalkSubMode.Peeking ? _currentSpot.PeekLeanSide : 0f;
        public Vector3? TargetCoverPosition => _currentSpot.IsValid ? _currentSpot.StandPosition : (Vector3?)null;

        public NemesisStalkState(NemesisStateContext ctx)
        {
            _ctx = ctx;
        }

        public override void Enter()
        {
            base.Enter();
            float min = Mathf.Max(1f, _ctx.Config.StalkDurationMin);
            float max = Mathf.Max(min, _ctx.Config.StalkDurationMax);
            _visitDuration = Random.Range(min, max);
            _elapsed = 0f;
            _intelElapsed = 0f;
            _nextIntelPingAt = _ctx.Config.IntelScanDelaySeconds;
            _repathCooldown = 0f;
            _peekTimer = 0f;
            _sightCheckTimer = 0f;
            _relocateStuckTimer = 0f;
            _previousSpotPos = null;
            _currentSpot = default;
            _subMode = StalkSubMode.Relocating;
            IsVisitExpired = false;
            IntelPingsEmitted = 0;
            LastIntelRecipientsCount = 0;
            HasClearHeadSight = true;

            _ctx.Gaze?.ResetGaze();
            _ctx.Cloak?.FadeCloakTo(_ctx.Config.StalkCloakAmount, 0.35f);
            _ctx.Animator?.PlayIdleRecon();

            AcquireNextCoverSpot();
        }

        public override void Update()
        {
            float dt = _ctx.DeltaTime;
            _elapsed += dt;
            if (_elapsed >= _visitDuration)
            {
                IsVisitExpired = true;
                _ctx.Movement?.Stop();
                return;
            }

            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player == null)
            {
                _ctx.Movement?.Stop();
                _ctx.Animator?.PlayIdleRecon();
                return;
            }

            Transform eyeTarget = _ctx.Gaze.PlayerCamera != null ? _ctx.Gaze.PlayerCamera.transform : player;
            Vector3 playerEyePos = _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform.position
                : player.position + Vector3.up * 1.65f;

            _ctx.HeadLook?.SetLookTarget(eyeTarget, 1f);
            TickOptionalIntelBeacon(player.position, dt);

            float distToPlayer = HorizontalDistance(_ctx.Transform.position, player.position);
            bool noticed = _ctx.Gaze.IsPlayerNoticing || _ctx.Gaze.IsPlayerStaring;

            if (_subMode == StalkSubMode.Relocating)
            {
                TickRelocating(player, playerEyePos, distToPlayer, noticed, dt);
            }
            else
            {
                TickPeeking(player, playerEyePos, distToPlayer, noticed, dt);
            }
        }

        public override void Exit()
        {
            _ctx.Movement?.Stop();
            _ctx.HeadLook?.SetPeekLean(0f);
            base.Exit();
        }

        private void TickRelocating(Transform player, Vector3 playerEyePos, float distToPlayer, bool noticed, float dt)
        {
            _ctx.HeadLook?.SetPeekLean(0f);

            _coverRetry -= dt;
            if (!_currentSpot.IsValid && _coverRetry <= 0f)
                AcquireNextCoverSpot();

            if (!_currentSpot.IsValid)
            {
                // Keep safe distance on Nemesis's current side of the player — never run across the player.
                Vector3 away = _ctx.Transform.position - player.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.05f)
                {
                    away = -player.forward;
                    away.y = 0f;
                }
                away = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.back;
                float safeDist = Mathf.Max(_ctx.Config.PreferredStalkDistance, _ctx.Config.CoverMinPlayerDistance + 1.5f);
                Vector3 fallbackPos = player.position + away * safeDist;
                MoveTowardTarget(fallbackPos, noticed, distToPlayer, dt);
                return;
            }

            float distToSpot = Vector3.Distance(_ctx.Transform.position, _currentSpot.StandPosition);
            _relocateStuckTimer += dt;

            // Tight arrival tolerance (0.30m) so Nemesis never stops short while her head is still behind the wall!
            bool reachedExactSpot = distToSpot <= 0.30f || (_ctx.Movement != null && _ctx.Movement.IsPointReached(0.28f));
            if (reachedExactSpot)
            {
                EnterPeekingMode(playerEyePos, player);
                return;
            }

            // Re-evaluate cover if player closed in on chosen cover, crossed into our transit path, or relocation took too long
            float spotToPlayer = HorizontalDistance(_currentSpot.StandPosition, player.position);
            bool playerInterceptedPath = distToPlayer < _ctx.Config.CoverMinPlayerDistance * 0.9f &&
                Vector3.Dot((_currentSpot.StandPosition - _ctx.Transform.position).normalized, (player.position - _ctx.Transform.position).normalized) > 0.25f;

            if (spotToPlayer > _ctx.Config.CoverMaxPlayerDistance + 3f ||
                spotToPlayer < _ctx.Config.CoverMinPlayerDistance * 0.95f ||
                playerInterceptedPath ||
                _relocateStuckTimer >= 5.5f)
            {
                AcquireNextCoverSpot();
                _relocateStuckTimer = 0f;
                return;
            }

            MoveTowardTarget(_currentSpot.StandPosition, noticed, distToPlayer, dt);
        }

        private void MoveTowardTarget(Vector3 destination, bool noticed, float distToPlayer, float dt)
        {
            // Deepen stealth only for longer off-screen relocations (> 2.5m); short corner step-outs stay in subtle Predator silhouette.
            bool offscreenSprint = !noticed && Vector3.Distance(_ctx.Transform.position, destination) > 2.5f;
            bool retreatingFromClosePlayer = distToPlayer < _ctx.Config.CoverMinPlayerDistance;
            float desiredCloak = offscreenSprint ? _ctx.Config.OffscreenRelocateCloakAmount : _ctx.Config.StalkCloakAmount;
            _ctx.Cloak?.FadeCloakTo(desiredCloak, 0.3f);

            float moveSpeed = offscreenSprint
                ? _ctx.Config.OffscreenCatchUpSpeed
                : (retreatingFromClosePlayer
                    ? Mathf.Max(_ctx.Config.StalkCloseSpeed, _ctx.Config.OffscreenCatchUpSpeed * 0.9f)
                    : _ctx.Config.StalkCloseSpeed);
            _repathCooldown -= dt;
            if (_repathCooldown <= 0f)
            {
                _ctx.Movement?.MoveTo(destination, moveSpeed);
                _repathCooldown = 0.2f;
            }

            float animSpeed = _ctx.Movement != null && _ctx.Movement.CurrentSpeed > 0.1f
                ? _ctx.Movement.CurrentSpeed
                : moveSpeed;
            _ctx.Animator?.PlayWalkStalk(animSpeed, _ctx.Config.WalkStalkBaseSpeed);
        }

        private void EnterPeekingMode(Vector3 playerEyePos, Transform player)
        {
            _subMode = StalkSubMode.Peeking;
            _peekTimer = 0f;
            _sightCheckTimer = 0f;
            _ctx.Movement?.Stop();
            _ctx.Animator?.PlayIdleRecon();
            _ctx.Cloak?.FadeCloakTo(_ctx.Config.StalkCloakAmount, 0.35f);
            _ctx.HeadLook?.SetPeekLean(_currentSpot.PeekLeanSide);

            HasClearHeadSight = EvaluateActualHeadSight(playerEyePos, player);
            if (!HasClearHeadSight && TryStepOutToClearHead(player, playerEyePos))
            {
                _subMode = StalkSubMode.Relocating;
                _relocateStuckTimer = 0f;
            }
        }

        private void TickPeeking(Transform player, Vector3 playerEyePos, float distToPlayer, bool noticed, float dt)
        {
            _peekTimer += dt;
            _sightCheckTimer += dt;

            _ctx.Movement?.Stop();
            _ctx.Movement?.LookAt(player.position);
            _ctx.Animator?.PlayIdleRecon();
            _ctx.Cloak?.FadeCloakTo(_ctx.Config.StalkCloakAmount, 0.35f);
            _ctx.HeadLook?.SetPeekLean(_currentSpot.PeekLeanSide);

            if (_sightCheckTimer >= 0.25f)
            {
                _sightCheckTimer = 0f;
                HasClearHeadSight = EvaluateActualHeadSight(playerEyePos, player);

                // Never stand behind a wall with the camera-head occluded!
                // First try stepping 0.55m out from the corner so the head clears; otherwise pick a fresh corner.
                if (!HasClearHeadSight)
                {
                    if (!TryStepOutToClearHead(player, playerEyePos))
                    {
                        _previousSpotPos = _currentSpot.IsValid ? _currentSpot.StandPosition : _ctx.Transform.position;
                        AcquireNextCoverSpot();
                    }

                    _subMode = StalkSubMode.Relocating;
                    _relocateStuckTimer = 0f;
                    return;
                }

                // Always maintain CoverMinPlayerDistance (8m+): relocate immediately if breached!
                bool tooClose = distToPlayer < _ctx.Config.CoverMinPlayerDistance;
                bool tooFar = distToPlayer > _ctx.Config.CoverMaxPlayerDistance;
                bool timeToReposition = !noticed && _peekTimer >= _ctx.Config.CoverRelocateInterval;

                if (tooClose || tooFar || timeToReposition)
                {
                    _previousSpotPos = _currentSpot.IsValid ? _currentSpot.StandPosition : _ctx.Transform.position;
                    AcquireNextCoverSpot();
                    _subMode = StalkSubMode.Relocating;
                    _relocateStuckTimer = 0f;
                }
            }
        }

        private bool EvaluateActualHeadSight(Vector3 playerEyePos, Transform player)
        {
            Vector3 actualHeadPos = _ctx.HeadLook != null
                ? _ctx.HeadLook.HeadWorldPosition
                : _ctx.Transform.position + Vector3.up * _ctx.Config.HeadEyeHeight;

            return NemesisCoverPeekSolver.HasClearWorldHeadSight(
                actualHeadPos,
                playerEyePos,
                _ctx.Config.ObstructionMask,
                _ctx.Transform,
                player);
        }

        private bool TryStepOutToClearHead(Transform player, Vector3 playerEyePos)
        {
            if (!_currentSpot.IsValid || Mathf.Abs(_currentSpot.PeekLeanSide) < 0.1f)
                return false;

            Vector3 toPlayer = player.position - _ctx.Transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f)
                return false;

            Vector3 lookDir = toPlayer.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, lookDir).normalized;
            Vector3 stepOutDir = right * Mathf.Sign(_currentSpot.PeekLeanSide);

            float[] offsets = { 0.45f, 0.85f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 candidate = _ctx.Transform.position + stepOutDir * offsets[i];
                if (_ctx.Agent.HasActiveNavMesh)
                {
                    if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out UnityEngine.AI.NavMeshHit hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas))
                        continue;
                    candidate = hit.position;
                    if (!NemesisCoverPeekSolver.HasCompletePath(_ctx.Transform.position, candidate, _coverPath))
                        continue;
                }

                if (HorizontalDistance(candidate, player.position) < _ctx.Config.CoverMinPlayerDistance)
                    continue;

                if (NemesisCoverPeekSolver.HasClearHeadSight(
                    candidate,
                    playerEyePos,
                    _ctx.Config.HeadEyeHeight,
                    _ctx.Config.ObstructionMask,
                    _ctx.Transform,
                    player,
                    _currentSpot.PeekLeanSide))
                {
                    _currentSpot = new CoverPeekSpot(true, true, candidate, lookDir, _currentSpot.PeekLeanSide, _currentSpot.Score);
                    return true;
                }
            }

            return false;
        }

        private void AcquireNextCoverSpot()
        {
            Transform player = _ctx.Gaze != null ? _ctx.Gaze.PlayerTransform : null;
            if (player == null)
            {
                _currentSpot = default;
                return;
            }

            Vector3 playerForward = _ctx.Gaze.PlayerCamera != null ? _ctx.Gaze.PlayerCamera.transform.forward : player.forward;
            Vector3 playerEyePos = _ctx.Gaze.PlayerCamera != null
                ? _ctx.Gaze.PlayerCamera.transform.position
                : player.position + Vector3.up * 1.65f;

            _coverRetry = 0.2f;
            bool useNavMesh = _ctx.Agent.HasActiveNavMesh;
            if (useNavMesh) _coverPath ??= new UnityEngine.AI.NavMeshPath();
            if (NemesisCoverPeekSolver.TryFindCoverPeekSpot(
                _ctx.Transform.position,
                player.position,
                playerForward,
                playerEyePos,
                _ctx.Config,
                _ctx.Transform,
                player,
                useNavMesh,
                _previousSpotPos,
                out CoverPeekSpot spot, useNavMesh ? _coverPath : null))
            {
                _currentSpot = spot;
            }
            else
            {
                _currentSpot = default;
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void TickOptionalIntelBeacon(Vector3 playerPos, float dt)
        {
            if (!_ctx.Config.EnableIntelBeacon)
                return;

            _intelElapsed += dt;
            if (_intelElapsed < _nextIntelPingAt)
                return;

            _nextIntelPingAt += Mathf.Max(1f, _ctx.Config.IntelPingIntervalSeconds);
            IntelPingsEmitted++;
            LastIntelRecipientsCount = EnemyIntelRelay.DispatchPlayerPosition(
                playerPos,
                _ctx.Config.IntelMaxRange,
                _ctx.Config.IntelMaxRecipients,
                _ctx.Config.IntelRequireNavMeshPath,
                source: _ctx.Agent);
        }
    }
}
