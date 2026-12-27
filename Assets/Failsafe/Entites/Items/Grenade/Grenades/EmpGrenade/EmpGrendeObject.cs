using System.Collections.Generic;
using Failsafe.Scripts.EffectSystem.Targets;
using UnityEngine;

public class EmpGrendeObject : BaseGrеnadeObject, IEmpSource
{
    private Vector3 _direction = new Vector3(0, 0, 0);
    private readonly HashSet<IEmpTarget> _empNotifiedTargets = new HashSet<IEmpTarget>();

    protected override void OnBundleExplosionEffectApplied(Collider hitInfo, Vector3 directionToEnemy)
    {
        CreateOnEnemyEffect(hitInfo);
        NotifyEmpTarget(hitInfo);
    }

    protected override void DamagebleExplosionEffect(Collider hitInfo)
    {
        base.DamagebleExplosionEffect(hitInfo);
        CreateOnEnemyEffect(hitInfo);
        NotifyEmpTarget(hitInfo);
    }

    protected override void PhysicsExplosionEffect(Collider hitInfo, Vector3 directionToEnemy) { }

    private void NotifyEmpTarget(Collider hitInfo)
    {
        if (hitInfo == null || Data == null)
            return;

        IEmpTarget target = hitInfo.GetComponent<IEmpTarget>() ?? hitInfo.GetComponentInParent<IEmpTarget>();
        if (target != null && _empNotifiedTargets.Add(target))
            target.OnEmpHit(_direction, Data.DurationOnEnemyEffect);
    }

    private void CreateOnEnemyEffect(Collider hitInfo)
    {
        if (Data.OnEnemyEffect == null)
            return;

        var onEnemyEffect = Instantiate(Data.OnEnemyEffect, hitInfo.transform);
        Destroy(onEnemyEffect, Data.DurationOnEnemyEffect);
    }
}
