using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Failsafe.Enemies.Sensors;

public class PatrolState : BehaviorState
{
    private Sensor[] _sensors;
    private Transform _enemyTransform;
    private EnemyMovePatterns _movePatterns;
    private EnemyMovement _movement;
    private EnemyGetData _getData;
    private NavMeshAgent _agent;
    private Enemy_ScriptableObject _config;
    private readonly float _patrolSpeed;
    private readonly float _patrolWaitTime;

    private Transform[] _manualPatrolPoints;
    private EnemyLinkTraverser _linkTraverser;

    private int _currentManualIndex = 0;
    private float _waitTimer = 0f;
    private bool _isWaiting = false;
    
    private Vector3 _lastPosition;
    private float _stuckTimer = 0f;
    private Vector3 _currentTargetPosition;
    private int _recoveryAttempts;
    private const float PatrolStoppingDistance = 0.1f;
    private const float MinimumProgress = 0.05f;
    private const float StuckTimeout = 2f;
    private const int MaximumRecoveryAttempts = 2;

    public PatrolState(
        Sensor[] sensors, Transform transform, EnemyMovePatterns movePatterns, 
        EnemyMovement movement, EnemyGetData getData, NavMeshAgent agent, 
        Enemy_ScriptableObject config,
        Transform[] manualPatrolPoints = null, EnemyLinkTraverser linkTraverser = null)
        : this(
            sensors,
            transform,
            movePatterns,
            movement,
            getData,
            agent,
            config != null ? config.PatrolingSpeed : 4f,
            config != null ? config.PatrollingWaitTime : 2f,
            manualPatrolPoints,
            linkTraverser)
    {
        _config = config;
    }

    public PatrolState(
        Sensor[] sensors, Transform transform, EnemyMovePatterns movePatterns,
        EnemyMovement movement, EnemyGetData getData, NavMeshAgent agent,
        float patrolSpeed, float patrolWaitTime,
        Transform[] manualPatrolPoints = null, EnemyLinkTraverser linkTraverser = null)
    {
        _sensors = sensors;
        _enemyTransform = transform;
        _movePatterns = movePatterns;
        _movement = movement;
        _getData = getData;
        _agent = agent;
        _patrolSpeed = patrolSpeed;
        _patrolWaitTime = patrolWaitTime;
        
        _manualPatrolPoints = manualPatrolPoints;
        _linkTraverser = linkTraverser;
    }

    public override void Enter()
    {
        _stuckTimer = 0f;
        _isWaiting = false;
        _lastPosition = _enemyTransform.position;
        _agent.stoppingDistance = PatrolStoppingDistance;

        MoveToNextPoint();
    }

    public override void Update()
    {
        // 1. Защита от прыжков (отключаем логику, пока паук на линке)
        if (_linkTraverser != null && _linkTraverser.IsTraversing)
        {
            ResetProgress();
            return; 
        }

        // 2. Основная логика
        if (_isWaiting)
        {
            HandleWaiting();
            return;
        }
        else
        {
            CheckDestinationReached();
            if (_isWaiting)
                return;
            // Поиск и подход к следующему прыжку контролирует маршрутизатор.
            if ((_linkTraverser != null && _linkTraverser.HasCommittedTraversal) ||
                _agent.pathPending || _movement.IsRotatingInPlace)
            {
                ResetProgress();
                return;
            }
            CheckForStuck();
        }
    }

    public override void Exit()
    {
        _movement.Stop();
    }

    private void MoveToNextPoint()
    {
        Vector3 targetPosition = _enemyTransform.position;

        // ПРИОРИТЕТ 1: Ручные точки из инспектора
        if (TryGetNextManualPoint(out Transform manualPoint))
        {
            targetPosition = manualPoint.position;
        }
        else
        {
            // ПРИОРИТЕТ 2: Точки текущей комнаты
            List<Transform> roomPoints = _getData.GetRoomPatrolPoints();
            if (roomPoints != null && roomPoints.Count > 0)
            {
                // Берем случайную точку из комнаты
                int randomIndex = Random.Range(0, roomPoints.Count);
                targetPosition = roomPoints[randomIndex].position;
            }
            // ПРИОРИТЕТ 3: Свободное блуждание, если точек комнаты нет
            else
            {
                // Блуждаем в радиусе 10 метров
                targetPosition = _movePatterns.RandomPointAround(_enemyTransform.position, 10f);
            }
        }

        _currentTargetPosition = targetPosition;
        _recoveryAttempts = 0;
        MoveToCurrentPoint();
    }

    private void MoveToCurrentPoint()
    {
        ResetProgress();
        float speed = _config != null ? _config.PatrolingSpeed : _patrolSpeed;
        _movement.MoveTo(_currentTargetPosition, speed);
    }

    private void ResetProgress()
    {
        _lastPosition = _enemyTransform.position;
        _stuckTimer = 0f;
    }

    private void CheckDestinationReached()
    {
        if (_movement.IsPointReached(_agent.stoppingDistance + 0.1f))
        {
            _isWaiting = true;
            float waitTime = _config != null ? _config.PatrollingWaitTime : _patrolWaitTime;
            _waitTimer = Mathf.Max(0f, waitTime);
            ResetProgress();
            _movement.Stop();
        }
    }

    private void HandleWaiting()
    {
        _waitTimer -= Time.deltaTime;
        
        if (_waitTimer <= 0f)
        {
            _isWaiting = false;
            MoveToNextPoint();
        }
    }

    private void CheckForStuck()
    {
        // Суммарное продвижение с контрольной позиции, а не скорость за кадр.
        // Иначе медленная ходьба и высокий FPS выглядят как застревание.
        if ((_enemyTransform.position - _lastPosition).sqrMagnitude >= MinimumProgress * MinimumProgress)
        {
            ResetProgress();
            _recoveryAttempts = 0;
            return;
        }

        _stuckTimer += Time.deltaTime;
        if (_stuckTimer <= StuckTimeout)
            return;
        if (_recoveryAttempts++ < MaximumRecoveryAttempts)
        {
            // Потеря пути не означает переход к следующей точке патруля.
            // Сначала восстанавливаем путь к текущей цели.
            if (_agent.isOnNavMesh && !_agent.isOnOffMeshLink)
                _agent.ResetPath();
            MoveToCurrentPoint();
        }
        else
            MoveToNextPoint();
    }

    private bool TryGetNextManualPoint(out Transform point)
    {
        point = null;

        if (_manualPatrolPoints == null || _manualPatrolPoints.Length == 0)
            return false;

        for (int i = 0; i < _manualPatrolPoints.Length; i++)
        {
            int index = _currentManualIndex % _manualPatrolPoints.Length;
            _currentManualIndex = (index + 1) % _manualPatrolPoints.Length;

            Transform candidate = _manualPatrolPoints[index];
            if (candidate == null)
                continue;

            point = candidate;
            return true;
        }

        return false;
    }
}
