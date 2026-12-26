using System.Collections.Generic;
using Failsafe.Enemies.Modular;
using Failsafe.Enemies.Sensors;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;

public readonly struct ChargeSettings
{
    public readonly bool Enabled;
    public readonly float MinRange;
    public readonly float MaxRange;
    public readonly float PrepareDuration;
    public readonly float Speed;
    public readonly float TurnSpeed;
    public readonly float Distance;
    public readonly float RecoveryDuration;
    public readonly float Cooldown;
    public readonly float WallStunDuration;
    public readonly EffectBundle HitEffects;
    public readonly LayerMask ObstacleLayers;
    public readonly LayerMask TargetLayers;
    public readonly LayerMask PushableLayers;
    public readonly float PushMaxMass;
    public readonly float PushMaxSize;
    public readonly float PushSpeed;
    public readonly bool RequireVision;

    public ChargeSettings(
        bool enabled,
        float minRange,
        float maxRange,
        float prepareDuration,
        float speed,
        float turnSpeed,
        float distance,
        float recoveryDuration,
        float cooldown,
        float wallStunDuration,
        EffectBundle hitEffects,
        LayerMask obstacleLayers,
        LayerMask targetLayers,
        LayerMask pushableLayers,
        float pushMaxMass,
        float pushMaxSize,
        float pushSpeed,
        bool requireVision = true)
    {
        Enabled = enabled;
        MinRange = minRange;
        MaxRange = maxRange;
        PrepareDuration = prepareDuration;
        Speed = speed;
        TurnSpeed = turnSpeed;
        Distance = distance;
        RecoveryDuration = recoveryDuration;
        Cooldown = cooldown;
        WallStunDuration = wallStunDuration;
        HitEffects = hitEffects;
        ObstacleLayers = obstacleLayers;
        TargetLayers = targetLayers;
        PushableLayers = pushableLayers;
        PushMaxMass = pushMaxMass;
        PushMaxSize = pushMaxSize;
        PushSpeed = pushSpeed;
        RequireVision = requireVision;
    }
}

public class MeleeChargeState : BehaviorState, IEnemyPauseAwareState
{
    private enum Phase { Prepare, Dash, Brake, WallStun }

    private struct Contact
    {
        public Collider Collider;
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
        public bool IsWall;
        public bool IsObstacle;
        public Rigidbody PushBody;
    }

    private const float ContactSkin = 0.02f;
    private const float ContactTolerance = 0.05f;
    private const float BlockedMovementGrace = 0.15f;
    private readonly Enemy _owner;
    private readonly Sensor[] _sensors;
    private readonly TargetTracker _targetTracker;
    private readonly EnemyMovement _movement;
    private readonly EnemyAnimator _animator;
    private readonly Enemy_ScriptableObject _config;
    private readonly ChargeSettings _settings;
    private readonly CapsuleCollider _bodyCollider;
    private readonly EnemyMemory _memory;
    private readonly EffectApplicationServiceResolver _effectResolver;
    private readonly Collider[] _overlaps = new Collider[16];
    private readonly RaycastHit[] _sweepHits = new RaycastHit[16];
    private readonly List<Contact> _pushContacts = new List<Contact>();
    private readonly HashSet<Rigidbody> _pushedBodies = new HashSet<Rigidbody>();
    private Phase _phase;
    private Vector3 _direction;
    private float _phaseTime;
    private float _nextChargeTime;
    private float _distanceMoved;
    private float _dashDistance;
    private float _dashSpeed;
    private float _brakeSpeed;
    private float _blockedTime;
    private bool _directMovementActive;
    private bool _hasHitPlayer;
    private bool _wasInterrupted;
    private bool _startRequested;
    private bool _hasStartedCharge;

