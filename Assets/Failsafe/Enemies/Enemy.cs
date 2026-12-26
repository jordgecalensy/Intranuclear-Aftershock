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

public class Enemy : MonoBehaviour, IDisableableAgent, IEmpTarget
{
    [SerializeField] private bool useRootMotion = true;
    
    [SerializeField] private EnemyAnimator _enemyAnimator; // Теперь это Component!
    [SerializeField] private WeaponController _weaponController;
    [SerializeField] private EnemyArchetypeConfig _archetypeConfig;
    [SerializeField] private Enemy_ScriptableObject _enemyConfig;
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
    private bool _forceLegacyMode;
    [Header("Настройки патрулирования")]
    [Tooltip("Если заданы ручные точки, враг будет ходить по ним. Если пусто - использует точки комнаты.")]
    [SerializeField] private Transform[] _manualPatrolPoints;

    [Header("Стан от уязвимой точки")]
    [SerializeField] private WeakPoint _stunWeakPoint;
    [SerializeField, Min(0.01f)] private float _weakPointStunDuration = 2f;
    [Tooltip("На сколько процентов уменьшить скорость передвижения после стана от уязвимой точки.")]
    [SerializeField, Range(0f, 100f)] private float _weakPointMoveSpeedReductionPercent;

    // Свойства
    public BehaviorState currentState;
    public BehaviorState CurrentState => _stateMachine?.CurrentState;
    public BehaviorStateMachine DebugStateMachine => _stateMachine;
    public AwarenessMeter DebugAwarenessMeter => _awarenessMeter;
    public bool IsUsingModularConfig => _builtGraph != null;
    public IHealth Health => _health;
    public EnemyMovement Movement => _enemyMovement;
    public Enemy_ScriptableObject EnemyConfig => _enemyConfig;
    public EnemyArchetypeConfig ArchetypeConfig => _archetypeConfig;
    public IEnemyArchetypeMetadata ArchetypeMetadata => (IEnemyArchetypeMetadata)_archetypeConfig ?? _enemyConfig;
    public WeakPoint StunWeakPoint => _stunWeakPoint;
    public bool UseRootMotion => useRootMotion;
    public bool IsEngagedWithPlayer =>
        _builtGraph != null
            ? _builtGraph.IsEngaged(CurrentState)
            : CurrentState is CheckState ||
              CurrentState is AlertState ||
              CurrentState is ChasingState ||
              CurrentState is AttackState ||
              CurrentState is BorzoiGrenadeAttackState ||
              CurrentState is BorzoiRetreatState ||
              CurrentState is MeleeAttackState ||
              CurrentState is MeleeChargeState ||
              CurrentState is SearchingState;

    [Inject]
    public void Construct(IHealth health) => _health = health;

    private void Awake()
    {
        // Автоматический поиск компонентов, если не заданы в Inspector
        if (!_animator) _animator = GetComponent<Animator>();
        if (!_navMeshAgent) _navMeshAgent = GetComponent<NavMeshAgent>();
        if (!_rb) _rb = GetComponent<Rigidbody>();
        if (!_weaponController) _weaponController = GetComponent<WeaponController>();
        if (!_enemyAnimator) _enemyAnimator = GetComponent<EnemyAnimator>(); 
        _linkTraverser = GetComponent<EnemyLinkTraverser>();
        _sensors = GetComponents<Sensor>();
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

        if (_archetypeConfig == null && _enemyConfig != null)
        {
            _awarenessMeter = new AwarenessMeter(_sensors, _enemyConfig);
            _awarenessMeter.Initialize();
            _awarenessMeter.ApplyCalmSensorParams();
        }
        
        if (_linkTraverser != null)
        {
            _linkTraverser.Initialize(_navMeshAgent, _enemyAnimator, _enemyMovement);
        }
    }

    private void Start()
    {
        if (_archetypeConfig != null && !_forceLegacyMode)
        {
            InitializeModular();
        }
        else
        {
            if (_awarenessMeter == null && _enemyConfig != null)
            {
                _awarenessMeter = new AwarenessMeter(_sensors, _enemyConfig);
                _awarenessMeter.Initialize();
                _awarenessMeter.ApplyCalmSensorParams();
            }

            InitializeLegacy();
        }

        if (_enemyGetData != null) _enemyGetData.RoomCheck();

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
            _rb,
            _weaponController,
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
            _health,
            _archetypeConfig);

        var graph = new EnemyGraphBuilder();

        var disabledState = new DisabledState(_animator, _enemyMovement);
        var stunnedState = new StunnedState(_enemyAnimator, _enemyMovement, transform);
        var deathState = new EnemyDeathState(_enemyAnimator, _enemyMovement, _animator, _archetypeConfig);

        graph.RegisterForcedState(disabledState);
        graph.RegisterForcedState(stunnedState);
        graph.RegisterForcedState(deathState);

        List<EnemyModuleConfig> orderedModules = _archetypeConfig.GetOrderedModules();
        for (int i = 0; i < orderedModules.Count; i++)
            orderedModules[i].Install(graph, _context);

