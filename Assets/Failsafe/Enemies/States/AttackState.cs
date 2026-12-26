using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.Damage.Implementation;
using UnityEngine;

public readonly struct RangedAttackSettings
{
    public readonly float AttackRangeMax;
    public readonly float AttackDelay;
    public readonly float AttackDuration;
    public readonly float AttackCooldown;
    public readonly bool RequireVision;

    public RangedAttackSettings(
        float attackRangeMax,
        float attackDelay,
        float attackDuration,
        float attackCooldown,
        bool requireVision = true)
    {
        AttackRangeMax = attackRangeMax;
        AttackDelay = attackDelay;
        AttackDuration = attackDuration;
        AttackCooldown = attackCooldown;
        RequireVision = requireVision;
    }
}

public class AttackState : BehaviorState
{
    private enum Phase { Delay, Attack, Cooldown } 
    
    private readonly Sensor[] _sensors;
    private readonly Transform _transform;
    private readonly Enemy_ScriptableObject _enemyConfig;
    private readonly RangedAttackSettings _settings;
    private readonly EnemyMovement _movement;
    private readonly EnemyAnimator _enemyAnimator;
    private readonly TargetTracker _targetTracker;
    private WeaponController _weaponController; 

    private Vector3? _targetAimPosition;
    private Phase _phase = Phase.Delay;
    private float _phaseTimer = 0f;
    private float _distanceToPlayer;
    private bool _wasReloading;

    private float AttackRangeMax => _enemyConfig != null ? _enemyConfig.AttackRangeMax : _settings.AttackRangeMax;
    private float AttackDelay => _enemyConfig != null ? _enemyConfig.AttackDelay : _settings.AttackDelay;
    private float AttackDuration => _enemyConfig != null ? _enemyConfig.AttackDuration : _settings.AttackDuration;
    private float AttackCooldown => _enemyConfig != null ? _enemyConfig.AttackCooldown : _settings.AttackCooldown;
    private bool RequireVision => _enemyConfig != null || _settings.RequireVision;

    public AttackState(Sensor[] sensors, Transform currentTransform, EnemyMovement movement,
        EnemyAnimator enemyAnimator, Enemy_ScriptableObject enemyConfig)
        : this(
            sensors,
            null,
            currentTransform,
            movement,
            enemyAnimator,
            enemyConfig != null
                ? new RangedAttackSettings(
                    enemyConfig.AttackRangeMax,
                    enemyConfig.AttackDelay,
                    enemyConfig.AttackDuration,
                    enemyConfig.AttackCooldown,
                    requireVision: true)
                : new RangedAttackSettings(15f, 1f, 5f, 4f, requireVision: true))
    {
        _enemyConfig = enemyConfig;
    }

    public AttackState(
        Sensor[] sensors,
        TargetTracker targetTracker,
        Transform currentTransform,
        EnemyMovement movement,
        EnemyAnimator enemyAnimator,
        RangedAttackSettings settings)
    {
        _sensors = sensors;
        _targetTracker = targetTracker;
        _transform = currentTransform;
        _movement = movement;
        _enemyAnimator = enemyAnimator;
        _settings = settings;
    }

    public bool PlayerOutOfAttackRange()
    {
        return _phase == Phase.Delay && (!_targetAimPosition.HasValue || _distanceToPlayer > AttackRangeMax);
    }

    public override void Enter()
    {
        base.Enter();
        _movement.Stop();
        
        if (_weaponController == null)
            _weaponController = _transform.GetComponent<WeaponController>();
        
        ResetTargetLock();
        _phase = Phase.Delay;
        _phaseTimer = 0f;
        
        if (_weaponController != null && _weaponController.IsReloading)
        {
            _wasReloading = true;
            _enemyAnimator.SetAttacking(false); 
        }
        else
        {
            _wasReloading = false;
            _enemyAnimator.StartAttacking(); 
        }
    }

    public override void Update()
    {
        UpdateTargetFromSensors();

        bool isReloading = _weaponController != null && _weaponController.IsReloading;

        if (isReloading)
        {
            if (!_wasReloading) 
            {
                _enemyAnimator.StartReloading();
                _wasReloading = true;
            }
            
            if (_targetAimPosition.HasValue) 
                _movement.LookAt(_targetAimPosition.Value);
            
            return; 
        }

        if (_wasReloading)
        {
            _enemyAnimator.StartAttacking();
            _wasReloading = false;
        }

        if (!_targetAimPosition.HasValue || _distanceToPlayer > AttackRangeMax)
        {
            CancelCombatToDelay();
            return;
        }

        _phaseTimer += Time.deltaTime;
        Vector3 aimPosition = _targetAimPosition.Value;
        _movement.LookAt(aimPosition);

        switch (_phase)
        {
            case Phase.Delay:
                if (_phaseTimer >= AttackDelay) EnterAttackPhase();
                break;

            case Phase.Attack:
                if (_weaponController != null)
                {
                    if (_weaponController.TryShoot(aimPosition))
                    {
                        if (!_weaponController.weaponStrategy.isContinuousFire)
                            _enemyAnimator.PlayAttackTrigger();
                    }
                }
                if (_phaseTimer >= AttackDuration) EnterCooldownPhase();
                break;

            case Phase.Cooldown:
                if (_phaseTimer >= AttackCooldown) EnterDelayPhase();
                break;
        }
    }

    public override void Exit()
    {
        base.Exit();
        if (_weaponController != null) _weaponController.StopShooting();
        
        _enemyAnimator.ClearCombat(); 
        ResetTargetLock();
    }

    private void EnterAttackPhase()
    {
        _phase = Phase.Attack;
        _phaseTimer = 0f;
    }

    private void EnterCooldownPhase()
    {
        _phase = Phase.Cooldown;
        _phaseTimer = 0f;
        
        if (_weaponController != null) _weaponController.StopShooting();
        _enemyAnimator.StopAttacking(); 
    }

    private void EnterDelayPhase()
    {
        _phase = Phase.Delay;
        _phaseTimer = 0f;
        _enemyAnimator.StartAttacking(); 
    }

    private void CancelCombatToDelay()
    {
        if (_weaponController != null) _weaponController.StopShooting();
        
        _enemyAnimator.ClearCombat(); 
        _phase = Phase.Delay;
        _phaseTimer = 0f;
        ResetTargetLock();
    }

    private void UpdateTargetFromSensors()
    {
        if (_targetTracker != null)
        {
            _targetTracker.Refresh();
            if (_targetTracker.TryGetAttackTarget(RequireVision, out _, out Vector3 aimPos, out _))
            {
                _targetAimPosition = aimPos;
                _distanceToPlayer = Vector3.Distance(_transform.position, aimPos);
                return;
            }

            ResetTargetLock();
            _distanceToPlayer = float.PositiveInfinity;
            return;
        }

        VisualSensor visual = null;
        for (int i = 0; i < _sensors.Length; i++)
        {
            if (_sensors[i] is VisualSensor v && v.IsActivated()) { visual = v; break; }
        }

        if (visual == null) { ResetTargetLock(); _distanceToPlayer = float.PositiveInfinity; return; }

        Transform targetPoint = visual.GetBestVisiblePointWithChestOverride();

        if (targetPoint == null) { ResetTargetLock(); _distanceToPlayer = float.PositiveInfinity; return; }
        
        _targetAimPosition = targetPoint.position;
        _distanceToPlayer = Vector3.Distance(_transform.position, targetPoint.position);
    }

    private void ResetTargetLock()
    {
        _targetAimPosition = null; 
    }
}