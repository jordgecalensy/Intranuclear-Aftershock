using Failsafe.Enemies.Modular;
using UnityEngine;
using UnityEngine.AI;

public sealed class BorzoiGrenadeAttackState : BehaviorState, IEnemyPauseAwareState, IEnemyLocomotionOverride
{
    private enum Phase { Ready, Throwing, Reloading }

    private const float AnimationTimeout = 7f;
    private const float AimRetryDelay = 0.25f;
    private const float SightGraceDuration = 0.5f;
    private const float BackpedalReplanInterval = 0.3f;
    private const float BackpedalRetryDelay = 0.45f;
    private const float BackpedalMinDistanceGain = 0.6f;
    private const float BackpedalProgressTimeout = 0.85f;
    private const float BackpedalStoppingDistance = 0.15f;

    private readonly BorzoiGrenadeLauncher _launcher;
    private readonly VisualSensor _vision;
    private readonly EnemyMovement _movement;
    private readonly EnemyAnimator _enemyAnimator;
    private readonly Animator _animator;
    private readonly NavMeshAgent _agent;
    private readonly EnemyMemory _memory;
    private readonly bool _enableKiteRetreat;
    private readonly float _meleeRange;

    private int _actionLayerIndex;
    private int _idleStateHash;
    private int _throwStateHash;
    private int _reloadStateHash;

    private Phase _phase;
    private float _nextThrowTime;
    private float _animationDeadline;
    private bool _released;
    private bool _animationFailed;

    private bool _hasTargetPosition;
    private Vector3 _lastKnownTarget;
    private float _sightDeadline;

    private bool _isBackpedaling;
    private bool _backpedalBlocked;
    private Vector3 _retreatDestination;
    private Vector3 _backpedalPathTarget;
    private Vector3 _progressPosition;
    private float _progressDeadline;
    private float _replanAt;
    private float _nextBackpedalAttempt;
    private float _previousStoppingDistance;

