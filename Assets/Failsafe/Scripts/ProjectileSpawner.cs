using Failsafe.Scripts.EffectSystem;
using UnityEngine;

public static class ProjectileSpawner
{
    public static bool CanSpawn(Projectile prefab, float speed)
    {
        return prefab != null && prefab.transform.parent == null &&
               prefab.enabled && prefab.gameObject.activeSelf && speed > 0f;
    }

    public static Projectile Spawn(
        Projectile prefab, Vector3 origin, Vector3 direction,
        float speed, float range, LayerMask hitMask,
        GameObject source, EffectBundle impactEffects, IEffectApplicationService effects,
        float power = 1f, float impactForce = 0f, EffectBundle impactPhysicsEffects = null,
        float flightFieldRadius = 0f, float flightFieldImpulse = 0f)
    {
        var projectile = Object.Instantiate(prefab, origin, Quaternion.LookRotation(direction));
        projectile.Initialize(speed, range, hitMask, power, impactForce,
            flightFieldRadius, flightFieldImpulse, source, impactEffects, impactPhysicsEffects, effects);
        return projectile;
    }
}