    private bool ChargeEnabled => _config != null ? _config.EnableCharge : _settings.Enabled;
    private float ChargeMinRange => _config != null ? _config.ChargeMinRange : _settings.MinRange;
    private float ChargeMaxRange => _config != null ? _config.ChargeMaxRange : _settings.MaxRange;
    private float ChargePrepareDuration => _config != null ? _config.ChargePrepareDuration : _settings.PrepareDuration;
    private float ChargeSpeed => _config != null ? _config.ChargeSpeed : _settings.Speed;
    private float ChargeTurnSpeed => _config != null ? _config.ChargeTurnSpeed : _settings.TurnSpeed;
    private float ChargeDistance => _config != null ? _config.ChargeDistance : _settings.Distance;
    private float ChargeRecoveryDuration => _config != null ? _config.ChargeRecoveryDuration : _settings.RecoveryDuration;
    private float ChargeCooldown => _config != null ? _config.ChargeCooldown : _settings.Cooldown;
    private float ChargeWallStunDuration => _config != null ? _config.ChargeWallStunDuration : _settings.WallStunDuration;
    private EffectBundle ChargeHitEffects => _config != null ? _config.ChargeHitEffects : _settings.HitEffects;
    private LayerMask ChargeObstacleLayers => _config != null ? _config.ChargeObstacleLayers : _settings.ObstacleLayers;
    private LayerMask ChargeTargetLayers => _config != null ? _config.ChargeTargetLayers : _settings.TargetLayers;
    private LayerMask ChargePushableLayers => _config != null ? _config.ChargePushableLayers : _settings.PushableLayers;
    private float ChargePushMaxMass => _config != null ? _config.ChargePushMaxMass : _settings.PushMaxMass;
    private float ChargePushMaxSize => _config != null ? _config.ChargePushMaxSize : _settings.PushMaxSize;
    private float ChargePushSpeed => _config != null ? _config.ChargePushSpeed : _settings.PushSpeed;
    private bool RequireVision => _config != null || _settings.RequireVision;

    public bool IsFinished { get; private set; }

    public MeleeChargeState(Enemy owner, Sensor[] sensors, EnemyMovement movement,
        EnemyAnimator animator, Enemy_ScriptableObject config, CapsuleCollider bodyCollider,
        EnemyMemory memory = null)
        : this(owner, sensors, null, movement, animator, default, bodyCollider, memory)
    {
        _config = config;
    }

    public MeleeChargeState(Enemy owner, Sensor[] sensors, TargetTracker targetTracker,
        EnemyMovement movement, EnemyAnimator animator, ChargeSettings settings,
        CapsuleCollider bodyCollider, EnemyMemory memory = null)
    {
        _owner = owner;
        _sensors = sensors;
        _targetTracker = targetTracker;
        _movement = movement;
        _animator = animator;
        _settings = settings;
        _bodyCollider = bodyCollider;
        _memory = memory;
        _effectResolver = new EffectApplicationServiceResolver(owner.gameObject);
    }

    public bool CanStart() => RequestStart(false);

    public bool CanStartOnFirstSight()
    {
        _startRequested = false;
        return !_hasStartedCharge && RequestStart(true);
    }

    private bool RequestStart(bool ignoreRange)
    {
        _startRequested = false;
        if (!ChargeEnabled || Time.time < _nextChargeTime ||
            !_owner.isActiveAndEnabled || _owner.Health == null || _owner.Health.IsDead ||
            _bodyCollider == null || !_bodyCollider.enabled || _movement.IsBusy)
            return false;

        if (!TryFindTargetPosition(out Vector3 targetPosition)) return false;

        float distance = Vector3.Distance(_owner.transform.position, targetPosition);
        _startRequested = ignoreRange ||
            (distance >= ChargeMinRange && distance <= ChargeMaxRange);
        return _startRequested;
    }

    public override void Enter()
    {
        base.Enter();
        IsFinished = _wasInterrupted || !_startRequested;
        _wasInterrupted = false;
        _startRequested = false;
        if (IsFinished) return;

        _hasStartedCharge = true;
        if (TryFindTargetPosition(out Vector3 targetPosition))
            _memory?.SetLastKnownPlayerPosition(targetPosition, targetPosition - _owner.transform.position);

        _movement.Stop();
        _phase = Phase.Prepare;
        _phaseTime = 0f;
        _distanceMoved = 0f;
        _blockedTime = 0f;
        _hasHitPlayer = false;
        _pushedBodies.Clear();
        _nextChargeTime = Time.time + Mathf.Max(0f, ChargeCooldown);
        _animator.BeginChargePreparation();
    }

    public override void Update()
    {
        if (IsFinished || Time.deltaTime <= 0f) return;

        switch (_phase)
        {
            case Phase.Prepare:
                UpdatePreparation();
                break;
            case Phase.Dash:
                UpdateDash();
                break;
            case Phase.Brake:
                UpdateBrake();
                break;
            case Phase.WallStun:
                _phaseTime += Time.deltaTime;
                if (_phaseTime >= ChargeWallStunDuration)
                {
                    _animator.IsInStun(false);
                    Finish();
                }
                break;
        }
    }

    public override void Exit()
    {
        _wasInterrupted = !IsFinished;
        EndMovement();
        if (_phase == Phase.WallStun)
            _animator.IsInStun(false);
        _animator.FinishCharge();
        base.Exit();
    }

