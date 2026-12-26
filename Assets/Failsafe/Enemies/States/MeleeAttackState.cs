using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

public readonly struct MeleeAttackSettings
{
    public readonly float AttackRangeMin;
    public readonly float AttackRangeMax;
    public readonly float AttackDelay;
    public readonly float AttackCooldown;
    public readonly float RecoilDuration;
    public readonly float StepDistance;
    public readonly float StepSpeed;
    public readonly float StepStoppingDistance;
    public readonly bool RequireVision;

    public MeleeAttackSettings(
        float attackRangeMin,
        float attackRangeMax,
        float attackDelay,
        float attackCooldown,
        float recoilDuration,
        float stepDistance,
        float stepSpeed,
        float stepStoppingDistance,
        bool requireVision = true)
    {
        AttackRangeMin = attackRangeMin;
        AttackRangeMax = attackRangeMax;
        AttackDelay = attackDelay;
        AttackCooldown = attackCooldown;
        RecoilDuration = recoilDuration;
        StepDistance = stepDistance;
        StepSpeed = stepSpeed;
        StepStoppingDistance = stepStoppingDistance;
        RequireVision = requireVision;
    }
}

public class MeleeAttackState : BehaviorState, IEnemyPauseAwareState
{
    private enum Phase { Delay, Swing, Recoil, Cooldown }
    private const float CounterattackWindupSpeed = 2f;

    private readonly Sensor[] _sensors;
    private readonly TargetTracker _targetTracker;
    private readonly Transform _transform;
    private readonly EnemyMovement _movement;
    private readonly EnemyAnimator _animator;
    private readonly Enemy_ScriptableObject _config;
    private readonly MeleeAttackSettings _settings;
    private readonly MeleeHitbox _hitbox;
    private readonly MeleeCombatRuntime _combatRuntime;
    private readonly BorzoiGrenadeLauncher _grenadeLauncher;
    private readonly BorzoiRetreatState _retreatState;
    private Vector3? _targetPosition;
    private Phase _phase;
    private float _timer;
    private bool _directionLocked;
    private bool _fastWindup;
    private bool _stepActive;
    private Vector3 _previousStepPosition;
    private float _stepDistanceMoved;
    private float _previousStoppingDistance;

    // Легаси-конструктор (сохранён на время миграции)
    public MeleeAttackState(Sensor[] sensors, Transform transform, EnemyMovement movement,
        EnemyAnimator animator, Enemy_ScriptableObject config, MeleeHitbox hitbox,
        BorzoiGrenadeLauncher grenadeLauncher = null, BorzoiRetreatState retreatState = null)
        : this(
            sensors,
            null,
            transform,
            movement,
            animator,
            config != null
                ? new MeleeAttackSettings(
                    config.AttackRangeMin,
                    config.AttackRangeMax,
                    config.AttackDelay,
                    config.AttackCooldown,
                    config.MeleeRecoilDuration,
                    config.MeleeStepDistance,
                    config.MeleeStepSpeed,
                    config.MeleeStepStoppingDistance,
                    requireVision: true)
                : new MeleeAttackSettings(1.5f, 1.9f, 0f, 1f, 0.15f, 0f, 1.6f, 1.05f, requireVision: true),
            hitbox,
            null)
    {
        _config = config;
        _grenadeLauncher = grenadeLauncher;
        _retreatState = retreatState;
    }

    // Чистый модульный конструктор — не знает о конкретных врагах (Borzoi и др.)
    public MeleeAttackState(
        Sensor[] sensors,
        TargetTracker targetTracker,
        Transform transform,
        EnemyMovement movement,
        EnemyAnimator animator,
        MeleeAttackSettings settings,
        MeleeHitbox hitbox,
        MeleeCombatRuntime combatRuntime)
    {
        _sensors = sensors;
        _targetTracker = targetTracker;
        _transform = transform;
        _movement = movement;
        _animator = animator;
        _settings = settings;
        _hitbox = hitbox;
        _combatRuntime = combatRuntime;
    }

    private float AttackRangeMin => _config != null ? _config.AttackRangeMin : _settings.AttackRangeMin;
    private float AttackRangeMax => _config != null ? _config.AttackRangeMax : _settings.AttackRangeMax;
    private float AttackDelay => _config != null ? _config.AttackDelay : _settings.AttackDelay;
    private float AttackCooldown => _config != null ? _config.AttackCooldown : _settings.AttackCooldown;
    private float MeleeRecoilDuration => _config != null ? _config.MeleeRecoilDuration : _settings.RecoilDuration;
    private float MeleeStepDistance => _config != null ? _config.MeleeStepDistance : _settings.StepDistance;
    private float MeleeStepSpeed => _config != null ? _config.MeleeStepSpeed : _settings.StepSpeed;
    private float MeleeStepStoppingDistance => _config != null ? _config.MeleeStepStoppingDistance : _settings.StepStoppingDistance;
    private bool RequireVision => _config != null || _settings.RequireVision;

    private float CombatRange => Mathf.Max(AttackRangeMin, AttackRangeMax);

    public bool CanRetreat => _phase == Phase.Cooldown;

    public event System.Action SwingCompleted;

    public bool PlayerOutOfAttackRange() => _phase == Phase.Delay && !TargetInRange();

    public override void Enter()
    {
        base.Enter();
        _hitbox.EndSwing();
        _phase = Phase.Delay;
        _timer = 0f;
        _directionLocked = false;
        UpdateTarget();
        _animator.CancelMeleeAttack();
        _animator.MeleeWindowOpened += OpenHitWindow;
        _animator.MeleeWindowClosed += CloseHitWindow;
        _animator.MeleeAttackFinished += FinishSwing;
        _hitbox.ObstacleHit += Recoil;
        _animator.StartAttacking();
        bool counterattack = _combatRuntime != null
            ? _combatRuntime.ShouldUseFastWindup()
            : _retreatState?.HasRetreatedSinceLastAttack == true;
        if ((counterattack || AttackDelay <= 0f) && TargetInRange())
            StartSwing(counterattack);
        else
            _movement.Stop();
    }

