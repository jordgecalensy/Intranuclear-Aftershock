using Failsafe.Enemies.Modular;
using UnityEngine;
using UnityEngine.AI;

public sealed class BorzoiGrenadeAttackState : BehaviorState, IEnemyPauseAwareState, IEnemyLocomotionOverride
{
    private enum Phase { Ready, Throwing, Reloading }
    private enum MoveMode { Stationary, Backpedaling, Advancing }

    private const float AnimationTimeout = 7f;
    private const float AimRetryDelay = 0.25f;
    private const float SightGraceDuration = 0.65f;
    private const float OuterLeaveHysteresis = 2.5f;
    private const float CommittedThrowRangeGrace = 4.5f;
    private const float BackpedalReplanInterval = 0.3f;
    private const float AdvanceReplanInterval = 0.25f;
    private const float BackpedalRetryDelay = 0.45f;
    private const float BackpedalMinDistanceGain = 0.6f;
    private const float BackpedalProgressTimeout = 0.85f;
    private const float KiteStoppingDistance = 0.15f;

    private readonly BorzoiGrenadeLauncher _launcher;
    private readonly VisualSensor _vision;
    private readonly EnemyMovement _movement;
    private readonly EnemyAnimator _enemyAnimator;
    private readonly Animator _animator;
    private readonly NavMeshAgent _agent;
    private readonly EnemyMemory _memory;
    private readonly bool _enableKiteRetreat;
    private readonly float _meleeRange;
    private readonly float _advanceSpeed;

    private int _actionLayerIndex;
    private int _idleStateHash;
    private int _throwStateHash;
    private int _reloadStateHash;

    private Phase _phase;
    private MoveMode _moveMode;
    private float _nextThrowTime;
    private float _animationDeadline;
    private bool _released;
    private bool _animationFailed;
    private bool _throwBlocked;

    private bool _hasTargetPosition;
    private Vector3 _lastKnownTarget;
    private Vector3 _committedThrowTarget;
    private bool _hasCommittedThrowTarget;
    private float _sightDeadline;

    private bool _backpedalBlocked;
    private Vector3 _moveDestination;
    private Vector3 _movePathTarget;
    private Vector3 _progressPosition;
    private float _progressDeadline;
    private float _replanAt;
    private float _nextBackpedalAttempt;
    private float _previousStoppingDistance;

    public bool SuppressStandardLocomotion => _moveMode != MoveMode.Stationary;
    public bool IsRetreatingAnimation => _moveMode == MoveMode.Backpedaling;

    public event System.Action GrenadeThrown;

    public BorzoiGrenadeAttackState(
        BorzoiGrenadeLauncher launcher,
        VisualSensor vision,
        EnemyMovement movement,
        EnemyAnimator enemyAnimator,
        Animator animator,
        NavMeshAgent agent = null,
        EnemyMemory memory = null,
        bool enableKiteRetreat = false,
        float meleeRange = 1.8f,
        float advanceSpeed = 0f)
    {
        _launcher = launcher;
        _vision = vision;
        _movement = movement;
        _enemyAnimator = enemyAnimator;
        _animator = animator;
        _agent = agent;
        _memory = memory;
        _enableKiteRetreat = enableKiteRetreat && agent != null;
        _meleeRange = Mathf.Max(0f, meleeRange);
        _advanceSpeed = advanceSpeed > 0.1f ? advanceSpeed : Mathf.Max(0.1f, launcher != null ? launcher.RetreatSpeed : 3.5f);
        ResolveAnimatorHashes();
    }

    private float KiteMinEngageDistance => _meleeRange + 0.65f;
    private float MeleeExitDistance => _meleeRange + 0.35f;
    private float LeaveMaxRange => _launcher.MaxRange + (_agent != null ? OuterLeaveHysteresis : 0f);