    private bool TryFindTargetPosition(out Vector3 targetPosition)
    {
        if (_targetTracker != null)
        {
            _targetTracker.Refresh();
            if (_targetTracker.TryGetAttackTarget(RequireVision, out Vector3 navPos, out _, out _))
            {
                targetPosition = navPos;
                return true;
            }

            targetPosition = default;
            return false;
        }

        foreach (Sensor sensor in _sensors)
        {
            if (sensor is VisualSensor visual && visual.IsActivated() &&
                visual.Target != null && visual.SignalSourcePosition.HasValue)
            {
                targetPosition = visual.Target.position;
                return true;
            }
        }

        targetPosition = default;
        return false;
    }

    private void UpdatePreparation()
    {
        if (!TryFindTargetPosition(out Vector3 targetPosition))
        {
            Finish();
            return;
        }

        _memory?.SetLastKnownPlayerPosition(targetPosition, targetPosition - _owner.transform.position);
        _movement.LookAt(targetPosition);
        _phaseTime += Time.deltaTime;
        if (_phaseTime < ChargePrepareDuration) return;

        _direction = targetPosition - _owner.transform.position;
        _direction.y = 0f;
        _dashDistance = Mathf.Min(Mathf.Max(0f, ChargeDistance), _direction.magnitude + 1.5f);
        _dashSpeed = Mathf.Max(0f, ChargeSpeed * _movement.SpeedMultiplier);
        if (_direction.sqrMagnitude < 0.001f || _dashDistance <= 0f ||
            _dashSpeed <= 0f || !_movement.BeginDirectMovement())
        {
            Finish();
            return;
        }

        _direction.Normalize();
        _owner.transform.rotation = Quaternion.LookRotation(_direction);
        _directMovementActive = true;
        _phase = Phase.Dash;
        _phaseTime = 0f;
        _animator.PlayChargeDash();
    }

    private void UpdateDash()
    {
        if (TryFindTargetPosition(out Vector3 targetPosition))
        {
            Vector3 targetDirection = targetPosition - _owner.transform.position;
            targetDirection.y = 0f;
            _memory?.SetLastKnownPlayerPosition(targetPosition, targetDirection);
            if (targetDirection.sqrMagnitude > 0.001f && Vector3.Dot(_direction, targetDirection) > 0f)
            {
                _direction = Vector3.RotateTowards(_direction, targetDirection.normalized,
                    Mathf.Max(0f, ChargeTurnSpeed) * Mathf.Deg2Rad * Time.deltaTime, 0f);
                _owner.transform.rotation = Quaternion.LookRotation(_direction);
            }
        }

        float distance = Mathf.Min(_dashSpeed * Time.deltaTime, _dashDistance - _distanceMoved);
        MoveDistance(Mathf.Max(0f, distance));
        if (_phase == Phase.Dash && _distanceMoved >= _dashDistance - 0.001f)
            BeginBrake(_dashSpeed);
    }

    private void UpdateBrake()
    {
        float duration = Mathf.Max(0.001f, ChargeRecoveryDuration);
        float middleTime = _phaseTime + Time.deltaTime * 0.5f;
        _phaseTime += Time.deltaTime;
        float speed = _brakeSpeed * (1f - Mathf.Clamp01(middleTime / duration));
        float remainingDistance = Mathf.Max(0f, ChargeDistance - _distanceMoved);
        if (_directMovementActive)
            MoveDistance(Mathf.Min(speed * Time.deltaTime, remainingDistance));

        if (_phase == Phase.Brake && _phaseTime >= duration)
            Finish();
    }

    private void MoveDistance(float distance)
    {
        if (distance <= 0f)
        {
            if (_phase == Phase.Dash)
                BeginBrake(_dashSpeed);
            else
                EndMovement();
            return;
        }

        bool hasContact = FindContact(distance + ContactSkin, out Contact contact);
        float safeDistance = hasContact
            ? Mathf.Clamp(contact.Distance - ContactSkin, 0f, distance)
            : distance;
        Vector3 actualMovement = _movement.MoveDirect(_direction * safeDistance);
        _distanceMoved += actualMovement.magnitude;
        float forwardDistance = Mathf.Max(0f, Vector3.Dot(actualMovement, _direction));
        float blockingDistance = hasContact ? contact.Distance : distance + ContactSkin;
        PushObjectsBefore(Mathf.Min(blockingDistance, forwardDistance + ContactSkin));

        if (hasContact && forwardDistance >= safeDistance - ContactTolerance)
        {
            if (contact.IsWall)
                EnterWallStun();
            else if (contact.IsObstacle)
                BeginBrake(0f);
            else
                HitPlayer(contact);
        }
        else if (safeDistance > 0.001f && forwardDistance < safeDistance * 0.2f)
        {
            _blockedTime += Time.deltaTime;
            if (_blockedTime >= BlockedMovementGrace)
            {
                // NavMesh remains authoritative at ledges and disconnected surfaces.
                if (_phase == Phase.Brake)
                    EndMovement();
                else
                    BeginBrake(0f);
            }
        }
        else
            _blockedTime = 0f;
    }