    public override void Update()
    {
        UpdateTarget();
        if (!_directionLocked && _targetPosition.HasValue)
            _movement.LookAt(_targetPosition.Value);

        if (_phase == Phase.Swing)
        {
            UpdateStep();
            return;
        }
        _timer += Time.deltaTime;

        if (_phase == Phase.Recoil)
        {
            if (_timer >= MeleeRecoilDuration)
            {
                _animator.FinishMeleeRecoil();
                EnterCooldown();
            }
            return;
        }

        if (_phase == Phase.Cooldown)
        {
            float cooldownMultiplier = _combatRuntime != null
                ? _combatRuntime.GetEffectiveCooldownMultiplier()
                : (_grenadeLauncher?.MeleeCooldownMultiplier ?? 1f);
            if (_timer < AttackCooldown * cooldownMultiplier) return;
            _phase = Phase.Delay;
            _timer = 0f;
        }
        if (TargetInRange() && _timer >= AttackDelay)
            StartSwing();
    }

    public override void Exit()
    {
        StopStep();
        ResetWindupSpeed();
        _animator.MeleeWindowOpened -= OpenHitWindow;
        _animator.MeleeWindowClosed -= CloseHitWindow;
        _animator.MeleeAttackFinished -= FinishSwing;
        _hitbox.ObstacleHit -= Recoil;
        _hitbox.EndSwing();
        _animator.CancelMeleeAttack();
        _targetPosition = null;
        base.Exit();
    }

    private void OpenHitWindow()
    {
        if (_phase != Phase.Swing || _directionLocked) return;
        _directionLocked = true;
        StopStep();
        ResetWindupSpeed();
        _hitbox.OpenWindow();
    }

    private void CloseHitWindow()
    {
        if (_phase == Phase.Swing) _hitbox.CloseWindow();
    }

    private void Recoil(float secondsBeforeCurrentPose)
    {
        if (_phase != Phase.Swing) return;
        StopStep();
        _hitbox.EndSwing();
        _phase = Phase.Recoil;
        _timer = 0f;
        _directionLocked = true;
        _animator.PlayMeleeRecoil(secondsBeforeCurrentPose);
    }

    private void FinishSwing()
    {
        if (_phase != Phase.Swing) return;
        StopStep();
        _hitbox.EndSwing();
        ResetWindupSpeed();
        EnterCooldown();
        _combatRuntime?.NotifySwingCompleted();
        SwingCompleted?.Invoke();
    }

    private void EnterCooldown()
    {
        _phase = Phase.Cooldown;
        _timer = 0f;
        _directionLocked = false;
    }

    private bool TargetInRange() => _targetPosition.HasValue &&
        Vector3.Distance(_transform.position, _targetPosition.Value) <= CombatRange;

    private void StartSwing(bool fastWindup = false)
    {
        _phase = Phase.Swing;
        _directionLocked = false;
        _fastWindup = fastWindup;
        if (_fastWindup)
            _animator.SetMeleeWindupSpeed(CounterattackWindupSpeed);

        if (_combatRuntime != null)
        {
            _hitbox.BeginSwingWithDamage(
                _combatRuntime.GetEffectiveDamage(),
                _combatRuntime.GetExtraSwingEffects());
        }
        else
        {
            _hitbox.BeginSwing(
                _grenadeLauncher?.MeleeDamageMultiplier ?? 1f,
                _grenadeLauncher?.DefensiveMeleeEffects);
        }

        _animator.PlayAttackTrigger();

        if (MeleeStepDistance <= 0f || MeleeStepSpeed <= 0f)
        {
            _movement.Stop();
            return;
        }

        _previousStepPosition = _transform.position;
        _stepDistanceMoved = 0f;
        _previousStoppingDistance = _movement.StoppingDistance;
        _movement.StoppingDistance = Mathf.Clamp(
            MeleeStepStoppingDistance, 0f, AttackRangeMin);
        _stepActive = true;
        UpdateStep();
    }

    private void ResetWindupSpeed()
    {
        if (!_fastWindup) return;
        _animator.SetMeleeWindupSpeed(1f);
        _fastWindup = false;
    }

    private void UpdateStep()
    {
        if (!_stepActive) return;

        _stepDistanceMoved += Vector3.Distance(_previousStepPosition, _transform.position);
        _previousStepPosition = _transform.position;
        float remainingDistance = MeleeStepDistance - _stepDistanceMoved;
        if (!_targetPosition.HasValue || remainingDistance <= 0f)
        {
            StopStep();
            return;
        }

        float speed = Mathf.Min(MeleeStepSpeed,
            remainingDistance / Mathf.Max(0.001f, Time.deltaTime));
        _movement.MoveTo(_targetPosition.Value, speed);
    }

    private void StopStep()
    {
        _movement.Stop();
        if (!_stepActive) return;

        _movement.StoppingDistance = _previousStoppingDistance;
        _stepActive = false;
    }

    private void UpdateTarget()
    {
        _targetPosition = null;
        if (_targetTracker != null)
        {
            _targetTracker.Refresh();
            if (_targetTracker.TryGetAttackTarget(RequireVision, out Vector3 navPos, out _, out _))
                _targetPosition = navPos;
            return;
        }

        foreach (var sensor in _sensors)
        {
            if (sensor is VisualSensor visual && visual.IsActivated() && visual.Target != null)
            {
                _targetPosition = visual.Target.position;
                break;
            }
        }
    }
}
