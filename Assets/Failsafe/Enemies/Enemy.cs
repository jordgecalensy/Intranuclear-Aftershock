using UnityEngine;
using UnityEngine.AI;
using Failsafe.Enemies;
using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem.Targets;
using Failsafe.Scripts.Health;
using VContainer;
using System.Collections.Generic;

public class Enemy : MonoBehaviour, IDisableableAgent, IEmpTarget, IStasisLock, IEnemyIntelReceiver
{
    [SerializeField] private bool useRootMotion = true;
    
    [SerializeField] private EnemyAnimator _enemyAnimator; // Теперь это Component!
    [SerializeField] private EnemyArchetypeConfig _archetypeConfig;
    [SerializeField] private Animator _animator;
    [SerializeField] private NavMeshAgent _navMeshAgent;
    [SerializeField] private Rigidbody _rb;
    
    private Sensor[] _sensors;
    private BehaviorStateMachine _stateMachine;
    private EnemyContext _context;
    private EnemyBuiltGraph _builtGraph;
    private EnemyMovement _enemyMovement;
    private EnemyGetData _enemyGetData;
    private AwarenessMeter _awarenessMeter;
    private EnemyMovePatterns _enemyMovePatterns;
    private EnemyMemory _enemyMemory;
    private TargetTracker _targetTracker;
    private EnemyAudioManagerBase _audioManager;
    private IHealth _health;
    private EnemyNavMeshActions _enemyNavMeshActions;
    private EnemyLinkTraverser _linkTraverser;
    private float _pendingWeakPointSpeedReductionPercent;
    private bool _hasPendingWeakPointSpeedReduction;
    [Header("Настройки патрулирования")]
    [Tooltip("Если заданы ручные точки, враг будет ходить по ним. Если пусто - использует точки комнаты.")]
    [SerializeField] private Transform[] _manualPatrolPoints;

    [Header("Стан от уязвимой точки")]
    [SerializeField] private WeakPoint _stunWeakPoint;

    public BehaviorState CurrentState => _stateMachine?.CurrentState;
    public BehaviorStateMachine DebugStateMachine => _stateMachine;
    public AwarenessMeter DebugAwarenessMeter => _awarenessMeter;
    public IHealth Health => _health;
    public EnemyMovement Movement => _enemyMovement;
    public EnemyArchetypeConfig ArchetypeConfig => _archetypeConfig;
    public IEnemyArchetypeMetadata ArchetypeMetadata => _archetypeConfig;
    public WeakPoint StunWeakPoint => _stunWeakPoint;
    public bool UseRootMotion => useRootMotion;
    public bool IsEngagedWithPlayer => _builtGraph != null && _builtGraph.IsEngaged(CurrentState);

    public bool CanAcceptIntelOrder =>
        isActiveAndEnabled &&
        (_health == null || !_health.IsDead) &&
        _stateMachine != null &&
        _context != null &&
        _context.TryGetService(out InvestigateIntelState _) &&
        IsInCalmIntelState();

    public Vector3 IntelReceiverPosition => transform.position;
    public NavMeshAgent IntelNavMeshAgent => _navMeshAgent;

    public bool TryReceiveIntelPosition(Vector3 worldPosition, object source = null)
    {
        if (!CanAcceptIntelOrder || !_context.TryGetService(out InvestigateIntelState intelState))
            return false;

        intelState.ReceiveOrder(worldPosition);
        return true;
    }

    private bool IsInCalmIntelState() =>
        CurrentState is DefaultState ||
        CurrentState is PatrolState ||
        CurrentState is InvestigateIntelState;

    [Inject]
    public void Construct(IHealth health) => _health = health;

