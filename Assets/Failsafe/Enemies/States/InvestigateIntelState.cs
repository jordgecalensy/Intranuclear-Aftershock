using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Calm, silent coordinate investigation state triggered by EnemyIntelRelay.
/// Walks at PatrolSpeed to relayed coordinates and inspects the nearby area without raising
/// AwarenessMeter, without playing AlertState, and without blocking checkpoint saves.
/// </summary>
public sealed class InvestigateIntelState : BehaviorState
{
    private const float ArrivalStoppingDistance = 0.5f;
    private const float ArrivalTolerance = 1.0f;
    private const float MinimumProgressDistance = 0.12f;
    private const float StuckTimeoutSeconds = 2.5f;
    private const float PendingOrderTtlSeconds = 5f;

    private readonly Transform _transform;
    private readonly EnemyMovePatterns _movePatterns;
    private readonly EnemyMovement _movement;
    private readonly NavMeshAgent _agent;
    private readonly EnemyLinkTraverser _linkTraverser;
    private readonly float _moveSpeed;
    private readonly float _inspectRadius;
    private readonly float _inspectDuration;
    private readonly float _inspectInterval;

    private Vector3 _originPoint;
    private bool _hasPendingOrder;
    private float _pendingOrderExpiresAt;
    private bool _isActive;
    private bool _hasReachedOrigin;
    private bool _isWaiting;
    private float _waitTimer;
    private float _investigateTimer;
    private Vector3 _lastProgressPosition;
    private float _stuckTimer;
    private float _previousStoppingDistance;

    public bool HasPendingOrder => _hasPendingOrder && Time.time <= _pendingOrderExpiresAt;
    public Vector3 TargetPoint => _originPoint;
    public bool IsFinished { get; private set; }

    public InvestigateIntelState(
        Transform transform,
        EnemyMovePatterns movePatterns,
        EnemyMovement movement,
        NavMeshAgent agent,
        float moveSpeed,
        float inspectRadius,
        float inspectDuration,
        float inspectInterval,
        EnemyLinkTraverser linkTraverser = null)
    {
        _transform = transform;
        _movePatterns = movePatterns;
        _movement = movement;
        _agent = agent;
        _linkTraverser = linkTraverser;
        _moveSpeed = Mathf.Max(0.1f, moveSpeed);
        _inspectRadius = Mathf.Max(0f, inspectRadius);
        _inspectDuration = Mathf.Max(0f, inspectDuration);
        _inspectInterval = Mathf.Max(0.25f, inspectInterval);
    }

    public void ReceiveOrder(Vector3 worldPosition)
    {
        _originPoint = worldPosition;
        IsFinished = false;

        if (_isActive)
        {
            // Already investigating: seamlessly redirect without leaving or bouncing the state.
            _hasPendingOrder = false;
            BeginTravelToOrigin();
            return;
        }

        _hasPendingOrder = true;
        _pendingOrderExpiresAt = Time.time + PendingOrderTtlSeconds;
    }

    public void ClearPendingOrder()
    {
        _hasPendingOrder = false;
    }

    public override void Enter()
    {
        base.Enter();
        _isActive = true;
        _hasPendingOrder = false;
        IsFinished = false;
        _previousStoppingDistance = _movement.StoppingDistance;
        _movement.StoppingDistance = ArrivalStoppingDistance;
        BeginTravelToOrigin();
    }

    public override void Update()
    {
        base.Update();

        if (_linkTraverser != null && _linkTraverser.IsTraversing)
        {
            ResetStuckProgress();
            return;
        }

        // Phase 1: Walk calmly to relayed coordinates.
        if (!_hasReachedOrigin)
        {
            if (_movement.IsPointReached(ArrivalTolerance))
            {
                ArriveAtOrigin();
                return;
            }

            if ((_linkTraverser != null && _linkTraverser.HasCommittedTraversal) ||
                (_agent != null && _agent.pathPending) ||
                _movement.IsRotatingInPlace)
            {
                ResetStuckProgress();
                return;
            }

            if (UpdateStuckTimer())
                ArriveAtOrigin();
            return;
        }

        // Phase 2: Calmly inspect nearby points around the relayed coordinates.
        _investigateTimer += Time.deltaTime;
        if (_investigateTimer >= _inspectDuration)
        {
            IsFinished = true;
            return;
        }

        if (_isWaiting)
        {
            _waitTimer -= Time.deltaTime;
            if (_waitTimer <= 0f)
            {
                _isWaiting = false;
                MoveToRandomNearbyInspectPoint();
            }
            return;
        }

        if (_movement.IsPointReached(ArrivalTolerance) || UpdateStuckTimer())
        {
            _movement.Stop();
            _isWaiting = true;
            _waitTimer = _inspectInterval;
            ResetStuckProgress();
        }
    }

    public override void Exit()
    {
        _isActive = false;
        _isWaiting = false;
        _waitTimer = 0f;
        _investigateTimer = 0f;
        _movement.Stop();
        _movement.StoppingDistance = _previousStoppingDistance;
        base.Exit();
    }

    private void BeginTravelToOrigin()
    {
        _hasReachedOrigin = false;
        _isWaiting = false;
        _waitTimer = 0f;
        _investigateTimer = 0f;
        ResetStuckProgress();
        _movement.MoveTo(_originPoint, _moveSpeed);
    }

    private void ArriveAtOrigin()
    {
        _movement.Stop();
        _hasReachedOrigin = true;
        _isWaiting = true;
        _waitTimer = _inspectInterval;
        ResetStuckProgress();
        if (_inspectDuration <= 0f)
            IsFinished = true;
    }

    private void MoveToRandomNearbyInspectPoint()
    {
        ResetStuckProgress();
        if (_inspectRadius <= 0.1f || _movePatterns == null)
        {
            _isWaiting = true;
            _waitTimer = _inspectInterval;
            return;
        }

        Vector3 point = _movePatterns.RandomPointAround(_originPoint, _inspectRadius);
        _movement.MoveTo(point, _moveSpeed);
    }

    private void ResetStuckProgress()
    {
        _lastProgressPosition = _transform != null ? _transform.position : Vector3.zero;
        _stuckTimer = 0f;
    }

    private bool UpdateStuckTimer()
    {
        if (_transform == null)
            return false;

        if ((_transform.position - _lastProgressPosition).sqrMagnitude >= MinimumProgressDistance * MinimumProgressDistance)
        {
            ResetStuckProgress();
            return false;
        }

        _stuckTimer += Time.deltaTime;
        return _stuckTimer >= StuckTimeoutSeconds;
    }
}
