using Failsafe.Enemies.Sensors;
using UnityEngine;

public class ChasingState : BehaviorState
{
    // Ссылки
    private readonly Transform _transform;
    private readonly EnemyNavMeshActions _navMeshActions;
    private readonly EnemyAnimator _enemyAnimator;
    private readonly EnemyMemory _enemyMemory;
    private readonly EnemyAudioManagerBase _audio;
    private readonly EnemyLinkTraverser _linkTraverser;
    private readonly TargetTracker _targetTracker;

    private readonly float _chaseSpeed;
    private float _attackRangeMin;
    private bool _useMeleeRange;
    private bool _requireVisionToAttack = true;

    // Переменные состояния
    private float _distanceToPlayer;
    private bool _playerInSight;
    private bool _hasTarget;
    private Transform _navigationTargetRoot;

    private float ChaseSpeed => _chaseSpeed;
    private float AttackRangeMin => _attackRangeMin;
    public ChasingState(
        Transform currentTransform,
        EnemyNavMeshActions navActions,
        EnemyMemory enemyMemory,
        TargetTracker targetTracker,
        float chaseSpeed,
        EnemyAnimator enemyAnimator,
        EnemyAudioManagerBase audio,
        EnemyLinkTraverser linkTraverser = null)
    {
        _transform = currentTransform;
        _navMeshActions = navActions;
        _enemyMemory = enemyMemory;
        _targetTracker = targetTracker;
        _chaseSpeed = chaseSpeed;
        _enemyAnimator = enemyAnimator;
        _audio = audio;
        _linkTraverser = linkTraverser;
    }

    public void ConfigureAttackRange(float attackRangeMin, bool useMeleeRange, bool requireVision)
    {
        _attackRangeMin = attackRangeMin;
        _useMeleeRange = useMeleeRange;
        _requireVisionToAttack = requireVision;
    }

    public bool PlayerInAttackRange()
    {
        bool targetQualified = _requireVisionToAttack ? _playerInSight : _hasTarget;
        return targetQualified &&
               (_linkTraverser == null || !_linkTraverser.HasCommittedTraversal) &&
               _distanceToPlayer <= AttackRangeMin;
    }

    public override void Enter()
    {
        base.Enter();
        _playerInSight = true;
        _hasTarget = true;
        _distanceToPlayer = float.MaxValue;
        
        if (_audio != null) _audio.PlayStateVoice(2);
    }

    public override void Update()
    {
        _playerInSight = false;
        _hasTarget = false;
        _distanceToPlayer = float.MaxValue;
        _navigationTargetRoot = null;

        if (_targetTracker != null)
        {
            _targetTracker.Refresh();
            if (_targetTracker.HasAnyTarget)
            {
                _hasTarget = true;
                _playerInSight = _targetTracker.HasVisualTarget;
                _navigationTargetRoot = _targetTracker.VisualTargetRoot;
                _distanceToPlayer = _useMeleeRange
                    ? _targetTracker.DistanceToNavigationTarget
                    : _targetTracker.DistanceToAimTarget;
            }
        }

        bool useStoppingDistance = _requireVisionToAttack ? _playerInSight : _hasTarget;
        if (useStoppingDistance)
        {
            float stoppingDistance = _useMeleeRange
                ? Mathf.Max(0f, AttackRangeMin - 0.1f)
                : AttackRangeMin;
            _navMeshActions.SetStoppingDistance(stoppingDistance);
        }
        else
        {
            _navMeshActions.SetStoppingDistance(0f);
        }

        Vector3 targetDest = _enemyMemory.LastKnownPlayerPosition;

        _navMeshActions.MoveToPoint(
            targetDest,
            ChaseSpeed,
            _playerInSight ? _navigationTargetRoot : null);
    }
}