    private void Awake()
    {
        if (_archetypeConfig == null)
        {
            Debug.LogError($"Enemy '{name}' is missing its archetype.", this);
            enabled = false;
            return;
        }

        // Автоматический поиск компонентов, если не заданы в Inspector
        if (!_animator) _animator = GetComponent<Animator>();
        if (!_navMeshAgent) _navMeshAgent = GetComponent<NavMeshAgent>();
        if (!_rb) _rb = GetComponent<Rigidbody>();
        if (!_enemyAnimator) _enemyAnimator = GetComponent<EnemyAnimator>(); 
        _linkTraverser = GetComponent<EnemyLinkTraverser>();
        _sensors = EnemyContext.GetConfiguredSensors(this, _archetypeConfig);
        _audioManager = GetComponent<EnemyAudioManagerBase>();

        // 1. Инициализируем МОТОР
        _enemyMovement = new EnemyMovement(
            transform,
            _navMeshAgent,
            _rb,
            this,
            useRootMotion,
            _linkTraverser);
        _enemyNavMeshActions = new EnemyNavMeshActions(
            _navMeshAgent,
            transform,
            _enemyMovement,
            _linkTraverser);

        // 2. Инициализируем ВИЗУАЛ (Просто передаем зависимость)
        // Больше никаких new EnemyAnimator(...)
        if (_enemyAnimator != null)
        {
            _enemyAnimator.Initialize(_enemyMovement);
        }
        else
        {
            Debug.LogError("EnemyAnimator component missing!");
        }

        // 3. Остальные системы
        _enemyGetData = new EnemyGetData(transform);
        _enemyMovePatterns = new EnemyMovePatterns(_navMeshAgent);
        _enemyMemory = new EnemyMemory();
        _targetTracker = new TargetTracker(_sensors, transform, _enemyMemory);

        if (_linkTraverser != null)
        {
            _linkTraverser.Initialize(_navMeshAgent, _enemyAnimator, _enemyMovement);
        }
    }

    private void Start()
    {
        InitializeModular();
        _enemyGetData.RoomCheck();

        if (_health != null)
        {
            _health.OnDeath += DeathState;
            _health.OnHealthChanged += HandleHealthChanged;
        }
    }

    private void HandleHealthChanged(float damage) => _audioManager?.PlayDamageVoice();

    private void InitializeModular()
    {
        _context = new EnemyContext(
            this,
            _animator,
            _enemyAnimator,
            _navMeshAgent,
            _enemyMovement,
            _enemyNavMeshActions,
            _enemyMovePatterns,
            _enemyGetData,
            _enemyMemory,
            _targetTracker,
            _linkTraverser,
            _audioManager,
            _sensors,
            _manualPatrolPoints,
            _stunWeakPoint,
            _archetypeConfig);

        _builtGraph = EnemyGraphBuilder.BuildFor(_context);
        if (_context.TryGetService(out AwarenessMeter modularMeter))
            _awarenessMeter = modularMeter;

        _stateMachine = _builtGraph.StateMachine;
    }

    private void OnDestroy()
    {
        EnemyIntelRelay.Unregister(this);

        if (_health != null)
        {
            _health.OnDeath -= DeathState;
            _health.OnHealthChanged -= HandleHealthChanged;
        }

        _context?.Dispose();
    }

    public void TriggerWeakPointStun(float stunDuration, float moveSpeedReductionPercent)
    {
        if (!isActiveAndEnabled || (_health != null && _health.IsDead)) return;
        if (_stateMachine == null || (CurrentState != null && CurrentState.IsTerminal)) return;

        _pendingWeakPointSpeedReductionPercent = Mathf.Max(
            _pendingWeakPointSpeedReductionPercent,
            Mathf.Clamp(moveSpeedReductionPercent, 0f, 100f));
        _hasPendingWeakPointSpeedReduction = true;

        StunnedState(Vector3.zero, Mathf.Max(0.01f, stunDuration));
        if (CurrentState is StunnedState stunned)
        {
            stunned.Completed -= ApplyWeakPointSpeedReduction;
            stunned.Completed += ApplyWeakPointSpeedReduction;
        }
        else
        {
            // Weak point broke while stun could not enter (e.g. frozen in Stasis / DisabledState):
            // preserve the permanent move speed debuff immediately instead of dropping it.
            ApplyWeakPointSpeedReduction();
        }
    }