        if (_context.TryGetService(out AwarenessMeter modularMeter))
            _awarenessMeter = modularMeter;

        _builtGraph = graph.Build();
        _stateMachine = _builtGraph.StateMachine;
    }

    private void InitializeLegacy()
    {
        // Инициализация стейтов (легаси-фолбэк на время миграции)
        var defaultState = new DefaultState(_sensors, transform, _enemyMovement);
        var alertState = new AlertState(_enemyMovement, _enemyAnimator, _sensors, _audioManager, 1.5f);
        
        var chasingState = new ChasingState(
            _sensors, 
            transform, 
            _enemyNavMeshActions,
            _enemyMemory, 
            _enemyConfig, 
            _enemyAnimator, 
            _audioManager,
            _linkTraverser
        );
        
        var patrolState = new PatrolState(
            _sensors, transform, _enemyMovePatterns, _enemyMovement, 
            _enemyGetData, _navMeshAgent, _enemyConfig,
            _manualPatrolPoints,
            _linkTraverser
        );
        
        BehaviorState attackState;
        System.Func<bool> canStartAttack;
        System.Func<bool> canLeaveAttack;
        MeleeChargeState chargeState = null;
        var grenadeLauncher = GetComponent<BorzoiGrenadeLauncher>();
        BorzoiGrenadeAttackState grenadeState = null;
        BorzoiRetreatState retreatState = null;
        if (grenadeLauncher != null)
        {
            var vision = GetComponent<VisualSensor>();
            grenadeState = new BorzoiGrenadeAttackState(grenadeLauncher, vision,
                _enemyMovement, _enemyAnimator, _animator);
            retreatState = new BorzoiRetreatState(grenadeLauncher, vision, _enemyMovement,
                _navMeshAgent, _enemyMemory, _enemyConfig.AttackRangeMin);
        }

        if (_enemyConfig.attackType == Enemy_ScriptableObject.AttackType.Melee)
        {
            var hitbox = GetComponentInChildren<MeleeHitbox>(true);
            if (hitbox == null) Debug.LogError("Melee Enemy requires a MeleeHitbox on its weapon.", this);
            var melee = new MeleeAttackState(_sensors, transform, _enemyMovement, _enemyAnimator,
                _enemyConfig, hitbox, grenadeLauncher, retreatState);
            attackState = melee;
            canStartAttack = () => hitbox != null && hitbox.isActiveAndEnabled && chasingState.PlayerInAttackRange();
            canLeaveAttack = melee.PlayerOutOfAttackRange;
            if (_enemyConfig.EnableCharge)
            {
                var body = GetComponent<CapsuleCollider>();
                if (body != null)
                {
                    chargeState = new MeleeChargeState(this, _sensors, _enemyMovement,
                        _enemyAnimator, _enemyConfig, body, _enemyMemory);
                }
                else
                {
                    Debug.LogError("Charge requires a CapsuleCollider on the enemy root.", this);
                }
            }
        }
        else
        {
            var ranged = new AttackState(_sensors, transform, _enemyMovement, _enemyAnimator, _enemyConfig);
            attackState = ranged;
            canStartAttack = chasingState.PlayerInAttackRange;
            canLeaveAttack = ranged.PlayerOutOfAttackRange;
        }
        
        var searchingState = new SearchingState(
            _sensors, transform, _enemyMovePatterns, _enemyMovement, 
            _enemyMemory, _navMeshAgent, _enemyConfig
        );
        
        var checkState = new CheckState(
            _sensors, transform, _enemyMovePatterns, _enemyMovement, 
            _enemyConfig, _audioManager
        );
        
        var disabledState = new DisabledState(_animator, _enemyMovement);
        var stunnedState = new StunnedState(_enemyAnimator, _enemyMovement, transform);
        var deathState = new EnemyDeathState(_enemyAnimator, _enemyMovement, _animator, _enemyConfig);

        if (chargeState != null)
        {
            System.Func<bool> openingCharge = () =>
                _awarenessMeter.IsChasing() && chargeState.CanStartOnFirstSight();
            defaultState.AddTransition(chargeState, openingCharge);
            patrolState.AddTransition(chargeState, openingCharge);
            checkState.AddTransition(chargeState, openingCharge);
            searchingState.AddTransition(chargeState, openingCharge);
            alertState.AddTransition(chargeState, openingCharge);
            chasingState.AddTransition(chargeState, openingCharge);
            chasingState.AddTransition(chargeState, chargeState.CanStart);
            chargeState.AddTransition(chasingState, () => chargeState.IsFinished);
        }

        // Переходы
        defaultState.AddTransition(alertState, _awarenessMeter.IsChasing);
        patrolState.AddTransition(alertState, _awarenessMeter.IsChasing);
        checkState.AddTransition(alertState, _awarenessMeter.IsChasing);
        checkState.AddTransition(patrolState, checkState.CheckEnd);
        alertState.AddTransition(chasingState, alertState.IsAnimationFinished);
        patrolState.AddTransition(checkState, _awarenessMeter.IsAlerted);
        defaultState.AddTransition(patrolState, defaultState.IsPatroling);
        chasingState.AddTransition(searchingState, _awarenessMeter.IsPlayerLost,
            retreatState != null ? retreatState.AllowRetreat : null);
        if (grenadeState != null)
        {
            chasingState.AddTransition(grenadeState, grenadeState.CanEnter);
            grenadeState.AddTransition(chasingState, grenadeState.CanLeave);
        }
        chasingState.AddTransition(attackState, canStartAttack);
        if (retreatState != null)
        {
            chasingState.AddTransition(retreatState, retreatState.CanEnter);
            grenadeState.GrenadeThrown += retreatState.AllowRetreat;
            if (attackState is MeleeAttackState melee)
            {
                melee.SwingCompleted += retreatState.AllowRetreat;
                melee.AddTransition(retreatState, () => melee.CanRetreat && retreatState.CanEnter());
            }
            retreatState.AddTransition(grenadeState, () => retreatState.IsFinished && grenadeState.CanEnter());
            retreatState.AddTransition(chasingState, () => retreatState.IsFinished);
        }
        attackState.AddTransition(chasingState, canLeaveAttack);
        searchingState.AddTransition(patrolState, searchingState.SearchingEnd);
        searchingState.AddTransition(alertState, _awarenessMeter.IsChasing);

        var forcedStates = new List<BehaviorForcedState> {disabledState, stunnedState, deathState};
        _stateMachine = new BehaviorStateMachine(defaultState, forcedStates);

        if (_stunWeakPoint != null)
            _stunWeakPoint.ThresholdReached += StunFromWeakPoint;
    }

    private void OnDestroy()
    {
        if (_health != null)
        {
            _health.OnDeath -= DeathState;
            _health.OnHealthChanged -= HandleHealthChanged;
        }

        _context?.Dispose();

        if (_stunWeakPoint != null)
            _stunWeakPoint.ThresholdReached -= StunFromWeakPoint;
    }

    public void TriggerWeakPointStun(float stunDuration, float moveSpeedReductionPercent)
    {
        if (!isActiveAndEnabled || (_health != null && _health.IsDead)) return;

        _pendingWeakPointSpeedReductionPercent = moveSpeedReductionPercent;
        StunnedState stunned = _stateMachine.GetForcedState<StunnedState>();
        if (stunned != null)
        {
            stunned.Completed -= ApplyWeakPointSpeedReduction;
            stunned.Completed += ApplyWeakPointSpeedReduction;
        }

        StunnedState(Vector3.zero, Mathf.Max(0.01f, stunDuration));
    }

    private void StunFromWeakPoint()
    {
        TriggerWeakPointStun(_weakPointStunDuration, _weakPointMoveSpeedReductionPercent);
    }

    private void ApplyWeakPointSpeedReduction()
    {
        StunnedState stunned = _stateMachine.GetForcedState<StunnedState>();
        if (stunned != null)
            stunned.Completed -= ApplyWeakPointSpeedReduction;

        _enemyMovement.SpeedMultiplier = 1f - Mathf.Clamp01(_pendingWeakPointSpeedReductionPercent / 100f);
    }

    private void OnDisable()
    {
        if (CurrentState is IEnemyPauseAwareState)
            CurrentState.Exit();
    }

    private void OnEnable()
    {
        if (CurrentState is IEnemyPauseAwareState)
            CurrentState.Enter();
    }

    void Update()
    {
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

        if (_context != null)
        {
            IReadOnlyList<IEnemyTickable> tickables = _context.Tickables;
            for (int i = 0; i < tickables.Count; i++)
                tickables[i].Tick();
        }
        else
        {
            _awarenessMeter?.Update();
        }

        currentState = _stateMachine.CurrentState;
    }

    void OnAnimatorMove()
    {
        _enemyAnimator.OnAnimatorMove();
    }

    // Остальные методы (Jump, LinkTester, DisabledState и т.д.) без изменений
    public void DeathState()
    {
        _linkTraverser?.CancelTraversal();
        _stateMachine.ForseChangeState<EnemyDeathState>();
    }

    public void DisableState(float? duration = null)
    {
        _linkTraverser?.CancelTraversal();
        _stateMachine.ForseChangeState<DisabledState>(duration);
    }

    public void DisableAgent(float? duration = null) => DisableState(duration);

    public void OnEmpHit(Vector3 impactDirection, float duration) => StunnedState(impactDirection, duration);

    public void StunnedState(Vector3 direction, float? duration = null)
    {
        if (!(_stateMachine.CurrentState is StunnedState))
        {
            _linkTraverser?.CancelTraversal();
            _stateMachine.GetForcedState<StunnedState>().SetDirection(direction);
            _stateMachine.ForseChangeState<StunnedState>(duration);
        }
    }
    public void SetManualPatrolPoints(Transform[] patrolPoints)
    {
        _manualPatrolPoints = patrolPoints;
    }

    /// <summary>
    /// QA/Debug helper: call right after Instantiate (before Start) to compare Legacy vs Modular behavior.
    /// </summary>
    public void DebugForceLegacyMode()
    {
        _forceLegacyMode = true;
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
