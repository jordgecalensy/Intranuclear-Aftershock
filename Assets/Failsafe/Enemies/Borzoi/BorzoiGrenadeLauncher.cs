using System;
using Failsafe.Enemies.Modular;
using Failsafe.Scripts.Damage;
using Failsafe.Scripts.EffectSystem;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;

[DisallowMultipleComponent]
public sealed class BorzoiGrenadeLauncher : MonoBehaviour
{
    private static readonly int GrenadesSpent = Animator.StringToHash("GrenadesSpent");

    [SerializeField] private Animator _animator;
    [SerializeField] private FragGrenadeObject _grenadePrefab;
    [SerializeField] private BorzoiFlashGrenade _flashGrenadePrefab;
    [SerializeField] private ThrowGrenadeData _throwData;
    [SerializeField] private Transform _launchPoint;
    [SerializeField] private WeakPoint _beltWeakPoint;
    private int _grenadesPerBelt;
    private int _flashGrenadesPerBelt;
    private float _minRange;
    private float _maxRange;
    private float _throwCooldown;
    private float _flightTime;
    private float _retreatSpeed;
    private EffectBundle _defensiveMeleeEffects;
    private float _spentMeleeDamageMultiplier;
    private float _spentMeleeCooldownMultiplier;
    private int _spinAttackEveryNSwings = 3;

    private int _remainingGrenades;
    private bool _hasReloaded;
    private int _depletedMeleeSwingCount;
    private Collider[] _ownerColliders;
    private IEffectApplicationService _effects;

    public bool IsReady =>
        isActiveAndEnabled && _animator != null && _grenadePrefab != null &&
        _throwData != null && _launchPoint != null;
    public bool NeedsReload => _remainingGrenades == 0 && !_hasReloaded;
    public bool IsDepleted => _remainingGrenades == 0 && _hasReloaded;
    public bool HasGrenades => IsReady && _remainingGrenades > 0;
    public float MinRange => _minRange;
    public float MaxRange => _maxRange;
    public float PreferredRange => Mathf.Lerp(_minRange, _maxRange, 0.3f);
    public float RetreatSpeed => _retreatSpeed;
    public float ThrowCooldown => _throwCooldown;
    public EffectBundle DefensiveMeleeEffects => HasGrenades ? _defensiveMeleeEffects : null;
    public float MeleeDamageMultiplier => IsDepleted ? _spentMeleeDamageMultiplier : 1f;
    public float MeleeCooldownMultiplier => IsDepleted ? _spentMeleeCooldownMultiplier : 1f;
    public bool ShouldUseSpinAttack =>
        IsDepleted &&
        _spinAttackEveryNSwings > 0 &&
        ((_depletedMeleeSwingCount + 1) % _spinAttackEveryNSwings == 0);

    private int BeltSize => Mathf.Max(1, _grenadesPerBelt);

    public event Action ReleaseRequested;
    public event Action ThrowFinished;
    public event Action ReloadFinished;

    [Inject]
    public void Construct(IEffectApplicationService effects) => _effects = effects;

    public void ApplyBalanceSettings(GrenadeLauncherModuleConfig settings)
    {
        _grenadesPerBelt = Mathf.Max(1, settings.GrenadesPerBelt);
        _flashGrenadesPerBelt = Mathf.Max(0, settings.FlashGrenadesPerBelt);
        _minRange = Mathf.Max(0f, settings.MinRange);
        _maxRange = Mathf.Max(_minRange, settings.MaxRange);
        _throwCooldown = Mathf.Max(0f, settings.ThrowCooldown);
        _flightTime = Mathf.Max(0.1f, settings.FlightTime);
        _retreatSpeed = Mathf.Max(0.1f, settings.RetreatSpeed);
        _defensiveMeleeEffects = settings.DefensiveMeleeEffects;
        _spentMeleeDamageMultiplier = Mathf.Max(1f, settings.SpentMeleeDamageMultiplier);
        _spentMeleeCooldownMultiplier = Mathf.Clamp(settings.SpentMeleeCooldownMultiplier, 0.1f, 1f);
        _spinAttackEveryNSwings = Mathf.Max(0, settings.SpinAttackEveryNSwings);
        _remainingGrenades = BeltSize;
        _hasReloaded = false;
        _depletedMeleeSwingCount = 0;
        SyncMeleeAnimatorVariant();
    }

    public void NotifyMeleeSwingCompleted()
    {
        if (!IsDepleted)
        {
            _depletedMeleeSwingCount = 0;
            SyncMeleeAnimatorVariant();
            return;
        }

        if (_spinAttackEveryNSwings > 0)
            _depletedMeleeSwingCount = (_depletedMeleeSwingCount + 1) % _spinAttackEveryNSwings;
        SyncMeleeAnimatorVariant();
    }

    private void SyncMeleeAnimatorVariant()
    {
        if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
            _animator.SetBool(GrenadesSpent, ShouldUseSpinAttack);
    }

    private void Awake()
    {
        _ownerColliders = GetComponentsInChildren<Collider>();
        if (_beltWeakPoint != null)
            _beltWeakPoint.ThresholdReached += DetonateBelt;
        if (!IsReady)
            Debug.LogError("Borzoi grenade launcher is missing a prefab, animator, throw data, or launch point.", this);
    }