    private void BeginBrake(float speed)
    {
        _phase = Phase.Brake;
        _phaseTime = 0f;
        _brakeSpeed = speed;
        if (speed <= 0f) EndMovement();
    }

    private void HitPlayer(Contact contact)
    {
        _hasHitPlayer = true;
        BeginBrake(0f);
        _effectResolver.TryResolve(Time.unscaledTime, true);
        if (ChargeHitEffects == null || _effectResolver.Service == null)
        {
            Debug.LogWarning("MeleeChargeState: charge hit effects or effect service are missing.", _owner);
            return;
        }

        _effectResolver.Service.Apply(ChargeHitEffects, new EffectContext(
            _owner.gameObject, contact.Collider, contact.Point, contact.Normal, _direction));
    }

    private void EnterWallStun()
    {
        EndMovement();
        _phase = Phase.WallStun;
        _phaseTime = 0f;
        _animator.FinishCharge();
        _animator.TryStun();
        _animator.IsInStun(true);
    }

    private void EndMovement()
    {
        if (_directMovementActive)
        {
            _movement.EndDirectMovement();
            _directMovementActive = false;
        }
        _movement.Stop();
    }

    private void Finish()
    {
        EndMovement();
        _animator.FinishCharge();
        IsFinished = true;
    }

    private bool FindContact(float distance, out Contact closest)
    {
        GetCapsule(out Vector3 pointA, out Vector3 pointB, out float radius);
        int mask = ChargeObstacleLayers.value | ChargeTargetLayers.value |
            ChargePushableLayers.value;
        closest = default;
        bool found = false;
        _pushContacts.Clear();

        Collider[] overlaps = _overlaps;
        int overlapCount = Physics.OverlapCapsuleNonAlloc(pointA, pointB, radius,
            overlaps, mask, QueryTriggerInteraction.Ignore);
        if (overlapCount == overlaps.Length)
        {
            overlaps = Physics.OverlapCapsule(pointA, pointB, radius, mask, QueryTriggerInteraction.Ignore);
            overlapCount = overlaps.Length;
        }

        Vector3 center = (pointA + pointB) * 0.5f;
        float bottom = Mathf.Min(pointA.y, pointB.y) - radius;
        for (int i = 0; i < overlapCount; i++)
        {
            Collider other = overlaps[i];
            if (!CreateContact(other, out Contact contact)) continue;

            Vector3 point = other.ClosestPoint(center);
            if ((contact.IsObstacle || contact.PushBody != null) &&
                (point.y <= bottom + ContactSkin * 2f ||
                !IsMovingInto(other, center))) continue;

            contact.Distance = 0f;
            contact.Point = point;
            contact.Normal = -_direction;
            CollectContact(contact, ref found, ref closest);
        }

        RaycastHit[] hits = _sweepHits;
        int hitCount = Physics.CapsuleCastNonAlloc(pointA, pointB, radius, _direction,
            hits, distance, mask, QueryTriggerInteraction.Ignore);
        if (hitCount == hits.Length)
        {
            hits = Physics.CapsuleCastAll(pointA, pointB, radius, _direction,
                distance, mask, QueryTriggerInteraction.Ignore);
            hitCount = hits.Length;
        }

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = hits[i];
            if (!CreateContact(hit.collider, out Contact contact)) continue;
            if (contact.IsObstacle && (hit.normal.y > 0.65f ||
                (hit.distance <= ContactSkin && !IsMovingInto(hit.collider, center)))) continue;

            contact.Distance = hit.distance;
            contact.Point = hit.point;
            contact.Normal = hit.normal;
            CollectContact(contact, ref found, ref closest);
        }
        return found;
    }

    private bool CreateContact(Collider other, out Contact contact)
    {
        contact = default;
        if (other == null || other.isTrigger || other.transform.IsChildOf(_owner.transform))
            return false;

        int layer = 1 << other.gameObject.layer;
        bool obstacleLayer = (ChargeObstacleLayers.value & layer) != 0;
        bool pushableLayer = (ChargePushableLayers.value & layer) != 0;
        contact.Collider = other;

        if (!obstacleLayer && (ChargeTargetLayers.value & layer) != 0)
            return !_hasHitPlayer;

        if (other.GetComponentInParent<Failsafe.Player.View.PlayerView>() != null ||
            other.GetComponentInParent<Enemy>() != null)
            return false;

        Rigidbody body = other.attachedRigidbody;
        if (body != null && !body.isKinematic)
        {
            if (_pushedBodies.Contains(body)) return false;
            if (!obstacleLayer && !pushableLayer) return false;

            if (pushableLayer && CanPush(body))
                contact.PushBody = body;
            else
                contact.IsObstacle = true;
            return true;
        }

        contact.IsWall = obstacleLayer && body == null;
        contact.IsObstacle = obstacleLayer || pushableLayer;
        return contact.IsObstacle;
    }

    private bool CanPush(Rigidbody body)
    {
        if (ChargePushSpeed <= 0f || body.mass > ChargePushMaxMass) return false;
        RigidbodyConstraints frozenHorizontal = RigidbodyConstraints.FreezePositionX |
            RigidbodyConstraints.FreezePositionZ;
        if ((body.constraints & frozenHorizontal) == frozenHorizontal) return false;

        Bounds bounds = default;
        bool foundCollider = false;
        foreach (Collider collider in body.GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled || collider.isTrigger || collider.attachedRigidbody != body) continue;
            if (foundCollider)
                bounds.Encapsulate(collider.bounds);
            else
            {
                bounds = collider.bounds;
                foundCollider = true;
            }
        }
        return foundCollider && Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) <=
            ChargePushMaxSize;
    }

    private bool IsMovingInto(Collider other, Vector3 bodyCenter)
    {
        Transform bodyTransform = _bodyCollider.transform;
        if (Physics.ComputePenetration(_bodyCollider, bodyTransform.position, bodyTransform.rotation,
            other, other.transform.position, other.transform.rotation, out Vector3 separation, out _))
            return separation.y <= 0.65f && Vector3.Dot(_direction, separation) < -0.05f;

        Vector3 towardContact = other.ClosestPoint(bodyCenter) - bodyCenter;
        towardContact.y = 0f;
        return towardContact.sqrMagnitude < 0.0001f ||
            Vector3.Dot(_direction, towardContact.normalized) > 0.05f;
    }

    private void CollectContact(Contact candidate, ref bool found, ref Contact closest)
    {
        if (candidate.PushBody != null)
            _pushContacts.Add(candidate);
        else
            ConsiderContact(candidate, ref found, ref closest);
    }

    private void PushObjectsBefore(float blockingDistance)
    {
        Vector3 bodyCenter = _bodyCollider.transform.TransformPoint(_bodyCollider.center);
        foreach (Contact contact in _pushContacts)
        {
            Rigidbody body = contact.PushBody;
            if (body == null || contact.Distance > blockingDistance + 0.0001f ||
                !_pushedBodies.Add(body)) continue;

            Vector3 outward = body.worldCenterOfMass - bodyCenter;
            outward.y = 0f;
            Vector3 pushDirection = (_direction + outward.normalized + Vector3.up * 0.2f).normalized;
            body.AddForce(pushDirection * Mathf.Max(0f, ChargePushSpeed), ForceMode.VelocityChange);
        }
    }

    private static void ConsiderContact(Contact candidate, ref bool found, ref Contact closest)
    {
        bool nearer = !found || candidate.Distance < closest.Distance - 0.0001f;
        bool wallAtSameDistance = found && candidate.IsWall && !closest.IsWall &&
            Mathf.Abs(candidate.Distance - closest.Distance) <= 0.0001f;
        if (!nearer && !wallAtSameDistance) return;

        closest = candidate;
        found = true;
    }

    private void GetCapsule(out Vector3 pointA, out Vector3 pointB, out float radius)
    {
        Transform bodyTransform = _bodyCollider.transform;
        Vector3 scale = bodyTransform.lossyScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        int axis = _bodyCollider.direction;
        Vector3 localAxis = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        float radiusScale = Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
        float bodyRadius = _bodyCollider.radius * radiusScale;
        radius = Mathf.Max(0.001f, bodyRadius - ContactSkin);
        float halfSegment = Mathf.Max(0f, _bodyCollider.height * scale[axis] * 0.5f - bodyRadius);
        Vector3 center = bodyTransform.TransformPoint(_bodyCollider.center);
        Vector3 offset = bodyTransform.rotation * localAxis * halfSegment;
        pointA = center - offset;
        pointB = center + offset;
    }
}