    public bool SuppressStandardLocomotion => _isBackpedaling;
    public bool IsRetreatingAnimation => _isBackpedaling;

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
        float meleeRange = 1.8f)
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
        ResolveAnimatorHashes();
    }

    private float KiteMinEngageDistance => _meleeRange + 0.45f;
    private float MeleeExitDistance => _meleeRange + 0.35f;

    private float KiteStartDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            return Mathf.Max(KiteMinEngageDistance, _launcher.MinRange + span * 0.55f);
        }
    }

    private float KiteStopDistance
    {
        get
        {
            float span = Mathf.Max(0f, _launcher.MaxRange - _launcher.MinRange);
            float desired = _launcher.MinRange + span * 0.75f;
            float maxSafe = Mathf.Max(_launcher.MinRange, _launcher.MaxRange - 0.75f);
            return Mathf.Max(KiteStartDistance, Mathf.Min(maxSafe, desired));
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

        if (!seesTarget)
            return false;

        if (_launcher.IsInRange(target))
            return true;

        if (_enableKiteRetreat &&
            _launcher.IsWithinMaxRange(target) &&
            HorizontalDistanceTo(target) > KiteMinEngageDistance &&
            _launcher.CanPlanThrowWhileKiting(target))
        {
            return true;
        }

        return false;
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

        if (!hasTarget)
            return true;

        if (!_launcher.IsWithinMaxRange(target))
            return true;

        if (_launcher.IsInRange(target))
            return false;

        // Target is closer than MinRange.
        float distance = HorizontalDistanceTo(target);
        if (!_enableKiteRetreat || distance <= MeleeExitDistance)
            return true;

        // Stay in attack state while actively kiting backwards or able to throw safely on the run.
        if (_launcher.CanPlanThrowWhileKiting(target))
            return false;

        return _backpedalBlocked || !_isBackpedaling;
    }

    public override void Enter()
    {
        base.Enter();
        ResolveAnimatorHashes();
        _phase = Phase.Ready;
        _isBackpedaling = false;
        _backpedalBlocked = false;
        _hasTargetPosition = false;
        _sightDeadline = Time.time + SightGraceDuration;
        _previousStoppingDistance = _movement.StoppingDistance;
        _movement.Stop();

        _launcher.ReleaseRequested += Release;
        _launcher.ThrowFinished += CompleteThrow;
        _launcher.ReloadFinished += CompleteReload;

        if (TryReadVisibleTarget(out Vector3 target))
        {
            RecordVisibleTarget(target);
            _movement.LookAt(target);
            UpdateBackpedal(target, hasFreshSight: true);
        }
    }

    public override void Update()
    {
        if (_animationFailed || !_launcher.IsReady)
        {
            _phase = Phase.Ready;
            StopBackpedaling();
            return;
        }

        bool seesPlayer = TryReadVisibleTarget(out Vector3 visibleTarget);
        if (seesPlayer)
            RecordVisibleTarget(visibleTarget);

        bool hasTarget = TryGetTrackedTarget(out Vector3 target);
        if (hasTarget)
        {
            _movement.LookAt(target);
            UpdateBackpedal(target, seesPlayer);
        }
        else
        {
            StopBackpedaling();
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
            bool canPlan = _enableKiteRetreat
                ? _launcher.CanPlanThrowWhileKiting(target)
                : _launcher.CanPlanThrow(target);

            if (!canPlan)
            {
                _nextThrowTime = Time.time + AimRetryDelay;
                return;
            }

            _phase = Phase.Throwing;
            _released = false;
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
        StopBackpedaling();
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
        _enableKiteRetreat &&
        _agent != null &&
        _agent.isActiveAndEnabled &&
        _agent.isOnNavMesh &&
        !_agent.isOnOffMeshLink &&
        !_movement.IsBusy;

    private void UpdateBackpedal(Vector3 target, bool hasFreshSight)
    {
        if (!CanMoveAgent)
        {
            StopBackpedaling();
            _backpedalBlocked = true;
            return;
        }

        float distance = HorizontalDistanceTo(target);
        if (!hasFreshSight && !_isBackpedaling)
            return;

        if (_isBackpedaling)
        {
            if (distance >= KiteStopDistance)
            {
                StopBackpedaling();
                _backpedalBlocked = false;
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

                StopBackpedaling();
                _backpedalBlocked = true;
                _nextBackpedalAttempt = Time.time + BackpedalRetryDelay;
                return;
            }

            bool reachedWaypoint = _movement.IsPointReached(0.45f);
            bool targetShifted = (target - _backpedalPathTarget).sqrMagnitude >= 1.5f * 1.5f;
            if (reachedWaypoint || (targetShifted && Time.time >= _replanAt))
            {
                if (!TryAssignBackpedalDestination(target))
                {
                    StopBackpedaling();
                    _backpedalBlocked = true;
                    _nextBackpedalAttempt = Time.time + BackpedalRetryDelay;
                }
            }

            return;
        }

        if (distance < KiteStartDistance && Time.time >= _nextBackpedalAttempt)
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
    }

    private bool TryAssignBackpedalDestination(Vector3 target)
    {
        if (!BorzoiBackpedalNavigator.TryFindDestination(
                _agent,
                target,
                KiteStopDistance,
                BackpedalMinDistanceGain,
                out Vector3 destination))
        {
            return false;
        }

        _isBackpedaling = true;
        _backpedalBlocked = false;
        _retreatDestination = destination;
        _backpedalPathTarget = target;
        _replanAt = Time.time + BackpedalReplanInterval;
        _progressPosition = _agent.transform.position;
        _progressDeadline = Time.time + BackpedalProgressTimeout;
        _movement.StoppingDistance = BackpedalStoppingDistance;
        _movement.MoveTo(_retreatDestination, _launcher.RetreatSpeed);
        return true;
    }

    private void StopBackpedaling()
    {
        if (!_isBackpedaling)
            return;

        _isBackpedaling = false;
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
        bool hasTarget = TryGetTrackedTarget(out Vector3 target);
        bool thrown = false;
        if (hasTarget)
        {
            thrown = _enableKiteRetreat
                ? _launcher.TryThrowWhileKiting(target)
                : _launcher.TryThrow(target);
        }

        if (thrown)
            GrenadeThrown?.Invoke();
        _nextThrowTime = Time.time + (thrown ? _launcher.ThrowCooldown : AimRetryDelay);
    }

    private void CompleteThrow()
    {
        if (_phase != Phase.Throwing)
            return;

        _phase = Phase.Ready;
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
        if (_actionLayerIndex > 0)
            _enemyAnimator.StopAttacking();
        else
            _enemyAnimator.StopReloading();
        _phase = Phase.Ready;
    }
}
