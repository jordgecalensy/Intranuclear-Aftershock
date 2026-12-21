using Failsafe.Scripts.EffectSystem;
using UnityEngine;

[CreateAssetMenu(menuName = "Combat/Strategies/Projectile")]
public class ProjectileStrategy : WeaponStrategy
{
    public GameObject projectilePrefab;

    [Header("Projectile Impact Physics")]
    [Tooltip("Отдельный пакет физических эффектов попадания. Его сила масштабируется через WeaponStats Hit Force.")]
    [SerializeField] private EffectBundle _impactPhysicsEffects;

    [Header("Projectile Flight Physics Field")]
    [Tooltip("Радиус движущейся сферы, которая ищет Rigidbody вокруг траектории снаряда.")]
    [SerializeField, Min(0f)] private float _flightFieldRadius;

    [Tooltip("Однократный импульс, расталкивающий каждый Rigidbody от траектории снаряда.")]
    [SerializeField, Min(0f)] private float _flightFieldImpulse;

    public override bool Fire(WeaponController controller, Vector3 targetPoint)
    {
        if (projectilePrefab == null)
        {
            Debug.LogError($"[{nameof(ProjectileStrategy)}] Projectile prefab is not assigned.", this);
            return false;
        }

        if (controller.firePoint == null)
        {
            Debug.LogError($"[{nameof(ProjectileStrategy)}] FirePoint is not assigned.", controller);
            return false;
        }

        if (stats == null)
        {
            Debug.LogError($"[{nameof(ProjectileStrategy)}] WeaponStats is not assigned.", this);
            return false;
        }

        Vector3 startPosition = controller.firePoint.position;
        Vector3 direction = targetPoint - startPosition;

        if (direction.sqrMagnitude <= 0.0001f)
            direction = controller.firePoint.forward;

        if (!projectilePrefab.TryGetComponent<Projectile>(out var prefab) ||
            !ProjectileSpawner.CanSpawn(prefab, stats.projectileSpeed))
        {
            Debug.LogError("[ProjectileStrategy] Check root Projectile component and speed.", projectilePrefab);
            return false;
        }

        ProjectileSpawner.Spawn(prefab, startPosition, direction,
            stats.projectileSpeed, stats.range, stats.hitMask,
            controller.gameObject, impactEffects, controller.Effects,
            power: stats.damage, impactForce: stats.hitForce, impactPhysicsEffects: _impactPhysicsEffects,
            flightFieldRadius: _flightFieldRadius, flightFieldImpulse: _flightFieldImpulse);

        return true;
    }

    private void OnValidate()
    {
        _flightFieldRadius = Mathf.Max(0f, _flightFieldRadius);
        _flightFieldImpulse = Mathf.Max(0f, _flightFieldImpulse);
    }
}
