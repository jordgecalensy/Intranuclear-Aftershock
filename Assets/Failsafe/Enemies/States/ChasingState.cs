using Failsafe.Enemies.Sensors;
using UnityEngine;

public class ChasingState : BehaviorState
{
    // Ссылки
    private readonly Sensor[] _sensors;
    private readonly Transform _transform;
    private readonly EnemyNavMeshActions _navMeshActions;
    private readonly Enemy_ScriptableObject _enemyConfig;
    private readonly EnemyAnimator _enemyAnimator;
    private readonly EnemyMemory _enemyMemory;
    private readonly EnemyAudioManagerBase _audio;
    private readonly EnemyLinkTraverser _linkTraverser;
    private readonly TargetTracker _targetTracker;

    // Настройки (для модульного режима без Enemy_ScriptableObject)
    private readonly float _chaseSpeed;
    private float _attackRangeMin;
    private bool _useMeleeRange;
    private readonly bool _requireVisionToAttack;

    // Переменные состояния
    private float _distanceToPlayer;
    private bool _playerInSight;
    private bool _hasTarget;
    private Transform _navigationTargetRoot;

    private float ChaseSpeed => _enemyConfig != null ? _enemyConfig.ChaseSpeed : _chaseSpeed;
    private float AttackRangeMin => _enemyConfig != null ? _enemyConfig.AttackRangeMin : _attackRangeMin;
    private bool UseMeleeRange => _enemyConfig != null
        ? _enemyConfig.attackType == Enemy_ScriptableObject.AttackType.Melee
        : _useMeleeRange;

    // Легаси-конструктор (сохранён для обратной совместимости)
    public ChasingState(Sensor[] sensors, Transform currentTransform, EnemyNavMeshActions navActions, 
                        EnemyMemory enemyMemory, Enemy_ScriptableObject enemyConfig, 
                        EnemyAnimator enemyAnimator, EnemyAudioManagerBase audio,
                        EnemyLinkTraverser linkTraverser = null)
        : this(
            sensors,
            currentTransform,
            navActions,
            enemyMemory,
            null,
            enemyConfig != null ? enemyConfig.ChaseSpeed : 6f,
            enemyConfig != null ? enemyConfig.AttackRangeMin : 10f,
            enemyConfig != null && enemyConfig.attackType == Enemy_ScriptableObject.AttackType.Melee,
            requireVisionToAttack: true,
            enemyAnimator,
            audio,
            linkTraverser)
    {
        _enemyConfig = enemyConfig;
    }

    // Модульный конструктор (поддерживает и зрение, и слепых врагов через TargetTracker)
    public ChasingState(
        Sensor[] sensors,
        Transform currentTransform,
        EnemyNavMeshActions navActions,
        EnemyMemory enemyMemory,
        TargetTracker targetTracker,
        float chaseSpeed,
        float attackRangeMin,
        bool useMeleeRange,
        bool requireVisionToAttack,
        EnemyAnimator enemyAnimator,
        EnemyAudioManagerBase audio,
        EnemyLinkTraverser linkTraverser = null)
    {
        _sensors = sensors;
        _transform = currentTransform;
        _navMeshActions = navActions;
        _enemyMemory = enemyMemory;
        _targetTracker = targetTracker;
        _chaseSpeed = chaseSpeed;
        _attackRangeMin = attackRangeMin;
        _useMeleeRange = useMeleeRange;
        _requireVisionToAttack = requireVisionToAttack;
        _enemyAnimator = enemyAnimator;
        _audio = audio;
        _linkTraverser = linkTraverser;
    }

    public void ConfigureAttackRange(float attackRangeMin, bool useMeleeRange)
    {
        _attackRangeMin = attackRangeMin;
        _useMeleeRange = useMeleeRange;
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
                _distanceToPlayer = UseMeleeRange
                    ? _targetTracker.DistanceToNavigationTarget
                    : _targetTracker.DistanceToAimTarget;
            }
        }
        else if (_sensors != null)
        {
            foreach (var sensor in _sensors)
            {
                if (!sensor.IsActivated())
                    continue;

                Vector3? signalPosition = sensor.SignalSourcePosition;
                if (!signalPosition.HasValue)
                    continue;

                _hasTarget = true;
                Vector3 sensedPosition = signalPosition.Value;
                Vector3 navigationPosition = sensedPosition;

                if (sensor is VisualSensor visual)
                {
                    _playerInSight = true;
                    _navigationTargetRoot = visual.Target;

                    if (_navigationTargetRoot != null)
                        navigationPosition = _navigationTargetRoot.position;
                }

                Vector3 rangePosition = UseMeleeRange ? navigationPosition : sensedPosition;
                _distanceToPlayer = Vector3.Distance(_transform.position, rangePosition);

                _enemyMemory.SetLastKnownPlayerPosition(
                    navigationPosition,
                    (navigationPosition - _transform.position).normalized);

                if (_playerInSight)
                    break;
            }
        }

        bool useStoppingDistance = _requireVisionToAttack ? _playerInSight : _hasTarget;
        if (useStoppingDistance)
        {
            float stoppingDistance = UseMeleeRange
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