    private void ApplyWeakPointSpeedReduction()
    {
        if (!_hasPendingWeakPointSpeedReduction) return;
        _hasPendingWeakPointSpeedReduction = false;

        StunnedState stunned = _stateMachine?.GetForcedState<StunnedState>();
        if (stunned != null)
            stunned.Completed -= ApplyWeakPointSpeedReduction;

        if (_enemyMovement != null)
        {
            float targetMultiplier = 1f - Mathf.Clamp01(_pendingWeakPointSpeedReductionPercent / 100f);
            _enemyMovement.SpeedMultiplier = Mathf.Min(_enemyMovement.SpeedMultiplier, targetMultiplier);
        }
    }

    private void OnDisable()
    {
        EnemyIntelRelay.Unregister(this);
        if (CurrentState is IEnemyPauseAwareState)
            CurrentState.Exit();
    }

    private void OnEnable()
    {
        EnemyIntelRelay.Register(this);
        if (CurrentState is IEnemyPauseAwareState)
            CurrentState.Enter();
    }

    void Update()
    {
        if (_stateMachine == null) return;
        if (_linkTraverser != null)
            _linkTraverser.CheckAndTraverseLink();

        bool isTraversing =
            _linkTraverser != null && _linkTraverser.IsTraversing;

        if (!isTraversing)
        {
            _stateMachine.Update();
            var locomotionOverride = CurrentState as IEnemyLocomotionOverride;
            bool suppressLocomotion = locomotionOverride != null && locomotionOverride.SuppressStandardLocomotion;
            bool retreating = locomotionOverride != null && locomotionOverride.IsRetreatingAnimation;
            if (!suppressLocomotion)
                _enemyMovement.HandleRotationAndMovement();
            if (_enemyAnimator != null)
                _enemyAnimator.ManualUpdate(retreating);
        }

        IReadOnlyList<IEnemyTickable> tickables = _context.Tickables;
        for (int i = 0; i < tickables.Count; i++)
            tickables[i].Tick();
    }

    void OnAnimatorMove()
    {
        _enemyAnimator?.OnAnimatorMove();
    }

    // Остальные методы (Jump, LinkTester, DisabledState и т.д.) без изменений
    public void DeathState()
    {
        _hasPendingWeakPointSpeedReduction = false;
        _linkTraverser?.CancelTraversal();
        _stateMachine?.ForseChangeState<EnemyDeathState>();
    }

    public void DisableState(float? duration = null)
    {
        if (_hasPendingWeakPointSpeedReduction)
            ApplyWeakPointSpeedReduction();
        _linkTraverser?.CancelTraversal();
        _stateMachine?.ForseChangeState<DisabledState>(duration);
    }

    public void DisableAgent(float? duration = null) => DisableState(duration);

    public void OnEmpHit(Vector3 impactDirection, float duration) => StunnedState(impactDirection, duration);

    public void StunnedState(Vector3 direction, float? duration = null)
    {
        if (_stateMachine == null || CurrentState is DisabledState || CurrentState.IsTerminal) return;
        _linkTraverser?.CancelTraversal();
        _stateMachine.GetForcedState<StunnedState>().SetDirection(direction);
        _stateMachine.ForseChangeState<StunnedState>(duration);
    }

    public void SetStasisLock(bool held)
    {
        var disabled = _stateMachine?.GetForcedState<DisabledState>();
        if (disabled == null) return;
        disabled.HeldByStasis = held;
        if (held) DisableState(0f);
    }

    public void SetManualPatrolPoints(Transform[] patrolPoints)
    {
        _manualPatrolPoints = patrolPoints;
    }

    public float DebugAlertness => _awarenessMeter != null ? _awarenessMeter.AlertnessValue : 0f;
    
    public bool DebugCanSeePlayer
    {
        get
        {
            if (_sensors == null) return false;
            foreach (var s in _sensors)
            {
                if (s is VisualSensor v && v.IsActivated()) return true;
            }
            return false;
        }
    }

    public bool DebugCanHearPlayer
    {
        get
        {
            if (_sensors == null) return false;
            foreach (var s in _sensors)
            {
                if (s is NoiseSensor n && n.IsActivated()) return true;
            }
            return false;
        }
    }
}