    private void OnEnable()
    {
        SyncMeleeAnimatorVariant();
    }

    private void OnDestroy()
    {
        if (_beltWeakPoint != null)
            _beltWeakPoint.ThresholdReached -= DetonateBelt;
    }

    // Animation Events on the throw and reload clips.
    public void ReleaseGrenade() => ReleaseRequested?.Invoke();
    public void FinishGrenadeThrow() => ThrowFinished?.Invoke();
    public void FinishGrenadeReload() => ReloadFinished?.Invoke();

    public bool IsTooClose(Vector3 target) =>
        (target - transform.position).sqrMagnitude < _minRange * _minRange;

    public bool IsWithinMaxRange(Vector3 target, float extraMaxRange = 0f)
    {
        float effectiveMax = _maxRange + Mathf.Max(0f, extraMaxRange);
        return (target - transform.position).sqrMagnitude <= effectiveMax * effectiveMax;
    }

    public bool IsInRange(Vector3 target)
    {
        float distanceSquared = (target - transform.position).sqrMagnitude;
        return distanceSquared >= _minRange * _minRange && distanceSquared <= _maxRange * _maxRange;
    }

    public bool CanPlanThrow(Vector3 target) => TryPlanThrow(target, allowBelowMinRange: false, extraMaxRange: 0f, out _, out _);

    public bool CanPlanThrowWhileKiting(Vector3 target) => TryPlanThrow(target, allowBelowMinRange: true, extraMaxRange: 0f, out _, out _);

    private bool TryPlanThrow(
        Vector3 target,
        bool allowBelowMinRange,
        float extraMaxRange,
        out BaseGrеnadeObject prefab,
        out Vector3 velocity)
    {
        prefab = _grenadePrefab;
        velocity = default;
        float effectiveMax = _maxRange + Mathf.Max(0f, extraMaxRange);
        float distSqr = (target - transform.position).sqrMagnitude;
        bool inAllowedRange = allowBelowMinRange
            ? distSqr <= effectiveMax * effectiveMax
            : distSqr >= _minRange * _minRange && distSqr <= effectiveMax * effectiveMax;
        if (!HasGrenades || !inAllowedRange)
            return false;

        int flashCount = Mathf.Clamp(_flashGrenadesPerBelt, 0, BeltSize - 1);
        bool isFlash = _flashGrenadePrefab != null && _remainingGrenades > BeltSize - flashCount;
        if (isFlash)
            prefab = _flashGrenadePrefab;

        float flightTime = Mathf.Clamp(_flightTime, 0.1f, Mathf.Max(0.1f, _throwData.GrenadeTimer - 0.1f));
        return BorzoiGrenadeAim.TryFindVelocity(_launchPoint.position, target, prefab.ExplosionRadius,
            flightTime, transform, isFlash, out velocity);
    }

    public bool TryThrowCommitted(Vector3 target, bool allowBelowMinRange, float extraMaxRange)
    {
        if (!TryPlanThrow(target, allowBelowMinRange, extraMaxRange, out var prefab, out Vector3 velocity))
            return false;

        Vector3 origin = _launchPoint.position;
        var grenade = SpawnGrenade(prefab, origin, _launchPoint.rotation);
        if (!grenade.TryGetComponent(out Rigidbody body))
        {
            Debug.LogError("Borzoi grenade prefab needs a Rigidbody.", prefab);
            Destroy(grenade.gameObject);
            return false;
        }

        grenade.gameObject.AddComponent<BorzoiGrenadeFlight>().Launch(body, _ownerColliders, velocity);
        grenade.ActivesionGranade(_throwData, false);
        if (_throwData.ThrowGrendeSfx.Guid != Guid.Empty)
            SoundUtils3D.Play(grenade.gameObject, _throwData.ThrowGrendeSfx);

        _remainingGrenades--;
        if (IsDepleted)
        {
            _depletedMeleeSwingCount = 0;
            SyncMeleeAnimatorVariant();
        }
        return true;
    }

    public void CompleteReload()
    {
        if (!NeedsReload)
            return;

        _hasReloaded = true;
        _remainingGrenades = BeltSize;
        if (_beltWeakPoint != null)
            _beltWeakPoint.gameObject.SetActive(false);
    }

    private void DetonateBelt()
    {
        if (_hasReloaded || _grenadePrefab == null)
            return;

        _remainingGrenades = 0;
        Transform belt = _beltWeakPoint.transform;
        belt.gameObject.SetActive(false);
        var grenade = SpawnGrenade(_grenadePrefab, belt.position, belt.rotation);
        grenade.Explosion(GetComponent<CapsuleCollider>());
    }

    private BaseGrеnadeObject SpawnGrenade(BaseGrеnadeObject prefab, Vector3 position, Quaternion rotation)
    {
        var grenade = Instantiate(prefab, position, rotation);
        if (grenade.gameObject.scene != gameObject.scene)
            SceneManager.MoveGameObjectToScene(grenade.gameObject, gameObject.scene);
        grenade.Construct(_effects);
        return grenade;
    }
}