    private float BackpedalStartDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            return Mathf.Max(KiteMinEngageDistance, _launcher.MinRange + span * 0.40f);
        }
    }

    private float BackpedalStopDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            float start = BackpedalStartDistance;
            float desired = _launcher.MinRange + span * 0.56f;
            return Mathf.Max(start + 0.4f, desired);
        }
    }

    private float AdvanceStartDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            float backStop = BackpedalStopDistance;
            float outer = _launcher.MaxRange - Mathf.Min(1.25f, span * 0.25f);
            return Mathf.Max(backStop + 0.5f, outer);
        }
    }

    private float AdvanceStopDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            float backStop = BackpedalStopDistance;
            float advStart = AdvanceStartDistance;
            float desired = _launcher.MaxRange - Mathf.Min(2.0f, span * 0.40f);
            return Mathf.Clamp(desired, backStop, Mathf.Max(backStop, advStart - 0.35f));
        }
    }

    public bool CanEnter()
    {
        if (_animationFailed || !_launcher.IsReady || _launcher.IsDepleted)
            return false;

        bool seesTarget = TryReadVisibleTarget(out Vector3 target);
        if (_launcher.NeedsReload)
        {
            // Yield to melee if player is already right in melee range before reload starts.
            if (seesTarget && HorizontalDistanceTo(target) <= KiteMinEngageDistance)
                return false;
            return true;
        }

        if (!seesTarget || (_throwBlocked && Time.time < _nextThrowTime))
            return false;

        bool inRange = _launcher.IsInRange(target);
        if (!inRange && (!_enableKiteRetreat || !_launcher.IsWithinMaxRange(target) ||
                         HorizontalDistanceTo(target) <= KiteMinEngageDistance))
            return false;

        // After a failed throw keep chasing until a safe trajectory is available.
        if (inRange && !_throwBlocked)
            return true;

        return TryPlanAttack(target);
    }

    private bool TryPlanAttack(Vector3 target)
    {
        bool canPlan = _enableKiteRetreat
            ? _launcher.CanPlanThrowWhileKiting(target)
            : _launcher.CanPlanThrow(target);
        _throwBlocked = !canPlan;
        if (_throwBlocked)
            _nextThrowTime = Mathf.Max(_nextThrowTime, Time.time + AimRetryDelay);
        return canPlan;
    }

    public bool CanLeave()
    {
        if (_phase != Phase.Ready)
            return false;

        if (_animationFailed || !_launcher.IsReady || _launcher.IsDepleted)
            return true;

        bool hasTarget = TryGetTrackedTarget(out Vector3 target);
        if (_launcher.NeedsReload)
            return false;

        if (_throwBlocked)
            return true;

        if (!hasTarget)
            return true;

        // Outer hysteresis prevents Chase <-> Grenade twitching when the player hovers at MaxRange.
        if (!_launcher.IsWithinMaxRange(target, _agent != null ? OuterLeaveHysteresis : 0f))
            return true;

        float distance = HorizontalDistanceTo(target);
        if (distance >= _launcher.MinRange)
            return false;

        // Target is closer than MinRange.
        if (!_enableKiteRetreat || distance <= MeleeExitDistance)
            return true;

        // Stay in attack state while actively kiting backwards or able to throw safely on the run.
        if (_launcher.CanPlanThrowWhileKiting(target))
            return false;

        return _backpedalBlocked || _moveMode != MoveMode.Backpedaling;
    }

    public override void Enter()
    {
        base.Enter();
        ResolveAnimatorHashes();
        _phase = Phase.Ready;
        _moveMode = MoveMode.Stationary;
        _throwBlocked = false;
        _backpedalBlocked = false;
        _hasTargetPosition = false;
        _hasCommittedThrowTarget = false;
        _sightDeadline = Time.time + SightGraceDuration;
        _previousStoppingDistance = _movement.StoppingDistance;

        _launcher.ReleaseRequested += Release;
        _launcher.ThrowFinished += CompleteThrow;
        _launcher.ReloadFinished += CompleteReload;

        if (TryReadVisibleTarget(out Vector3 target))
        {
            RecordVisibleTarget(target);
            _movement.LookAt(target);
            UpdateKiteMovement(target, hasFreshSight: true);
            if (_moveMode == MoveMode.Stationary)
                _movement.Stop();
        }
        else
        {
            _movement.Stop();
        }
    }

    public override void Update()
    {
        if (_animationFailed || !_launcher.IsReady)
        {
            _phase = Phase.Ready;
            StopMovement();
            return;
        }

        bool seesPlayer = TryReadVisibleTarget(out Vector3 visibleTarget);
        if (seesPlayer)
            RecordVisibleTarget(visibleTarget);

        bool hasTarget = TryGetTrackedTarget(out Vector3 target);
        if (hasTarget)
        {
            _movement.LookAt(target);
            UpdateKiteMovement(target, seesPlayer);
        }
        else
        {
            StopMovement();
        }

        if (_phase != Phase.Ready)
        {
            if (Time.time >= _animationDeadline)
            {
                Debug.LogError($"Borzoi {_phase} animation did not send its completion event.", _launcher);
                _animationFailed = true;
                _phase = Phase.Ready;
            }
            return;
        }

        if (_launcher.NeedsReload)
        {
            _phase = Phase.Reloading;
            _animationDeadline = Time.time + AnimationTimeout;
            _enemyAnimator.StartReloading();
            PlayUpperBodyState(_reloadStateHash);
            return;
        }

        bool canThrowRange = hasTarget &&
            (_launcher.IsInRange(target) ||
             (_enableKiteRetreat && _launcher.IsWithinMaxRange(target) && HorizontalDistanceTo(target) > MeleeExitDistance));

        if (!_launcher.IsDepleted && canThrowRange && Time.time >= _nextThrowTime)
        {
            if (!TryPlanAttack(target))
                return;

            _phase = Phase.Throwing;
            _released = false;
            _committedThrowTarget = target;
            _hasCommittedThrowTarget = true;
            _animationDeadline = Time.time + AnimationTimeout;
            _enemyAnimator.StartAttacking();
            PlayUpperBodyState(_throwStateHash);
        }
    }

    public override void Exit()
    {
        _launcher.ReleaseRequested -= Release;
        _launcher.ThrowFinished -= CompleteThrow;
        _launcher.ReloadFinished -= CompleteReload;
        _phase = Phase.Ready;
        _hasCommittedThrowTarget = false;
        StopMovement();
        _movement.StoppingDistance = _previousStoppingDistance;

        if (_animator != null && _animator.isActiveAndEnabled)
        {
            _enemyAnimator.StopAttacking();
            if (_animator.runtimeAnimatorController != null)
                _animator.Play(_idleStateHash, _actionLayerIndex, 0f);
        }

        base.Exit();
    }

    private void ResolveAnimatorHashes()
    {
        _actionLayerIndex = 0;
        string layerName = "Base Layer";
        if (_animator != null && _animator.runtimeAnimatorController != null && _animator.layerCount > 0)
        {
            int meleeIdx = _animator.GetLayerIndex("Melee");
            if (meleeIdx > 0 && meleeIdx < _animator.layerCount)
            {
                _actionLayerIndex = meleeIdx;
                layerName = _animator.GetLayerName(meleeIdx);
            }
            else
            {
                layerName = _animator.GetLayerName(0);
            }
        }

        _idleStateHash = Animator.StringToHash(layerName + (_actionLayerIndex > 0 ? ".CombatIdle" : ".Idle"));
        _throwStateHash = Animator.StringToHash(layerName + ".Throw");
        _reloadStateHash = Animator.StringToHash(layerName + ".Reload");
    }

    private void PlayUpperBodyState(int stateHash)
    {
        if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
            return;

        _animator.Play(stateHash, _actionLayerIndex, 0f);
        if (_actionLayerIndex > 0 && _animator.GetLayerWeight(_actionLayerIndex) < 0.05f)
            _animator.SetLayerWeight(_actionLayerIndex, 0.05f);
    }

    private bool CanMoveAgent =>
        _agent != null &&
        _agent.isActiveAndEnabled &&
        _agent.isOnNavMesh &&
        !_agent.isOnOffMeshLink &&
        !_movement.IsBusy;

    private void UpdateKiteMovement(Vector3 target, bool hasFreshSight)
    {
        if (!CanMoveAgent)
        {
            StopMovement();
            _backpedalBlocked = true;
            return;
        }

        float distance = HorizontalDistanceTo(target);
        if (!hasFreshSight && _moveMode == MoveMode.Stationary)
            return;

        // 1. Currently backpedaling (Band 1)
        if (_moveMode == MoveMode.Backpedaling)
        {
            if (!_enableKiteRetreat || distance >= BackpedalStopDistance)
            {
                StopMovement();
                _backpedalBlocked = false;
                if (distance > AdvanceStartDistance)
                    AssignAdvanceDestination(target);
                return;
            }

            Vector3 currentPos = _agent.transform.position;
            if ((currentPos - _progressPosition).sqrMagnitude >= 0.16f)
            {
                _progressPosition = currentPos;
                _progressDeadline = Time.time + BackpedalProgressTimeout;
            }
            else if (Time.time >= _progressDeadline)
            {
                if (TryAssignBackpedalDestination(target))
                    return;

                StopMovement();
                _backpedalBlocked = true;
                _nextBackpedalAttempt = Time.time + BackpedalRetryDelay;
                return;
            }

            bool reachedWaypoint = _movement.IsPointReached(0.45f);
            bool targetShifted = (target - _movePathTarget).sqrMagnitude >= 1.5f * 1.5f;
            if (reachedWaypoint || (targetShifted && Time.time >= _replanAt))
            {
                if (!TryAssignBackpedalDestination(target))
                {
                    StopMovement();
                    _backpedalBlocked = true;
                    _nextBackpedalAttempt = Time.time + BackpedalRetryDelay;
                }
            }

            return;
        }

        // 2. Currently advancing forward while firing/reloading (Band 3 — prevents MaxRange edge twitching)
        if (_moveMode == MoveMode.Advancing)
        {
            if (distance <= AdvanceStopDistance)
            {
                StopMovement();
                if (_enableKiteRetreat && distance < BackpedalStartDistance && Time.time >= _nextBackpedalAttempt)
                    TryAssignBackpedalDestination(target);
                return;
            }

            bool reached = _movement.IsPointReached(0.6f);
            bool targetShifted = (target - _movePathTarget).sqrMagnitude >= 1.0f * 1.0f;
            if (reached || (targetShifted && Time.time >= _replanAt))
                AssignAdvanceDestination(target);
            return;
        }

        // 3. Currently stationary (Band 2 sweet spot) — enter Band 1 or Band 3 if player crosses hysteresis edge
        if (_enableKiteRetreat && distance < BackpedalStartDistance && Time.time >= _nextBackpedalAttempt)
        {
            if (TryAssignBackpedalDestination(target))
            {
                _backpedalBlocked = false;
            }
            else
            {
                _backpedalBlocked = true;
                _nextBackpedalAttempt = Time.time + BackpedalRetryDelay;
            }
        }
        else if (distance > AdvanceStartDistance && distance <= LeaveMaxRange)
        {
            AssignAdvanceDestination(target);
        }
    }

    private bool TryAssignBackpedalDestination(Vector3 target)
    {
        if (!BorzoiBackpedalNavigator.TryFindDestination(
                _agent,
                target,
                BackpedalStopDistance,
                BackpedalMinDistanceGain,
                out Vector3 destination))
        {
            return false;
        }

        _moveMode = MoveMode.Backpedaling;
        _backpedalBlocked = false;
        _moveDestination = destination;
        _movePathTarget = target;
        _replanAt = Time.time + BackpedalReplanInterval;
        _progressPosition = _agent.transform.position;
        _progressDeadline = Time.time + BackpedalProgressTimeout;
        _movement.StoppingDistance = KiteStoppingDistance;
        _movement.MoveTo(_moveDestination, _launcher.RetreatSpeed);
        return true;
    }

    private void AssignAdvanceDestination(Vector3 target)
    {
        _moveMode = MoveMode.Advancing;
        _backpedalBlocked = false;
        _moveDestination = target;
        _movePathTarget = target;
        _replanAt = Time.time + AdvanceReplanInterval;
        _movement.StoppingDistance = KiteStoppingDistance;
        _movement.MoveTo(_moveDestination, _advanceSpeed);
    }

    private void StopMovement()
    {
        if (_moveMode == MoveMode.Stationary)
            return;

        _moveMode = MoveMode.Stationary;
        _movement.Stop();
    }

    private bool TryReadVisibleTarget(out Vector3 position)
    {
        position = default;
        if (_vision == null || !_vision.SeenPlayer || !_vision.SignalSourcePosition.HasValue || _vision.Target == null)
            return false;

        position = _vision.Target.position;
        return true;
    }

    private void RecordVisibleTarget(Vector3 position)
    {
        _hasTargetPosition = true;
        _lastKnownTarget = position;
        _sightDeadline = Time.time + SightGraceDuration;
        if (_memory != null)
        {
            Vector3 origin = _agent != null ? _agent.transform.position : _launcher.transform.position;
            _memory.SetLastKnownPlayerPosition(position, position - origin);
        }
    }

    private bool TryGetTrackedTarget(out Vector3 position)
    {
        if (TryReadVisibleTarget(out position))
            return true;

        if (_hasTargetPosition && Time.time < _sightDeadline)
        {
            position = _lastKnownTarget;
            return true;
        }

        position = default;
        return false;
    }

    private float HorizontalDistanceTo(Vector3 target)
    {
        Vector3 origin = _agent != null ? _agent.transform.position : _launcher.transform.position;
        return Vector3.ProjectOnPlane(target - origin, Vector3.up).magnitude;
    }

    private void Release()
    {
        if (_phase != Phase.Throwing || _released)
            return;

        _released = true;
        bool thrown = false;

        // Allow extra outer grace for an already-committed throw so stepping across MaxRange
        // during the ~0.4s windup never causes a dry-fire / aborted throw.
        if (TryGetTrackedTarget(out Vector3 liveTarget))
            thrown = _launcher.TryThrowCommitted(liveTarget, _enableKiteRetreat, CommittedThrowRangeGrace);

        if (!thrown && _hasCommittedThrowTarget)
            thrown = _launcher.TryThrowCommitted(_committedThrowTarget, _enableKiteRetreat, CommittedThrowRangeGrace);

        _throwBlocked = !thrown;
        if (thrown)
            GrenadeThrown?.Invoke();
        _nextThrowTime = Time.time + (thrown ? _launcher.ThrowCooldown : AimRetryDelay);
    }

    private void CompleteThrow()
    {
        if (_phase != Phase.Throwing)
            return;

        _phase = Phase.Ready;
        _hasCommittedThrowTarget = false;
        if (_actionLayerIndex > 0)
            _enemyAnimator.StopAttacking();

        if (!_released)
        {
            Debug.LogError("Borzoi throw clip is missing its grenade release event.", _launcher);
            _animationFailed = true;
        }
    }

    private void CompleteReload()
    {
        if (_phase != Phase.Reloading)
            return;

        _launcher.CompleteReload();
        _throwBlocked = false;
        if (_actionLayerIndex > 0)
            _enemyAnimator.StopAttacking();
        else
            _enemyAnimator.StopReloading();
        _phase = Phase.Ready;
    }
}
